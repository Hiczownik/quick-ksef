using System.Net;
using System.Net.Http.Json;
using System.Text;
using QuickKsef.Domain.Common;

namespace QuickKsef.Api.IntegrationTests.Invoices;

/// <summary>Foreign-currency invoices through the API, with the fake NBP (every currency at 4.5 PLN).</summary>
[Collection(ApiTestGroup.Name)]
public class InvoiceCurrencyTests(QuickKsefApiFactory factory)
{
    private static readonly DateOnly Today = PolishCalendar.Today(TimeProvider.System);

    private static async Task<Guid> CreateDraftAsync(HttpClient client, string? currency)
    {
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
            currency,
            lines = new[] { new { name = "Development", quantity = 10, unit = "h", unitNetPrice = 100m, vatRate = "23" } },
        });
        draft.EnsureSuccessStatusCode();
        return (await draft.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    [Fact]
    public async Task Issuing_a_euro_invoice_fixes_the_nbp_rate_and_the_vat_in_pln()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var id = await CreateDraftAsync(client, "eur");

        var draft = await client.GetFromJsonAsync<InvoiceDto>($"/api/invoices/{id}");
        Assert.Equal("EUR", draft!.Currency);
        Assert.Null(draft.ExchangeRate);
        Assert.Null(draft.VatSummary.Single().VatPln); // not known until the rate is

        var issued = await (await client.PostAsync($"/api/invoices/{id}/issue", null)).Content.ReadFromJsonAsync<InvoiceDto>();

        // Rate from the business day before the sale (today): the fake publishes "yesterday".
        Assert.Equal(new RateDto("EUR", FakeExchangeRates.Rate, "999/A/NBP/TEST", Today.AddDays(-1)), issued!.ExchangeRate);
        Assert.Equal(230m, issued.VatSummary.Single().Vat);
        Assert.Equal(1035m, issued.VatSummary.Single().VatPln); // 230 EUR × 4.5
        Assert.Equal(1035m, issued.VatTotalPln);
        Assert.Equal(1230m, issued.GrossTotal);                  // still in EUR

        var xml = Encoding.UTF8.GetString(await client.GetByteArrayAsync($"/api/invoices/{id}/xml"));
        Assert.Contains("<KodWaluty>EUR</KodWaluty>", xml, StringComparison.Ordinal);
        Assert.Contains("<P_14_1W>1035.00</P_14_1W>", xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_an_nbp_rate_the_invoice_stays_a_draft()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var id = await CreateDraftAsync(client, FakeExchangeRates.UnavailableCurrency);

        var response = await client.PostAsync($"/api/invoices/{id}/issue", null);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Null((await client.GetFromJsonAsync<InvoiceDto>($"/api/invoices/{id}"))!.ExchangeRate);
        Assert.Equal("Draft", (await client.GetFromJsonAsync<StatusDto>($"/api/invoices/{id}"))!.Status);
    }

    [Fact]
    public async Task Unknown_currency_is_a_field_error()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        await CreateDraftAsync(client, currency: null); // sets up the company and a contractor
        var contractors = await client.GetFromJsonAsync<PageDto>("/api/contractors");

        var response = await client.PostAsJsonAsync("/api/invoices", new
        {
            contractorId = contractors!.Items[0].Id,
            saleDate = Today,
            dueDate = Today,
            paymentMethod = "Cash",
            currency = "BTC",
            lines = new[] { new { name = "A", quantity = 1, unit = "h", unitNetPrice = 1m, vatRate = "23" } },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("currency", (await response.Content.ReadFromJsonAsync<ValidationProblemDto>())!.Errors.Keys);
    }

    [Fact]
    public async Task Dashboard_counts_a_foreign_invoice_in_pln()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var id = await CreateDraftAsync(client, "USD");
        (await client.PostAsync($"/api/invoices/{id}/issue", null)).EnsureSuccessStatusCode();

        var dashboard = await client.GetFromJsonAsync<DashboardDto>("/api/dashboard");

        Assert.Equal(4500m, dashboard!.Months[^1].Net);         // 1000 USD × 4.5
        Assert.Equal(4500m + 1035m, dashboard.Unpaid.Gross);     // net and VAT in PLN
    }

    private sealed record IdDto(Guid Id);

    private sealed record StatusDto(string Status);

    private sealed record RateDto(string Currency, decimal Rate, string TableNumber, DateOnly EffectiveDate);

    private sealed record VatRowDto(string VatRate, decimal Vat, decimal? VatPln);

    private sealed record InvoiceDto(
        string Currency, RateDto? ExchangeRate, List<VatRowDto> VatSummary, decimal? VatTotalPln, decimal GrossTotal);

    private sealed record ContractorDto(Guid Id);

    private sealed record PageDto(List<ContractorDto> Items);

    private sealed record ValidationProblemDto(Dictionary<string, string[]> Errors);

    private sealed record MonthDto(decimal Net);

    private sealed record TotalDto(decimal Gross);

    private sealed record DashboardDto(List<MonthDto> Months, TotalDto Unpaid);
}
