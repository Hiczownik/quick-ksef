namespace QuickKsef.Api.Auth;

/// <summary>
/// The refresh token travels only in an HttpOnly cookie: JavaScript (and so an XSS attack)
/// can't read it, and SameSite=Strict keeps other sites from sending it.
/// The short-lived access token is returned in the response body and kept in memory by the frontend.
/// </summary>
public static class RefreshTokenCookie
{
    public const string Name = "qk_refresh";

    // Sent only to the auth endpoints, not with every API request.
    private const string Path = "/api/auth";

    public static string? Read(HttpRequest request) =>
        request.Cookies.TryGetValue(Name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    public static void Write(HttpResponse response, string token, DateTimeOffset expiresAt) =>
        response.Cookies.Append(Name, token, CreateOptions(expiresAt));

    public static void Delete(HttpResponse response) =>
        response.Cookies.Delete(Name, CreateOptions(expiresAt: null));

    private static CookieOptions CreateOptions(DateTimeOffset? expiresAt) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expiresAt,
        IsEssential = true,
    };
}
