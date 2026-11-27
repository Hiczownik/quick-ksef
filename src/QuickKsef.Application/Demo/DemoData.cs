using QuickKsef.Domain.Common;
using QuickKsef.Domain.Companies;
using QuickKsef.Domain.Contractors;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Demo;

/// <summary>Everything a fresh demo account starts with.</summary>
public sealed record DemoAccountData(Company Company, IReadOnlyList<Contractor> Contractors, IReadOnlyList<Invoice> Invoices);

/// <summary>
/// A year of a small software company's invoices, for someone trying the app: some paid, some overdue, one corrected,
/// one draft. Built only with the domain's own methods, so the data follows every rule real data does (gap-free
/// numbers, VAT rounding, correction differences). Names are made up and NIPs random, so no real company appears;
/// nothing is in KSeF, as the visitor can connect to the KSeF TEST environment and send an invoice themselves.
/// </summary>
public static class DemoData
{
    private const int PaymentDays = 14;

    private static readonly string[] Buyers =
    [
        "Nowak Logistyka sp. z o.o.|ul. Portowa 12|80-858|Gdańsk",
        "Studio Zielińska|ul. Floriańska 3|31-019|Kraków",
        "Wiśniewski Budownictwo S.A.|ul. Grunwaldzka 186|60-166|Poznań",
        "Mazur Consulting|ul. Piotrkowska 120|90-006|Łódź",
    ];

    /// <summary>Months ago, day of the month, buyer, net amount, paid.</summary>
    private static readonly (int MonthsAgo, int Day, int Buyer, decimal Net, bool Paid)[] History =
    [
        (11, 6, 2, 9800m, true), (10, 9, 0, 12400m, true), (9, 4, 1, 6100m, true), (8, 12, 3, 8700m, true),
        (7, 7, 2, 14300m, true), (6, 3, 0, 11200m, true), (5, 10, 1, 7400m, true), (4, 5, 3, 13900m, true),
        (3, 8, 2, 16800m, true), (2, 6, 0, 15200m, false), (2, 19, 1, 5300m, true), (1, 4, 3, 17600m, false),
        (1, 21, 2, 9900m, true),
    ];

    public static DemoAccountData Create(Guid ownerId, DateOnly today, DateTimeOffset now, Random random)
    {
        var company = Company.Create(ownerId, CompanyDetails.Create(
            "Kowalska Software sp. z o.o.", RandomNip(random), "ul. Marszałkowska 84/92", "00-514", "Warszawa",
            "61109010140000071219812874").Value);
        var seller = new InvoiceParty(company.Name, company.Nip, company.Address);

        var contractors = Buyers.Select(line => line.Split('|'))
            .Select(b => Contractor.Create(ownerId, ContractorDetails.Create(b[0], RandomNip(random), b[1], b[2], b[3]).Value))
            .ToList();
        var parties = contractors.ConvertAll(c => new InvoiceParty(c.Name, c.Nip, c.Address));

        var numbers = new Dictionary<(int Year, int Month, InvoiceKind Kind), int>();
        int Next(DateOnly day, InvoiceKind kind) =>
            numbers[(day.Year, day.Month, kind)] = numbers.GetValueOrDefault((day.Year, day.Month, kind)) + 1;

        Invoice Draft(InvoiceParty buyer, DateOnly saleDay, IReadOnlyList<InvoiceLineInput> lines) =>
            Invoice.CreateDraft(ownerId, InvoiceContent.Create(
                seller, company.BankAccount, buyer, saleDay, saleDay.AddDays(PaymentDays), PaymentMethod.Transfer, null,
                lines, new ValidationErrors()).Value, now);

        var invoices = new List<Invoice>();
        Invoice? toCorrect = null;
        foreach (var (monthsAgo, dayOfMonth, buyer, net, paid) in History)
        {
            var month = today.AddMonths(-monthsAgo);
            var day = new DateOnly(month.Year, month.Month, Math.Min(dayOfMonth, DateTime.DaysInMonth(month.Year, month.Month)));
            var invoice = Draft(parties[buyer], day, [new InvoiceLineInput("Usługi programistyczne", 1m, "usł.", net, "23")]);
            invoice.Issue(day, Next(day, InvoiceKind.Regular));
            if (paid)
            {
                invoice.MarkAsPaid(Min(day.AddDays(PaymentDays - 2), today), today);
            }

            invoices.Add(invoice);
            toCorrect ??= monthsAgo == 3 ? invoice : null;
        }

        // This month: a bigger invoice, not due yet.
        var thisMonth = Draft(parties[0], today,
        [
            new InvoiceLineInput("Wdrożenie systemu magazynowego", 40m, "h", 180m, "23"),
            new InvoiceLineInput("Licencja roczna", 1m, "szt.", 2400m, "23"),
            new InvoiceLineInput("Szkolenie zespołu", 1m, "usł.", 1500m, "23"),
        ]);
        thisMonth.Issue(today, Next(today, InvoiceKind.Regular));
        invoices.Add(thisMonth);

        // A discount agreed after an invoice three months ago, corrected last month.
        var correction = Invoice.CreateCorrectionDraft(toCorrect!, toCorrect!.Lines, now).Value;
        correction.UpdateCorrectionDraft(
            "Rabat 10% zgodnie z aneksem do umowy",
            [new InvoiceLineInput("Usługi programistyczne", 1m, "usł.", toCorrect.NetTotal * 0.9m, "23")],
            null);
        var correctionDay = new DateOnly(today.AddMonths(-1).Year, today.AddMonths(-1).Month, 2);
        correction.IssueCorrection(correctionDay, Next(correctionDay, InvoiceKind.Correction), toCorrect);
        invoices.Add(correction);

        // A draft, ready to be issued and sent to KSeF.
        invoices.Add(Draft(parties[1], today, [new InvoiceLineInput("Projekt graficzny aplikacji", 1m, "usł.", 3200m, "23")]));

        return new DemoAccountData(company, contractors, invoices);
    }

    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;

    /// <summary>
    /// A random NIP that passes every check: the checksum and a valid tax office prefix (not starting with 0, no "00").
    /// Random, so demo companies don't collide in KSeF TEST, which is shared by everyone.
    /// </summary>
    public static string RandomNip(Random random)
    {
        int[] weights = [6, 5, 7, 2, 3, 4, 5, 6, 7];
        while (true)
        {
            var digits = new int[9];
            digits[0] = random.Next(1, 10);
            for (var i = 1; i < digits.Length; i++)
            {
                digits[i] = random.Next(0, 10);
            }

            var check = digits.Select((d, i) => d * weights[i]).Sum() % 11;
            var nip = string.Concat(digits) + check;
            if (check < 10 && Nip.Create(nip).IsSuccess)
            {
                return nip;
            }
        }
    }
}
