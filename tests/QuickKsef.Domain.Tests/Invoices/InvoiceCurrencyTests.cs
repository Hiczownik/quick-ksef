using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Domain.Tests.Invoices;

public class InvoiceCurrencyTests
{
    private static readonly DateOnly SaleDay = new(2026, 11, 26);
    private static readonly DateOnly IssueDay = new(2026, 11, 27);

    // NBP table 230/A/NBP/2026 of 25 November: the last business day before the sale day.
    private static readonly ExchangeRate Eur = new("EUR", 4.4802m, "230/A/NBP/2026", new DateOnly(2026, 11, 25));

    private static Result<InvoiceContent> Content(string? currency, DateOnly? saleDay = null, ValidationErrors? errors = null)
    {
        var party = new InvoiceParty("Kowalski IT", Nip.Create("5260250274").Value, Address.Create("ul. Prosta 1", "00-850", "Warszawa").Value);
        return InvoiceContent.Create(
            party, null, party, saleDay ?? SaleDay, IssueDay.AddDays(14), PaymentMethod.Cash, null,
            [new InvoiceLineInput("Development", 10m, "h", 100m, "23"), new InvoiceLineInput("Book", 1m, "szt.", 100m, "8")],
            errors ?? new ValidationErrors(), currency);
    }

    private static Invoice Draft(string? currency, DateOnly? saleDay = null) =>
        Invoice.CreateDraft(Guid.NewGuid(), Content(currency, saleDay).Value, DateTimeOffset.UtcNow);

    [Fact]
    public void Pln_is_the_default_and_its_pln_amounts_are_the_amounts()
    {
        var invoice = Draft(currency: null);

        Assert.Equal("PLN", invoice.Currency);
        Assert.Equal(invoice.NetTotal, invoice.NetTotalPln);
        Assert.Equal(invoice.GrossTotal, invoice.GrossTotalPln);
        Assert.All(invoice.VatSummary(), t => Assert.Equal(t.Vat, t.VatPln));
    }

    [Theory]
    [InlineData("eur", "EUR")]
    [InlineData(" USD ", "USD")]
    public void Currency_code_is_normalized(string typed, string stored)
    {
        Assert.Equal(stored, Draft(typed).Currency);
    }

    [Theory]
    [InlineData("XDR")] // an NBP basket, not a currency
    [InlineData("BTC")]
    [InlineData("EURO")]
    public void Only_pln_and_nbp_table_a_currencies_are_accepted(string currency)
    {
        var result = Content(currency);

        Assert.False(result.IsSuccess);
        Assert.True(result.Error!.Details!.ContainsKey("currency"));
    }

    [Fact]
    public void Foreign_currency_draft_has_no_pln_amounts_yet()
    {
        var invoice = Draft("EUR");

        Assert.Null(invoice.NetTotalPln);
        Assert.Null(invoice.GrossTotalPln);
        Assert.All(invoice.VatSummary(), t => Assert.Null(t.VatPln));
    }

    [Fact]
    public void Issuing_converts_the_vat_of_each_rate_to_pln_rounded_to_grosze()
    {
        var invoice = Draft("EUR");

        Assert.True(invoice.Issue(IssueDay, 1, Eur).IsSuccess);

        Assert.Equal(Eur, invoice.ExchangeRate);
        var summary = invoice.VatSummary();
        Assert.Equal(1030.45m, summary.Single(t => t.VatRate == VatRate.Rate23).VatPln); // 230 × 4.4802 = 1030.446
        Assert.Equal(35.84m, summary.Single(t => t.VatRate == VatRate.Rate8).VatPln);              // 8 × 4.4802 = 35.8416
        Assert.Equal(4928.22m, invoice.NetTotalPln);                                         // 1100 × 4.4802 = 4928.22
        Assert.Equal(1030.45m + 35.84m, invoice.VatTotalPln);                                // the sum of the rows
        Assert.Equal(4928.22m + 1066.29m, invoice.GrossTotalPln);
    }

    [Fact]
    public void Rate_day_is_the_sale_day_or_the_issue_day_when_the_invoice_comes_first()
    {
        Assert.Equal(SaleDay, Draft("EUR").ExchangeRateDay(IssueDay));
        Assert.Equal(IssueDay, Draft("EUR", saleDay: IssueDay.AddDays(5)).ExchangeRateDay(IssueDay));
    }

    [Fact]
    public void A_rate_that_does_not_fit_is_a_programming_error()
    {
        Assert.Throws<ArgumentException>(() => Draft("EUR").Issue(IssueDay, 1));
        Assert.Throws<ArgumentException>(() => Draft("EUR").Issue(IssueDay, 1, Eur with { Currency = "USD" }));
        // A rate from the sale day itself is too late: the law takes the business day before.
        Assert.Throws<ArgumentException>(() => Draft("EUR").Issue(IssueDay, 1, Eur with { EffectiveDate = SaleDay }));
        Assert.Throws<ArgumentException>(() => Draft(currency: null).Issue(IssueDay, 1, Eur));
    }
}
