namespace QuickKsef.Domain.Invoices;

/// <summary>
/// The UPO of an accepted invoice: KSeF's official confirmation of receipt, an XML signed by the Ministry.
/// Kept apart from the invoice, so loading an invoice doesn't load this document too.
/// </summary>
public sealed class KsefUpo
{
    // For EF Core.
    private KsefUpo()
    {
    }

    public Guid InvoiceId { get; private set; }

    public byte[] Content { get; private set; } = [];

    public DateTimeOffset ReceivedAt { get; private set; }

    public static KsefUpo Create(Guid invoiceId, byte[] content, DateTimeOffset receivedAt) =>
        new() { InvoiceId = invoiceId, Content = content, ReceivedAt = receivedAt };
}
