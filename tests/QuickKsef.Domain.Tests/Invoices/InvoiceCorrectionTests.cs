using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Domain.Tests.Invoices;

public class InvoiceCorrectionTests
{
    private static readonly DateOnly IssueDay = new(2026, 11, 10);
    private static readonly DateOnly CorrectionDay = new(2026, 11, 27);
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly KsefNumber Number = KsefNumber.Create("5265877635-20250826-0100001AF629-AF").Value;

    // 10 h × 150 = 1 500 net at 23%: 345 VAT, 1 845 gross.
    private static readonly InvoiceLineInput Development = new("Programowanie", 10m, "h", 150m, "23");

    private static Invoice Draft(string? currency = null)
    {
        var party = new InvoiceParty("Kowalski IT", Nip.Create("5260250274").Value, Address.Create("ul. Prosta 1", "00-850", "Warszawa").Value);
        var content = InvoiceContent.Create(
            party, null, party, IssueDay, IssueDay.AddDays(14), PaymentMethod.Cash, null, [Development], new ValidationErrors(), currency).Value;
        return Invoice.CreateDraft(Guid.NewGuid(), content, Now);
    }

    private static Invoice Issued()
    {
        var invoice = Draft();
        invoice.Issue(IssueDay, 1);
        return invoice;
    }

    private static Invoice CorrectionOf(Invoice original) =>
        Invoice.CreateCorrectionDraft(original, original.Lines, Now).Value;

    [Fact]
    public void New_correction_starts_with_the_invoice_lines_and_changes_nothing()
    {
        var original = Issued();

        var correction = CorrectionOf(original);

        Assert.Equal(InvoiceKind.Correction, correction.Kind);
        Assert.Equal(original.Id, correction.CorrectedInvoiceId);
        Assert.Equal(original.Buyer, correction.Buyer);
        Assert.Single(correction.LinesBefore);
        Assert.Single(correction.Lines);
        Assert.False(correction.ChangesAnything);
        Assert.Equal(0m, correction.GrossTotal);
    }

    [Fact]
    public void Lower_price_gives_negative_differences_per_vat_rate()
    {
        var correction = CorrectionOf(Issued());

        // 10 h × 120 instead of × 150.
        correction.UpdateCorrectionDraft("Rabat", [Development with { UnitNetPrice = 120m }], null);

        Assert.True(correction.ChangesAnything);
        var difference = Assert.Single(correction.VatSummary());
        Assert.Equal(new VatRateTotal(VatRate.Rate23, -300m, -69m, -369m, VatPln: -69m), difference);
        Assert.Equal(-300m, correction.NetTotal);
        Assert.Equal(-369m, correction.GrossTotal);
        Assert.Equal(1845m, correction.VatSummaryBefore().Single().Gross);
        Assert.Equal(1476m, correction.VatSummaryAfter().Single().Gross);
    }

    [Fact]
    public void A_new_vat_rate_appears_in_the_difference_next_to_an_unchanged_one()
    {
        var correction = CorrectionOf(Issued());

        correction.UpdateCorrectionDraft(null, [Development, new InvoiceLineInput("Książka", 1m, "szt.", 100m, "8")], null);

        Assert.Equal(
            [new VatRateTotal(VatRate.Rate23, 0m, 0m, 0m, 0m), new VatRateTotal(VatRate.Rate8, 100m, 8m, 108m, 8m)],
            correction.VatSummary());
    }

    [Fact]
    public void No_lines_after_cancels_the_invoice()
    {
        var correction = CorrectionOf(Issued());

        Assert.True(correction.UpdateCorrectionDraft("Zwrot towaru", [], null).IsSuccess);

        Assert.Equal(-1845m, correction.GrossTotal);
    }

    [Fact]
    public void Issuing_numbers_it_in_its_own_series_and_names_the_corrected_invoice()
    {
        var original = Issued();
        original.QueueForKsef();
        original.MarkSentToKsef("session", "invoice");
        original.MarkAcceptedByKsef(Number, Now);
        var correction = CorrectionOf(original);
        correction.UpdateCorrectionDraft(null, [Development with { Quantity = 9m }], null);

        Assert.True(correction.IssueCorrection(CorrectionDay, 1, original).IsSuccess);

        Assert.Equal("KOR/2026/11/001", correction.Number);
        Assert.Equal("FV/2026/11/001", correction.CorrectedNumber);
        Assert.Equal(IssueDay, correction.CorrectedIssueDate);
        Assert.Equal(Number, correction.CorrectedKsefNumber);
    }

    [Fact]
    public void Invoice_outside_ksef_is_corrected_without_a_ksef_number()
    {
        var original = Issued();
        var correction = CorrectionOf(original);
        correction.UpdateCorrectionDraft(null, [], null);

        correction.IssueCorrection(CorrectionDay, 1, original);

        Assert.Null(correction.CorrectedKsefNumber);
    }

    [Fact]
    public void Correction_that_changes_nothing_cannot_be_issued()
    {
        var original = Issued();

        Assert.Equal(InvoiceErrors.NothingCorrected, CorrectionOf(original).IssueCorrection(CorrectionDay, 1, original).Error);
    }

    [Fact]
    public void Correction_waits_while_the_invoice_is_on_its_way_into_ksef()
    {
        var original = Issued();
        var correction = CorrectionOf(original);
        correction.UpdateCorrectionDraft(null, [], null);
        original.QueueForKsef();

        Assert.Equal(InvoiceErrors.CorrectedInvoiceGoingToKsef, correction.IssueCorrection(CorrectionDay, 1, original).Error);
    }

    [Fact]
    public void Only_issued_pln_invoices_can_be_corrected()
    {
        var issued = Issued();
        var correction = CorrectionOf(issued);
        correction.UpdateCorrectionDraft(null, [], null);
        correction.IssueCorrection(CorrectionDay, 1, issued);

        Assert.Equal(InvoiceErrors.CannotCorrectDraft, Invoice.CreateCorrectionDraft(Draft(), [], Now).Error);
        Assert.Equal(InvoiceErrors.CannotCorrectCorrection, Invoice.CreateCorrectionDraft(correction, [], Now).Error);
        var euro = Draft("EUR");
        euro.Issue(IssueDay, 1, new ExchangeRate("EUR", 4.4809m, "229/A/NBP/2026", IssueDay.AddDays(-1)));
        Assert.Equal(InvoiceErrors.CorrectionInForeignCurrency, Invoice.CreateCorrectionDraft(euro, euro.Lines, Now).Error);
    }

    [Fact]
    public void Correction_is_not_paid_and_not_edited_like_an_invoice()
    {
        var original = Issued();
        var correction = CorrectionOf(original);
        correction.UpdateCorrectionDraft(null, [], null);
        correction.IssueCorrection(CorrectionDay, 1, original);

        Assert.Equal(InvoiceErrors.CorrectionCannotBePaid, correction.MarkAsPaid(CorrectionDay, CorrectionDay).Error);
        Assert.False(correction.IsOverdue(CorrectionDay.AddYears(1)));
        Assert.Equal(InvoiceErrors.CorrectionHasItsOwnForm, CorrectionOf(original).UpdateDraft(null!).Error);
    }

    [Fact]
    public void Exempt_lines_need_their_legal_basis()
    {
        var correction = CorrectionOf(Issued());

        var result = correction.UpdateCorrectionDraft(null, [Development with { VatRate = "zw" }], null);

        Assert.True(result.Error!.Details!.ContainsKey("vatExemptionBasis"));
    }
}
