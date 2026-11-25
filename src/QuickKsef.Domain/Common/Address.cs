using System.Text.RegularExpressions;

namespace QuickKsef.Domain.Common;

/// <summary>A Polish postal address. Foreign addresses can be added later with their own rules.</summary>
public sealed partial record Address
{
    public const int StreetMaxLength = 200;
    public const int CityMaxLength = 100;

    private Address(string street, string postalCode, string city)
    {
        Street = street;
        PostalCode = postalCode;
        City = city;
    }

    /// <summary>Street with building and apartment number, e.g. "ul. Prosta 12/4".</summary>
    public string Street { get; }

    /// <summary>Format 00-000.</summary>
    public string PostalCode { get; }

    public string City { get; }

    // Only Polish addresses for now.
    public const string CountryCode = "PL";

    /// <summary>Validates every field and reports all problems at once, keyed by field name.</summary>
    public static Result<Address> Create(string? street, string? postalCode, string? city)
    {
        var errors = new ValidationErrors();

        street = street?.Trim();
        postalCode = postalCode?.Trim();
        city = city?.Trim();

        errors.Require("street", street, "Street", StreetMaxLength);
        errors.Require("city", city, "City", CityMaxLength);

        if (string.IsNullOrEmpty(postalCode))
        {
            errors.Add("postalCode", "Postal code is required.");
        }
        else if (!PostalCodeFormat().IsMatch(postalCode))
        {
            errors.Add("postalCode", "Postal code must have the format 00-000.");
        }

        if (errors.Any)
        {
            return errors.ToError("Address.Invalid", "The address is invalid.");
        }

        return new Address(street!, postalCode!, city!);
    }

    [GeneratedRegex(@"^\d{2}-\d{3}$")]
    private static partial Regex PostalCodeFormat();
}
