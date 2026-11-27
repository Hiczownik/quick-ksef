using System.Buffers.Text;
using System.Globalization;
using Microsoft.Extensions.Options;
using QuickKsef.Application.Ksef;

namespace QuickKsef.Infrastructure.Ksef;

/// <summary>
/// KOD I links, as in the official documentation (kody-qr.md):
/// <c>{address}/invoice/{seller NIP}/{issue date DD-MM-RRRR}/{SHA-256 of the file, Base64URL}</c>.
/// </summary>
internal sealed class KsefVerificationLinks(IOptions<KsefOptions> options) : IKsefVerificationLinks
{
    public Uri InvoiceUrl(string sellerNip, DateOnly issueDate, byte[] invoiceFileSha256)
    {
        var date = issueDate.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
        var hash = Base64Url.EncodeToString(invoiceFileSha256);
        return new Uri(options.Value.VerificationAddress, $"invoice/{sellerNip}/{date}/{hash}");
    }
}
