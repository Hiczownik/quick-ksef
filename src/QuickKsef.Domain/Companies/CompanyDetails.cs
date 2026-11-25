using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Companies;

/// <summary>Validated company data. Can only be created through <see cref="Create"/>.</summary>
public sealed record CompanyDetails
{
    public const int NameMaxLength = 256;

    private CompanyDetails(string name, Nip nip, Address address, BankAccountNumber? bankAccount)
    {
        Name = name;
        Nip = nip;
        Address = address;
        BankAccount = bankAccount;
    }

    public string Name { get; }

    public Nip Nip { get; }

    public Address Address { get; }

    public BankAccountNumber? BankAccount { get; }

    public static Result<CompanyDetails> Create(
        string? name,
        string? nip,
        string? street,
        string? postalCode,
        string? city,
        string? bankAccount)
    {
        var errors = new ValidationErrors();

        name = name?.Trim();
        errors.Require("name", name, "Company name", NameMaxLength);

        var nipResult = Nip.Create(nip);
        if (!nipResult.IsSuccess)
        {
            errors.Add("nip", nipResult.Error!.Message);
        }

        var addressResult = Address.Create(street, postalCode, city);
        if (!addressResult.IsSuccess)
        {
            errors.Merge(addressResult.Error!);
        }

        BankAccountNumber? account = null;
        if (!string.IsNullOrWhiteSpace(bankAccount))
        {
            var accountResult = BankAccountNumber.Create(bankAccount);
            if (accountResult.IsSuccess)
            {
                account = accountResult.Value;
            }
            else
            {
                errors.Add("bankAccount", accountResult.Error!.Message);
            }
        }

        if (errors.Any)
        {
            return errors.ToError("Company.Invalid", "The company data is invalid.");
        }

        return new CompanyDetails(name!, nipResult.Value, addressResult.Value, account);
    }
}
