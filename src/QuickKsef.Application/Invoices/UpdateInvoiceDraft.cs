using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

/// <summary>
/// Replaces the content of a draft. Seller and buyer are copied again, so saving a draft
/// picks up changes in the company profile or the contractor.
/// </summary>
public sealed class UpdateInvoiceDraftHandler(IApplicationDbContext db, ICurrentUser currentUser)
{
    public async Task<Result<InvoiceDto>> HandleAsync(Guid id, SaveInvoiceRequest request, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices
            .SingleOrDefaultAsync(i => i.Id == id && i.OwnerId == currentUser.Id, cancellationToken);
        if (invoice is null)
        {
            return InvoiceErrors.NotFound;
        }

        if (invoice.Status != InvoiceStatus.Draft)
        {
            return InvoiceErrors.NotDraft;
        }

        // Before validating the form: a correction's form data would fail for the wrong reasons.
        if (invoice.IsCorrection)
        {
            return InvoiceErrors.CorrectionHasItsOwnForm;
        }

        var content = await InvoiceContentBuilder.BuildAsync(db, currentUser.Id, request, cancellationToken);
        if (!content.IsSuccess)
        {
            return content.Error!;
        }

        var updated = invoice.UpdateDraft(content.Value);
        if (!updated.IsSuccess)
        {
            return updated.Error!;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Issued (or edited) by another request since it was loaded.
            return InvoiceErrors.ChangedByAnotherRequest;
        }

        return InvoiceDto.From(invoice);
    }
}
