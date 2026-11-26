using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

/// <param name="Search">Part of the invoice number or the buyer's name.</param>
/// <param name="IssuedFrom">Issue date from (inclusive). Drafts have no issue date, so a date filter hides them.</param>
/// <param name="IssuedTo">Issue date to (inclusive).</param>
public sealed record ListInvoicesQuery(
    InvoiceStatus? Status,
    DateOnly? IssuedFrom,
    DateOnly? IssuedTo,
    string? Search,
    int? Page,
    int? PageSize);

/// <summary>Drafts first (newest first), then issued invoices from the newest number.</summary>
public sealed class ListInvoicesHandler(IApplicationDbContext db, ICurrentUser currentUser)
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

        var search = query.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            invoices = invoices.Where(i => i.Number!.Contains(search) || i.Buyer.Name.Contains(search));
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
                BuyerName = i.Buyer.Name, BuyerNip = i.Buyer.Nip, i.GrossTotal, i.Currency, i.KsefStatus,
            })
            .ToListAsync(cancellationToken);

        var items = rows.ConvertAll(r => new InvoiceSummaryDto(
            r.Id, r.Number, r.Status, r.IssueDate, r.SaleDate, r.DueDate, r.BuyerName, r.BuyerNip.Value, r.GrossTotal, r.Currency, r.KsefStatus));

        return new PagedList<InvoiceSummaryDto>(items, page, pageSize, totalCount);
    }
}
