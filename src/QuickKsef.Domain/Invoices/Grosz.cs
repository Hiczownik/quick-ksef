namespace QuickKsef.Domain.Invoices;

/// <summary>Rounding to full grosze (0.01 PLN), as the VAT act requires.</summary>
public static class Grosz
{
    /// <summary>
    /// Half a grosz and more rounds up, less rounds down. This is NOT the .NET default:
    /// Math.Round uses banker's rounding (to even), which would turn 0.125 into 0.12 instead of 0.13.
    /// </summary>
    public static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static bool HasAtMostDecimals(decimal value, int decimals) => Math.Round(value, decimals) == value;
}
