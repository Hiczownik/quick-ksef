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
        string? exemptionBasis = null,
        KsefInfoDto? ksef = null) => new(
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
        [new VatRateTotalDto("23", 1500m, 345m, 1845m, 345m), new VatRateTotalDto("zw", 150m, 0m, 150m, 0m)],
        1650m,
        345m,
        1995m,
        ksef ?? new KsefInfoDto(KsefStatus.NotSent, null, null, null, HasUpo: false));

    private const string KsefNumber = "5260250274-20261125-0100001AF629-AF";
    private static readonly Uri VerificationUrl =
        new("https://qr-test.ksef.mf.gov.pl/invoice/5260250274/25-11-2026/UtQp9Gpc51y-u3xApZjIjgkpZ01js-J8KflSPW8WzIE");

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

    [Fact]
    public void Invoice_in_ksef_has_its_verification_code_with_the_ksef_number_under_it()
    {
        var text = TextOf(Invoice(ksef: new KsefInfoDto(
            KsefStatus.Accepted, KsefNumber, DateTimeOffset.UtcNow, null, HasUpo: true, VerificationUrl)));

        Assert.Contains("Faktura w KSeF", text, StringComparison.Ordinal);
        Assert.Contains(KsefNumber, text, StringComparison.Ordinal);
        Assert.Contains(VerificationUrl.AbsoluteUri, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Invoice_waiting_for_its_ksef_number_says_offline_under_the_code()
    {
        var text = TextOf(Invoice(ksef: new KsefInfoDto(
            KsefStatus.Sent, null, null, null, HasUpo: false, VerificationUrl)));

        Assert.Contains("OFFLINE", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Invoice_not_in_ksef_has_no_verification_code()
    {
        Assert.DoesNotContain("Faktura w KSeF", TextOf(Invoice()), StringComparison.Ordinal);
    }

    [Fact]
    public void Verification_code_is_a_clickable_link_too()
    {
        var pdf = new InvoicePdfGenerator().Generate(Invoice(ksef: new KsefInfoDto(
            KsefStatus.Accepted, KsefNumber, DateTimeOffset.UtcNow, null, HasUpo: true, VerificationUrl)));
        using var document = PdfDocument.Open(pdf);

        var links = document.GetPages().SelectMany(p => p.GetHyperlinks()).Select(l => l.Uri);

        Assert.Contains(VerificationUrl.AbsoluteUri, links);
    }

    private static InvoiceDto Eur(InvoiceStatus status) => Invoice(status) with
    {
        Currency = "EUR",
        VatSummary =
        [
            new VatRateTotalDto("23", 1500m, 345m, 1845m, status == InvoiceStatus.Issued ? 1545.91m : null),
            new VatRateTotalDto("zw", 150m, 0m, 150m, status == InvoiceStatus.Issued ? 0m : null),
        ],
        ExchangeRate = status == InvoiceStatus.Issued
            ? new ExchangeRateDto("EUR", 4.4809m, "229/A/NBP/2026", new DateOnly(2026, 11, 25))
            : null,
        VatTotalPln = status == InvoiceStatus.Issued ? 1545.91m : null,
    };

    [Fact]
    public void Foreign_currency_invoice_shows_the_vat_in_pln_and_the_nbp_rate()
    {
        var text = TextOf(Eur(InvoiceStatus.Issued));

        Assert.Contains("VAT w PLN", text, StringComparison.Ordinal);
        Assert.Contains("1 545,91", text, StringComparison.Ordinal);
        Assert.Contains("1 995,00 EUR", text, StringComparison.Ordinal);
        Assert.Contains("1 EUR = 4,4809 PLN", text, StringComparison.Ordinal);
        Assert.Contains("tabela 229/A/NBP/2026 z dnia 2026-11-25", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Foreign_currency_draft_says_the_rate_is_set_when_issuing()
    {
        var text = TextOf(Eur(InvoiceStatus.Draft));

        Assert.Contains("zostanie ustalony przy wystawieniu", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Pln_invoice_has_no_pln_column_or_rate()
    {
        var text = TextOf(Invoice());

        Assert.DoesNotContain("VAT w PLN", text, StringComparison.Ordinal);
        Assert.DoesNotContain("kursie NBP", text, StringComparison.Ordinal);
    }

    private static InvoiceDto Correction(IReadOnlyList<InvoiceLineDto> linesAfter, decimal grossDifference) => Invoice() with
    {
        Number = "KOR/2026/11/001",
        Kind = InvoiceKind.Correction,
        Lines = linesAfter,
        GrossTotal = grossDifference,
        Correction = new CorrectionDto(
            Guid.NewGuid(),
            "FV/2026/11/001",
            new DateOnly(2026, 11, 10),
            "5260250274-20261110-0100001AF629-AF",
            "Rabat za opóźnienie",
            [new InvoiceLineDto(1, "Programowanie", 10m, "h", 150m, "23", 1500m)],
            [],
            []),
    };

    [Fact]
    public void Correction_names_the_corrected_invoice_and_shows_lines_before_and_after()
    {
        var text = TextOf(Correction([new InvoiceLineDto(1, "Programowanie", 10m, "h", 120m, "23", 1200m)], -369m));

        Assert.Contains("Faktura korygująca", text, StringComparison.Ordinal);
        Assert.Contains("KOR/2026/11/001", text, StringComparison.Ordinal);
        Assert.Contains("do faktury nr FV/2026/11/001 z dnia 2026-11-10", text, StringComparison.Ordinal);
        Assert.Contains("5260250274-20261110-0100001AF629-AF", text, StringComparison.Ordinal);
        Assert.Contains("Przyczyna korekty: Rabat za opóźnienie", text, StringComparison.Ordinal);
        Assert.Contains("Przed korektą", text, StringComparison.Ordinal);
        Assert.Contains("Po korekcie", text, StringComparison.Ordinal);
        Assert.Contains("1 500,00", text, StringComparison.Ordinal);
        Assert.Contains("1 200,00", text, StringComparison.Ordinal);
        Assert.Contains("Do zwrotu: 369,00 PLN", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Termin płatności", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Correction_to_zero_says_so()
    {
        var text = TextOf(Correction([], -1845m));

        Assert.Contains("korekta do zera", text, StringComparison.Ordinal);
        Assert.Contains("Do zwrotu: 1 845,00 PLN", text, StringComparison.Ordinal);
    }
}
