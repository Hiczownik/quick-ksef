using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

/// <param name="Search">Part of the invoice number or the buyer's name.</param>
/// <param name="IssuedFrom">Issue date from (inclusive). Drafts have no issue date, so a date filter hides them.</param>
/// <param name="IssuedTo">Issue date to (inclusive).</param>
/// <param name="Payment">Only paid, unpaid or overdue invoices; any of them means issued ones only.</param>
public sealed record ListInvoicesQuery(
    InvoiceStatus? Status,
    DateOnly? IssuedFrom,
    DateOnly? IssuedTo,
    string? Search,
    int? Page,
    int? PageSize,
    PaymentFilter? Payment = null);

public enum PaymentFilter
{
    Paid,

    /// <summary>Not paid yet, overdue or not.</summary>
    Unpaid,

    /// <summary>Not paid and past the due date.</summary>
    Overdue,
}

/// <summary>Drafts first (newest first), then issued invoices from the newest number.</summary>
public sealed class ListInvoicesHandler(IApplicationDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
{
    public async Task<PagedList<InvoiceSummaryDto>> HandleAsync(ListInvoicesQuery query, CancellationToken cancellationToken)
    {
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize);

        var invoices = db.Invoices.AsNoTracking().Where(i => i.OwnerId == currentUser.Id);

        if (query.Status is { } status)
        {
            invoices = invoices.Where(i => i.Status == status);
        }

        if (query.IssuedFrom is { } from)
        {
            invoices = invoices.Where(i => i.IssueDate >= from);
        }

        if (query.IssuedTo is { } to)
        {
            invoices = invoices.Where(i => i.IssueDate <= to);
        }

        if (query.Payment is { } payment)
        {
            var today = PolishCalendar.Today(timeProvider);
            invoices = payment switch
            {
                PaymentFilter.Paid => invoices.Where(i => i.Status == InvoiceStatus.Issued && i.Kind == InvoiceKind.Regular && i.PaidOn != null),
                PaymentFilter.Unpaid => invoices.Where(i => i.Status == InvoiceStatus.Issued && i.Kind == InvoiceKind.Regular && i.PaidOn == null),
                // The same rule as Invoice.IsOverdue, written so SQL Server can run it.
                _ => invoices.Where(i => i.Status == InvoiceStatus.Issued && i.Kind == InvoiceKind.Regular && i.PaidOn == null && i.DueDate < today),
            };
        }

        var search = query.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            var lowered = search.ToLowerInvariant();
            // Inside the query this is SQL lower(), not .NET's culture rules: PostgreSQL compares text
            // case-sensitively, and people type names in any case.
#pragma warning disable CA1304, CA1311, CA1862
            invoices = invoices.Where(i => i.Number!.ToLower().Contains(lowered) || i.Buyer.Name.ToLower().Contains(lowered));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var totalCount = await invoices.CountAsync(cancellationToken);
        var rows = await invoices
            .OrderBy(i => i.Status == InvoiceStatus.Draft ? 0 : 1)
            .ThenByDescending(i => i.IssueDate)
            .ThenByDescending(i => i.SequenceNumber)
            // Not by Id: SQL Server sorts GUIDs in its own byte order, so version 7 GUIDs aren't chronological there.
            .ThenByDescending(i => i.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            // Only the columns the list needs, not the lines.
            .Select(i => new
            {
                i.Id, i.Number, i.Status, i.IssueDate, i.SaleDate, i.DueDate,
                BuyerName = i.Buyer.Name, BuyerNip = i.Buyer.Nip, i.GrossTotal, i.Currency, i.KsefStatus, i.PaidOn, i.Kind,
            })
            .ToListAsync(cancellationToken);

        var items = rows.ConvertAll(r => new InvoiceSummaryDto(
            r.Id, r.Number, r.Status, r.IssueDate, r.SaleDate, r.DueDate, r.BuyerName, r.BuyerNip.Value, r.GrossTotal, r.Currency, r.KsefStatus, r.PaidOn, r.Kind));

        return new PagedList<InvoiceSummaryDto>(items, page, pageSize, totalCount);
    }
}
