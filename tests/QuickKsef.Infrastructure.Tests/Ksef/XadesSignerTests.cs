using System.Security.Cryptography;
using System.Security.Cryptography.Xml;
using System.Xml;
using QuickKsef.Domain.Common;
using QuickKsef.Infrastructure.Ksef;
using QuickKsef.Infrastructure.Ksef.TestEnvironment;

namespace QuickKsef.Infrastructure.Tests.Ksef;

public class XadesSignerTests
{
    private const string XadesNamespace = "http://uri.etsi.org/01903/v1.3.2#";
    private static readonly Nip TestNip = Nip.Create("5260250274").Value;
    private static readonly DateTimeOffset SigningTime = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static (XmlDocument Signed, System.Security.Cryptography.X509Certificates.X509Certificate2 Certificate) SignRequest()
    {
        var certificate = KsefTestCertificate.Create(TestNip, TimeProvider.System);
        var xml = KsefAuthenticator.AuthTokenRequest("20261126-CR-0000000001-0000000001-01", TestNip);
        var document = new XmlDocument { PreserveWhitespace = true };
        document.LoadXml(XadesSigner.Sign(xml, certificate, SigningTime));
        return (document, certificate);
    }

    private static XmlNamespaceManager Namespaces(XmlDocument document)
    {
        var namespaces = new XmlNamespaceManager(document.NameTable);
        namespaces.AddNamespace("ds", SignedXml.XmlDsigNamespaceUrl);
        namespaces.AddNamespace("xades", XadesNamespace);
        namespaces.AddNamespace("a", "http://ksef.mf.gov.pl/auth/token/2.1");
        return namespaces;
    }

    [Fact]
    public void Signature_is_valid_and_covers_the_document_and_the_xades_properties()
    {
        var (signed, certificate) = SignRequest();
        using (certificate)
        {
            var signatureElement = (XmlElement)signed.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!;
            var verifier = new SignedXml(signed);
            verifier.LoadXml(signatureElement);

            Assert.True(verifier.CheckSignature(certificate, verifySignatureOnly: true));
            Assert.Contains(verifier.SignedInfo!.References.Cast<Reference>(), r => r.Uri == "#SignedProperties");
            Assert.Contains(verifier.SignedInfo.References.Cast<Reference>(), r => r.Uri == string.Empty);
        }
    }

    [Fact]
    public void Changing_the_signed_document_breaks_the_signature()
    {
        var (signed, certificate) = SignRequest();
        using (certificate)
        {
            signed.SelectSingleNode("//a:Nip", Namespaces(signed))!.InnerText = "7740001454";
            var verifier = new SignedXml(signed);
            verifier.LoadXml((XmlElement)signed.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!);

            Assert.False(verifier.CheckSignature(certificate, verifySignatureOnly: true));
        }
    }

    [Fact]
    public void Xades_properties_identify_the_signing_certificate_and_time()
    {
        var (signed, certificate) = SignRequest();
        using (certificate)
        {
            var namespaces = Namespaces(signed);
            var digest = signed.SelectSingleNode("//xades:SigningCertificate//ds:DigestValue", namespaces)!.InnerText;

            Assert.Equal(Convert.ToBase64String(certificate.GetCertHash(HashAlgorithmName.SHA256)), digest);
            Assert.Equal("2026-11-26T12:00:00Z", signed.SelectSingleNode("//xades:SigningTime", namespaces)!.InnerText);
        }
    }

    [Fact]
    public void Test_certificate_carries_the_nip_where_ksef_reads_it()
    {
        using var certificate = KsefTestCertificate.Create(TestNip, TimeProvider.System);

        // KSeF reads the NIP from serialNumber (OID 2.5.4.5) in the form TINPL-{nip}.
        Assert.Contains("SERIALNUMBER=TINPL-5260250274", certificate.Subject, StringComparison.Ordinal);
        Assert.True(certificate.HasPrivateKey);
    }
}
