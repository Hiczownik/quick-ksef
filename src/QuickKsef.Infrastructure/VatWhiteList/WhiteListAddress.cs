using System.Text.RegularExpressions;

namespace QuickKsef.Infrastructure.VatWhiteList;

/// <summary>
/// The register returns an address as one line, e.g. "ŚWIĘTOKRZYSKA 12, 00-916 WARSZAWA".
/// This splits it into the fields of the contractor form.
/// </summary>
internal static partial class WhiteListAddress
{
    public static (string? Street, string? PostalCode, string? City) Split(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return (null, null, null);
        }

        var match = Format().Match(address.Trim());

        // An unknown format is not an error: the user gets the whole line in "street" and fixes it by hand.
        return match.Success
            ? (match.Groups["street"].Value.Trim(), match.Groups["postalCode"].Value, match.Groups["city"].Value.Trim())
            : (address.Trim(), null, null);
    }

    // The street part is greedy, so "UL. DŁUGA 1, LOK. 2, 00-001 GDAŃSK" splits at the last comma.
    [GeneratedRegex(@"^(?<street>.+),\s*(?<postalCode>\d{2}-\d{3})\s+(?<city>.+)$")]
    private static partial Regex Format();
}
