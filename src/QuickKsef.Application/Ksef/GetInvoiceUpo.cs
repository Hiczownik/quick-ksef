using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Application.Invoices;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Ksef;

public sealed record UpoFile(string FileName, byte[] Content);

/// <summary>The UPO (KSeF's signed confirmation of receipt) of an accepted invoice, to download and keep.</summary>
public sealed class GetInvoiceUpoHandler(IApplicationDbContext db, ICurrentUser currentUser)
{
    public async Task<Result<UpoFile>> HandleAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.AsNoTracking()
            .Where(i => i.Id == invoiceId && i.OwnerId == currentUser.Id)
            .Select(i => new { i.Number })
            .SingleOrDefaultAsync(cancellationToken);
        if (invoice is null)
        {
            return InvoiceErrors.NotFound;
        }

        var upo = await db.KsefUpos.AsNoTracking()
            .SingleOrDefaultAsync(u => u.InvoiceId == invoiceId, cancellationToken);
        if (upo is null)
        {
            return KsefErrors.NoUpo;
        }

        return new UpoFile($"UPO_{invoice.Number!.Replace('/', '_')}.xml", upo.Content);
    }
}
