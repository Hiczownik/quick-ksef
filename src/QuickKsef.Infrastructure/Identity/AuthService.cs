using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QuickKsef.Application.Auth;
using QuickKsef.Domain.Common;
using QuickKsef.Infrastructure.Persistence;

namespace QuickKsef.Infrastructure.Identity;

internal sealed class AuthService(
    UserManager<ApplicationUser> userManager,
    QuickKsefDbContext db,
    TokenService tokenService,
    IOptions<JwtOptions> jwtOptions,
    IOptions<DemoOptions> demoOptions,
    TimeProvider timeProvider) : IAuthService
{
    /// <summary>Demo accounts get addresses in a reserved domain (RFC 2606), which can never receive mail.</summary>
    private const string DemoEmailDomain = "demo.quickksef.invalid";

    public async Task<Result<AuthTokens>> StartDemoAsync(CancellationToken cancellationToken)
    {
        var options = demoOptions.Value;
        if (!options.Enabled)
        {
            return AuthErrors.DemoUnavailable;
        }

        var now = timeProvider.GetUtcNow();
        await DeleteExpiredDemosAsync(now, cancellationToken);

        // A ceiling, so a flood of clicks can't fill the database (the rate limit is per IP only).
        var active = await db.Users.CountAsync(u => u.DemoExpiresAt != null, cancellationToken);
        if (active >= options.MaxActiveAccounts)
        {
            return AuthErrors.DemoUnavailable;
        }

        // No password: a demo account is reachable only through the tokens issued here.
        var email = $"demo-{Guid.NewGuid():N}@{DemoEmailDomain}";
        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            DemoExpiresAt = now.Add(options.Lifetime),
        };
        var created = await userManager.CreateAsync(user);
        if (!created.Succeeded)
        {
            return AuthErrors.DemoUnavailable;
        }

        var data = Application.Demo.DemoData.Create(user.Id, PolishCalendar.Today(timeProvider), now, Random.Shared);
        db.Companies.Add(data.Company);
        db.Contractors.AddRange(data.Contractors);
        db.Invoices.AddRange(data.Invoices);

        var tokens = IssueTokens(user);
        await db.SaveChangesAsync(cancellationToken);
        return tokens;
    }

    /// <summary>
    /// Deletes demo accounts past their time, with everything they own (the database cascades from the user).
    /// Done here, when the next demo starts, rather than by a timer: a timer would wake the serverless database
    /// every hour just to find nothing to do.
    /// </summary>
    private async Task DeleteExpiredDemosAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var expired = db.Users.Where(u => u.DemoExpiresAt != null && u.DemoExpiresAt < now).Select(u => u.Id);

        // Corrections point at their invoice with a restricting key, so they go first.
        await db.Invoices.Where(i => expired.Contains(i.OwnerId) && i.CorrectedInvoiceId != null)
            .ExecuteDeleteAsync(cancellationToken);
        await db.Users.Where(u => u.DemoExpiresAt != null && u.DemoExpiresAt < now).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<Result<RegisteredUser>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = request.Email,
            Email = request.Email,
        };

        var result = await userManager.CreateAsync(user, request.Password);
        if (result.Succeeded)
        {
            return new RegisteredUser(user.Id, request.Email);
        }

        if (result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail)
                                         or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return AuthErrors.EmailTaken;
        }

        return AuthErrors.RegistrationFailed(ToValidationDetails(result.Errors));
    }

    public async Task<Result<AuthTokens>> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            return AuthErrors.InvalidCredentials;
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return AuthErrors.LockedOut;
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            // Counts the failure; after too many, Identity locks the account for a while.
            await userManager.AccessFailedAsync(user);
            return AuthErrors.InvalidCredentials;
        }

        await userManager.ResetAccessFailedCountAsync(user);

        var tokens = IssueTokens(user);
        await db.SaveChangesAsync(cancellationToken);
        return tokens;
    }

    public async Task<Result<AuthTokens>> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var hash = TokenService.HashRefreshToken(refreshToken);

        var stored = await db.Set<RefreshToken>()
            .Include(t => t.User)
            .SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);

        if (stored is null)
        {
            return AuthErrors.InvalidRefreshToken;
        }

        if (stored.RevokedAt is not null)
        {
            // A rotated token was used again: it was probably stolen.
            // End every session of this user so the attacker's copy stops working too.
            await RevokeAllSessionsAsync(stored.UserId, now, cancellationToken);
            return AuthErrors.InvalidRefreshToken;
        }

        if (!stored.IsActive(now))
        {
            return AuthErrors.InvalidRefreshToken;
        }

        stored.Revoke(now);
        var tokens = IssueTokens(stored.User);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request rotated this token at the same moment; only one may win.
            return AuthErrors.InvalidRefreshToken;
        }

        return tokens;
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var hash = TokenService.HashRefreshToken(refreshToken);
        var stored = await db.Set<RefreshToken>().SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (stored is null)
        {
            return;
        }

        stored.Revoke(timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    private AuthTokens IssueTokens(ApplicationUser user)
    {
        var now = timeProvider.GetUtcNow();
        var (accessToken, accessExpiresAt) = tokenService.CreateAccessToken(user);
        var (refreshToken, refreshHash) = TokenService.CreateRefreshToken();
        var refreshExpiresAt = now.Add(jwtOptions.Value.RefreshTokenLifetime);

        db.Set<RefreshToken>().Add(new RefreshToken
        {
            Id = Guid.CreateVersion7(),
            UserId = user.Id,
            TokenHash = refreshHash,
            CreatedAt = now,
            ExpiresAt = refreshExpiresAt,
        });

        return new AuthTokens(accessToken, accessExpiresAt, refreshToken, refreshExpiresAt);
    }

    private async Task RevokeAllSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await db.Set<RefreshToken>()
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    private static Dictionary<string, string[]> ToValidationDetails(IEnumerable<IdentityError> errors) =>
        errors
            .GroupBy(e => e.Code.Contains("Password", StringComparison.Ordinal) ? "password" : "email")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
}
