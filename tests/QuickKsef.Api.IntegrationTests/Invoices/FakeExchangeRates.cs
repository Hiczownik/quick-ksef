using QuickKsef.Application.Invoices;
using QuickKsef.Domain.Common;
using QuickKsef.Domain.Invoices;

namespace QuickKsef.Api.IntegrationTests.Invoices;

/// <summary>NBP without the network: every currency is worth 4.5 PLN, published the day before; CHF is "unavailable".</summary>
public sealed class FakeExchangeRates : IExchangeRates
{
    public const decimal Rate = 4.5m;
    public const string UnavailableCurrency = "CHF";

    public Task<Result<ExchangeRate>> LastBeforeAsync(string currency, DateOnly day, CancellationToken cancellationToken) =>
        Task.FromResult<Result<ExchangeRate>>(currency == UnavailableCurrency
            ? ExchangeRateErrors.Unavailable
            : new ExchangeRate(currency, Rate, "999/A/NBP/TEST", day.AddDays(-1)));
}
