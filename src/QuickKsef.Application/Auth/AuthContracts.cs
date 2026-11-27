using System.ComponentModel.DataAnnotations;

namespace QuickKsef.Application.Auth;

public sealed record RegisterRequest(
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Required, MaxLength(128)] string Password);

public sealed record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

public sealed record RegisteredUser(Guid Id, string Email);

/// <summary>A fresh access token plus the refresh token used to get the next one.</summary>
public sealed record AuthTokens(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);

/// <summary>Claims of our own in the access token.</summary>
public static class AuthClaims
{
    /// <summary>On a demo account's tokens: when the account is deleted, so the app can say so.</summary>
    public const string DemoExpires = "demo_expires";
}
