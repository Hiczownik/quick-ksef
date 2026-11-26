namespace QuickKsef.Domain.Common;

/// <summary>
/// Polish tax identification number (NIP): 10 digits, the last one a checksum.
/// Accepts common input formats ("526-025-02-74", "PL5260250274") and stores digits only.
/// </summary>
public sealed record Nip
{
    private static readonly int[] Weights = [6, 5, 7, 2, 3, 4, 5, 6, 7];

    private Nip(string value) => Value = value;

    public string Value { get; }

    public static Result<Nip> Create(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return Invalid("NIP is required.");
        }

        var normalized = input.Trim().ToUpperInvariant();
        if (normalized.StartsWith("PL", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        normalized = normalized.Replace("-", string.Empty, StringComparison.Ordinal)
                               .Replace(" ", string.Empty, StringComparison.Ordinal);

        if (normalized.Length != 10 || !normalized.All(char.IsAsciiDigit))
        {
            return Invalid("NIP must have 10 digits.");
        }

        if (!HasValidTaxOfficePrefix(normalized))
        {
            return Invalid("NIP is not valid (it can't start with 0 or have 00 in the 2nd and 3rd digit).");
        }

        if (!HasValidChecksum(normalized))
        {
            return Invalid("NIP is not valid (wrong checksum).");
        }

        return new Nip(normalized);
    }

    /// <summary>
    /// The first three digits are the code of the tax office that assigned the NIP: never starting with 0,
    /// never "x00". The official FA(3) schema enforces it ([1-9]((\d[1-9])|([1-9]\d))\d{7}), so a NIP with
    /// only a correct checksum would pass here and be rejected by KSeF.
    /// </summary>
    private static bool HasValidTaxOfficePrefix(string digits) =>
        digits[0] != '0' && !(digits[1] == '0' && digits[2] == '0');

    public override string ToString() => Value;

    private static bool HasValidChecksum(string digits)
    {
        var sum = 0;
        for (var i = 0; i < Weights.Length; i++)
        {
            sum += Weights[i] * (digits[i] - '0');
        }

        var checksum = sum % 11;

        // A remainder of 10 is never assigned as a NIP.
        return checksum != 10 && checksum == digits[9] - '0';
    }

    private static Error Invalid(string message) => new("Nip.Invalid", message, ErrorType.Validation);
}
