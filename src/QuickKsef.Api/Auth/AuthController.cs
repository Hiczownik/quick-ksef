using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.JsonWebTokens;
using QuickKsef.Api.Common;
using QuickKsef.Application.Auth;

namespace QuickKsef.Api.Auth;

public sealed record AccessTokenResponse(string AccessToken, DateTimeOffset ExpiresAt);

/// <param name="DemoExpiresAt">Set for a demo account: when it's deleted.</param>
public sealed record CurrentUserResponse(Guid Id, string Email, DateTimeOffset? DemoExpiresAt = null)
{
    public bool IsDemo => DemoExpiresAt is not null;
}

[Route("api/auth")]
public sealed class AuthController(IAuthService authService) : ApiControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<RegisteredUser>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await authService.RegisterAsync(request, cancellationToken);

        return result.IsSuccess
            ? Created("/api/auth/me", result.Value)
            : ToProblem(result.Error!);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<AccessTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await authService.LoginAsync(request, cancellationToken);
        if (!result.IsSuccess)
        {
            return ToProblem(result.Error!);
        }

        return Ok(IssueTokens(result.Value));
    }

    /// <summary>
    /// "Try the demo": a fresh, private account with a year of sample invoices, logged in at once. It's deleted after
    /// a day; nobody else sees what the visitor does in it.
    /// </summary>
    [HttpPost("demo")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Demo)]
    [ProducesResponseType<AccessTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Demo(CancellationToken cancellationToken)
    {
        var result = await authService.StartDemoAsync(cancellationToken);
        return result.IsSuccess ? Ok(IssueTokens(result.Value)) : ToProblem(result.Error!);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType<AccessTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        var refreshToken = RefreshTokenCookie.Read(Request);
        if (refreshToken is null)
        {
            return ToProblem(AuthErrors.InvalidRefreshToken);
        }

        var result = await authService.RefreshAsync(refreshToken, cancellationToken);
        if (!result.IsSuccess)
        {
            RefreshTokenCookie.Delete(Response);
            return ToProblem(result.Error!);
        }

        return Ok(IssueTokens(result.Value));
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var refreshToken = RefreshTokenCookie.Read(Request);
        if (refreshToken is not null)
        {
            await authService.LogoutAsync(refreshToken, cancellationToken);
        }

        RefreshTokenCookie.Delete(Response);
        return NoContent();
    }

    [HttpGet("me")]
    [ProducesResponseType<CurrentUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult Me()
    {
        var id = Guid.Parse(User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value);
        var email = User.FindFirst(JwtRegisteredClaimNames.Email)?.Value ?? string.Empty;
        var demoExpiresAt = User.FindFirst(AuthClaims.DemoExpires)?.Value is { } value
            ? DateTimeOffset.Parse(value, System.Globalization.CultureInfo.InvariantCulture)
            : (DateTimeOffset?)null;

        return Ok(new CurrentUserResponse(id, email, demoExpiresAt));
    }

    private AccessTokenResponse IssueTokens(AuthTokens tokens)
    {
        RefreshTokenCookie.Write(Response, tokens.RefreshToken, tokens.RefreshTokenExpiresAt);
        return new AccessTokenResponse(tokens.AccessToken, tokens.AccessTokenExpiresAt);
    }
}
