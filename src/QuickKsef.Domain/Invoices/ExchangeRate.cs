namespace QuickKsef.Domain.Invoices;

/// <summary>An NBP average exchange rate (table A): 1 <see cref="Currency"/> = <see cref="Rate"/> PLN.</summary>
/// <param name="TableNumber">The NBP table it comes from, e.g. "230/A/NBP/2026"; printed on the invoice.</param>
/// <param name="EffectiveDate">The business day the table was published for.</param>
public sealed record ExchangeRate(string Currency, decimal Rate, string TableNumber, DateOnly EffectiveDate);

/// <summary>The currencies an invoice can be issued in.</summary>
public static class Currencies
{
    public const string Pln = "PLN";

    /// <summary>
    /// The currencies of NBP table A (checked 2026-11-26): the ones with a daily average rate, which the VAT act
    /// (art. 31a) uses to convert the VAT into PLN. XDR is left out: it's a basket, not a currency.
    /// </summary>
    public static readonly IReadOnlySet<string> Foreign = new HashSet<string>(StringComparer.Ordinal)
    {
        "AUD", "BRL", "CAD", "CHF", "CLP", "CNY", "CZK", "DKK", "EUR", "GBP", "HKD", "HUF", "IDR", "ILS", "INR",
        "ISK", "JPY", "KRW", "MXN", "MYR", "NOK", "NZD", "PHP", "RON", "SEK", "SGD", "THB", "TRY", "UAH", "USD", "ZAR",
    };

    public static bool IsSupported(string code) => code == Pln || Foreign.Contains(code);
}
