using System.Security.Cryptography;

namespace QuickKsef.Domain.Invoices;

/// <summary>
/// The exact FA(3) XML file an invoice was sent to KSeF as. KSeF identifies an invoice file by its SHA-256 hash,
/// and the QR verification code (KOD I) contains that hash; the XML can't be written again identically later, as
/// its header holds the time it was made (DataWytworzeniaFa). So the sent file is kept: the buyer downloads that
/// file, and its hash goes into the QR code. Kept apart from the invoice, like the UPO.
/// </summary>
public sealed class KsefInvoiceFile
{
    // For EF Core.
    private KsefInvoiceFile()
    {
    }

    public Guid InvoiceId { get; private set; }

    public byte[] Content { get; private set; } = [];

    /// <summary>SHA-256 of <see cref="Content"/>: what KSeF and the QR code call the invoice file's hash.</summary>
    public byte[] Sha256 { get; private set; } = [];

    public DateTimeOffset SentAt { get; private set; }

    public static KsefInvoiceFile Create(Guid invoiceId, byte[] content, DateTimeOffset sentAt) =>
        new() { InvoiceId = invoiceId, Content = content, Sha256 = SHA256.HashData(content), SentAt = sentAt };
}
