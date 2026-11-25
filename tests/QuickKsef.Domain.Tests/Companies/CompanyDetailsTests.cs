using QuickKsef.Domain.Companies;

namespace QuickKsef.Domain.Tests.Companies;

public class CompanyDetailsTests
{
    [Fact]
    public void Creates_details_from_valid_input()
    {
        var result = CompanyDetails.Create(
            " Kowalski IT ", "526-025-02-74", "ul. Prosta 12/4", "00-850", "Warszawa", "61 1090 1014 0000 0712 1981 2874");

        Assert.True(result.IsSuccess);
        Assert.Equal("Kowalski IT", result.Value.Name);
        Assert.Equal("5260250274", result.Value.Nip.Value);
        Assert.Equal("00-850", result.Value.Address.PostalCode);
        Assert.Equal("61109010140000071219812874", result.Value.BankAccount!.Value);
    }

    [Fact]
    public void Bank_account_is_optional()
    {
        var result = CompanyDetails.Create("Kowalski IT", "5260250274", "ul. Prosta 12/4", "00-850", "Warszawa", bankAccount: null);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.BankAccount);
    }

    [Fact]
    public void Reports_every_invalid_field_at_once()
    {
        var result = CompanyDetails.Create(
            name: "", nip: "1234567890", street: "", postalCode: "00850", city: "", bankAccount: "123");

        Assert.False(result.IsSuccess);
        var fields = result.Error!.Details!.Keys;
        Assert.Equivalent(new[] { "name", "nip", "street", "postalCode", "city", "bankAccount" }, fields);
    }

    [Fact]
    public void Rejects_too_long_name()
    {
        var result = CompanyDetails.Create(
            new string('a', CompanyDetails.NameMaxLength + 1), "5260250274", "ul. Prosta 12/4", "00-850", "Warszawa", null);

        Assert.False(result.IsSuccess);
        Assert.True(result.Error!.Details!.ContainsKey("name"));
    }
}
