namespace QuickKsef.Application.Common;

/// <summary>
/// Encrypts secrets before they are stored (KSeF tokens), so a database leak alone doesn't reveal them.
/// Implemented with ASP.NET Core Data Protection in Infrastructure.
/// </summary>
public interface ISecretProtector
{
    string Protect(string secret);

    string Unprotect(string protectedSecret);
}
