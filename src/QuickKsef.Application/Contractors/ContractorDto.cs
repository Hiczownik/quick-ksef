using QuickKsef.Domain.Common;
using QuickKsef.Domain.Contractors;

namespace QuickKsef.Application.Contractors;

public sealed record ContractorDto(
    Guid Id,
    string Name,
    string Nip,
    string Street,
    string PostalCode,
    string City,
    string CountryCode)
{
    public static ContractorDto From(Contractor contractor) => new(
        contractor.Id,
        contractor.Name,
        contractor.Nip.Value,
        contractor.Address.Street,
        contractor.Address.PostalCode,
        contractor.Address.City,
        Address.CountryCode);
}

/// <summary>Contractor data as the user typed it in the form.</summary>
public sealed record SaveContractorRequest(
    string? Name,
    string? Nip,
    string? Street,
    string? PostalCode,
    string? City)
{
    public Result<ContractorDetails> ToDetails() => ContractorDetails.Create(Name, Nip, Street, PostalCode, City);
}

public static class ContractorErrors
{
    // Another user's contractor also returns NotFound, so nobody can probe which ids exist.
    public static readonly Error NotFound = new(
        "Contractor.NotFound", "Contractor not found.", ErrorType.NotFound);

    public static readonly Error DuplicateNip = new(
        "Contractor.DuplicateNip", "You already have a contractor with this NIP.", ErrorType.Conflict);
}
