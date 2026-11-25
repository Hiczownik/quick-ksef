using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

/// <summary>Only drafts can be deleted: deleting an issued invoice would leave a gap in the numbering.</summary>
public sealed class DeleteInvoiceDraftHandler(IApplicationDbContext db, ICurrentUser currentUser)
{
    public async Task<Result> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        // One statement with the status in the WHERE clause: a draft that is being issued
        // right now can't be deleted in between.
        var deleted = await db.Invoices
            .Where(i => i.Id == id && i.OwnerId == currentUser.Id && i.Status == InvoiceStatus.Draft)
            .ExecuteDeleteAsync(cancellationToken);

        if (deleted == 1)
        {
            return Result.Success();
        }

        var exists = await db.Invoices.AnyAsync(i => i.Id == id && i.OwnerId == currentUser.Id, cancellationToken);
        return exists ? InvoiceErrors.NotDraft : InvoiceErrors.NotFound;
    }
}
