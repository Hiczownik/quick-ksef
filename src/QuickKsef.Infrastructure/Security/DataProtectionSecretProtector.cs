using Microsoft.AspNetCore.DataProtection;
using QuickKsef.Application.Common;

namespace QuickKsef.Infrastructure.Security;

/// <summary>
/// Encrypts secrets with ASP.NET Core Data Protection (authenticated encryption, keys rotated automatically).
/// The purpose string isolates these values: a value protected for another purpose can't be unprotected here.
/// </summary>
internal sealed class DataProtectionSecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    private const string Purpose = "QuickKsef.KsefToken.v1";

    private readonly IDataProtector _protector = provider.CreateProtector(Purpose);

    public string Protect(string secret) => _protector.Protect(secret);

    public string Unprotect(string protectedSecret) => _protector.Unprotect(protectedSecret);
}
