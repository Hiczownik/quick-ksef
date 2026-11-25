using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

/// <summary>Renders an invoice as a PDF. Implemented in Infrastructure with QuestPDF.</summary>
public interface IInvoicePdfGenerator
{
    byte[] Generate(InvoiceDto invoice);
}

public sealed record InvoicePdf(string FileName, byte[] Content);

/// <summary>
/// The invoice as a PDF. A draft can be previewed too; its PDF is clearly marked as not being an invoice.
/// </summary>
public sealed class GetInvoicePdfHandler(GetInvoiceHandler getInvoice, IInvoicePdfGenerator generator)
{
    public async Task<Result<InvoicePdf>> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var invoice = await getInvoice.HandleAsync(id, cancellationToken);
        if (!invoice.IsSuccess)
        {
            return invoice.Error!;
        }

        var fileName = invoice.Value.Status == InvoiceStatus.Draft
            ? $"draft-{invoice.Value.Id}.pdf"
            : $"{invoice.Value.Number!.Replace('/', '_')}.pdf";

        return new InvoicePdf(fileName, generator.Generate(invoice.Value));
    }
}
