using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;

namespace QuickKsef.Infrastructure.Ksef.TestEnvironment;

/// <summary>
/// Signs an XML document with an enveloped XAdES-BES signature (auth/podpis-xades.md): an XML-DSig signature
/// over the document plus "qualifying properties" (signing time and a hash of the signing certificate),
/// which are signed too. Follows the pattern of the official C# client (github.com/CIRFMF/ksef-client-csharp, MIT).
/// </summary>
internal static class XadesSigner
{
    private const string XadesNamespace = "http://uri.etsi.org/01903/v1.3.2#";
    private const string SignedPropertiesType = "http://uri.etsi.org/01903#SignedProperties";
    private const string SignatureId = "Signature";
    private const string SignedPropertiesId = "SignedProperties";

    public static string Sign(string xml, X509Certificate2 certificate, DateTimeOffset signingTime)
    {
        var document = new XmlDocument { PreserveWhitespace = true };
        document.LoadXml(xml);

        using var key = certificate.GetRSAPrivateKey()
            ?? throw new InvalidOperationException("The certificate has no RSA private key.");

        var signedXml = new XadesSignedXml(document) { SigningKey = key };
        signedXml.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;
        signedXml.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;
        signedXml.Signature.Id = SignatureId;

        signedXml.KeyInfo = new KeyInfo();
        signedXml.KeyInfo.AddClause(new KeyInfoX509Data(certificate));

        // 1. The document itself, without the signature that will be placed inside it.
        var documentReference = new Reference(string.Empty) { DigestMethod = SignedXml.XmlDsigSHA256Url };
        documentReference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        documentReference.AddTransform(new XmlDsigExcC14NTransform());
        signedXml.AddReference(documentReference);

        // 2. The XAdES signed properties: this is what makes it XAdES and not plain XML-DSig.
        var propertiesReference = new Reference("#" + SignedPropertiesId)
        {
            Type = SignedPropertiesType,
            DigestMethod = SignedXml.XmlDsigSHA256Url,
        };
        propertiesReference.AddTransform(new XmlDsigExcC14NTransform());
        signedXml.AddReference(propertiesReference);

        signedXml.AddQualifyingProperties(QualifyingProperties(certificate, signingTime));
        signedXml.ComputeSignature();

        document.DocumentElement!.AppendChild(document.ImportNode(signedXml.GetXml(), deep: true));
        return document.OuterXml;
    }

    private static XmlNodeList QualifyingProperties(X509Certificate2 certificate, DateTimeOffset signingTime)
    {
        var certificateDigest = Convert.ToBase64String(certificate.GetCertHash(HashAlgorithmName.SHA256));
        // X509SerialNumber is a decimal integer; GetSerialNumber() returns the bytes little-endian.
        var serialNumber = new BigInteger(certificate.GetSerialNumber(), isUnsigned: true)
            .ToString(CultureInfo.InvariantCulture);

        var properties = new XmlDocument();
        properties.LoadXml($"""
            <xades:QualifyingProperties Target="#{SignatureId}" xmlns:xades="{XadesNamespace}" xmlns:ds="{SignedXml.XmlDsigNamespaceUrl}">
              <xades:SignedProperties Id="{SignedPropertiesId}">
                <xades:SignedSignatureProperties>
                  <xades:SigningTime>{signingTime.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}</xades:SigningTime>
                  <xades:SigningCertificate>
                    <xades:Cert>
                      <xades:CertDigest>
                        <ds:DigestMethod Algorithm="{SignedXml.XmlDsigSHA256Url}" />
                        <ds:DigestValue>{certificateDigest}</ds:DigestValue>
                      </xades:CertDigest>
                      <xades:IssuerSerial>
                        <ds:X509IssuerName>{System.Security.SecurityElement.Escape(certificate.Issuer)}</ds:X509IssuerName>
                        <ds:X509SerialNumber>{serialNumber}</ds:X509SerialNumber>
                      </xades:IssuerSerial>
                    </xades:Cert>
                  </xades:SigningCertificate>
                </xades:SignedSignatureProperties>
              </xades:SignedProperties>
            </xades:QualifyingProperties>
            """);
        return properties.ChildNodes;
    }

    /// <summary>
    /// SignedXml only finds "#Id" references in the signed document, not inside the signature's own
    /// ds:Object. The XAdES properties live there, so the lookup is extended to those objects.
    /// </summary>
    private sealed class XadesSignedXml(XmlDocument document) : SignedXml(document)
    {
        private readonly List<XmlNodeList> _objects = [];

        public void AddQualifyingProperties(XmlNodeList properties)
        {
            _objects.Add(properties);
            AddObject(new DataObject { Data = properties });
        }

        public override XmlElement? GetIdElement(XmlDocument? document, string idValue) =>
            base.GetIdElement(document, idValue)
            ?? _objects
                .SelectMany(nodes => nodes.Cast<XmlNode>())
                .SelectMany(node => node.SelectNodes(".//*[@Id]")?.Cast<XmlElement>() ?? [])
                .FirstOrDefault(element => element.GetAttribute("Id") == idValue);
    }
}
