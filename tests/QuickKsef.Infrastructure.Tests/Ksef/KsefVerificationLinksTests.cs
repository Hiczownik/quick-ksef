using System.Buffers.Text;
using Microsoft.Extensions.Options;
using QuickKsef.Infrastructure.Ksef;

namespace QuickKsef.Infrastructure.Tests.Ksef;

public class KsefVerificationLinksTests
{
    // The example in the official documentation (kody-qr.md, "KOD I – Generowanie linku").
    private const string DocumentedNip = "1111111111";
    private const string DocumentedHash = "UtQp9Gpc51y-u3xApZjIjgkpZ01js-J8KflSPW8WzIE";
    private const string DocumentedUrl =
        "https://qr-test.ksef.mf.gov.pl/invoice/1111111111/01-02-2026/UtQp9Gpc51y-u3xApZjIjgkpZ01js-J8KflSPW8WzIE";

    private static readonly DateOnly DocumentedIssueDate = new(2026, 2, 1);

    private static KsefVerificationLinks Links(KsefEnvironment environment) =>
        new(Options.Create(new KsefOptions { Environment = environment }));

    [Fact]
    public void Builds_the_documented_example_link()
    {
        var hash = Base64Url.DecodeFromChars(DocumentedHash);

        var url = Links(KsefEnvironment.Test).InvoiceUrl(DocumentedNip, DocumentedIssueDate, hash);

        Assert.Equal(DocumentedUrl, url.AbsoluteUri);
    }

    [Theory]
    [InlineData(KsefEnvironment.Fake, "https://qr-test.ksef.mf.gov.pl/")]
    [InlineData(KsefEnvironment.Test, "https://qr-test.ksef.mf.gov.pl/")]
    [InlineData(KsefEnvironment.Demo, "https://qr-demo.ksef.mf.gov.pl/")]
    [InlineData(KsefEnvironment.Production, "https://qr.ksef.mf.gov.pl/")]
    public void Each_environment_links_to_its_own_verification_page(KsefEnvironment environment, string address)
    {
        var url = Links(environment).InvoiceUrl(DocumentedNip, DocumentedIssueDate, Base64Url.DecodeFromChars(DocumentedHash));

        Assert.StartsWith($"{address}invoice/", url.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public void Hashes_use_url_safe_base64_without_padding()
    {
        // 0xFB 0xFF ... encodes to "+/" in plain Base64; the link must use "-_" and no "=".
        var hash = Enumerable.Repeat((byte)0xFB, 32).ToArray();

        var url = Links(KsefEnvironment.Test).InvoiceUrl(DocumentedNip, DocumentedIssueDate, hash);

        var segment = url.AbsoluteUri[(url.AbsoluteUri.LastIndexOf('/') + 1)..];
        Assert.Equal(Base64Url.EncodeToString(hash), segment);
        Assert.DoesNotContain('+', segment);
        Assert.DoesNotContain('/', segment);
        Assert.DoesNotContain('=', segment);
    }
}
