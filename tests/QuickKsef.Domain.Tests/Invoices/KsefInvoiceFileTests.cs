using System.Text;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Domain.Tests.Invoices;

public class KsefInvoiceFileTests
{
    [Fact]
    public void Keeps_the_sent_bytes_and_their_sha256()
    {
        var content = Encoding.ASCII.GetBytes("abc");

        var file = KsefInvoiceFile.Create(Guid.NewGuid(), content, DateTimeOffset.UtcNow);

        Assert.Equal(content, file.Content);
        // The standard SHA-256 test vector for "abc" (FIPS 180-2, appendix B.1).
        Assert.Equal(
            "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD",
            Convert.ToHexString(file.Sha256));
    }
}
