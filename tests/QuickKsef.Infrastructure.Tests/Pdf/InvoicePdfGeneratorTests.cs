using QuickKsef.Application.Invoices;
using QuickKsef.Domain.Invoices;
using QuickKsef.Infrastructure.Pdf;
using UglyToad.PdfPig;

namespace QuickKsef.Infrastructure.Tests.Pdf;

/// <summary>Generates real PDFs and reads their text back, so the tests check content, not just "some bytes".</summary>
public class InvoicePdfGeneratorTests
{
    static InvoicePdfGeneratorTests() => QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

    private static InvoiceDto Invoice(
        InvoiceStatus status = InvoiceStatus.Issued,
        PaymentMethod paymentMethod = PaymentMethod.Transfer,
        string? exemptionBasis = null) => new(
        Guid.NewGuid(),
        status == InvoiceStatus.Issued ? "FV/2026/11/001" : null,
        status,
        status == InvoiceStatus.Issued ? new DateOnly(2026, 11, 25) : null,
        new DateOnly(2026, 11, 24),
        new DateOnly(2026, 12, 9),
        paymentMethod,
        "PLN",
        new InvoicePartyDto("Kowalski IT", "5260250274", "ul. Prosta 12/4", "00-850", "Warszawa", "PL"),
        "61109010140000071219812874",
        new InvoicePartyDto("Nowak Sp. z o.o.", "7680002466", "ul. Długa 1", "31-147", "Kraków", "PL"),
        exemptionBasis,
        [
            new InvoiceLineDto(1, "Programowanie", 10m, "h", 150m, "23", 1500m),
            new InvoiceLineDto(2, "Szkolenie", 1.5m, "usł.", 100m, "zw", 150m),
        ],
        [new VatRateTotalDto("23", 1500m, 345m, 1845m), new VatRateTotalDto("zw", 150m, 0m, 150m)],
        1650m,
        345m,
        1995m,
        new KsefInfoDto(KsefStatus.NotSent, null, null, null, HasUpo: false));

    private static string TextOf(InvoiceDto invoice)
    {
        var pdf = new InvoicePdfGenerator().Generate(invoice);
        using var document = PdfDocument.Open(pdf);

        // Normalize spaces: Polish number formatting uses (narrow) non-breaking spaces as thousand separators.
        return string.Join(" ", document.GetPages().Select(p => p.Text))
            .Replace(' ', ' ')
            .Replace(' ', ' ');
    }

    [Fact]
    public void Contains_the_legally_required_data()
    {
        var text = TextOf(Invoice(exemptionBasis: "art. 43 ust. 1 pkt 29 ustawy o VAT"));

        Assert.Contains("Faktura VAT", text, StringComparison.Ordinal);
        Assert.Contains("FV/2026/11/001", text, StringComparison.Ordinal);
        Assert.Contains("2026-11-25", text, StringComparison.Ordinal); // issue date
        Assert.Contains("2026-11-24", text, StringComparison.Ordinal); // sale date
        Assert.Contains("Kowalski IT", text, StringComparison.Ordinal);
        Assert.Contains("5260250274", text, StringComparison.Ordinal);
        Assert.Contains("Nowak Sp. z o.o.", text, StringComparison.Ordinal);
        Assert.Contains("7680002466", text, StringComparison.Ordinal);
        Assert.Contains("Programowanie", text, StringComparison.Ordinal);
        Assert.Contains("1 845,00", text, StringComparison.Ordinal);
        Assert.Contains("1 995,00 PLN", text, StringComparison.Ordinal);
        Assert.Contains("art. 43 ust. 1 pkt 29 ustawy o VAT", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Polish_letters_survive()
    {
        var text = TextOf(Invoice());

        Assert.Contains("Kraków", text, StringComparison.Ordinal);
        Assert.Contains("ul. Długa 1", text, StringComparison.Ordinal);
        Assert.Contains("Sposób płatności: przelew", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Transfer_shows_the_account_number_grouped()
    {
        Assert.Contains("61 1090 1014 0000 0712 1981 2874", TextOf(Invoice()), StringComparison.Ordinal);
        Assert.DoesNotContain("1090 1014", TextOf(Invoice(paymentMethod: PaymentMethod.Cash)), StringComparison.Ordinal);
    }

    [Fact]
    public void Draft_is_marked_as_not_an_invoice()
    {
        var text = TextOf(Invoice(InvoiceStatus.Draft));

        Assert.Contains("PROJEKT – NIE JEST FAKTURĄ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Faktura VAT", text, StringComparison.Ordinal);
    }
}
