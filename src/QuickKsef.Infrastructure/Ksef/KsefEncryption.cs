using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Caching.Memory;
using QuickKsef.Application.Ksef;
using QuickKsef.Infrastructure.Ksef.Api;

namespace QuickKsef.Infrastructure.Ksef;

/// <summary>A key published by KSeF and the id that tells KSeF which key was used.</summary>
internal sealed record KsefPublicKey(byte[] CertificateDer, string PublicKeyId);

/// <summary>A fresh AES-256 key and IV for one session, plus the key encrypted for KSeF.</summary>
internal sealed record SessionKey(byte[] Key, byte[] InitializationVector, string EncryptedKey, string PublicKeyId);

/// <summary>
/// The encryption KSeF requires (bezpieczenstwo/klucze-publiczne-do-szyfrowania.md, sesja-interaktywna.md):
/// RSA-OAEP with SHA-256 using the Ministry's public keys, AES-256-CBC with PKCS#7 for invoices, SHA-256 hashes.
/// </summary>
internal sealed class KsefEncryption(KsefApi api, IMemoryCache cache, TimeProvider timeProvider)
{
    private const int AesKeyBytes = 32;
    private const int AesIvBytes = 16;

    // Keys rotate rarely and the list is public, so it's fetched at most once an hour.
    private static readonly TimeSpan KeyCacheDuration = TimeSpan.FromHours(1);
    private const string CacheKey = "ksef-public-keys";

    /// <summary>"{token}|{timestampMs}" encrypted with the token-encryption key, for POST /auth/ksef-token.</summary>
    public async Task<(string EncryptedToken, string PublicKeyId)> EncryptTokenAsync(
        string ksefToken, long challengeTimestampMs, CancellationToken cancellationToken)
    {
        var key = await GetKeyAsync(KsefKeyUsage.TokenEncryption, cancellationToken);
        var plain = System.Text.Encoding.UTF8.GetBytes($"{ksefToken}|{challengeTimestampMs}");
        return (Convert.ToBase64String(EncryptRsaOaep(key, plain)), key.PublicKeyId);
    }

    /// <summary>A new key for each session, as the documentation recommends.</summary>
    public async Task<SessionKey> NewSessionKeyAsync(CancellationToken cancellationToken)
    {
        var publicKey = await GetKeyAsync(KsefKeyUsage.SymmetricKeyEncryption, cancellationToken);
        var key = RandomNumberGenerator.GetBytes(AesKeyBytes);
        var iv = RandomNumberGenerator.GetBytes(AesIvBytes);
        return new SessionKey(key, iv, Convert.ToBase64String(EncryptRsaOaep(publicKey, key)), publicKey.PublicKeyId);
    }

    public static byte[] EncryptAes(byte[] plain, SessionKey sessionKey)
    {
        using var aes = Aes.Create();
        aes.Key = sessionKey.Key;
        return aes.EncryptCbc(plain, sessionKey.InitializationVector, PaddingMode.PKCS7);
    }

    public static string Sha256Base64(byte[] data) => Convert.ToBase64String(SHA256.HashData(data));

    private static byte[] EncryptRsaOaep(KsefPublicKey key, byte[] plain)
    {
        using var certificate = X509CertificateLoader.LoadCertificate(key.CertificateDer);
        using var rsa = certificate.GetRSAPublicKey()
            ?? throw new KsefException("The KSeF public key certificate has no RSA key.");
        return rsa.Encrypt(plain, RSAEncryptionPadding.OaepSHA256);
    }

    private async Task<KsefPublicKey> GetKeyAsync(string usage, CancellationToken cancellationToken)
    {
        var keys = await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = KeyCacheDuration;
            return await api.GetPublicKeyCertificatesAsync(cancellationToken);
        }) ?? [];

        var now = timeProvider.GetUtcNow();
        var current = keys.FirstOrDefault(k => k.Usage.Contains(usage) && k.ValidFrom <= now && now <= k.ValidTo)
            ?? throw new KsefException($"KSeF published no valid public key for {usage}.");

        return new KsefPublicKey(Convert.FromBase64String(current.Certificate), current.PublicKeyId);
    }
}
