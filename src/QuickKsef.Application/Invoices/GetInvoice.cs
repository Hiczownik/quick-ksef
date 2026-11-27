using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Application.Ksef;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

public sealed class GetInvoiceHandler(IApplicationDbContext db, ICurrentUser currentUser, IKsefVerificationLinks links)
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
        var corrections = invoice.IsCorrection
            ? []
            : await db.Invoices.AsNoTracking()
                .Where(i => i.CorrectedInvoiceId == id)
                .OrderBy(i => i.CreatedAt)
                .Select(i => new CorrectionSummaryDto(i.Id, i.Number, i.Status, i.IssueDate, i.GrossTotal))
                .ToListAsync(cancellationToken);
        return InvoiceDto.From(invoice, hasUpo, await VerificationUrlAsync(invoice, cancellationToken), corrections);
    }

    /// <summary>
    /// The QR verification link (KOD I), for an invoice whose file is in KSeF: sent and waiting for its number, or
    /// accepted. A rejected invoice isn't in KSeF, so there's nothing to verify.
    /// </summary>
    private async Task<Uri?> VerificationUrlAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        if (invoice.KsefStatus is not (KsefStatus.Sent or KsefStatus.Accepted))
        {
            return null;
        }

        var hash = await db.KsefInvoiceFiles.AsNoTracking()
            .Where(f => f.InvoiceId == invoice.Id)
            .Select(f => f.Sha256)
            .SingleOrDefaultAsync(cancellationToken);

        // Invoices sent before the files were kept have no hash, and so no code.
        return hash is null ? null : links.InvoiceUrl(invoice.Seller.Nip.Value, invoice.IssueDate!.Value, hash);
    }
}
