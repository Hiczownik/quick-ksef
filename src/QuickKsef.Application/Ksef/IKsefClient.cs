using QuickKsef.Domain.Common;

namespace QuickKsef.Application.Ksef;

/// <summary>
/// The national e-invoicing system (KSeF), as the use cases need it. Implemented in Infrastructure
/// with the KSeF API 2.0; a fake implementation is used in tests and when no environment is configured.
/// </summary>
/// <remarks>Network and protocol failures throw <see cref="KsefException"/>; callers retry later.</remarks>
public interface IKsefClient
{
    /// <summary>True for the TEST environment, where a token can be created without a qualified signature.</summary>
    bool CanCreateTestTokens { get; }

    /// <summary>
    /// TEST environment only: creates a KSeF token for a NIP by logging in with a self-signed certificate,
    /// which only TEST accepts. In production the user generates the token in the Ministry's app.
    /// </summary>
    Task<string> CreateTestTokenAsync(Nip nip, CancellationToken cancellationToken);

    /// <summary>Logs in with the credentials, to check them before they are saved. Throws when KSeF refuses them.</summary>
    Task VerifyCredentialsAsync(KsefCredentials credentials, CancellationToken cancellationToken);

    /// <summary>The environment the client talks to, shown to the user ("Test", "Production"…).</summary>
    string EnvironmentName { get; }

    /// <summary>
    /// Sends one invoice (FA(3) XML) in its own interactive session and closes the session.
    /// KSeF processes it asynchronously: check the result with <see cref="GetInvoiceStatusAsync"/>.
    /// </summary>
    Task<KsefSubmission> SendInvoiceAsync(KsefCredentials credentials, byte[] fa3Xml, CancellationToken cancellationToken);

    Task<KsefInvoiceStatus> GetInvoiceStatusAsync(
        KsefCredentials credentials, KsefSubmission submission, CancellationToken cancellationToken);

    /// <summary>The UPO (official confirmation of receipt) of an accepted invoice: XML signed by the Ministry.</summary>
    Task<byte[]> GetUpoAsync(KsefCredentials credentials, KsefSubmission submission, CancellationToken cancellationToken);
}

/// <summary>What KSeF needs to let us act for a company: its NIP and a KSeF token with invoice permissions.</summary>
public sealed record KsefCredentials(Nip Nip, string Token)
{
    // The token is a secret: keep it out of logs and exception messages.
    public override string ToString() => $"KsefCredentials {{ Nip = {Nip.Value}, Token = *** }}";
}

/// <summary>Where a sent invoice can be found again: its session and its own reference number.</summary>
public sealed record KsefSubmission(string SessionReferenceNumber, string InvoiceReferenceNumber);

public enum KsefInvoiceState
{
    /// <summary>Received, not processed yet (codes 100, 150).</summary>
    Processing,

    /// <summary>Accepted with a KSeF number (code 200). From now on the invoice legally exists in KSeF.</summary>
    Accepted,

    /// <summary>Rejected (codes 4xx/5xx), e.g. a duplicate number or a schema error.</summary>
    Rejected,
}

public sealed record KsefInvoiceStatus(
    KsefInvoiceState State,
    int Code,
    string Description,
    string? KsefNumber,
    IReadOnlyList<string> Details);

/// <summary>KSeF couldn't be reached or answered unexpectedly. Not the user's fault; worth retrying later.</summary>
public sealed class KsefException : Exception
{
    public KsefException()
    {
    }

    public KsefException(string message) : base(message)
    {
    }

    public KsefException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
