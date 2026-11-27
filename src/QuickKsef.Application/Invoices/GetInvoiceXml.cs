using Microsoft.EntityFrameworkCore;
using QuickKsef.Application.Common;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

/// <summary>
/// Writes an issued invoice as the structured XML that KSeF accepts (schema FA(3)).
/// Implemented in Infrastructure, which also validates the result against the official XSD.
/// </summary>
public interface IInvoiceXmlWriter
{
    /// <param name="generatedAt">Goes into the header (DataWytworzeniaFa).</param>
    /// <returns>UTF-8 without BOM, as KSeF requires.</returns>
    byte[] WriteFa3(Invoice invoice, DateTimeOffset generatedAt);
}

public sealed record InvoiceXml(string FileName, byte[] Content);

/// <summary>
/// The FA(3) XML of an issued invoice, to download and inspect. Drafts have no number yet, so no XML.
/// Once the invoice has been sent to KSeF it's the file that was sent, the one KSeF and the QR code refer to.
/// </summary>
public sealed class GetInvoiceXmlHandler(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    IInvoiceXmlWriter writer,
    TimeProvider timeProvider)
{
    public async Task<Result<InvoiceXml>> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices
            .AsNoTracking()
            .SingleOrDefaultAsync(i => i.Id == id && i.OwnerId == currentUser.Id, cancellationToken);
        if (invoice is null)
        {
            return InvoiceErrors.NotFound;
        }

        if (invoice.Status == InvoiceStatus.Draft)
        {
            return InvoiceErrors.NotIssued;
        }

        var sent = await db.KsefInvoiceFiles.AsNoTracking()
            .Where(f => f.InvoiceId == id)
            .Select(f => f.Content)
            .SingleOrDefaultAsync(cancellationToken);
        var xml = sent ?? writer.WriteFa3(invoice, timeProvider.GetUtcNow());
        return new InvoiceXml($"{invoice.Number!.Replace('/', '_')}.xml", xml);
    }
}
