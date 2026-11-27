using QuickKsef.Domain.Common;

namespace QuickKsef.Application.Auth;

/// <summary>
/// Registration and token handling. Implemented in Infrastructure,
/// because it depends on ASP.NET Core Identity and the database.
/// </summary>
public interface IAuthService
{
    Task<Result<RegisteredUser>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);

    Task<Result<AuthTokens>> LoginAsync(LoginRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Exchanges a refresh token for a new token pair. The old refresh token stops working (rotation).
    /// Reusing an already rotated token revokes every active session of that user.
    /// </summary>
    Task<Result<AuthTokens>> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>
    /// Creates a fresh demo account with a year of sample data and logs into it. Expired demo accounts are deleted
    /// first. Fails when demos are switched off or too many are active.
    /// </summary>
    Task<Result<AuthTokens>> StartDemoAsync(CancellationToken cancellationToken);

    /// <summary>Revokes the refresh token. Unknown or already revoked tokens are ignored.</summary>
    Task LogoutAsync(string refreshToken, CancellationToken cancellationToken);
}
