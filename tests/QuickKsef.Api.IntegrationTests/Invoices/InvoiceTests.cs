using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using QuickKsef.Domain.Common;

namespace QuickKsef.Api.IntegrationTests.Invoices;

[Collection(ApiTestGroup.Name)]
public class InvoiceTests(QuickKsefApiFactory factory)
{
    private static readonly DateOnly Today = PolishCalendar.Today(TimeProvider.System);

    /// <summary>A user with a company profile (with a bank account) and one contractor.</summary>
    private async Task<(HttpClient Client, Guid ContractorId)> CreateSellerAsync()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        (await client.PutAsJsonAsync("/api/company", new
        {
            name = "Kowalski IT",
            nip = "5260250274",
            street = "ul. Prosta 12/4",
            postalCode = "00-850",
            city = "Warszawa",
            bankAccount = "61109010140000071219812874",
        })).EnsureSuccessStatusCode();

        var contractor = await client.PostAsJsonAsync("/api/contractors", new
        {
            name = "Nowak Sp. z o.o.",
            nip = "7680002466",
            street = "ul. Długa 1",
            postalCode = "31-147",
            city = "Kraków",
        });
        contractor.EnsureSuccessStatusCode();

        return (client, (await contractor.Content.ReadFromJsonAsync<IdDto>())!.Id);
    }

    private static object Draft(Guid contractorId, DateOnly? dueDate = null) => new
    {
        contractorId,
        saleDate = Today,
        dueDate = dueDate ?? Today.AddDays(14),
        paymentMethod = "Transfer",
        lines = new object[]
        {
            new { name = "Programming", quantity = 10, unit = "h", unitNetPrice = 150.00m, vatRate = "23" },
            new { name = "Book", quantity = 1, unit = "szt.", unitNetPrice = 50.00m, vatRate = "5" },
        },
    };

    private static async Task<InvoiceDto> CreateDraftAsync(HttpClient client, object draft)
    {
        var response = await client.PostAsJsonAsync("/api/invoices", draft);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<InvoiceDto>())!;
    }

    private static string ExpectedNumber(int sequence) =>
        string.Create(CultureInfo.InvariantCulture, $"FV/{Today.Year}/{Today.Month:00}/{sequence:000}");

    [Fact]
    public async Task Create_draft_copies_seller_and_buyer_and_calculates_totals()
    {
        var (client, contractorId) = await CreateSellerAsync();

        var response = await client.PostAsJsonAsync("/api/invoices", Draft(contractorId));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var invoice = (await response.Content.ReadFromJsonAsync<InvoiceDto>())!;
        Assert.Equal("Draft", invoice.Status);
        Assert.Null(invoice.Number);
        Assert.Equal("Kowalski IT", invoice.Seller.Name);
        Assert.Equal("Nowak Sp. z o.o.", invoice.Buyer.Name);
        Assert.Equal("61109010140000071219812874", invoice.SellerBankAccount);
        Assert.Equal(
            [new VatRateTotalDto("23", 1500m, 345m, 1845m), new VatRateTotalDto("5", 50m, 2.5m, 52.5m)],
            invoice.VatSummary);
        Assert.Equal(1897.5m, invoice.GrossTotal);
        Assert.Equal([1, 2], invoice.Lines.Select(l => l.Position));
    }

    [Fact]
    public async Task Create_with_invalid_data_returns_all_field_errors()
    {
        var (client, _) = await CreateSellerAsync();

        var response = await client.PostAsJsonAsync("/api/invoices", new
        {
            contractorId = Guid.NewGuid(),
            lines = new[] { new { name = "", quantity = -1, unit = "h", unitNetPrice = 1m, vatRate = "23" } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDto>();
        Assert.Equivalent(
            new[] { "contractorId", "saleDate", "dueDate", "paymentMethod", "lines[0].name", "lines[0].quantity" },
            problem!.Errors.Keys);
    }

    [Fact]
    public async Task Create_needs_a_company_profile()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var response = await client.PostAsJsonAsync("/api/invoices", Draft(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Invoice.CompanyMissing", (await response.Content.ReadFromJsonAsync<ProblemDto>())!.Code);
    }

    [Fact]
    public async Task Another_users_contractor_cannot_be_the_buyer()
    {
        var (alice, _) = await CreateSellerAsync();
        var (_, bobsContractor) = await CreateSellerAsync();

        var response = await alice.PostAsJsonAsync("/api/invoices", Draft(bobsContractor));

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDto>();
        Assert.Equal(["contractorId"], problem!.Errors.Keys);
    }

    [Fact]
    public async Task Draft_can_be_updated_and_deleted()
    {
        var (client, contractorId) = await CreateSellerAsync();
        var draft = await CreateDraftAsync(client, Draft(contractorId));

        var update = await client.PutAsJsonAsync($"/api/invoices/{draft.Id}", new
        {
            contractorId,
            saleDate = Today,
            dueDate = Today,
            paymentMethod = "Cash",
            lines = new[] { new { name = "Consulting", quantity = 1, unit = "usł.", unitNetPrice = 100m, vatRate = "23" } },
        });
        var updated = await update.Content.ReadFromJsonAsync<InvoiceDto>();
        var delete = await client.DeleteAsync($"/api/invoices/{draft.Id}");

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal(123m, updated!.GrossTotal);
        Assert.Single(updated.Lines);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/invoices/{draft.Id}")).StatusCode);
    }

    [Fact]
    public async Task Issue_numbers_invoices_one_after_another()
    {
        var (client, contractorId) = await CreateSellerAsync();
        var first = await CreateDraftAsync(client, Draft(contractorId));
        var second = await CreateDraftAsync(client, Draft(contractorId));

        var issuedFirst = await (await client.PostAsync($"/api/invoices/{first.Id}/issue", null)).Content.ReadFromJsonAsync<InvoiceDto>();
        var issuedSecond = await (await client.PostAsync($"/api/invoices/{second.Id}/issue", null)).Content.ReadFromJsonAsync<InvoiceDto>();

        Assert.Equal(ExpectedNumber(1), issuedFirst!.Number);
        Assert.Equal(ExpectedNumber(2), issuedSecond!.Number);
        Assert.Equal("Issued", issuedFirst.Status);
        Assert.Equal(Today, issuedFirst.IssueDate);
    }

    [Fact]
    public async Task Each_user_has_their_own_numbering()
    {
        var (alice, alicesContractor) = await CreateSellerAsync();
        var (bob, bobsContractor) = await CreateSellerAsync();
        var alicesDraft = await CreateDraftAsync(alice, Draft(alicesContractor));
        var bobsDraft = await CreateDraftAsync(bob, Draft(bobsContractor));

        var alices = await (await alice.PostAsync($"/api/invoices/{alicesDraft.Id}/issue", null)).Content.ReadFromJsonAsync<InvoiceDto>();
        var bobs = await (await bob.PostAsync($"/api/invoices/{bobsDraft.Id}/issue", null)).Content.ReadFromJsonAsync<InvoiceDto>();

        Assert.Equal(ExpectedNumber(1), alices!.Number);
        Assert.Equal(ExpectedNumber(1), bobs!.Number);
    }

    [Fact]
    public async Task Issuing_in_parallel_gives_unique_numbers_without_gaps()
    {
        var (client, contractorId) = await CreateSellerAsync();
        var drafts = new List<InvoiceDto>();
        for (var i = 0; i < 5; i++)
        {
            drafts.Add(await CreateDraftAsync(client, Draft(contractorId)));
        }

        var responses = await Task.WhenAll(drafts.Select(d => client.PostAsync($"/api/invoices/{d.Id}/issue", null)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var numbers = await Task.WhenAll(responses.Select(async r => (await r.Content.ReadFromJsonAsync<InvoiceDto>())!.Number));
        Assert.Equal(Enumerable.Range(1, 5).Select(ExpectedNumber), numbers.Order());
    }

    [Fact]
    public async Task Issuing_the_same_draft_twice_in_parallel_uses_one_number()
    {
        var (client, contractorId) = await CreateSellerAsync();
        var draft = await CreateDraftAsync(client, Draft(contractorId));

        var responses = await Task.WhenAll(
            client.PostAsync($"/api/invoices/{draft.Id}/issue", null),
            client.PostAsync($"/api/invoices/{draft.Id}/issue", null));

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Conflict],
            responses.Select(r => r.StatusCode).Order());
        var next = await CreateDraftAsync(client, Draft(contractorId));
        var issuedNext = await (await client.PostAsync($"/api/invoices/{next.Id}/issue", null)).Content.ReadFromJsonAsync<InvoiceDto>();
        Assert.Equal(ExpectedNumber(2), issuedNext!.Number);
    }

    [Fact]
    public async Task Issued_invoice_cannot_be_changed_or_deleted()
    {
        var (client, contractorId) = await CreateSellerAsync();
        var draft = await CreateDraftAsync(client, Draft(contractorId));
        await client.PostAsync($"/api/invoices/{draft.Id}/issue", null);

        var update = await client.PutAsJsonAsync($"/api/invoices/{draft.Id}", Draft(contractorId));
        var delete = await client.DeleteAsync($"/api/invoices/{draft.Id}");
        var issueAgain = await client.PostAsync($"/api/invoices/{draft.Id}/issue", null);

        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, issueAgain.StatusCode);
    }

    [Fact]
    public async Task Cannot_issue_with_a_due_date_in_the_past()
    {
        var (client, contractorId) = await CreateSellerAsync();
        var draft = await CreateDraftAsync(client, Draft(contractorId, dueDate: Today.AddDays(-1)));

        var response = await client.PostAsync($"/api/invoices/{draft.Id}/issue", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["dueDate"], (await response.Content.ReadFromJsonAsync<ValidationProblemDto>())!.Errors.Keys);
    }

    [Fact]
    public async Task Another_users_invoice_looks_like_it_does_not_exist()
    {
        var (alice, contractorId) = await CreateSellerAsync();
        var bob = await factory.CreateAuthenticatedClientAsync();
        var draft = await CreateDraftAsync(alice, Draft(contractorId));
        var url = $"/api/invoices/{draft.Id}";

        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"{url}/issue", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync(url)).StatusCode);
        Assert.Equal(0, (await bob.GetFromJsonAsync<PageDto>("/api/invoices"))!.TotalCount);
    }

    [Fact]
    public async Task List_shows_drafts_first_and_can_be_filtered()
    {
        var (client, contractorId) = await CreateSellerAsync();
        var issued1 = await CreateDraftAsync(client, Draft(contractorId));
        var issued2 = await CreateDraftAsync(client, Draft(contractorId));
        await CreateDraftAsync(client, Draft(contractorId));
        await client.PostAsync($"/api/invoices/{issued1.Id}/issue", null);
        await client.PostAsync($"/api/invoices/{issued2.Id}/issue", null);

        var all = await client.GetFromJsonAsync<PageDto>("/api/invoices");
        var issued = await client.GetFromJsonAsync<PageDto>("/api/invoices?status=Issued");
        var byNumber = await client.GetFromJsonAsync<PageDto>($"/api/invoices?search={Uri.EscapeDataString(ExpectedNumber(2))}");
        var byBuyer = await client.GetFromJsonAsync<PageDto>("/api/invoices?search=nowak&pageSize=1");

        Assert.Equal([null, ExpectedNumber(2), ExpectedNumber(1)], all!.Items.Select(i => i.Number));
        Assert.Equal(2, issued!.TotalCount);
        Assert.Equal([ExpectedNumber(2)], byNumber!.Items.Select(i => i.Number));
        Assert.Equal(3, byBuyer!.TotalCount);
        Assert.Single(byBuyer.Items);
        Assert.Equal("7680002466", byBuyer.Items[0].BuyerNip);
    }

    [Fact]
    public async Task Pdf_is_downloaded_with_the_number_as_file_name()
    {
        var (client, contractorId) = await CreateSellerAsync();
        var draft = await CreateDraftAsync(client, Draft(contractorId));
        await client.PostAsync($"/api/invoices/{draft.Id}/issue", null);

        var response = await client.GetAsync($"/api/invoices/{draft.Id}/pdf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal($"{ExpectedNumber(1).Replace('/', '_')}.pdf", response.Content.Headers.ContentDisposition!.FileName);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF"u8.ToArray(), bytes[..4]);
    }

    [Fact]
    public async Task Pdf_of_another_users_invoice_is_not_found()
    {
        var (alice, contractorId) = await CreateSellerAsync();
        var bob = await factory.CreateAuthenticatedClientAsync();
        var draft = await CreateDraftAsync(alice, Draft(contractorId));

        var response = await bob.GetAsync($"/api/invoices/{draft.Id}/pdf");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Issued_invoice_can_be_downloaded_as_fa3_xml()
    {
        var (client, contractorId) = await CreateSellerAsync();
        var draft = await CreateDraftAsync(client, Draft(contractorId));
        await client.PostAsync($"/api/invoices/{draft.Id}/issue", null);

        var response = await client.GetAsync($"/api/invoices/{draft.Id}/xml");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/xml", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal($"{ExpectedNumber(1).Replace('/', '_')}.xml", response.Content.Headers.ContentDisposition!.FileName);
        var xml = System.Xml.Linq.XDocument.Parse(await response.Content.ReadAsStringAsync());
        System.Xml.Linq.XNamespace ns = "http://crd.gov.pl/wzor/2025/06/25/13775/";
        Assert.Equal(ExpectedNumber(1), xml.Root!.Element(ns + "Fa")!.Element(ns + "P_2")!.Value);
        Assert.Equal("1897.50", xml.Root.Element(ns + "Fa")!.Element(ns + "P_15")!.Value);
    }

    [Fact]
    public async Task Draft_has_no_fa3_xml()
    {
        var (client, contractorId) = await CreateSellerAsync();
        var draft = await CreateDraftAsync(client, Draft(contractorId));

        var response = await client.GetAsync($"/api/invoices/{draft.Id}/xml");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Invoice.NotIssued", (await response.Content.ReadFromJsonAsync<ProblemDto>())!.Code);
    }

    private sealed record IdDto(Guid Id);

    private sealed record PartyDto(string Name, string Nip);

    private sealed record LineDto(int Position, string Name, decimal NetAmount);

    private sealed record VatRateTotalDto(string VatRate, decimal Net, decimal Vat, decimal Gross);

    private sealed record InvoiceDto(
        Guid Id,
        string? Number,
        string Status,
        DateOnly? IssueDate,
        PartyDto Seller,
        string? SellerBankAccount,
        PartyDto Buyer,
        List<LineDto> Lines,
        List<VatRateTotalDto> VatSummary,
        decimal GrossTotal);

    private sealed record SummaryDto(Guid Id, string? Number, string BuyerNip, decimal GrossTotal);

    private sealed record PageDto(List<SummaryDto> Items, int TotalCount);

    private sealed record ProblemDto(string Code);

    private sealed record ValidationProblemDto(Dictionary<string, string[]> Errors);
}
