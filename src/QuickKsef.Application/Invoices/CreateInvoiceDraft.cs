using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

public sealed class CreateInvoiceDraftHandler(IApplicationDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
{
    public async Task<Result<InvoiceDto>> HandleAsync(SaveInvoiceRequest request, CancellationToken cancellationToken)
    {
        var content = await InvoiceContentBuilder.BuildAsync(db, currentUser.Id, request, cancellationToken);
        if (!content.IsSuccess)
        {
            return content.Error!;
        }

        var invoice = Invoice.CreateDraft(currentUser.Id, content.Value, timeProvider.GetUtcNow());
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(cancellationToken);

        return InvoiceDto.From(invoice);
    }
}
