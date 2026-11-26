using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using QuickKsef.Domain.Common;

namespace QuickKsef.Infrastructure.Ksef.TestEnvironment;

/// <summary>
/// A self-signed certificate that imitates a qualified certificate of a person acting for a company.
/// Only the KSeF TEST environment accepts it (auth/testowe-certyfikaty-i-podpisy-xades.md).
/// KSeF reads the NIP from the subject's serialNumber in the form "TINPL-{nip}" (auth/podpis-xades.md).
/// </summary>
internal static class KsefTestCertificate
{
    private const int KeySizeBits = 2048;

    // Valid from slightly in the past, so a small clock difference with KSeF can't make it "not yet valid".
    private static readonly TimeSpan BackdateBy = TimeSpan.FromHours(1);
    private static readonly TimeSpan ValidFor = TimeSpan.FromDays(1);

    public static X509Certificate2 Create(Nip nip, TimeProvider timeProvider)
    {
        // OIDs: 2.5.4.42 givenName, 2.5.4.4 surname, 2.5.4.5 serialNumber, 2.5.4.3 commonName, 2.5.4.6 country.
        var subject = new X500DistinguishedName(
            $"2.5.4.42=Test, 2.5.4.4=QuickKsef, 2.5.4.5=TINPL-{nip.Value}, 2.5.4.3=QuickKsef Test, 2.5.4.6=PL");

        using var rsa = RSA.Create(KeySizeBits);
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));

        var now = timeProvider.GetUtcNow();
        return request.CreateSelfSigned(now - BackdateBy, now + ValidFor);
    }
}
