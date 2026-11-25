using QuickKsef.Application.Contractors;
using QuickKsef.Domain.Common;

namespace QuickKsef.Api.IntegrationTests.Contractors;

/// <summary>A VAT register with one known business and one NIP that simulates an outage.</summary>
public sealed class FakeVatWhiteList : IVatWhiteList
{
    public const string KnownNip = "5260250274";

    /// <summary>A valid NIP for which the register "doesn't answer".</summary>
    public const string OutageNip = "2222222222";

    public static readonly VatSubject Known = new(
        "MINISTERSTWO FINANSÓW", KnownNip, VatStatus.Active, "ŚWIĘTOKRZYSKA 12", "00-916", "WARSZAWA");

    public Task<Result<VatSubject>> FindByNipAsync(Nip nip, CancellationToken cancellationToken)
    {
        Result<VatSubject> result = nip.Value switch
        {
            KnownNip => Known,
            OutageNip => VatWhiteListErrors.Unavailable,
            _ => VatWhiteListErrors.NotFound,
        };

        return Task.FromResult(result);
    }
}
