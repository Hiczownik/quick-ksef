using Microsoft.AspNetCore.Identity;

namespace QuickKsef.Infrastructure.Persistence;

/// <summary>
/// The login account. It lives in Infrastructure, not Domain, because it is tied to
/// ASP.NET Core Identity; the domain only needs the user's id.
/// </summary>
public class ApplicationUser : IdentityUser<Guid>
{
}
