namespace QuickKsef.Infrastructure.Ksef.Api;

// Request and response bodies of the KSeF API 2.0, only the fields this app uses.
// Names follow open-api.json from github.com/CIRFMF/ksef-api; JSON is camelCase.

internal sealed record ChallengeResponse(string Challenge, DateTimeOffset Timestamp, long TimestampMs);

internal sealed record TokenInfo(string Token, DateTimeOffset ValidUntil);

internal sealed record AuthenticationInitResponse(string ReferenceNumber, TokenInfo AuthenticationToken);

internal sealed record ContextIdentifier(string Type, string Value);

internal sealed record TokenAuthenticationRequest(
    string Challenge,
    ContextIdentifier ContextIdentifier,
    string EncryptedToken,
    string PublicKeyId);

internal sealed record StatusInfo(int Code, string Description, IReadOnlyList<string>? Details);

internal sealed record AuthenticationStatusResponse(StatusInfo Status);

internal sealed record AuthenticationTokensResponse(TokenInfo AccessToken, TokenInfo RefreshToken);

internal sealed record GenerateTokenRequest(IReadOnlyList<string> Permissions, string Description);

internal sealed record GenerateTokenResponse(string ReferenceNumber, string Token);

internal sealed record TokenStatusResponse(string ReferenceNumber, string Status);

internal sealed record PublicKeyCertificate(
    string Certificate,
    string PublicKeyId,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidTo,
    IReadOnlyList<string> Usage);

internal sealed record FormCode(string SystemCode, string SchemaVersion, string Value);

internal sealed record EncryptionInfo(string EncryptedSymmetricKey, string InitializationVector, string PublicKeyId);

internal sealed record OpenOnlineSessionRequest(FormCode FormCode, EncryptionInfo Encryption);

internal sealed record OpenOnlineSessionResponse(string ReferenceNumber, DateTimeOffset ValidUntil);

internal sealed record SendInvoiceRequest(
    string InvoiceHash,
    long InvoiceSize,
    string EncryptedInvoiceHash,
    long EncryptedInvoiceSize,
    string EncryptedInvoiceContent);

internal sealed record SendInvoiceResponse(string ReferenceNumber);

internal sealed record InvoiceStatusResponse(string ReferenceNumber, string? KsefNumber, StatusInfo Status);

internal static class KsefStatusCodes
{
    public const int InProgress = 100;
    public const int Processing = 150;
    public const int Success = 200;
}

internal static class KsefTokenStatus
{
    public const string Pending = "Pending";
    public const string Active = "Active";
}

internal static class KsefKeyUsage
{
    public const string TokenEncryption = "KsefTokenEncryption";
    public const string SymmetricKeyEncryption = "SymmetricKeyEncryption";
}
