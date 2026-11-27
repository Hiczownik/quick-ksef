using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;
using QuickKsef.Infrastructure.Persistence;

namespace QuickKsef.Api.IntegrationTests.Invoices;

[Collection(ApiTestGroup.Name)]
public class InvoicePaymentTests(QuickKsefApiFactory factory)
{
    private static readonly DateOnly Today = PolishCalendar.Today(TimeProvider.System);

    private static async Task<Guid> CreateContractorAsync(HttpClient client)
    {
        (await client.PutAsJsonAsync("/api/company", new
        {
            name = "Kowalski IT", nip = "5260250274", street = "ul. Prosta 12/4", postalCode = "00-850", city = "Warszawa",
        })).EnsureSuccessStatusCode();
        var contractor = await client.PostAsJsonAsync("/api/contractors", new
        {
            name = "Nowak Sp. z o.o.", nip = "7740001454", street = "ul. Długa 1", postalCode = "31-147", city = "Kraków",
        });
        contractor.EnsureSuccessStatusCode();
        return (await contractor.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static async Task<Guid> CreateDraftAsync(HttpClient client, Guid contractorId)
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
        return (await draft.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static async Task<Guid> IssueAsync(HttpClient client, Guid contractorId)
    {
        var id = await CreateDraftAsync(client, contractorId);
        (await client.PostAsync($"/api/invoices/{id}/issue", null)).EnsureSuccessStatusCode();
        return id;
    }

    /// <summary>
    /// An invoice issued a month ago, due two weeks later, so overdue today. Written to the database directly:
    /// the API only issues invoices today.
    /// </summary>
    private async Task<Guid> SeedOverdueAsync(HttpClient client)
    {
        var me = await client.GetFromJsonAsync<MeDto>("/api/auth/me");
        var issued = Today.AddMonths(-1);
        var party = new InvoiceParty("Nowak Sp. z o.o.", Nip.Create("7740001454").Value, Address.Create("ul. Długa 1", "31-147", "Kraków").Value);
        var content = InvoiceContent.Create(
            party, null, party, issued, issued.AddDays(14), PaymentMethod.Cash, null,
            [new InvoiceLineInput("Programowanie", 1m, "h", 100m, "23")], new ValidationErrors()).Value;
        var invoice = Invoice.CreateDraft(me!.Id, content, DateTimeOffset.UtcNow);
        invoice.Issue(issued, 1);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuickKsefDbContext>();
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice.Id;
    }

    private static async Task<List<Guid>> ListAsync(HttpClient client, string payment) =>
        (await client.GetFromJsonAsync<PageDto>($"/api/invoices?payment={payment}"))!.Items.ConvertAll(i => i.Id);

    [Fact]
    public async Task Issued_invoice_can_be_marked_paid_and_unpaid_again()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var id = await IssueAsync(client, await CreateContractorAsync(client));

        var paid = await client.PutAsJsonAsync($"/api/invoices/{id}/payment", new { paidOn = Today });

        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
        Assert.Equal(Today, (await paid.Content.ReadFromJsonAsync<InvoiceDto>())!.PaidOn);
        Assert.Equal(Today, (await client.GetFromJsonAsync<InvoiceDto>($"/api/invoices/{id}"))!.PaidOn);

        var unpaid = await client.DeleteAsync($"/api/invoices/{id}/payment");

        Assert.Equal(HttpStatusCode.OK, unpaid.StatusCode);
        Assert.Null((await unpaid.Content.ReadFromJsonAsync<InvoiceDto>())!.PaidOn);
    }

    [Fact]
    public async Task Payment_date_is_required_and_cannot_be_in_the_future()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var id = await IssueAsync(client, await CreateContractorAsync(client));

        var missing = await client.PutAsJsonAsync($"/api/invoices/{id}/payment", new { });
        var future = await client.PutAsJsonAsync($"/api/invoices/{id}/payment", new { paidOn = Today.AddDays(1) });

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("paidOn", (await missing.Content.ReadFromJsonAsync<ValidationProblemDto>())!.Errors.Keys);
        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
        Assert.Contains("paidOn", (await future.Content.ReadFromJsonAsync<ValidationProblemDto>())!.Errors.Keys);
    }

    [Fact]
    public async Task Draft_cannot_be_paid()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var id = await CreateDraftAsync(client, await CreateContractorAsync(client));

        var response = await client.PutAsJsonAsync($"/api/invoices/{id}/payment", new { paidOn = Today });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Another_users_invoice_cannot_be_paid()
    {
        var owner = await factory.CreateAuthenticatedClientAsync();
        var id = await IssueAsync(owner, await CreateContractorAsync(owner));
        var stranger = await factory.CreateAuthenticatedClientAsync();

        var response = await stranger.PutAsJsonAsync($"/api/invoices/{id}/payment", new { paidOn = Today });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task List_filters_by_payment_status()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var contractorId = await CreateContractorAsync(client);
        var draft = await CreateDraftAsync(client, contractorId);
        var unpaid = await IssueAsync(client, contractorId);
        var paid = await IssueAsync(client, contractorId);
        (await client.PutAsJsonAsync($"/api/invoices/{paid}/payment", new { paidOn = Today })).EnsureSuccessStatusCode();
        var overdue = await SeedOverdueAsync(client);

        Assert.Equal([paid], await ListAsync(client, "Paid"));
        Assert.Equal(new HashSet<Guid> { unpaid, overdue }, (await ListAsync(client, "Unpaid")).ToHashSet());
        Assert.Equal([overdue], await ListAsync(client, "Overdue"));
        Assert.DoesNotContain(draft, await ListAsync(client, "Unpaid")); // drafts aren't invoices yet

        var summary = (await client.GetFromJsonAsync<PageDto>("/api/invoices"))!.Items.Single(i => i.Id == paid);
        Assert.Equal(Today, summary.PaidOn);
    }

    private sealed record IdDto(Guid Id);

    private sealed record MeDto(Guid Id);

    private sealed record InvoiceDto(Guid Id, DateOnly? PaidOn);

    private sealed record SummaryDto(Guid Id, DateOnly? PaidOn);

    private sealed record PageDto(List<SummaryDto> Items);

    private sealed record ValidationProblemDto(Dictionary<string, string[]> Errors);
}
