using System.Buffers.Text;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuickKsef.Domain.Common;
using QuickKsef.Infrastructure.Persistence;

namespace QuickKsef.Api.IntegrationTests.Ksef;

/// <summary>
/// The KSeF flow through the API, with the fake KSeF client and the real background job server
/// (Hangfire on the test SQL Server): connect, send, wait for the KSeF number, download the UPO.
/// </summary>
[Collection(ApiTestGroup.Name)]
public class KsefTests(QuickKsefApiFactory factory)
{
    private const string SellerNip = "5260250274";
    private static readonly TimeSpan JobTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    private static readonly DateOnly Today = PolishCalendar.Today(TimeProvider.System);

    private async Task<(HttpClient Client, Guid ContractorId)> CreateSellerAsync()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        (await client.PutAsJsonAsync("/api/company", new
        {
            name = "Kowalski IT",
            nip = SellerNip,
            street = "ul. Prosta 12/4",
            postalCode = "00-850",
            city = "Warszawa",
        })).EnsureSuccessStatusCode();

        var contractor = await client.PostAsJsonAsync("/api/contractors", new
        {
            name = "Nowak Sp. z o.o.",
            nip = "7740001454",
            street = "ul. Długa 1",
            postalCode = "31-147",
            city = "Kraków",
        });
        contractor.EnsureSuccessStatusCode();
        return (client, (await contractor.Content.ReadFromJsonAsync<IdDto>())!.Id);
    }

    private static async Task<Guid> IssueInvoiceAsync(HttpClient client, Guid contractorId)
    {
        var draft = await client.PostAsJsonAsync("/api/invoices", new
        {
            contractorId,
            saleDate = Today,
            dueDate = Today.AddDays(14),
            paymentMethod = "Cash",
            lines = new[] { new { name = "Programowanie", quantity = 10, unit = "h", unitNetPrice = 150m, vatRate = "23" } },
        });
        draft.EnsureSuccessStatusCode();
        var id = (await draft.Content.ReadFromJsonAsync<IdDto>())!.Id;
        (await client.PostAsync($"/api/invoices/{id}/issue", null)).EnsureSuccessStatusCode();
        return id;
    }

    private static async Task<InvoiceDto> WaitForAsync(HttpClient client, Guid id, Func<InvoiceDto, bool> condition)
    {
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            var invoice = (await client.GetFromJsonAsync<InvoiceDto>($"/api/invoices/{id}"))!;
            if (condition(invoice) || stopwatch.Elapsed > JobTimeout)
            {
                return invoice;
            }
            await Task.Delay(PollInterval);
        }
    }

    [Fact]
    public async Task Connecting_requires_a_company_profile()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsync("/api/company/ksef/test-token", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Test_token_connects_the_company_and_is_stored_encrypted()
    {
        var (client, _) = await CreateSellerAsync();

        var response = await client.PostAsync("/api/company/ksef/test-token", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var connection = await response.Content.ReadFromJsonAsync<ConnectionDto>();
        Assert.True(connection!.Connected);
        Assert.Equal("Fake", connection.Environment);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuickKsefDbContext>();
        var stored = await db.Companies.AsNoTracking()
            .Where(c => c.KsefConnectedAt != null)
            .Select(c => c.ProtectedKsefToken)
            .ToListAsync();
        Assert.All(stored, token => Assert.DoesNotContain("fake-ksef-token", token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Refused_token_is_reported_on_the_token_field_and_not_saved()
    {
        var (client, _) = await CreateSellerAsync();

        var response = await client.PutAsJsonAsync("/api/company/ksef", new { token = "invalid-token" });
        var connection = await client.GetFromJsonAsync<ConnectionDto>("/api/company/ksef");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDto>();
        Assert.Contains("did not accept", problem!.Errors["token"][0], StringComparison.Ordinal);
        Assert.False(connection!.Connected);
    }

    [Fact]
    public async Task Pasted_token_connects_and_disconnect_removes_it()
    {
        var (client, _) = await CreateSellerAsync();

        var connect = await client.PutAsJsonAsync("/api/company/ksef", new { token = "20261126-EC-PASTED-TOKEN" });
        var disconnect = await client.DeleteAsync("/api/company/ksef");

        Assert.True((await connect.Content.ReadFromJsonAsync<ConnectionDto>())!.Connected);
        Assert.False((await disconnect.Content.ReadFromJsonAsync<ConnectionDto>())!.Connected);
    }

    [Fact]
    public async Task Sending_requires_a_ksef_connection()
    {
        var (client, contractorId) = await CreateSellerAsync();
        var id = await IssueInvoiceAsync(client, contractorId);

        var response = await client.PostAsync($"/api/invoices/{id}/ksef", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Ksef.NotConnected", (await response.Content.ReadFromJsonAsync<ProblemDto>())!.Code);
    }

    [Fact]
    public async Task Invoice_is_sent_in_the_background_and_gets_a_ksef_number_and_upo()
    {
        var (client, contractorId) = await CreateSellerAsync();
        (await client.PostAsync("/api/company/ksef/test-token", null)).EnsureSuccessStatusCode();
        var id = await IssueInvoiceAsync(client, contractorId);

        var response = await client.PostAsync($"/api/invoices/{id}/ksef", null);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("Sending", (await response.Content.ReadFromJsonAsync<InvoiceDto>())!.Ksef.Status);

        var done = await WaitForAsync(client, id, i => i.Ksef.HasUpo);
        Assert.Equal("Accepted", done.Ksef.Status);
        Assert.StartsWith($"{SellerNip}-", done.Ksef.KsefNumber, StringComparison.Ordinal);
        Assert.NotNull(done.Ksef.AcceptedAt);

        var upo = await client.GetAsync($"/api/invoices/{id}/upo");
        Assert.Equal(HttpStatusCode.OK, upo.StatusCode);
        Assert.Equal("application/xml", upo.Content.Headers.ContentType!.MediaType);

        var list = await client.GetFromJsonAsync<PageDto>("/api/invoices?status=Issued");
        Assert.Equal("Accepted", list!.Items.Single(i => i.Id == id).KsefStatus);
    }

    [Fact]
    public async Task Sent_invoice_gets_a_verification_link_to_the_exact_file_sent()
    {
        var (client, contractorId) = await CreateSellerAsync();
        (await client.PostAsync("/api/company/ksef/test-token", null)).EnsureSuccessStatusCode();
        var id = await IssueInvoiceAsync(client, contractorId);

        var before = await client.GetFromJsonAsync<InvoiceDto>($"/api/invoices/{id}");
        Assert.Null(before!.Ksef.VerificationUrl); // not in KSeF yet: no code

        (await client.PostAsync($"/api/invoices/{id}/ksef", null)).EnsureSuccessStatusCode();
        var done = await WaitForAsync(client, id, i => i.Ksef.Status == "Accepted");

        // The XML download is now the file that was sent: the same bytes every time, though it holds a timestamp.
        var xml = await client.GetByteArrayAsync($"/api/invoices/{id}/xml");
        Assert.Equal(xml, await client.GetByteArrayAsync($"/api/invoices/{id}/xml"));

        // KOD I: {address}/invoice/{seller NIP}/{issue date DD-MM-RRRR}/{SHA-256 of that file, Base64URL}.
        var issueDate = Today.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
        Assert.Equal(
            $"https://qr-test.ksef.mf.gov.pl/invoice/{SellerNip}/{issueDate}/{Base64Url.EncodeToString(SHA256.HashData(xml))}",
            done.Ksef.VerificationUrl!.AbsoluteUri);
    }

    [Fact]
    public async Task Invoice_cannot_be_sent_twice()
    {
        var (client, contractorId) = await CreateSellerAsync();
        (await client.PostAsync("/api/company/ksef/test-token", null)).EnsureSuccessStatusCode();
        var id = await IssueInvoiceAsync(client, contractorId);

        await client.PostAsync($"/api/invoices/{id}/ksef", null);
        var second = await client.PostAsync($"/api/invoices/{id}/ksef", null);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("Ksef.AlreadySent", (await second.Content.ReadFromJsonAsync<ProblemDto>())!.Code);
    }

    [Fact]
    public async Task Drafts_cannot_be_sent_and_have_no_upo()
    {
        var (client, contractorId) = await CreateSellerAsync();
        (await client.PostAsync("/api/company/ksef/test-token", null)).EnsureSuccessStatusCode();
        var draft = await client.PostAsJsonAsync("/api/invoices", new
        {
            contractorId,
            saleDate = Today,
            dueDate = Today,
            paymentMethod = "Cash",
            lines = new[] { new { name = "A", quantity = 1, unit = "szt.", unitNetPrice = 1m, vatRate = "23" } },
        });
        var id = (await draft.Content.ReadFromJsonAsync<IdDto>())!.Id;

        var send = await client.PostAsync($"/api/invoices/{id}/ksef", null);
        var upo = await client.GetAsync($"/api/invoices/{id}/upo");

        Assert.Equal("Invoice.NotIssued", (await send.Content.ReadFromJsonAsync<ProblemDto>())!.Code);
        Assert.Equal(HttpStatusCode.NotFound, upo.StatusCode);
    }

    [Fact]
    public async Task Another_users_invoice_cannot_be_sent()
    {
        var (alice, contractorId) = await CreateSellerAsync();
        var id = await IssueInvoiceAsync(alice, contractorId);
        var (bob, _) = await CreateSellerAsync();
        (await bob.PostAsync("/api/company/ksef/test-token", null)).EnsureSuccessStatusCode();

        var response = await bob.PostAsync($"/api/invoices/{id}/ksef", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private sealed record IdDto(Guid Id);

    private sealed record ConnectionDto(bool Connected, string Environment, bool CanCreateTestToken);

    private sealed record KsefInfoDto(
        string Status, string? KsefNumber, DateTimeOffset? AcceptedAt, string? Error, bool HasUpo, Uri? VerificationUrl);

    private sealed record InvoiceDto(Guid Id, string? Number, KsefInfoDto Ksef);

    private sealed record SummaryDto(Guid Id, string KsefStatus);

    private sealed record PageDto(List<SummaryDto> Items);

    private sealed record ProblemDto(string Code);

    private sealed record ValidationProblemDto(Dictionary<string, string[]> Errors);
}
