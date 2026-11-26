using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

public sealed class GetInvoiceHandler(IApplicationDbContext db, ICurrentUser currentUser)
{
    public async Task<Result<InvoiceDto>> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices
            .AsNoTracking()
            .SingleOrDefaultAsync(i => i.Id == id && i.OwnerId == currentUser.Id, cancellationToken);

        if (invoice is null)
        {
            return InvoiceErrors.NotFound;
        }

        var hasUpo = await db.KsefUpos.AnyAsync(u => u.InvoiceId == id, cancellationToken);
        return InvoiceDto.From(invoice, hasUpo);
    }
}
