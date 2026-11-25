using QuickKsef.Domain.Common;
using QuickKsef.Domain.Companies;

namespace QuickKsef.Application.Companies;

public sealed record CompanyDto(
    Guid Id,
    string Name,
    string Nip,
    string Street,
    string PostalCode,
    string City,
    string CountryCode,
    string? BankAccount)
{
    public static CompanyDto From(Company company) => new(
        company.Id,
        company.Name,
        company.Nip.Value,
        company.Address.Street,
        company.Address.PostalCode,
        company.Address.City,
        Address.CountryCode,
        company.BankAccount?.Value);
}

public static class CompanyErrors
{
    public static readonly Error NotSetUp = new(
        "Company.NotSetUp", "Company profile has not been set up yet.", ErrorType.NotFound);
}
