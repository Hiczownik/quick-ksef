using Microsoft.IdentityModel.JsonWebTokens;
using QuickKsef.Application.Common;

namespace QuickKsef.Api.Auth;

/// <summary>Reads the user id from the "sub" claim of the validated access token.</summary>
internal sealed class HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid Id
    {
        get
        {
            var sub = httpContextAccessor.HttpContext?.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;

            // Only used behind [Authorize], so a missing claim is a bug, not a user error.
            return Guid.TryParse(sub, out var id)
                ? id
                : throw new InvalidOperationException("No authenticated user in the current request.");
        }
    }
}
