using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Application.Invoices;

/// <summary>NBP average exchange rates (table A). Implemented in Infrastructure with NBP's public API.</summary>
public interface IExchangeRates
{
    /// <summary>
    /// The rate from the last business day before <paramref name="day"/>, as art. 31a of the VAT act requires.
    /// Fails with <see cref="ExchangeRateErrors.Unavailable"/> when NBP can't be reached or has no rate.
    /// </summary>
    Task<Result<ExchangeRate>> LastBeforeAsync(string currency, DateOnly day, CancellationToken cancellationToken);
}

public static class ExchangeRateErrors
{
    public static readonly Error Unavailable = new(
        "ExchangeRate.Unavailable",
        "The NBP exchange rate couldn't be fetched, so the invoice wasn't issued. Try again in a moment.",
        ErrorType.Unavailable);
}
