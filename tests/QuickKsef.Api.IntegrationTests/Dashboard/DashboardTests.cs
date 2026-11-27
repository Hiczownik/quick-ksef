using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;
using QuickKsef.Infrastructure.Persistence;

namespace QuickKsef.Api.IntegrationTests.Dashboard;

[Collection(ApiTestGroup.Name)]
public class DashboardTests(QuickKsefApiFactory factory)
{
    private const int MonthsShown = 12;

    private static readonly DateOnly Today = PolishCalendar.Today(TimeProvider.System);
    private static readonly DateOnly ThisMonth = new(Today.Year, Today.Month, 1);

    /// <summary>
    /// Writes an issued invoice with any issue date straight to the database (the API only issues today).
    /// Net 100 × <paramref name="quantity"/>, 23% VAT.
    /// </summary>
    private async Task<Invoice> SeedAsync(
        Guid ownerId, DateOnly issued, int sequence, int quantity, int daysToPay = 14, DateOnly? paidOn = null)
    {
        var party = new InvoiceParty("Nowak Sp. z o.o.", Nip.Create("7740001454").Value, Address.Create("ul. Długa 1", "31-147", "Kraków").Value);
        var content = InvoiceContent.Create(
            party, null, party, issued, issued.AddDays(daysToPay), PaymentMethod.Cash, null,
            [new InvoiceLineInput("Programowanie", quantity, "h", 100m, "23")], new ValidationErrors()).Value;
        var invoice = Invoice.CreateDraft(ownerId, content, DateTimeOffset.UtcNow);
        invoice.Issue(issued, sequence);
        if (paidOn is { } day)
        {
            invoice.MarkAsPaid(day, Today);
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuickKsefDbContext>();
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice;
    }

    private static async Task<Guid> MyIdAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<MeDto>("/api/auth/me"))!.Id;

    [Fact]
    public async Task New_user_sees_twelve_empty_months_ending_this_month()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard");

        Assert.Equal("PLN", dashboard!.Currency);
        Assert.Equal(MonthsShown, dashboard.Months.Count);
        Assert.Equal(ThisMonth.AddMonths(1 - MonthsShown), dashboard.Months[0].Month);
        Assert.Equal(ThisMonth, dashboard.Months[^1].Month);
        Assert.All(dashboard.Months, m => Assert.Equal(0m, m.Net));
        Assert.Equal(new TotalDto(0, 0m), dashboard.Unpaid);
        Assert.Equal(new TotalDto(0, 0m), dashboard.Overdue);
        Assert.Empty(dashboard.MostOverdue);
        Assert.Equal(0, dashboard.NotInKsef);
        Assert.Equal(0, dashboard.Drafts);
    }

    [Fact]
    public async Task Sums_sales_per_month_and_finds_unpaid_and_overdue_invoices()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var me = await MyIdAsync(client);
        var twoMonthsAgo = ThisMonth.AddMonths(-2);
        var lastMonth = ThisMonth.AddMonths(-1);

        // Two months ago: 1 230 gross, paid; and 2 460 gross, unpaid since long ago: overdue.
        await SeedAsync(me, twoMonthsAgo, 1, quantity: 10, paidOn: twoMonthsAgo);
        var longOverdue = await SeedAsync(me, twoMonthsAgo.AddDays(1), 2, quantity: 20);
        // Last month: 615 gross, unpaid, due long after today: unpaid but not overdue.
        await SeedAsync(me, lastMonth, 1, quantity: 5, daysToPay: 120);
        // Thirteen months ago: outside the chart, but still unpaid and overdue.
        var ancient = await SeedAsync(me, ThisMonth.AddMonths(-13), 1, quantity: 1);
        // A draft, and nothing from another user.
        (await client.PutAsJsonAsync("/api/company", new
        {
            name = "Kowalski IT", nip = "5260250274", street = "ul. Prosta 12/4", postalCode = "00-850", city = "Warszawa",
        })).EnsureSuccessStatusCode();
        var contractor = await client.PostAsJsonAsync("/api/contractors", new
        {
            name = "Nowak Sp. z o.o.", nip = "7740001454", street = "ul. Długa 1", postalCode = "31-147", city = "Kraków",
        });
        (await client.PostAsJsonAsync("/api/invoices", new
        {
            contractorId = (await contractor.Content.ReadFromJsonAsync<IdDto>())!.Id,
            saleDate = Today,
            dueDate = Today,
            paymentMethod = "Cash",
            lines = new[] { new { name = "Szkolenie", quantity = 1, unit = "h", unitNetPrice = 100m, vatRate = "23" } },
        })).EnsureSuccessStatusCode();
        await SeedAsync(await factory.CreateUserAsync(), lastMonth, 1, quantity: 99);

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard");

        var byMonth = dashboard!.Months.ToDictionary(m => m.Month);
        Assert.Equal(new MonthDto(twoMonthsAgo, 3000m, 3690m, 2), byMonth[twoMonthsAgo]);
        Assert.Equal(new MonthDto(lastMonth, 500m, 615m, 1), byMonth[lastMonth]);
        Assert.Equal(0m, byMonth[ThisMonth].Net); // the draft isn't a sale

        Assert.Equal(new TotalDto(3, 2460m + 615m + 123m), dashboard.Unpaid);
        Assert.Equal(new TotalDto(2, 2460m + 123m), dashboard.Overdue);
        Assert.Equal([ancient.Id, longOverdue.Id], dashboard.MostOverdue.Select(i => i.Id));
        Assert.Equal(Today.DayNumber - longOverdue.DueDate.DayNumber, dashboard.MostOverdue[1].DaysOverdue);

        Assert.Equal(4, dashboard.NotInKsef); // all four issued invoices were never sent
        Assert.Equal(1, dashboard.Drafts);
    }

    [Fact]
    public async Task Requires_login()
    {
        var response = await factory.CreateApiClient().GetAsync("/api/dashboard");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private sealed record IdDto(Guid Id);

    private sealed record MeDto(Guid Id);

    private sealed record MonthDto(DateOnly Month, decimal Net, decimal Gross, int InvoiceCount);

    private sealed record TotalDto(int Count, decimal Gross);

    private sealed record OverdueDto(Guid Id, string Number, DateOnly DueDate, int DaysOverdue, decimal Gross);

    private sealed record DashboardDto(
        string Currency,
        List<MonthDto> Months,
        TotalDto Unpaid,
        TotalDto Overdue,
        List<OverdueDto> MostOverdue,
        int NotInKsef,
        int Drafts);
}
