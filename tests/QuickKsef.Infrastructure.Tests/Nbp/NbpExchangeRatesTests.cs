using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using QuickKsef.Application.Invoices;
using QuickKsef.Domain.Invoices;
using QuickKsef.Infrastructure.Nbp;

namespace QuickKsef.Infrastructure.Tests.Nbp;

/// <summary>Tests the client against a recorded response of the real NBP API, without calling it.</summary>
public sealed class NbpExchangeRatesTests : IDisposable
{
    // GET exchangerates/rates/a/eur/2026-11-13/2026-11-26/ (shortened): oldest first, business days only.
    private const string EurResponse = """
        {"table":"A","currency":"euro","code":"EUR","rates":[
        {"no":"228/A/NBP/2026","effectiveDate":"2026-11-24","mid":4.4633},
        {"no":"229/A/NBP/2026","effectiveDate":"2026-11-25","mid":4.4809},
        {"no":"230/A/NBP/2026","effectiveDate":"2026-11-26","mid":4.4802}]}
        """;

    private static readonly DateOnly SaleDay = new(2026, 11, 27);

    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    private NbpExchangeRates Create(StubHandler server) =>
        new(new HttpClient(server) { BaseAddress = new Uri("https://nbp.example/api/") }, _cache, NullLogger<NbpExchangeRates>.Instance);

    [Fact]
    public async Task Takes_the_last_rate_before_the_day()
    {
        var server = new StubHandler(HttpStatusCode.OK, EurResponse);

        var result = await Create(server).LastBeforeAsync("EUR", SaleDay, CancellationToken.None);

        Assert.Equal(new ExchangeRate("EUR", 4.4802m, "230/A/NBP/2026", new DateOnly(2026, 11, 26)), result.Value);
        // Two weeks back, up to the day before: the range always holds the last business day.
        Assert.Equal(
            "https://nbp.example/api/exchangerates/rates/a/eur/2026-11-13/2026-11-26/?format=json",
            server.Requests.Single().AbsoluteUri);
    }

    [Fact]
    public async Task Asks_nbp_only_once_per_currency_and_day()
    {
        var server = new StubHandler(HttpStatusCode.OK, EurResponse);
        var rates = Create(server);

        await rates.LastBeforeAsync("EUR", SaleDay, CancellationToken.None);
        await rates.LastBeforeAsync("EUR", SaleDay, CancellationToken.None);

        Assert.Single(server.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "404 NotFound - Not Found - Brak danych")] // no table in the range
    [InlineData(HttpStatusCode.ServiceUnavailable, "")]
    [InlineData(HttpStatusCode.OK, """{"table":"A","code":"EUR","rates":[]}""")]
    public async Task No_rate_means_the_invoice_cannot_be_issued_yet(HttpStatusCode status, string body)
    {
        var server = new StubHandler(status, body);

        var result = await Create(server).LastBeforeAsync("EUR", SaleDay, CancellationToken.None);

        Assert.Equal(ExchangeRateErrors.Unavailable, result.Error);
    }

    [Fact]
    public async Task Network_failure_is_reported_and_not_cached()
    {
        var failing = new StubHandler(new HttpRequestException("Connection refused"));

        var result = await Create(failing).LastBeforeAsync("EUR", SaleDay, CancellationToken.None);

        Assert.Equal(ExchangeRateErrors.Unavailable, result.Error);
        var working = new StubHandler(HttpStatusCode.OK, EurResponse);
        Assert.True((await Create(working).LastBeforeAsync("EUR", SaleDay, CancellationToken.None)).IsSuccess);
    }

    public void Dispose() => _cache.Dispose();

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpResponseMessage> _respond;

        public StubHandler(HttpStatusCode status, string body) =>
            _respond = () => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        public StubHandler(Exception exception) => _respond = () => throw exception;

        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(_respond());
        }
    }
}
