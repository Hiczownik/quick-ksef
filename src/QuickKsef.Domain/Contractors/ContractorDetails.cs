using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Contractors;

/// <summary>Validated contractor data. Can only be created through <see cref="Create"/>.</summary>
public sealed record ContractorDetails
{
    public const int NameMaxLength = 256;

    private ContractorDetails(string name, Nip nip, Address address)
    {
        Name = name;
        Nip = nip;
        Address = address;
    }

    public string Name { get; }

    public Nip Nip { get; }

    public Address Address { get; }

    public static Result<ContractorDetails> Create(
        string? name,
        string? nip,
        string? street,
        string? postalCode,
        string? city)
    {
        var errors = new ValidationErrors();

        name = name?.Trim();
        errors.Require("name", name, "Contractor name", NameMaxLength);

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

        if (errors.Any)
        {
            return errors.ToError("Contractor.Invalid", "The contractor data is invalid.");
        }

        return new ContractorDetails(name!, nipResult.Value, addressResult.Value);
    }
}
