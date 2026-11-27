using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using QuickKsef.Application.Invoices;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Infrastructure.Ksef.Fa3;

/// <summary>
/// Maps an issued invoice to the FA(3) structure. Element names and order follow the official schema;
/// the result is validated against it before it's returned, so an invalid XML never reaches KSeF.
/// </summary>
internal sealed class Fa3InvoiceWriter : IInvoiceXmlWriter
{
    private static readonly XNamespace Ns = Fa3Schema.Namespace;

    // FA(3) yes/no flags: 1 = yes, 2 = no ("Adnotacje", buyer flags).
    private const string Yes = "1";
    private const string No = "2";

    // FormaPlatnosci codes from the schema.
    private const string PaymentCash = "1";
    private const string PaymentTransfer = "6";

    /// <summary>How one of our VAT rates appears in FA(3): the code in P_12 and its summary fields.</summary>
    private sealed record RateFields(VatRate Rate, string P12, string NetField, string? VatField);

    /// <summary>In the order the schema defines the summary fields (P_13_1, P_14_1, P_13_2, …): the XML must follow it.</summary>
    private static readonly RateFields[] Rates =
    [
        new(VatRate.Rate23, "23", "P_13_1", "P_14_1"),
        new(VatRate.Rate8, "8", "P_13_2", "P_14_2"),
        new(VatRate.Rate5, "5", "P_13_3", "P_14_3"),
        // Domestic 0% (not intra-EU supply or export, which have their own codes).
        new(VatRate.Rate0, "0 KR", "P_13_6_1", null),
        new(VatRate.Exempt, "zw", "P_13_7", null),
        // Outside Polish VAT: supplies outside Poland ("np I"). Services under art. 100 (np II) aren't supported yet.
        new(VatRate.NotSubject, "np I", "P_13_8", null),
    ];

    private static RateFields FieldsFor(VatRate rate) => Rates.Single(r => r.Rate == rate);

    public byte[] WriteFa3(Invoice invoice, DateTimeOffset generatedAt)
    {
        if (invoice.Status == InvoiceStatus.Draft || invoice.Number is null || invoice.IssueDate is null)
        {
            throw new InvalidOperationException("Only issued invoices can be written as FA(3).");
        }

        var document = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(Ns + "Faktura",
                Header(generatedAt),
                Party("Podmiot1", invoice.Seller),
                Party("Podmiot2", invoice.Buyer, isBuyer: true),
                Body(invoice)));

        var xml = Serialize(document);

        var errors = Fa3Schema.Validate(xml);
        if (errors.Count > 0)
        {
            // A bug in this mapping, not a user error: the domain only allows valid invoices.
            throw new InvalidOperationException(
                $"Generated FA(3) XML for {invoice.Number} is invalid: {string.Join("; ", errors)}");
        }

        return xml;
    }

    private static XElement Header(DateTimeOffset generatedAt) =>
        new(Ns + "Naglowek",
            new XElement(Ns + "KodFormularza",
                new XAttribute("kodSystemowy", Fa3Schema.SystemCode),
                new XAttribute("wersjaSchemy", Fa3Schema.SchemaVersion),
                Fa3Schema.FormValue),
            new XElement(Ns + "WariantFormularza", "3"),
            new XElement(Ns + "DataWytworzeniaFa", generatedAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)),
            new XElement(Ns + "SystemInfo", "QuickKsef"));

    private static XElement Party(string elementName, InvoiceParty party, bool isBuyer = false) =>
        new(Ns + elementName,
            new XElement(Ns + "DaneIdentyfikacyjne",
                new XElement(Ns + "NIP", party.Nip.Value),
                new XElement(Ns + "Nazwa", party.Name)),
            new XElement(Ns + "Adres",
                new XElement(Ns + "KodKraju", Domain.Common.Address.CountryCode),
                new XElement(Ns + "AdresL1", party.Address.Street),
                new XElement(Ns + "AdresL2", $"{party.Address.PostalCode} {party.Address.City}")),
            // Required for the buyer in FA(3): not a local government unit (JST), not a VAT group member (GV).
            isBuyer ? new XElement(Ns + "JST", No) : null,
            isBuyer ? new XElement(Ns + "GV", No) : null);

    private static XElement Body(Invoice invoice)
    {
        // On a correction the summary is the difference (after minus before), as FA(3) requires.
        var summary = invoice.VatSummary();
        var isExempt = invoice.Lines.Concat(invoice.LinesBefore).Any(l => l.VatRate == VatRate.Exempt);

        return new XElement(Ns + "Fa",
            new XElement(Ns + "KodWaluty", invoice.Currency),
            new XElement(Ns + "P_1", Date(invoice.IssueDate!.Value)),
            new XElement(Ns + "P_2", invoice.Number),
            // The sale date goes on the invoice only when it differs from the issue date (art. 106e ust. 1 pkt 3).
            invoice.SaleDate != invoice.IssueDate ? new XElement(Ns + "P_6", Date(invoice.SaleDate)) : null,
            RateTotals(summary, invoice.IsInForeignCurrency),
            new XElement(Ns + "P_15", Money(invoice.GrossTotal)),
            Annotations(invoice, isExempt),
            new XElement(Ns + "RodzajFaktury", invoice.IsCorrection ? "KOR" : "VAT"),
            invoice.IsCorrection ? CorrectionData(invoice) : null,
            Lines(invoice),
            // A correction's payment follows from the corrected invoice; FA(3) doesn't need it repeated.
            invoice.IsCorrection ? null : Payment(invoice));
    }

    /// <summary>
    /// What the correction corrects (DaneFaKorygowanej): the invoice's issue date and number, and its KSeF number, or
    /// the marker that it was issued outside KSeF. TypKorekty is optional and left out: when a correction takes
    /// effect for VAT depends on why it's made, which the seller's accountant decides.
    /// </summary>
    private static IEnumerable<XElement> CorrectionData(Invoice invoice)
    {
        if (invoice.CorrectionReason is { } reason)
        {
            yield return new XElement(Ns + "PrzyczynaKorekty", reason);
        }

        yield return new XElement(Ns + "DaneFaKorygowanej",
            new XElement(Ns + "DataWystFaKorygowanej", Date(invoice.CorrectedIssueDate!.Value)),
            new XElement(Ns + "NrFaKorygowanej", invoice.CorrectedNumber),
            invoice.CorrectedKsefNumber is { } ksefNumber
                ? new object[] { new XElement(Ns + "NrKSeF", Yes), new XElement(Ns + "NrKSeFFaKorygowanej", ksefNumber.Value) }
                : [new XElement(Ns + "NrKSeFN", Yes)]);
    }

    /// <summary>
    /// The lines. A correction shows the lines before it (marked StanPrzed) and then the lines after it, as separate
    /// rows; all rows are numbered in one sequence, so every NrWierszaFa is unique.
    /// </summary>
    private static IEnumerable<XElement> Lines(Invoice invoice)
    {
        var before = invoice.LinesBefore.OrderBy(l => l.Position).ToList();
        var after = invoice.Lines.OrderBy(l => l.Position);
        return before.Select((line, i) => Line(line, invoice.ExchangeRate, number: i + 1, isBefore: true))
            .Concat(after.Select((line, i) => Line(line, invoice.ExchangeRate, number: before.Count + i + 1, isBefore: false)));
    }

    /// <summary>
    /// Net and VAT totals per rate, in schema order. On a foreign-currency invoice each VAT amount is followed by
    /// the same VAT in PLN (P_14_1W…), which the VAT act requires (art. 106e ust. 11).
    /// </summary>
    private static IEnumerable<XElement> RateTotals(IReadOnlyList<VatRateTotal> summary, bool inForeignCurrency) =>
        Rates.SelectMany(fields =>
        {
            var total = summary.FirstOrDefault(s => s.VatRate == fields.Rate);
            if (total is null)
            {
                return [];
            }

            if (fields.VatField is null)
            {
                return [new XElement(Ns + fields.NetField, Money(total.Net))];
            }

            return new[]
            {
                new XElement(Ns + fields.NetField, Money(total.Net)),
                new XElement(Ns + fields.VatField, Money(total.Vat)),
                inForeignCurrency ? new XElement(Ns + fields.VatField + "W", Money(total.VatPln!.Value)) : null,
            }.OfType<XElement>();
        });

    private static XElement Annotations(Invoice invoice, bool isExempt) =>
        new(Ns + "Adnotacje",
            new XElement(Ns + "P_16", No), // cash accounting method
            new XElement(Ns + "P_17", No), // self-billing
            new XElement(Ns + "P_18", No), // reverse charge
            new XElement(Ns + "P_18A", No), // split payment mechanism
            new XElement(Ns + "Zwolnienie",
                isExempt
                    ? new object[] { new XElement(Ns + "P_19", Yes), new XElement(Ns + "P_19A", invoice.VatExemptionBasis) }
                    : [new XElement(Ns + "P_19N", Yes)]),
            new XElement(Ns + "NoweSrodkiTransportu", new XElement(Ns + "P_22N", Yes)),
            new XElement(Ns + "P_23", No), // simplified triangular procedure
            new XElement(Ns + "PMarzy", new XElement(Ns + "P_PMarzyN", Yes)));

    /// <param name="rate">On a foreign-currency invoice, the rate used for the VAT in PLN (KursWaluty).</param>
    /// <param name="isBefore">A correction's row showing the state before it (StanPrzed).</param>
    private static XElement Line(InvoiceLine line, ExchangeRate? rate, int number, bool isBefore) =>
        new(Ns + "FaWiersz",
            new XElement(Ns + "NrWierszaFa", number),
            new XElement(Ns + "P_7", line.Name),
            new XElement(Ns + "P_8A", line.Unit),
            new XElement(Ns + "P_8B", Quantity(line.Quantity)),
            new XElement(Ns + "P_9A", Money(line.UnitNetPrice)),
            new XElement(Ns + "P_11", Money(line.NetAmount)),
            new XElement(Ns + "P_12", FieldsFor(line.VatRate).P12),
            rate is null ? null : new XElement(Ns + "KursWaluty", Quantity(rate.Rate)),
            isBefore ? new XElement(Ns + "StanPrzed", Yes) : null);

    private static XElement Payment(Invoice invoice) =>
        new(Ns + "Platnosc",
            new XElement(Ns + "TerminPlatnosci", new XElement(Ns + "Termin", Date(invoice.DueDate))),
            new XElement(Ns + "FormaPlatnosci",
                invoice.PaymentMethod == PaymentMethod.Transfer ? PaymentTransfer : PaymentCash),
            invoice is { PaymentMethod: PaymentMethod.Transfer, SellerBankAccount: { } account }
                ? new XElement(Ns + "RachunekBankowy", new XElement(Ns + "NrRB", account.Value))
                : null);

    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // Amounts with a dot and exactly 2 decimals, quantities without trailing zeros: the schema's decimal format.
    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Quantity(decimal quantity) => quantity.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>UTF-8 without BOM: KSeF rejects files that start with a byte order mark.</summary>
    private static byte[] Serialize(XDocument document)
    {
        using var stream = new MemoryStream();
        var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), Indent = true };
        using (var writer = XmlWriter.Create(stream, settings))
        {
            document.Save(writer);
        }
        return stream.ToArray();
    }
}
