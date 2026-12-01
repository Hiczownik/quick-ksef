using QuickKsef.Infrastructure.Persistence;

namespace QuickKsef.Infrastructure.Identity;

/// <summary>
/// One login session. Only a SHA-256 hash of the token is stored, so a leaked
/// database doesn't give anyone working tokens.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    public ApplicationUser User { get; init; } = null!;

    public required string TokenHash { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Optimistic concurrency: two parallel refreshes with the same token can't both succeed.</summary>
    /// <summary>PostgreSQL's xmin: changes on every update, for optimistic concurrency.</summary>
    public uint RowVersion { get; private set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;

    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
