using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Domain.Tests.Invoices;

public class InvoiceTests
{
    private static readonly DateOnly Today = new(2026, 11, 25);

    private static readonly InvoiceParty Seller = new(
        "Kowalski IT", Nip.Create("5260250274").Value, Address.Create("ul. Prosta 12/4", "00-850", "Warszawa").Value);

    private static readonly InvoiceParty Buyer = new(
        "Nowak Sp. z o.o.", Nip.Create("7680002466").Value, Address.Create("ul. Długa 1", "31-147", "Kraków").Value);

    private static readonly BankAccountNumber Account = BankAccountNumber.Create("61109010140000071219812874").Value;

    private static InvoiceLineInput Line(decimal quantity, decimal price, string vatRate = "23") =>
        new("Programming", quantity, "h", price, vatRate);

    private static Result<InvoiceContent> Content(
        IReadOnlyList<InvoiceLineInput> lines,
        PaymentMethod paymentMethod = PaymentMethod.Transfer,
        BankAccountNumber? account = null,
        string? exemptionBasis = null,
        DateOnly? dueDate = null) =>
        InvoiceContent.Create(
            Seller, account ?? Account, Buyer, Today, dueDate ?? Today.AddDays(14), paymentMethod, exemptionBasis, lines, new ValidationErrors());

    private static Invoice Draft(params InvoiceLineInput[] lines) =>
        Invoice.CreateDraft(Guid.NewGuid(), Content(lines).Value, DateTimeOffset.UtcNow);

    [Fact]
    public void Line_net_amount_is_quantity_times_price_rounded_to_grosze()
    {
        var invoice = Draft(Line(1.5m, 33.33m));

        Assert.Equal(50.00m, invoice.Lines[0].NetAmount); // 49.995 rounds half up
    }

    [Fact]
    public void Vat_is_calculated_per_rate_from_the_sum_of_net_amounts()
    {
        // Per line: 0.05 * 23% = 0.0115 -> 0.01, three times = 0.03.
        // Per rate: 0.15 * 23% = 0.0345 -> 0.03. Same here, but the next test shows where they differ.
        var invoice = Draft(Line(1, 0.05m), Line(1, 0.05m), Line(1, 0.05m));

        Assert.Equal(0.15m, invoice.NetTotal);
        Assert.Equal(0.03m, invoice.VatTotal);
        Assert.Equal(0.18m, invoice.GrossTotal);
    }

    [Fact]
    public void Per_rate_vat_differs_from_summing_rounded_line_vat()
    {
        // Per line: 0.02 * 23% = 0.0046 -> 0.00, so summing lines would give 0.00 VAT.
        // Per rate: 0.06 * 23% = 0.0138 -> 0.01.
        var invoice = Draft(Line(1, 0.02m), Line(1, 0.02m), Line(1, 0.02m));

        Assert.Equal(0.01m, invoice.VatTotal);
    }

    [Fact]
    public void Half_a_grosz_rounds_up_not_to_even()
    {
        // 0.50 * 5% = 0.025. Banker's rounding (the .NET default) would give 0.02.
        var invoice = Draft(Line(1, 0.50m, "5"));

        Assert.Equal(0.03m, invoice.VatTotal);
    }

    [Fact]
    public void Vat_summary_has_one_row_per_rate_highest_rate_first()
    {
        var invoice = Draft(
            Line(1, 100m, "8"),
            Line(2, 100m, "23"),
            Line(1, 50m, "8"),
            Line(1, 10m, "np"));

        Assert.Equal(
            [
                new VatRateTotal(VatRate.Rate23, 200m, 46m, 246m, VatPln: 46m),
                new VatRateTotal(VatRate.Rate8, 150m, 12m, 162m, VatPln: 12m),
                new VatRateTotal(VatRate.NotSubject, 10m, 0m, 10m, VatPln: 0m),
            ],
            invoice.VatSummary());
        Assert.Equal(418m, invoice.GrossTotal);
    }

    [Fact]
    public void Reports_line_errors_with_the_line_index()
    {
        var result = Content([Line(1, 100m), new InvoiceLineInput("", 0, "h", 1.001m, "22")]);

        Assert.False(result.IsSuccess);
        Assert.Equivalent(
            new[] { "lines[1].name", "lines[1].quantity", "lines[1].unitNetPrice", "lines[1].vatRate" },
            result.Error!.Details!.Keys);
    }

    [Fact]
    public void Needs_at_least_one_line()
    {
        var result = Content([]);

        Assert.True(result.Error!.Details!.ContainsKey("lines"));
    }

    [Fact]
    public void Exempt_lines_need_the_legal_basis()
    {
        Assert.True(Content([Line(1, 100m, "zw")]).Error!.Details!.ContainsKey("vatExemptionBasis"));
        Assert.True(Content([Line(1, 100m, "zw")], exemptionBasis: "art. 113 ust. 1 ustawy o VAT").IsSuccess);
    }

    [Fact]
    public void Transfer_needs_a_bank_account_of_the_seller()
    {
        var withoutAccount = InvoiceContent.Create(
            Seller, null, Buyer, Today, Today, PaymentMethod.Transfer, null, [Line(1, 1m)], new ValidationErrors());
        var cash = InvoiceContent.Create(
            Seller, null, Buyer, Today, Today, PaymentMethod.Cash, null, [Line(1, 1m)], new ValidationErrors());

        Assert.True(withoutAccount.Error!.Details!.ContainsKey("paymentMethod"));
        Assert.True(cash.IsSuccess);
    }

    [Fact]
    public void Issue_assigns_the_number_and_issue_date()
    {
        var invoice = Draft(Line(1, 100m));

        var result = invoice.Issue(Today, 7);

        Assert.True(result.IsSuccess);
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
        Assert.Equal("FV/2026/11/007", invoice.Number);
        Assert.Equal(Today, invoice.IssueDate);
    }

    [Fact]
    public void Issued_invoice_cannot_be_changed_or_issued_again()
    {
        var invoice = Draft(Line(1, 100m));
        invoice.Issue(Today, 1);

        Assert.Equal(InvoiceErrors.NotDraft, invoice.UpdateDraft(Content([Line(1, 1m)]).Value).Error);
        Assert.Equal(InvoiceErrors.NotDraft, invoice.Issue(Today, 2).Error);
        Assert.Equal("FV/2026/11/001", invoice.Number);
        Assert.Equal(100m, invoice.NetTotal);
    }

    [Fact]
    public void Cannot_issue_with_a_due_date_in_the_past()
    {
        var invoice = Invoice.CreateDraft(
            Guid.NewGuid(), Content([Line(1, 1m)], dueDate: Today.AddDays(-1)).Value, DateTimeOffset.UtcNow);

        var result = invoice.Issue(Today, 1);

        Assert.Equal(InvoiceErrors.DueDateInPast, result.Error);
        Assert.Equal(InvoiceStatus.Draft, invoice.Status);
    }

    [Theory]
    [InlineData("23", 23)]
    [InlineData("ZW", 0)]
    [InlineData(" np ", 0)]
    public void Vat_rate_is_found_by_code(string code, decimal percent)
    {
        Assert.Equal(percent, VatRate.FromCode(code)!.Percent);
    }
}
