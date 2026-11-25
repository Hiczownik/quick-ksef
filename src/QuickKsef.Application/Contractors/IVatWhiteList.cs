using QuickKsef.Domain.Common;

namespace QuickKsef.Application.Contractors;

/// <summary>
/// The Ministry of Finance register of VAT payers ("Biała lista podatników VAT").
/// Implemented in Infrastructure; tests use a fake.
/// </summary>
public interface IVatWhiteList
{
    /// <summary>
    /// Finds a VAT payer by NIP. Fails with <see cref="VatWhiteListErrors.NotFound"/>
    /// or <see cref="VatWhiteListErrors.Unavailable"/>.
    /// </summary>
    Task<Result<VatSubject>> FindByNipAsync(Nip nip, CancellationToken cancellationToken);
}

/// <summary>
/// A business as the register knows it. The address is split into form fields when its format
/// is recognized; otherwise the whole address is in <see cref="Street"/> for the user to fix.
/// </summary>
public sealed record VatSubject(
    string Name,
    string Nip,
    VatStatus Status,
    string? Street,
    string? PostalCode,
    string? City);

public enum VatStatus
{
    /// <summary>"Czynny": an active VAT payer.</summary>
    Active,

    /// <summary>"Zwolniony": registered, but exempt from VAT.</summary>
    Exempt,

    /// <summary>A status this app doesn't know yet.</summary>
    Other,
}

public static class VatWhiteListErrors
{
    public static readonly Error NotFound = new(
        "VatWhiteList.NotFound", "No VAT payer with this NIP was found in the register.", ErrorType.NotFound);

    public static readonly Error Unavailable = new(
        "VatWhiteList.Unavailable",
        "The VAT register is not available right now. Try again later or fill in the data manually.",
        ErrorType.Unavailable);
}
