using Microsoft.Extensions.Options;
using QuickKsef.Application.Ksef;
using QuickKsef.Domain.Common;
using QuickKsef.Infrastructure.Ksef.Api;
using QuickKsef.Infrastructure.Ksef.Fa3;
using QuickKsef.Infrastructure.Ksef.TestEnvironment;

namespace QuickKsef.Infrastructure.Ksef;

/// <summary>The real KSeF API 2.0 client: our own thin implementation of the flows the app needs.</summary>
internal sealed class KsefClient(
    KsefApi api,
    KsefAuthenticator authenticator,
    KsefEncryption encryption,
    TimeProvider timeProvider,
    IOptions<KsefOptions> options) : IKsefClient
{
    /// <summary>A token for this app only needs to send and read invoices, nothing else (least privilege).</summary>
    private static readonly string[] TokenPermissions = ["InvoiceWrite", "InvoiceRead"];
    private const string TestTokenDescription = "QuickKsef (TEST environment)";

    public bool CanCreateTestTokens => options.Value.Environment == KsefEnvironment.Test;

    public string EnvironmentName => options.Value.Environment.ToString();

    public async Task VerifyCredentialsAsync(KsefCredentials credentials, CancellationToken cancellationToken) =>
        await authenticator.GetAccessTokenAsync(credentials, cancellationToken);

    public async Task<string> CreateTestTokenAsync(Nip nip, CancellationToken cancellationToken)
    {
        if (!CanCreateTestTokens)
        {
            throw new InvalidOperationException("Self-signed certificates are accepted only by the KSeF TEST environment.");
        }

        using var certificate = KsefTestCertificate.Create(nip, timeProvider);
        var accessToken = await authenticator.GetAccessTokenWithCertificateAsync(nip, certificate, cancellationToken);

        var generated = await api.GenerateTokenAsync(
            new GenerateTokenRequest(TokenPermissions, TestTokenDescription), accessToken, cancellationToken);

        // A new token is "Pending" until KSeF has activated it and assigned its permissions.
        for (var poll = 0; poll < options.Value.MaxPolls; poll++)
        {
            var status = await api.GetTokenStatusAsync(generated.ReferenceNumber, accessToken, cancellationToken);
            if (status.Status == KsefTokenStatus.Active)
            {
                return generated.Token;
            }

            if (status.Status != KsefTokenStatus.Pending)
            {
                throw new KsefException($"KSeF could not activate the token: {status.Status}.");
            }

            await Task.Delay(options.Value.PollInterval, timeProvider, cancellationToken);
        }

        throw new KsefException("The KSeF token was not activated in time.");
    }

    public async Task<KsefSubmission> SendInvoiceAsync(
        KsefCredentials credentials, byte[] fa3Xml, CancellationToken cancellationToken)
    {
        var accessToken = await authenticator.GetAccessTokenAsync(credentials, cancellationToken);
        var sessionKey = await encryption.NewSessionKeyAsync(cancellationToken);

        var session = await api.OpenOnlineSessionAsync(
            new OpenOnlineSessionRequest(
                new FormCode(Fa3Schema.SystemCode, Fa3Schema.SchemaVersion, Fa3Schema.FormValue),
                new EncryptionInfo(
                    sessionKey.EncryptedKey, Convert.ToBase64String(sessionKey.InitializationVector), sessionKey.PublicKeyId)),
            accessToken,
            cancellationToken);

        var encrypted = KsefEncryption.EncryptAes(fa3Xml, sessionKey);
        var sent = await api.SendInvoiceAsync(
            session.ReferenceNumber,
            new SendInvoiceRequest(
                KsefEncryption.Sha256Base64(fa3Xml),
                fa3Xml.Length,
                KsefEncryption.Sha256Base64(encrypted),
                encrypted.Length,
                Convert.ToBase64String(encrypted)),
            accessToken,
            cancellationToken);

        // One invoice per session: closing it right away starts the UPO; the invoice's status stays available.
        await api.CloseOnlineSessionAsync(session.ReferenceNumber, accessToken, cancellationToken);

        return new KsefSubmission(session.ReferenceNumber, sent.ReferenceNumber);
    }

    public async Task<KsefInvoiceStatus> GetInvoiceStatusAsync(
        KsefCredentials credentials, KsefSubmission submission, CancellationToken cancellationToken)
    {
        var accessToken = await authenticator.GetAccessTokenAsync(credentials, cancellationToken);
        var response = await api.GetInvoiceStatusAsync(
            submission.SessionReferenceNumber, submission.InvoiceReferenceNumber, accessToken, cancellationToken);

        return ToStatus(response);
    }

    public async Task<byte[]> GetUpoAsync(
        KsefCredentials credentials, KsefSubmission submission, CancellationToken cancellationToken)
    {
        var accessToken = await authenticator.GetAccessTokenAsync(credentials, cancellationToken);
        return await api.GetInvoiceUpoAsync(
            submission.SessionReferenceNumber, submission.InvoiceReferenceNumber, accessToken, cancellationToken);
    }

    /// <summary>Status codes from the documentation of GET /sessions/{ref}/invoices/{invoiceRef}.</summary>
    internal static KsefInvoiceStatus ToStatus(InvoiceStatusResponse response)
    {
        var status = response.Status;
        var state = status.Code switch
        {
            KsefStatusCodes.InProgress or KsefStatusCodes.Processing => KsefInvoiceState.Processing,
            KsefStatusCodes.Success => KsefInvoiceState.Accepted,
            _ => KsefInvoiceState.Rejected,
        };

        return new KsefInvoiceStatus(
            state,
            status.Code,
            status.Description,
            state == KsefInvoiceState.Accepted ? response.KsefNumber : null,
            status.Details ?? []);
    }
}
