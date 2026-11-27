namespace QuickKsef.Application.Ksef;

/// <summary>
/// Links to the Ministry's public verification pages (kody-qr.md). They differ per KSeF environment, which only
/// Infrastructure knows.
/// </summary>
public interface IKsefVerificationLinks
{
    /// <summary>
    /// The link in an invoice's QR code (KOD I): opening it shows whether the invoice is in KSeF, unchanged, and lets
    /// the buyer download its XML.
    /// </summary>
    /// <param name="sellerNip">The seller's NIP, as in the invoice.</param>
    /// <param name="issueDate">The issue date (P_1 in the XML).</param>
    /// <param name="invoiceFileSha256">SHA-256 of the exact XML file sent to KSeF.</param>
    Uri InvoiceUrl(string sellerNip, DateOnly issueDate, byte[] invoiceFileSha256);
}
