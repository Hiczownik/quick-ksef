using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using QuickKsef.Application.Ksef;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Infrastructure.Ksef;

/// <summary>
/// KSeF without a network, for tests and offline development (Ksef:Environment = Fake).
/// Every invoice is "accepted" on the first status check and gets a made-up KSeF number in the
/// official format, with a valid checksum.
/// </summary>
internal sealed class FakeKsefClient(TimeProvider timeProvider) : IKsefClient
{
    private const string FakeTokenPrefix = "fake-ksef-token-";
    private const int KsefNumberRandomLength = 12;
    private const int AcceptedCode = 200;

    private readonly ConcurrentDictionary<string, (Nip Seller, DateTimeOffset SentAt)> _sent = new();

    public bool CanCreateTestTokens => true;

    public string EnvironmentName => "Fake";

    /// <summary>Accepts any token except an empty one, so tests can also check the "refused" path.</summary>
    public Task VerifyCredentialsAsync(KsefCredentials credentials, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(credentials.Token) || credentials.Token.StartsWith("invalid", StringComparison.Ordinal)
            ? throw new KsefException("KSeF authentication failed: 450 Token unieważniony")
            : Task.CompletedTask;

    public Task<string> CreateTestTokenAsync(Nip nip, CancellationToken cancellationToken) =>
        Task.FromResult(FakeTokenPrefix + nip.Value);

    public Task<KsefSubmission> SendInvoiceAsync(KsefCredentials credentials, byte[] fa3Xml, CancellationToken cancellationToken)
    {
        var submission = new KsefSubmission($"fake-session-{Guid.NewGuid():N}", $"fake-invoice-{Guid.NewGuid():N}");
        _sent[submission.InvoiceReferenceNumber] = (credentials.Nip, timeProvider.GetUtcNow());
        return Task.FromResult(submission);
    }

    public Task<KsefInvoiceStatus> GetInvoiceStatusAsync(
        KsefCredentials credentials, KsefSubmission submission, CancellationToken cancellationToken)
    {
        if (!_sent.TryGetValue(submission.InvoiceReferenceNumber, out var sent))
        {
            throw new KsefException($"Unknown invoice reference {submission.InvoiceReferenceNumber}.");
        }

        var random = Guid.NewGuid().ToString("N")[..KsefNumberRandomLength].ToUpperInvariant();
        var date = sent.SentAt.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var ksefNumber = KsefNumber.FromData($"{sent.Seller.Value}-{date}-{random}");

        return Task.FromResult(new KsefInvoiceStatus(KsefInvoiceState.Accepted, AcceptedCode, "Sukces", ksefNumber.Value, []));
    }

    public Task<byte[]> GetUpoAsync(KsefCredentials credentials, KsefSubmission submission, CancellationToken cancellationToken) =>
        Task.FromResult(Encoding.UTF8.GetBytes(
            $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><FakeUpo invoice=\"{submission.InvoiceReferenceNumber}\" />"));
}
