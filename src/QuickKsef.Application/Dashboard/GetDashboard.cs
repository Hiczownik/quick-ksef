using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Dashboard;

/// <summary>Net and gross sales of one calendar month, by issue date.</summary>
/// <param name="Month">The month's first day.</param>
public sealed record MonthlyRevenueDto(DateOnly Month, decimal Net, decimal Gross, int InvoiceCount);

/// <summary>How many invoices, and their gross total.</summary>
public sealed record InvoiceTotalDto(int Count, decimal Gross);

public sealed record OverdueInvoiceDto(Guid Id, string Number, string BuyerName, DateOnly DueDate, int DaysOverdue, decimal Gross);

/// <summary>The start page: how sales go, and what needs doing.</summary>
/// <param name="Months">The last <see cref="GetDashboardHandler.MonthsShown"/> months, oldest first, empty months as zeros.</param>
/// <param name="Unpaid">All issued invoices not paid yet, overdue ones included.</param>
/// <param name="Overdue">The unpaid ones past their due date.</param>
/// <param name="MostOverdue">The longest overdue first.</param>
/// <param name="NotInKsef">Issued invoices not (successfully) in KSeF: never sent, failed, or rejected.</param>
public sealed record DashboardDto(
    string Currency,
    DateOnly Today,
    IReadOnlyList<MonthlyRevenueDto> Months,
    InvoiceTotalDto Unpaid,
    InvoiceTotalDto Overdue,
    IReadOnlyList<OverdueInvoiceDto> MostOverdue,
    int NotInKsef,
    int Drafts);

/// <summary>
/// Everything is summed in SQL (totals are stored on the invoice for this), in a handful of small queries.
/// All amounts are in PLN: foreign-currency invoices count with their PLN equivalents at the invoice's NBP rate.
/// </summary>
public sealed class GetDashboardHandler(IApplicationDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
{
    public const int MonthsShown = 12;
    public const int MostOverdueShown = 5;

    private static readonly KsefStatus[] NotInKsefStatuses = [KsefStatus.NotSent, KsefStatus.SendFailed, KsefStatus.Rejected];

    public async Task<DashboardDto> HandleAsync(CancellationToken cancellationToken)
    {
        var today = PolishCalendar.Today(timeProvider);
        var firstMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(1 - MonthsShown);

        var mine = db.Invoices.AsNoTracking().Where(i => i.OwnerId == currentUser.Id);
        var issued = mine.Where(i => i.Status == InvoiceStatus.Issued);
        // Corrections change the month's sales (by their own issue date) but aren't paid on their own.
        var unpaid = issued.Where(i => i.Kind == InvoiceKind.Regular && i.PaidOn == null);
        // The same rule as Invoice.IsOverdue, written so SQL Server can run it.
        var overdue = unpaid.Where(i => i.DueDate < today);

        var sales = await issued
            .Where(i => i.IssueDate >= firstMonth)
            .GroupBy(i => new { i.IssueDate!.Value.Year, i.IssueDate.Value.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Net = g.Sum(i => i.NetTotalPln!.Value), Gross = g.Sum(i => i.GrossTotalPln!.Value), Count = g.Count() })
            .ToListAsync(cancellationToken);

        // Every month, also those without sales, so the chart's months are evenly spaced.
        var months = Enumerable.Range(0, MonthsShown)
            .Select(offset => firstMonth.AddMonths(offset))
            .Select(month => sales.SingleOrDefault(s => s.Year == month.Year && s.Month == month.Month) is { } s
                ? new MonthlyRevenueDto(month, s.Net, s.Gross, s.Count)
                : new MonthlyRevenueDto(month, 0m, 0m, 0))
            .ToList();

        var mostOverdue = await overdue
            .OrderBy(i => i.DueDate)
            .ThenBy(i => i.IssueDate)
            .Take(MostOverdueShown)
            .Select(i => new { i.Id, i.Number, BuyerName = i.Buyer.Name, i.DueDate, GrossTotal = i.GrossTotalPln!.Value })
            .ToListAsync(cancellationToken);

        return new DashboardDto(
            Invoice.DefaultCurrency,
            today,
            months,
            await TotalAsync(unpaid, cancellationToken),
            await TotalAsync(overdue, cancellationToken),
            mostOverdue.ConvertAll(i => new OverdueInvoiceDto(
                i.Id, i.Number!, i.BuyerName, i.DueDate, today.DayNumber - i.DueDate.DayNumber, i.GrossTotal)),
            await mine.CountAsync(i => i.Status == InvoiceStatus.Issued && NotInKsefStatuses.Contains(i.KsefStatus), cancellationToken),
            await mine.CountAsync(i => i.Status == InvoiceStatus.Draft, cancellationToken));
    }

    private static async Task<InvoiceTotalDto> TotalAsync(IQueryable<Invoice> invoices, CancellationToken cancellationToken)
    {
        // One query for both numbers: group everything into a single group.
        var total = await invoices
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Gross = g.Sum(i => i.GrossTotalPln!.Value) })
            .SingleOrDefaultAsync(cancellationToken);
        return total is null ? new InvoiceTotalDto(0, 0m) : new InvoiceTotalDto(total.Count, total.Gross);
    }
}
