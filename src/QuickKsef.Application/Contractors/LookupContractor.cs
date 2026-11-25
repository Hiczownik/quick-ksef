using QuickKsef.Domain.Common;

namespace QuickKsef.Application.Contractors;

/// <summary>
/// Looks up a business in the VAT register so the contractor form can be filled in from just a NIP.
/// Nothing is saved: the user checks the data and then creates the contractor.
/// </summary>
public sealed class LookupContractorHandler(IVatWhiteList vatWhiteList)
{
    public async Task<Result<VatSubject>> HandleAsync(string? nip, CancellationToken cancellationToken)
    {
        var parsed = Nip.Create(nip);
        if (!parsed.IsSuccess)
        {
            var errors = new ValidationErrors();
            errors.Add("nip", parsed.Error!.Message);
            return errors.ToError("Contractor.InvalidNip", "The NIP is invalid.");
        }

        return await vatWhiteList.FindByNipAsync(parsed.Value, cancellationToken);
    }
}
