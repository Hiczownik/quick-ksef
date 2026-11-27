using System.Text;
using System.Xml.Linq;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;
using QuickKsef.Infrastructure.Ksef.Fa3;

namespace QuickKsef.Infrastructure.Tests.Ksef;

/// <summary>
/// Every generated XML is validated against the official FA(3) schema (the writer does it itself and
/// throws when invalid), and the tests check that the values land in the right fields.
/// </summary>
public class Fa3InvoiceWriterTests
{
    private static readonly XNamespace Ns = Fa3Schema.Namespace;
    private static readonly DateOnly IssueDate = new(2026, 11, 26);
    private static readonly DateTimeOffset GeneratedAt = new(2026, 11, 26, 10, 30, 0, TimeSpan.Zero);

    private static readonly InvoiceParty Seller = new(
        "Kowalski IT", Nip.Create("5260250274").Value, Address.Create("ul. Prosta 12/4", "00-850", "Warszawa").Value);

    private static readonly InvoiceParty Buyer = new(
        "ORLEN SPÓŁKA AKCYJNA", Nip.Create("7740001454").Value, Address.Create("CHEMIKÓW 7", "09-411", "PŁOCK").Value);

    private static Invoice Issued(
        IReadOnlyList<InvoiceLineInput> lines,
        PaymentMethod payment = PaymentMethod.Transfer,
        DateOnly? saleDate = null,
        string? exemptionBasis = null)
    {
        var content = InvoiceContent.Create(
            Seller,
            BankAccountNumber.Create("61109010140000071219812874").Value,
            Buyer,
            saleDate ?? IssueDate,
            IssueDate.AddDays(14),
            payment,
            exemptionBasis,
            lines,
            new ValidationErrors()).Value;

        var invoice = Invoice.CreateDraft(Guid.NewGuid(), content, GeneratedAt);
        invoice.Issue(IssueDate, 1);
        return invoice;
    }

    private static XElement Write(Invoice invoice)
    {
        var bytes = new Fa3InvoiceWriter().WriteFa3(invoice, GeneratedAt);
        return XDocument.Parse(Encoding.UTF8.GetString(bytes)).Root!;
    }

    private static InvoiceLineInput Line(string name, decimal quantity, decimal price, string rate) =>
        new(name, quantity, "szt.", price, rate);

    [Fact]
    public void Writes_a_valid_fa3_invoice_with_seller_buyer_and_number()
    {
        var xml = Write(Issued([Line("Programowanie", 10m, 150m, "23")]));

        Assert.Equal("FA", xml.Element(Ns + "Naglowek")!.Element(Ns + "KodFormularza")!.Value);
        Assert.Equal("5260250274", xml.Element(Ns + "Podmiot1")!.Descendants(Ns + "NIP").Single().Value);
        Assert.Equal("7740001454", xml.Element(Ns + "Podmiot2")!.Descendants(Ns + "NIP").Single().Value);
        Assert.Equal("09-411 PŁOCK", xml.Element(Ns + "Podmiot2")!.Descendants(Ns + "AdresL2").Single().Value);

        var fa = xml.Element(Ns + "Fa")!;
        Assert.Equal("FV/2026/11/001", fa.Element(Ns + "P_2")!.Value);
        Assert.Equal("2026-11-26", fa.Element(Ns + "P_1")!.Value);
        Assert.Equal("1500.00", fa.Element(Ns + "P_13_1")!.Value);
        Assert.Equal("345.00", fa.Element(Ns + "P_14_1")!.Value);
        Assert.Equal("1845.00", fa.Element(Ns + "P_15")!.Value);
    }

    [Fact]
    public void Foreign_currency_invoice_has_the_vat_in_pln_and_the_rate_on_each_line()
    {
        var content = InvoiceContent.Create(
            Seller, BankAccountNumber.Create("61109010140000071219812874").Value, Buyer, IssueDate, IssueDate.AddDays(14),
            PaymentMethod.Transfer, null, [Line("Development", 10m, 100m, "23"), Line("Book", 1m, 100m, "8")],
            new ValidationErrors(), currency: "EUR").Value;
        var invoice = Invoice.CreateDraft(Guid.NewGuid(), content, GeneratedAt);
        invoice.Issue(IssueDate, 1, new ExchangeRate("EUR", 4.4809m, "229/A/NBP/2026", new DateOnly(2026, 11, 25)));

        // Valid against the official schema: the writer checks every XML it writes.
        var fa = Write(invoice).Element(Ns + "Fa")!;

        Assert.Equal("EUR", fa.Element(Ns + "KodWaluty")!.Value);
        Assert.Equal("230.00", fa.Element(Ns + "P_14_1")!.Value);   // in EUR
        Assert.Equal("1030.61", fa.Element(Ns + "P_14_1W")!.Value); // 230 × 4.4809 = 1030.607
        Assert.Equal("8.00", fa.Element(Ns + "P_14_2")!.Value);
        Assert.Equal("35.85", fa.Element(Ns + "P_14_2W")!.Value);   // 8 × 4.4809 = 35.8472
        Assert.Equal("1338.00", fa.Element(Ns + "P_15")!.Value);    // the total stays in EUR
        Assert.All(fa.Elements(Ns + "FaWiersz"), line => Assert.Equal("4.4809", line.Element(Ns + "KursWaluty")!.Value));
    }

    [Fact]
    public void Pln_invoice_has_no_pln_copies_of_the_vat_and_no_rate()
    {
        var fa = Write(Issued([Line("Programowanie", 10m, 150m, "23")])).Element(Ns + "Fa")!;

        Assert.Equal("PLN", fa.Element(Ns + "KodWaluty")!.Value);
        Assert.Null(fa.Element(Ns + "P_14_1W"));
        Assert.Empty(fa.Descendants(Ns + "KursWaluty"));
    }

    private static Invoice Correction(Invoice original, IReadOnlyList<InvoiceLineInput> linesAfter, string? reason = "Rabat")
    {
        var correction = Invoice.CreateCorrectionDraft(original, original.Lines, GeneratedAt).Value;
        correction.UpdateCorrectionDraft(reason, linesAfter, null);
        correction.IssueCorrection(IssueDate.AddDays(1), 1, original);
        return correction;
    }

    [Fact]
    public void Correction_shows_lines_before_and_after_and_the_differences()
    {
        var original = Issued([Line("Programowanie", 10m, 150m, "23")]);
        original.QueueForKsef();
        original.MarkSentToKsef("session", "invoice");
        original.MarkAcceptedByKsef(KsefNumber.Create("5265877635-20250826-0100001AF629-AF").Value, GeneratedAt);

        // Valid against the official schema: the writer checks every XML it writes.
        var fa = Write(Correction(original, [Line("Programowanie", 10m, 120m, "23")])).Element(Ns + "Fa")!;

        Assert.Equal("KOR", fa.Element(Ns + "RodzajFaktury")!.Value);
        Assert.Equal("Rabat", fa.Element(Ns + "PrzyczynaKorekty")!.Value);
        var corrected = fa.Element(Ns + "DaneFaKorygowanej")!;
        Assert.Equal("2026-11-26", corrected.Element(Ns + "DataWystFaKorygowanej")!.Value);
        Assert.Equal("FV/2026/11/001", corrected.Element(Ns + "NrFaKorygowanej")!.Value);
        Assert.Equal("5265877635-20250826-0100001AF629-AF", corrected.Element(Ns + "NrKSeFFaKorygowanej")!.Value);

        var rows = fa.Elements(Ns + "FaWiersz").ToList();
        Assert.Equal(["1", "2"], rows.Select(r => r.Element(Ns + "NrWierszaFa")!.Value));
        Assert.Equal("1", rows[0].Element(Ns + "StanPrzed")!.Value);   // before: 10 × 150
        Assert.Equal("1500.00", rows[0].Element(Ns + "P_11")!.Value);
        Assert.Null(rows[1].Element(Ns + "StanPrzed"));                // after: 10 × 120
        Assert.Equal("1200.00", rows[1].Element(Ns + "P_11")!.Value);

        Assert.Equal("-300.00", fa.Element(Ns + "P_13_1")!.Value);
        Assert.Equal("-69.00", fa.Element(Ns + "P_14_1")!.Value);
        Assert.Equal("-369.00", fa.Element(Ns + "P_15")!.Value);
        Assert.Null(fa.Element(Ns + "Platnosc"));
    }

    [Fact]
    public void Correction_of_an_invoice_outside_ksef_says_so_and_can_cancel_it()
    {
        var original = Issued([Line("Programowanie", 10m, 150m, "23")]);

        var fa = Write(Correction(original, [], reason: null)).Element(Ns + "Fa")!;

        Assert.Equal("1", fa.Element(Ns + "DaneFaKorygowanej")!.Element(Ns + "NrKSeFN")!.Value);
        Assert.Null(fa.Element(Ns + "PrzyczynaKorekty"));
        Assert.Single(fa.Elements(Ns + "FaWiersz")); // only the line before
        Assert.Equal("-1845.00", fa.Element(Ns + "P_15")!.Value);
    }

    [Fact]
    public void Every_vat_rate_goes_to_its_own_fields()
    {
        var xml = Write(Issued(
            [
                Line("A", 1m, 100m, "23"),
                Line("B", 1m, 100m, "8"),
                Line("C", 1m, 100m, "5"),
                Line("D", 1m, 100m, "0"),
                Line("E", 1m, 100m, "zw"),
                Line("F", 1m, 100m, "np"),
            ],
            exemptionBasis: "art. 43 ust. 1 pkt 29 lit. b ustawy o VAT"));

        var fa = xml.Element(Ns + "Fa")!;
        Assert.Equal(
            ["23", "8", "5", "0 KR", "zw", "np I"],
            fa.Elements(Ns + "FaWiersz").Select(l => l.Element(Ns + "P_12")!.Value));
        Assert.Equal("23.00", fa.Element(Ns + "P_14_1")!.Value);
        Assert.Equal("8.00", fa.Element(Ns + "P_14_2")!.Value);
        Assert.Equal("5.00", fa.Element(Ns + "P_14_3")!.Value);
        Assert.Equal("100.00", fa.Element(Ns + "P_13_6_1")!.Value);
        Assert.Equal("100.00", fa.Element(Ns + "P_13_7")!.Value);
        Assert.Equal("100.00", fa.Element(Ns + "P_13_8")!.Value);
        Assert.Equal("636.00", fa.Element(Ns + "P_15")!.Value);
    }

    [Fact]
    public void Exempt_invoice_states_the_legal_basis()
    {
        var xml = Write(Issued([Line("Szkolenie", 1m, 2500m, "zw")], exemptionBasis: "art. 113 ust. 1 ustawy o VAT"));

        var exemption = xml.Descendants(Ns + "Zwolnienie").Single();
        Assert.Equal("1", exemption.Element(Ns + "P_19")!.Value);
        Assert.Equal("art. 113 ust. 1 ustawy o VAT", exemption.Element(Ns + "P_19A")!.Value);
    }

    [Fact]
    public void Non_exempt_invoice_marks_no_exemption()
    {
        var xml = Write(Issued([Line("A", 1m, 1m, "23")]));

        Assert.Equal("1", xml.Descendants(Ns + "P_19N").Single().Value);
    }

    [Fact]
    public void Sale_date_is_written_only_when_it_differs_from_the_issue_date()
    {
        var sameDay = Write(Issued([Line("A", 1m, 1m, "23")]));
        var earlier = Write(Issued([Line("A", 1m, 1m, "23")], saleDate: IssueDate.AddDays(-5)));

        Assert.Empty(sameDay.Descendants(Ns + "P_6"));
        Assert.Equal("2026-11-21", earlier.Descendants(Ns + "P_6").Single().Value);
    }

    [Theory]
    [InlineData(PaymentMethod.Transfer, "6", true)]
    [InlineData(PaymentMethod.Cash, "1", false)]
    public void Payment_method_and_bank_account(PaymentMethod method, string code, bool hasAccount)
    {
        var xml = Write(Issued([Line("A", 1m, 1m, "23")], payment: method));

        Assert.Equal(code, xml.Descendants(Ns + "FormaPlatnosci").Single().Value);
        Assert.Equal(hasAccount, xml.Descendants(Ns + "NrRB").Any());
        Assert.Equal("2026-12-10", xml.Descendants(Ns + "Termin").Single().Value);
    }

    [Fact]
    public void Quantities_keep_their_decimals_and_amounts_use_a_dot()
    {
        var xml = Write(Issued([Line("Programowanie", 1.5m, 33.33m, "23")]));

        var line = xml.Descendants(Ns + "FaWiersz").Single();
        Assert.Equal("1.5", line.Element(Ns + "P_8B")!.Value);
        Assert.Equal("33.33", line.Element(Ns + "P_9A")!.Value);
        Assert.Equal("50.00", line.Element(Ns + "P_11")!.Value);
    }

    [Fact]
    public void Output_is_utf8_without_byte_order_mark()
    {
        var bytes = new Fa3InvoiceWriter().WriteFa3(Issued([Line("Książka", 1m, 1m, "5")]), GeneratedAt);

        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Contains("Książka", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void Drafts_cannot_be_written()
    {
        var draft = Invoice.CreateDraft(
            Guid.NewGuid(),
            InvoiceContent.Create(Seller, null, Buyer, IssueDate, IssueDate, PaymentMethod.Cash, null, [Line("A", 1m, 1m, "23")], new ValidationErrors()).Value,
            GeneratedAt);

        Assert.Throws<InvalidOperationException>(() => new Fa3InvoiceWriter().WriteFa3(draft, GeneratedAt));
    }
}

internal static class Fa3InvoiceWriterTestData
{
    public static byte[] ValidInvoiceXml()
    {
        var seller = new InvoiceParty("Kowalski IT", Nip.Create("5260250274").Value, Address.Create("ul. Prosta 1", "00-850", "Warszawa").Value);
        var content = InvoiceContent.Create(
            seller, null, seller, new DateOnly(2026, 11, 26), new DateOnly(2026, 12, 10), PaymentMethod.Cash, null,
            [new InvoiceLineInput("A", 1m, "szt.", 10m, "23")], new ValidationErrors()).Value;
        var generatedAt = new DateTimeOffset(2026, 11, 26, 10, 0, 0, TimeSpan.Zero);
        var invoice = Invoice.CreateDraft(Guid.NewGuid(), content, generatedAt);
        invoice.Issue(new DateOnly(2026, 11, 26), 1);
        return new Fa3InvoiceWriter().WriteFa3(invoice, generatedAt);
    }
}

public class Fa3SchemaTests
{
    private static readonly XNamespace Ns = Fa3Schema.Namespace;

    [Fact]
    public void Rejects_xml_that_breaks_the_schema()
    {
        const string missingNumber = """
            <Faktura xmlns="http://crd.gov.pl/wzor/2025/06/25/13775/">
              <Naglowek><KodFormularza kodSystemowy="FA (3)" wersjaSchemy="1-0E">FA</KodFormularza></Naglowek>
            </Faktura>
            """;

        var errors = Fa3Schema.Validate(Encoding.UTF8.GetBytes(missingNumber));

        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Rejects_a_valid_invoice_with_two_elements_swapped()
    {
        // Proves the validator really checks the structure: the same content in the wrong order must fail.
        var valid = Fa3InvoiceWriterTestData.ValidInvoiceXml();
        var document = XDocument.Parse(Encoding.UTF8.GetString(valid));
        var fa = document.Root!.Element(Ns + "Fa")!;
        var total = fa.Element(Ns + "P_15")!;
        total.Remove();
        fa.Element(Ns + "P_2")!.AddBeforeSelf(total);

        var errors = Fa3Schema.Validate(Encoding.UTF8.GetBytes(document.ToString()));

        Assert.Empty(Fa3Schema.Validate(valid));
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Rejects_an_invoice_in_another_namespace()
    {
        var errors = Fa3Schema.Validate(Encoding.UTF8.GetBytes("<Faktura xmlns=\"urn:something-else\" />"));

        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Reports_xml_that_is_not_well_formed()
    {
        var errors = Fa3Schema.Validate(Encoding.UTF8.GetBytes("<Faktura>"));

        Assert.Contains(errors, e => e.StartsWith("Not well-formed", StringComparison.Ordinal));
    }
}

public class Fa3SchemaOfficialSampleTests
{
    [Fact]
    public void Accepts_the_official_sample_invoice_of_the_ministry()
    {
        // invoice-template-fa-3.xml from github.com/CIRFMF/ksef-client-csharp (MIT), placeholders filled in.
        var sample = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Ksef", "official-fa3-sample.xml"));

        Assert.Empty(Fa3Schema.Validate(sample));
    }
}
