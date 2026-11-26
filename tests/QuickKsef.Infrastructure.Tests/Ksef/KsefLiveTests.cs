using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using QuickKsef.Application.Ksef;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;
using QuickKsef.Infrastructure.Ksef;
using QuickKsef.Infrastructure.Ksef.Api;
using QuickKsef.Infrastructure.Ksef.Fa3;
using Xunit.Abstractions;

namespace QuickKsef.Infrastructure.Tests.Ksef;

/// <summary>Runs only when KSEF_LIVE_TESTS=1: these tests talk to the Ministry's real TEST environment.</summary>
public sealed class LiveKsefFactAttribute : FactAttribute
{
    public const string Variable = "KSEF_LIVE_TESTS";

    public LiveKsefFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(Variable) != "1")
        {
            Skip = $"Talks to the real KSeF TEST environment. Set {Variable}=1 to run.";
        }
    }
}

/// <summary>
/// The whole flow against https://api-test.ksef.mf.gov.pl: create a token with a self-signed certificate,
/// authenticate with it, send an FA(3) invoice, wait for its KSeF number, download the UPO.
/// TEST data is shared by everyone, so the seller NIP and the invoice number are random.
/// </summary>
public sealed class KsefLiveTests : IDisposable
{
    private readonly ITestOutputHelper _output;

    private static readonly TimeSpan ProcessingTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan StatusPollInterval = TimeSpan.FromSeconds(2);
    private const int MaxSequenceNumber = 999_999;

    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly HttpClient _http;
    private readonly KsefClient _client;

    public KsefLiveTests(ITestOutputHelper output)
    {
        _output = output;
        var options = Options.Create(new KsefOptions { Environment = KsefEnvironment.Test, MaxPolls = 60 });
        _http = new HttpClient { BaseAddress = options.Value.BaseAddress };
        var api = new KsefApi(_http);
        var encryption = new KsefEncryption(api, _cache, TimeProvider.System);
        var authenticator = new KsefAuthenticator(api, encryption, _cache, TimeProvider.System, options);
        _client = new KsefClient(api, authenticator, encryption, TimeProvider.System, options);
    }

    [LiveKsefFact]
    public async Task Sends_an_invoice_and_gets_a_ksef_number_and_upo()
    {
        var sellerNip = RandomNip();
        var token = await _client.CreateTestTokenAsync(sellerNip, CancellationToken.None);
        var credentials = new KsefCredentials(sellerNip, token);

        var xml = new Fa3InvoiceWriter().WriteFa3(IssuedInvoice(sellerNip), DateTimeOffset.UtcNow);
        var submission = await _client.SendInvoiceAsync(credentials, xml, CancellationToken.None);

        var status = await WaitUntilProcessedAsync(credentials, submission);
        Assert.True(
            status.State == KsefInvoiceState.Accepted,
            $"Rejected: {status.Code} {status.Description} {string.Join("; ", status.Details)}");
        var ksefNumber = KsefNumber.Create(status.KsefNumber).Value;
        Assert.StartsWith(sellerNip.Value, ksefNumber.Value, StringComparison.Ordinal);

        var upo = Encoding.UTF8.GetString(await _client.GetUpoAsync(credentials, submission, CancellationToken.None));
        Assert.Contains(ksefNumber.Value, upo, StringComparison.Ordinal);

        _output.WriteLine($"Seller NIP: {sellerNip.Value}");
        _output.WriteLine($"Session: {submission.SessionReferenceNumber}, invoice: {submission.InvoiceReferenceNumber}");
        _output.WriteLine($"Status: {status.Code} {status.Description}, KSeF number: {ksefNumber.Value}");
        var signed = upo.Contains("Signature", StringComparison.Ordinal);
        _output.WriteLine($"UPO: {upo.Length} characters, signed by the Ministry: {signed}");
    }

    private async Task<KsefInvoiceStatus> WaitUntilProcessedAsync(KsefCredentials credentials, KsefSubmission submission)
    {
        var deadline = DateTimeOffset.UtcNow + ProcessingTimeout;
        while (true)
        {
            var status = await _client.GetInvoiceStatusAsync(credentials, submission, CancellationToken.None);
            if (status.State != KsefInvoiceState.Processing || DateTimeOffset.UtcNow > deadline)
            {
                return status;
            }
            await Task.Delay(StatusPollInterval);
        }
    }

    private static Invoice IssuedInvoice(Nip sellerNip)
    {
        var today = PolishCalendar.Today(TimeProvider.System);
        var seller = new InvoiceParty("QuickKsef Test Sp. z o.o.", sellerNip, Address.Create("ul. Testowa 1", "00-001", "Warszawa").Value);
        var buyer = new InvoiceParty("Odbiorca Testowy", RandomNip(), Address.Create("ul. Polna 2", "31-147", "Kraków").Value);
        var content = InvoiceContent.Create(
            seller,
            BankAccountNumber.Create("61109010140000071219812874").Value,
            buyer,
            today,
            today.AddDays(14),
            PaymentMethod.Transfer,
            "art. 43 ust. 1 pkt 29 lit. b ustawy o VAT",
            [
                new InvoiceLineInput("Programowanie aplikacji", 1.5m, "h", 33.33m, "23"),
                new InvoiceLineInput("Szkolenie", 1m, "usł.", 2500m, "zw"),
                new InvoiceLineInput("Książka", 2m, "szt.", 89.99m, "5"),
            ],
            new ValidationErrors()).Value;

        var invoice = Invoice.CreateDraft(Guid.NewGuid(), content, DateTimeOffset.UtcNow);
        // A random number in this month, so it can't collide with another integrator's invoice for the same NIP.
        invoice.Issue(today, Random.Shared.Next(1, MaxSequenceNumber));
        return invoice;
    }

    /// <summary>A random NIP with a valid checksum (the docs ask for random NIPs on TEST).</summary>
    internal static Nip RandomNip()
    {
        while (true)
        {
            var digits = string.Concat(Enumerable.Range(0, 9).Select(_ => Random.Shared.Next(0, 10)));
            for (var check = 0; check < 10; check++)
            {
                var result = Nip.Create(digits + check);
                if (result.IsSuccess)
                {
                    return result.Value;
                }
            }
        }
    }

    public void Dispose()
    {
        _cache.Dispose();
        _http.Dispose();
    }
}
