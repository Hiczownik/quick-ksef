using System.Numerics;

namespace QuickKsef.Domain.Common;

/// <summary>
/// Polish bank account number (NRB): 26 digits, validated with the IBAN mod-97 check.
/// Accepts spaces and an optional "PL" prefix; stores the 26 digits only.
/// </summary>
public sealed record BankAccountNumber
{
    // "PL" as IBAN digits: P = 25, L = 21.
    private const string CountryCodeDigits = "2521";

    private BankAccountNumber(string value) => Value = value;

    public string Value { get; }

    public static Result<BankAccountNumber> Create(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return Invalid("Bank account number is required.");
        }

        var normalized = input.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        if (normalized.StartsWith("PL", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        if (normalized.Length != 26 || !normalized.All(char.IsAsciiDigit))
        {
            return Invalid("Bank account number must have 26 digits.");
        }

        // IBAN check: move country code and check digits to the end; the number mod 97 must be 1.
        var rearranged = normalized[2..] + CountryCodeDigits + normalized[..2];
        if (BigInteger.Parse(rearranged, System.Globalization.CultureInfo.InvariantCulture) % 97 != 1)
        {
            return Invalid("Bank account number is not valid (wrong check digits).");
        }

        return new BankAccountNumber(normalized);
    }

    public override string ToString() => Value;

    private static Error Invalid(string message) => new("BankAccount.Invalid", message, ErrorType.Validation);
}
