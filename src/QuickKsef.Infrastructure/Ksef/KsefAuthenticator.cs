using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using QuickKsef.Application.Ksef;
using QuickKsef.Domain.Common;
using QuickKsef.Infrastructure.Ksef.Api;
using QuickKsef.Infrastructure.Ksef.TestEnvironment;

namespace QuickKsef.Infrastructure.Ksef;

/// <summary>
/// Gets an access token (JWT) for a company (uwierzytelnianie.md): challenge → proof of identity
/// (KSeF token or XAdES signature) → wait until KSeF verifies it → redeem the access token.
/// </summary>
internal sealed class KsefAuthenticator(
    KsefApi api,
    KsefEncryption encryption,
    IMemoryCache cache,
    TimeProvider timeProvider,
    IOptions<KsefOptions> options)
{
    private const string NipContext = "Nip";
    private const string AuthTokenNamespace = "http://ksef.mf.gov.pl/auth/token/2.1";

    // An access token is reused until shortly before it expires, instead of logging in for every request.
    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromMinutes(1);

    public async Task<string> GetAccessTokenAsync(KsefCredentials credentials, CancellationToken cancellationToken)
    {
        // The cache key contains a hash of the KSeF token, never the token itself.
        var cacheKey = $"ksef-access:{credentials.Nip.Value}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credentials.Token)))}";
        if (cache.TryGetValue(cacheKey, out string? cached) && cached is not null)
        {
            return cached;
        }

        var challenge = await api.GetChallengeAsync(cancellationToken);
        var (encryptedToken, publicKeyId) = await encryption.EncryptTokenAsync(
            credentials.Token, challenge.TimestampMs, cancellationToken);

        var started = await api.AuthenticateWithTokenAsync(
            new TokenAuthenticationRequest(
                challenge.Challenge, new ContextIdentifier(NipContext, credentials.Nip.Value), encryptedToken, publicKeyId),
            cancellationToken);

        var accessToken = await FinishAsync(started, cancellationToken);
        cache.Set(cacheKey, accessToken.Token, accessToken.ValidUntil - ExpiryMargin);
        return accessToken.Token;
    }

    /// <summary>TEST environment: logs in with a self-signed certificate and an XAdES-signed AuthTokenRequest.</summary>
    public async Task<string> GetAccessTokenWithCertificateAsync(
        Nip nip, X509Certificate2 certificate, CancellationToken cancellationToken)
    {
        var challenge = await api.GetChallengeAsync(cancellationToken);
        var request = AuthTokenRequest(challenge.Challenge, nip);
        var signed = XadesSigner.Sign(request, certificate, timeProvider.GetUtcNow());

        var started = await api.AuthenticateWithXadesAsync(signed, cancellationToken);
        return (await FinishAsync(started, cancellationToken)).Token;
    }

    /// <summary>The document to sign (auth/schemy/schemat_auth_v2-1.xsd). The NIP is read from the certificate.</summary>
    internal static string AuthTokenRequest(string challenge, Nip nip)
    {
        XNamespace ns = AuthTokenNamespace;
        return new XDocument(
            new XElement(ns + "AuthTokenRequest",
                new XElement(ns + "Challenge", challenge),
                new XElement(ns + "ContextIdentifier", new XElement(ns + "Nip", nip.Value)),
                new XElement(ns + "SubjectIdentifierType", "certificateSubject")))
            .ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Authentication is asynchronous: poll until KSeF has verified it, then redeem the access token.</summary>
    private async Task<TokenInfo> FinishAsync(AuthenticationInitResponse started, CancellationToken cancellationToken)
    {
        var authenticationToken = started.AuthenticationToken.Token;
        for (var poll = 0; poll < options.Value.MaxPolls; poll++)
        {
            var status = (await api.GetAuthenticationStatusAsync(
                started.ReferenceNumber, authenticationToken, cancellationToken)).Status;

            if (status.Code == KsefStatusCodes.Success)
            {
                return (await api.RedeemTokensAsync(authenticationToken, cancellationToken)).AccessToken;
            }

            if (status.Code != KsefStatusCodes.InProgress)
            {
                var details = status.Details is { Count: > 0 } d ? $" ({string.Join("; ", d)})" : string.Empty;
                throw new KsefException($"KSeF authentication failed: {status.Code} {status.Description}{details}");
            }

            await Task.Delay(options.Value.PollInterval, timeProvider, cancellationToken);
        }

        throw new KsefException("KSeF authentication did not finish in time.");
    }
}
