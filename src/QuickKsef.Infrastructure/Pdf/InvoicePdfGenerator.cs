using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QRCoder;
using QuickKsef.Application.Invoices;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Infrastructure.Pdf;

/// <summary>
/// The printable invoice. Labels are in Polish: the app's UI is in English, but the document
/// goes to Polish businesses and their accountants.
/// </summary>
internal sealed class InvoicePdfGenerator : IInvoicePdfGenerator
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    public byte[] Generate(InvoiceDto invoice) => new InvoiceDocument(invoice).GeneratePdf();

    private sealed class InvoiceDocument(InvoiceDto invoice) : IDocument
    {
        private static readonly Color Accent = Colors.Blue.Darken3;
        private static readonly Color LineColor = Colors.Grey.Lighten1;

        private static readonly string[] SummaryTitles = ["Stawka", "Netto", "VAT", "Brutto"];

        // The QR code's side in points (about 3.5 cm), with room under it for the 35-character KSeF number.
        private const float QrSize = 100;
        private const float QrColumnWidth = 120;

        // Under the code while KSeF hasn't given the invoice its number yet (kody-qr.md).
        private const string NoKsefNumberYet = "OFFLINE";

        private bool IsDraft => invoice.Status == InvoiceStatus.Draft;

        private bool IsInForeignCurrency => invoice.Currency != Currencies.Pln;

        private CorrectionDto? Correction => invoice.Correction;

        private string Title => Correction is null ? "Faktura VAT" : "Faktura korygująca";

        public DocumentMetadata GetMetadata() => new()
        {
            Title = IsDraft ? "Projekt faktury" : $"{Title} {invoice.Number}",
            Author = invoice.Seller.Name,
            Creator = "QuickKsef",
        };

        public void Compose(IDocumentContainer container)
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(36);
                page.DefaultTextStyle(text => text.FontSize(9));

                page.Header().Element(ComposeHeader);
                page.Content().PaddingVertical(16).Element(ComposeContent);
                page.Footer().AlignCenter().Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontSize(7).FontColor(Colors.Grey.Darken1));
                    text.Span("Strona ");
                    text.CurrentPageNumber();
                    text.Span(" z ");
                    text.TotalPages();
                });
            });
        }

        private void ComposeHeader(IContainer container)
        {
            container.Row(row =>
            {
                row.RelativeItem().Column(column =>
                {
                    if (IsDraft)
                    {
                        column.Item().Text("PROJEKT – NIE JEST FAKTURĄ").FontSize(16).Bold().FontColor(Colors.Red.Darken2);
                    }
                    else
                    {
                        column.Item().Text(Title).FontSize(16).Bold().FontColor(Accent);
                        column.Item().Text($"nr {invoice.Number}").FontSize(12).Bold();
                    }

                    if (Correction is { } correction)
                    {
                        column.Item().PaddingTop(4).Text(text =>
                        {
                            text.Span("do faktury nr ");
                            text.Span(correction.CorrectedNumber).Bold();
                            text.Span($" z dnia {FormatDate(correction.CorrectedIssueDate!.Value)}");
                        });
                        if (correction.CorrectedKsefNumber is { } ksefNumber)
                        {
                            column.Item().Text($"numer KSeF: {ksefNumber}").FontSize(8);
                        }
                    }
                });

                row.ConstantItem(180).Column(column =>
                {
                    column.Spacing(2);
                    DateLine(column, "Data wystawienia:", invoice.IssueDate is { } issued ? FormatDate(issued) : "—");
                    DateLine(column, "Data sprzedaży:", FormatDate(invoice.SaleDate));
                });
            });
        }

        private static void DateLine(ColumnDescriptor column, string label, string value) =>
            column.Item().Row(row =>
            {
                row.RelativeItem().AlignRight().Text(label).FontColor(Colors.Grey.Darken2);
                row.ConstantItem(70).AlignRight().Text(value);
            });

        private void ComposeContent(IContainer container)
        {
            container.Column(column =>
            {
                column.Spacing(16);

                column.Item().Row(row =>
                {
                    row.RelativeItem().Element(c => ComposeParty(c, "Sprzedawca", invoice.Seller));
                    row.ConstantItem(24);
                    row.RelativeItem().Element(c => ComposeParty(c, "Nabywca", invoice.Buyer));
                });

                if (Correction is { } correction)
                {
                    if (correction.Reason is { } reason)
                    {
                        column.Item().Text(text =>
                        {
                            text.Span("Przyczyna korekty: ").Bold();
                            text.Span(reason);
                        });
                    }

                    column.Item().Column(lines =>
                    {
                        lines.Item().PaddingBottom(4).Text("Przed korektą").Bold();
                        lines.Item().Element(c => ComposeLines(c, correction.LinesBefore));
                    });
                    column.Item().Column(lines =>
                    {
                        lines.Item().PaddingBottom(4).Text("Po korekcie").Bold();
                        if (invoice.Lines.Count == 0)
                        {
                            lines.Item().Text("Brak pozycji: korekta do zera.").Italic();
                        }
                        else
                        {
                            lines.Item().Element(c => ComposeLines(c, invoice.Lines));
                        }
                    });
                }
                else
                {
                    column.Item().Element(c => ComposeLines(c, invoice.Lines));
                }

                column.Item().Row(row =>
                {
                    row.RelativeItem().Element(ComposePayment);
                    row.ConstantItem(24);
                    row.RelativeItem(IsInForeignCurrency ? 1.3f : 1f).Element(ComposeVatSummary);
                });

                if (IsInForeignCurrency)
                {
                    column.Item().Element(ComposeExchangeRate);
                }

                if (invoice.VatExemptionBasis is { } basis)
                {
                    column.Item().Text(text =>
                    {
                        text.Span("Podstawa zwolnienia z VAT: ").Bold();
                        text.Span(basis);
                    });
                }

                if (invoice.Ksef.VerificationUrl is { } url)
                {
                    column.Item().ShowEntire().Element(c => ComposeKsefCode(c, url));
                }
            });
        }

        /// <summary>
        /// The QR verification code (KOD I) required on an invoice sent to KSeF when it reaches the buyer another way,
        /// as this PDF does: the code, the KSeF number under it, and the same link as text.
        /// </summary>
        private void ComposeKsefCode(IContainer container, Uri url)
        {
            container.BorderTop(1).BorderColor(LineColor).PaddingTop(10).Row(row =>
            {
                row.ConstantItem(QrColumnWidth).Column(column =>
                {
                    column.Item().AlignCenter().Width(QrSize).Height(QrSize).Svg(QrCodeSvg(url));
                    column.Item().AlignCenter().Text(invoice.Ksef.KsefNumber ?? NoKsefNumberYet).FontSize(6);
                });
                row.ConstantItem(12);
                row.RelativeItem().AlignMiddle().Column(column =>
                {
                    column.Spacing(3);
                    column.Item().Text("Faktura w KSeF").Bold().FontColor(Accent);
                    column.Item().Text("Zeskanuj kod, aby sprawdzić fakturę w Krajowym Systemie e-Faktur i pobrać jej plik XML.");
                    column.Item().Hyperlink(url.AbsoluteUri).Text(url.AbsoluteUri).FontSize(7).FontColor(Colors.Grey.Darken2);
                });
            });
        }

        /// <summary>A vector QR code (ISO/IEC 18004, as the documentation requires), sharp at any print size.</summary>
        private static string QrCodeSvg(Uri url)
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(url.AbsoluteUri, QRCodeGenerator.ECCLevel.M);
            return new SvgQRCode(data).GetGraphic(
                pixelsPerModule: 1,
                darkColorHex: "#000000",
                lightColorHex: "#ffffff",
                drawQuietZones: true,
                sizingMode: SvgQRCode.SizingMode.ViewBoxAttribute);
        }

        private static void ComposeParty(IContainer container, string title, InvoicePartyDto party)
        {
            container.Column(column =>
            {
                column.Item().BorderBottom(1).BorderColor(LineColor).PaddingBottom(2)
                    .Text(title).Bold().FontColor(Accent);
                column.Item().PaddingTop(4).Text(party.Name).Bold();
                column.Item().Text(party.Street);
                column.Item().Text($"{party.PostalCode} {party.City}");
                column.Item().Text($"NIP: {party.Nip}");
            });
        }

        private static void ComposeLines(IContainer container, IReadOnlyList<InvoiceLineDto> lines)
        {
            container.Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(22);   // Lp.
                    columns.RelativeColumn(4);    // Nazwa
                    columns.RelativeColumn(1f);   // Ilość
                    columns.RelativeColumn(0.8f); // J.m.
                    columns.RelativeColumn(1.5f); // Cena netto
                    columns.RelativeColumn(0.7f); // VAT
                    columns.RelativeColumn(1.6f); // Wartość netto
                });

                table.Header(header =>
                {
                    string[] titles = ["Lp.", "Nazwa towaru lub usługi", "Ilość", "J.m.", "Cena netto", "VAT", "Wartość netto"];
                    for (var i = 0; i < titles.Length; i++)
                    {
                        var cell = header.Cell().Background(Accent).Padding(4);
                        var text = i is 0 or 1 or 3 ? cell.Text(titles[i]) : cell.AlignRight().Text(titles[i]);
                        text.FontColor(Colors.White).Bold();
                    }
                });

                foreach (var line in lines)
                {
                    Cell(table).Text(line.Position.ToString(Polish));
                    Cell(table).Text(line.Name);
                    Cell(table).AlignRight().Text(FormatQuantity(line.Quantity));
                    Cell(table).Text(line.Unit);
                    Cell(table).AlignRight().Text(FormatMoney(line.UnitNetPrice));
                    Cell(table).AlignRight().Text(FormatRate(line.VatRate));
                    Cell(table).AlignRight().Text(FormatMoney(line.NetAmount));
                }
            });
        }

        private static IContainer Cell(TableDescriptor table) =>
            table.Cell().BorderBottom(0.5f).BorderColor(LineColor).Padding(4);

        /// <summary>
        /// Totals per VAT rate. A foreign-currency invoice also shows each VAT amount in PLN, as the VAT act requires
        /// (art. 106e ust. 11); on a draft that column says the rate is set when the invoice is issued.
        /// </summary>
        private void ComposeVatSummary(IContainer container)
        {
            container.Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn();
                    columns.RelativeColumn(1.3f);
                    columns.RelativeColumn(1.3f);
                    columns.RelativeColumn(1.3f);
                    if (IsInForeignCurrency)
                    {
                        columns.RelativeColumn(1.3f);
                    }
                });

                foreach (var title in IsInForeignCurrency ? [.. SummaryTitles, "VAT w PLN"] : SummaryTitles)
                {
                    table.Cell().BorderBottom(1).BorderColor(LineColor).Padding(3).AlignRight().Text(title).Bold();
                }

                foreach (var total in invoice.VatSummary)
                {
                    table.Cell().Padding(3).AlignRight().Text(FormatRate(total.VatRate));
                    table.Cell().Padding(3).AlignRight().Text(FormatMoney(total.Net));
                    table.Cell().Padding(3).AlignRight().Text(FormatMoney(total.Vat));
                    table.Cell().Padding(3).AlignRight().Text(FormatMoney(total.Gross));
                    if (IsInForeignCurrency)
                    {
                        table.Cell().Padding(3).AlignRight().Text(total.VatPln is { } pln ? FormatMoney(pln) : "—");
                    }
                }

                table.Cell().BorderTop(1).BorderColor(LineColor).Padding(3).AlignRight().Text("Razem").Bold();
                table.Cell().BorderTop(1).BorderColor(LineColor).Padding(3).AlignRight().Text(FormatMoney(invoice.NetTotal)).Bold();
                table.Cell().BorderTop(1).BorderColor(LineColor).Padding(3).AlignRight().Text(FormatMoney(invoice.VatTotal)).Bold();
                table.Cell().BorderTop(1).BorderColor(LineColor).Padding(3).AlignRight().Text(FormatMoney(invoice.GrossTotal)).Bold();
                if (IsInForeignCurrency)
                {
                    table.Cell().BorderTop(1).BorderColor(LineColor).Padding(3).AlignRight()
                        .Text(invoice.VatTotalPln is { } pln ? FormatMoney(pln) : "—").Bold();
                }
            });
        }

        /// <summary>Which NBP rate converted the VAT: the table number and date are what an auditor checks.</summary>
        private void ComposeExchangeRate(IContainer container)
        {
            container.Text(text =>
            {
                text.DefaultTextStyle(style => style.FontColor(Colors.Grey.Darken2));
                text.Span($"Kwoty w {invoice.Currency}. ");
                if (invoice.ExchangeRate is { } rate)
                {
                    text.Span("VAT przeliczono po średnim kursie NBP: ");
                    text.Span($"1 {rate.Currency} = {rate.Rate.ToString("0.0000##", Polish)} PLN").Bold();
                    text.Span($" (tabela {rate.TableNumber} z dnia {FormatDate(rate.EffectiveDate)}).");
                }
                else
                {
                    text.Span("Kurs NBP do przeliczenia VAT na PLN zostanie ustalony przy wystawieniu faktury.");
                }
            });
        }

        private void ComposePayment(IContainer container)
        {
            container.Column(column =>
            {
                column.Spacing(3);
                // A correction lowering the amount means money back to the buyer.
                var refund = invoice.GrossTotal < 0;
                column.Item().Text(text =>
                {
                    text.Span(refund ? "Do zwrotu: " : Correction is null ? "Do zapłaty: " : "Do dopłaty: ").FontSize(12).Bold();
                    text.Span($"{FormatMoney(Math.Abs(invoice.GrossTotal))} {invoice.Currency}").FontSize(12).Bold().FontColor(Accent);
                });
                if (Correction is not null)
                {
                    // The corrected invoice's payment terms still apply; nothing else to repeat.
                    return;
                }

                column.Item().Text($"Sposób płatności: {(invoice.PaymentMethod == PaymentMethod.Transfer ? "przelew" : "gotówka")}");
                column.Item().Text($"Termin płatności: {FormatDate(invoice.DueDate)}");

                if (invoice.PaymentMethod == PaymentMethod.Transfer && invoice.SellerBankAccount is { } account)
                {
                    column.Item().Text($"Numer konta: {FormatAccount(account)}");
                }
            });
        }

        private static string FormatDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static string FormatMoney(decimal amount) => amount.ToString("N2", Polish);

        private static string FormatQuantity(decimal quantity) => quantity.ToString("0.######", Polish);

        private static string FormatRate(string code) => code is "zw" or "np" ? code : $"{code}%";

        /// <summary>"61 1090 1014 0000 0712 1981 2874": the usual way to print a Polish account number.</summary>
        private static string FormatAccount(string digits) =>
            digits[..2] + " " + string.Join(' ', Enumerable.Range(0, 6).Select(i => digits.Substring(2 + (i * 4), 4)));
    }
}
