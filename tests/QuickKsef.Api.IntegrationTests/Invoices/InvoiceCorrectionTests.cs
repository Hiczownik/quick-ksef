using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using QuickKsef.Domain.Common;

namespace QuickKsef.Api.IntegrationTests.Invoices;

/// <summary>Correction invoices through the API: create, change, issue, and how they show up elsewhere.</summary>
[Collection(ApiTestGroup.Name)]
public class InvoiceCorrectionTests(QuickKsefApiFactory factory)
{
    private static readonly DateOnly Today = PolishCalendar.Today(TimeProvider.System);

    private static object LineAt(decimal price, decimal quantity = 10) =>
        new { name = "Programowanie", quantity, unit = "h", unitNetPrice = price, vatRate = "23" };

    /// <summary>A user with an issued invoice: 10 h × 150 = 1 500 net, 1 845 gross.</summary>
    private async Task<(HttpClient Client, Guid InvoiceId)> IssuedInvoiceAsync()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        (await client.PutAsJsonAsync("/api/company", new
        {
            name = "Kowalski IT", nip = "5260250274", street = "ul. Prosta 12/4", postalCode = "00-850", city = "Warszawa",
        })).EnsureSuccessStatusCode();
        var contractor = await client.PostAsJsonAsync("/api/contractors", new
        {
            name = "Nowak Sp. z o.o.", nip = "7740001454", street = "ul. Długa 1", postalCode = "31-147", city = "Kraków",
        });
        var draft = await client.PostAsJsonAsync("/api/invoices", new
        {
            contractorId = (await contractor.Content.ReadFromJsonAsync<IdDto>())!.Id,
            saleDate = Today,
            dueDate = Today.AddDays(14),
            paymentMethod = "Cash",
            lines = new[] { LineAt(150m) },
        });
        var id = (await draft.Content.ReadFromJsonAsync<IdDto>())!.Id;
        (await client.PostAsync($"/api/invoices/{id}/issue", null)).EnsureSuccessStatusCode();
        return (client, id);
    }

    private static async Task<InvoiceDto> CorrectAsync(HttpClient client, Guid invoiceId, decimal newPrice, bool issue = true)
    {
        var created = await client.PostAsync($"/api/invoices/{invoiceId}/corrections", null);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var correction = (await created.Content.ReadFromJsonAsync<InvoiceDto>())!;

        (await client.PutAsJsonAsync($"/api/invoices/{correction.Id}/correction", new
        {
            correctionReason = "Rabat",
            lines = new[] { LineAt(newPrice) },
        })).EnsureSuccessStatusCode();

        if (issue)
        {
            (await client.PostAsync($"/api/invoices/{correction.Id}/issue", null)).EnsureSuccessStatusCode();
        }

        return (await client.GetFromJsonAsync<InvoiceDto>($"/api/invoices/{correction.Id}"))!;
    }

    [Fact]
    public async Task Correction_starts_as_a_copy_of_the_invoice()
    {
        var (client, invoiceId) = await IssuedInvoiceAsync();

        var response = await client.PostAsync($"/api/invoices/{invoiceId}/corrections", null);
        var correction = (await response.Content.ReadFromJsonAsync<InvoiceDto>())!;

        Assert.Equal("Correction", correction.Kind);
        Assert.Equal("Draft", correction.Status);
        Assert.Equal(invoiceId, correction.Correction!.CorrectedInvoiceId);
        Assert.Equal($"FV/{Today:yyyy}/{Today:MM}/001", correction.Correction.CorrectedNumber);
        Assert.Equal(1500m, correction.Correction.LinesBefore.Single().NetAmount);
        Assert.Equal(1500m, correction.Lines.Single().NetAmount);
        Assert.Equal(0m, correction.GrossTotal);
    }

    [Fact]
    public async Task Issued_correction_has_its_own_number_and_the_difference_and_is_listed_on_the_invoice()
    {
        var (client, invoiceId) = await IssuedInvoiceAsync();

        var correction = await CorrectAsync(client, invoiceId, newPrice: 120m);

        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"KOR/{Today:yyyy}/{Today:MM}/001"), correction.Number);
        Assert.Equal(-369m, correction.GrossTotal);
        Assert.Equal("Rabat", correction.Correction!.Reason);

        var invoice = await client.GetFromJsonAsync<InvoiceDto>($"/api/invoices/{invoiceId}");
        Assert.Equal([correction.Id], invoice!.Corrections!.Select(c => c.Id));

        var xml = Encoding.UTF8.GetString(await client.GetByteArrayAsync($"/api/invoices/{correction.Id}/xml"));
        Assert.Contains("<RodzajFaktury>KOR</RodzajFaktury>", xml, StringComparison.Ordinal);
        Assert.Contains("<P_15>-369.00</P_15>", xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Next_correction_starts_where_the_previous_one_ended()
    {
        var (client, invoiceId) = await IssuedInvoiceAsync();
        await CorrectAsync(client, invoiceId, newPrice: 120m);

        var second = await CorrectAsync(client, invoiceId, newPrice: 100m);

        Assert.Equal(1200m, second.Correction!.LinesBefore.Single().NetAmount);
        Assert.Equal(-246m, second.GrossTotal); // 1 476 → 1 230
        Assert.EndsWith("/002", second.Number, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Correction_made_before_another_was_issued_cannot_be_issued()
    {
        var (client, invoiceId) = await IssuedInvoiceAsync();
        var stale = await CorrectAsync(client, invoiceId, newPrice: 130m, issue: false);
        await CorrectAsync(client, invoiceId, newPrice: 120m);

        var response = await client.PostAsync($"/api/invoices/{stale.Id}/issue", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Invoice.CorrectionOutdated", (await response.Content.ReadFromJsonAsync<ProblemDto>())!.Code);
    }

    [Fact]
    public async Task Correction_that_changes_nothing_is_not_issued()
    {
        var (client, invoiceId) = await IssuedInvoiceAsync();
        var draft = (await (await client.PostAsync($"/api/invoices/{invoiceId}/corrections", null))
            .Content.ReadFromJsonAsync<InvoiceDto>())!;

        var response = await client.PostAsync($"/api/invoices/{draft.Id}/issue", null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("lines", (await response.Content.ReadFromJsonAsync<ValidationProblemDto>())!.Errors.Keys);
    }

    [Fact]
    public async Task Correction_is_edited_only_through_its_own_endpoint_and_is_not_paid()
    {
        var (client, invoiceId) = await IssuedInvoiceAsync();
        var correction = await CorrectAsync(client, invoiceId, newPrice: 120m, issue: false);

        var asInvoice = await client.PutAsJsonAsync($"/api/invoices/{correction.Id}", new { lines = new[] { LineAt(1m) } });
        var invoiceAsCorrection = await client.PutAsJsonAsync($"/api/invoices/{invoiceId}/correction", new { lines = Array.Empty<object>() });
        (await client.PostAsync($"/api/invoices/{correction.Id}/issue", null)).EnsureSuccessStatusCode();
        var paid = await client.PutAsJsonAsync($"/api/invoices/{correction.Id}/payment", new { paidOn = Today });

        Assert.Equal(HttpStatusCode.Conflict, asInvoice.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, invoiceAsCorrection.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, paid.StatusCode);
    }

    [Fact]
    public async Task Drafts_and_other_users_invoices_cannot_be_corrected()
    {
        var (client, invoiceId) = await IssuedInvoiceAsync();
        var correctionDraft = await CorrectAsync(client, invoiceId, newPrice: 120m, issue: false);
        var stranger = await factory.CreateAuthenticatedClientAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/invoices/{correctionDraft.Id}/corrections", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/invoices/{invoiceId}/corrections", null)).StatusCode);
    }

    [Fact]
    public async Task Dashboard_counts_the_correction_in_sales_but_not_as_unpaid()
    {
        var (client, invoiceId) = await IssuedInvoiceAsync();
        await CorrectAsync(client, invoiceId, newPrice: 120m);

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard");

        Assert.Equal(1200m, dashboard!.Months[^1].Net);           // 1 500 − 300
        Assert.Equal(new TotalDto(1, 1845m), dashboard.Unpaid);   // the invoice itself, as issued
    }

    private sealed record IdDto(Guid Id);

    private sealed record LineDto(decimal NetAmount);

    private sealed record CorrectionInfoDto(Guid CorrectedInvoiceId, string? CorrectedNumber, string? Reason, List<LineDto> LinesBefore);

    private sealed record CorrectionSummaryDto(Guid Id);

    private sealed record InvoiceDto(
        Guid Id,
        string? Number,
        string Status,
        string Kind,
        decimal GrossTotal,
        List<LineDto> Lines,
        CorrectionInfoDto? Correction,
        List<CorrectionSummaryDto>? Corrections);

    private sealed record ProblemDto(string Code);

    private sealed record ValidationProblemDto(Dictionary<string, string[]> Errors);

    private sealed record MonthDto(decimal Net);

    private sealed record TotalDto(int Count, decimal Gross);

    private sealed record DashboardDto(List<MonthDto> Months, TotalDto Unpaid);
}
