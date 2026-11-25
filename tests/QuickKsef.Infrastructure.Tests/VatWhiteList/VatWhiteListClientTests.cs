using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using QuickKsef.Application.Contractors;
using QuickKsef.Domain.Common;
using QuickKsef.Infrastructure.VatWhiteList;

namespace QuickKsef.Infrastructure.Tests.VatWhiteList;

/// <summary>
/// Tests the client against recorded responses of the real API, without calling it.
/// </summary>
public sealed class VatWhiteListClientTests : IDisposable
{
    // Shortened response of the real API for the Ministry of Finance's own NIP.
    private const string FoundResponse = """
        {"result":{"subject":{"name":"MINISTERSTWO FINANSÓW","nip":"5260250274","statusVat":"Czynny",
        "regon":"000002217","residenceAddress":"ŚWIĘTOKRZYSKA 12, 00-916 WARSZAWA","workingAddress":null,
        "accountNumbers":["59101010100075912222000000"],"hasVirtualAccounts":true},
        "requestDateTime":"25-11-2026 22:14:57","requestId":"pqPAT-99c50j9"}}
        """;

    private const string NotFoundResponse = """
        {"result":{"subject":null,"requestDateTime":"25-11-2026 22:14:57","requestId":"sxctT-99c50j9"}}
        """;

    private static readonly Nip MinistryNip = Nip.Create("5260250274").Value;

    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    [Fact]
    public async Task Maps_a_found_subject()
    {
        var server = new StubHandler(HttpStatusCode.OK, FoundResponse);

        var result = await CreateClient(server).FindByNipAsync(MinistryNip, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            new VatSubject("MINISTERSTWO FINANSÓW", "5260250274", VatStatus.Active, "ŚWIĘTOKRZYSKA 12", "00-916", "WARSZAWA"),
            result.Value);
    }

    [Fact]
    public async Task Uses_working_address_when_there_is_no_registered_office()
    {
        var soleTrader = FoundResponse
            .Replace("\"residenceAddress\":\"ŚWIĘTOKRZYSKA 12, 00-916 WARSZAWA\"", "\"residenceAddress\":null", StringComparison.Ordinal)
            .Replace("\"workingAddress\":null", "\"workingAddress\":\"KRZYWA 5, 31-147 KRAKÓW\"", StringComparison.Ordinal)
            .Replace("Czynny", "Zwolniony", StringComparison.Ordinal);

        var result = await CreateClient(new StubHandler(HttpStatusCode.OK, soleTrader))
            .FindByNipAsync(MinistryNip, CancellationToken.None);

        Assert.Equal("KRAKÓW", result.Value.City);
        Assert.Equal(VatStatus.Exempt, result.Value.Status);
    }

    [Fact]
    public async Task Asks_for_the_nip_on_the_current_polish_date()
    {
        var server = new StubHandler(HttpStatusCode.OK, FoundResponse);
        // 23:30 UTC in winter is already the next day in Poland (UTC+1).
        var lateEvening = new FixedTime(new DateTimeOffset(2026, 11, 25, 23, 30, 0, TimeSpan.Zero));

        await CreateClient(server, lateEvening).FindByNipAsync(MinistryNip, CancellationToken.None);

        Assert.Equal("/api/search/nip/5260250274?date=2026-11-26", server.Requests.Single().PathAndQuery);
    }

    [Fact]
    public async Task Not_found_is_reported_and_cached()
    {
        var server = new StubHandler(HttpStatusCode.OK, NotFoundResponse);
        var client = CreateClient(server);

        var first = await client.FindByNipAsync(MinistryNip, CancellationToken.None);
        var second = await client.FindByNipAsync(MinistryNip, CancellationToken.None);

        Assert.Equal(VatWhiteListErrors.NotFound, first.Error);
        Assert.Equal(VatWhiteListErrors.NotFound, second.Error);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task Found_subject_is_cached()
    {
        var server = new StubHandler(HttpStatusCode.OK, FoundResponse);
        var client = CreateClient(server);

        await client.FindByNipAsync(MinistryNip, CancellationToken.None);
        var second = await client.FindByNipAsync(MinistryNip, CancellationToken.None);

        Assert.True(second.IsSuccess);
        Assert.Single(server.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "oops")]
    [InlineData(HttpStatusCode.BadRequest, """{"message":"Nieprawidłowy NIP.","code":"WL-115"}""")]
    [InlineData(HttpStatusCode.OK, "<html>not json</html>")]
    public async Task Error_responses_are_reported_as_unavailable_and_not_cached(HttpStatusCode status, string body)
    {
        var server = new StubHandler(status, body);
        var client = CreateClient(server);

        var first = await client.FindByNipAsync(MinistryNip, CancellationToken.None);
        await client.FindByNipAsync(MinistryNip, CancellationToken.None);

        Assert.Equal(VatWhiteListErrors.Unavailable, first.Error);
        Assert.Equal(2, server.Requests.Count);
    }

    [Fact]
    public async Task Network_failure_is_reported_as_unavailable()
    {
        var server = new StubHandler(new HttpRequestException("No route to host"));

        var result = await CreateClient(server).FindByNipAsync(MinistryNip, CancellationToken.None);

        Assert.Equal(VatWhiteListErrors.Unavailable, result.Error);
    }

    private VatWhiteListClient CreateClient(StubHandler server, TimeProvider? time = null)
    {
        var http = new HttpClient(server) { BaseAddress = new Uri("https://wl-api.example/") };
        var options = Options.Create(new VatWhiteListOptions { BaseAddress = http.BaseAddress });

        return new VatWhiteListClient(
            http, _cache, time ?? TimeProvider.System, options, NullLogger<VatWhiteListClient>.Instance);
    }

    public void Dispose() => _cache.Dispose();

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpResponseMessage> _respond;

        public StubHandler(HttpStatusCode status, string body) =>
            _respond = () => new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };

        public StubHandler(Exception exception) => _respond = () => throw exception;

        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(_respond());
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
