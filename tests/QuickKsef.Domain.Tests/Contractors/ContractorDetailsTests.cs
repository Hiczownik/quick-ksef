using QuickKsef.Domain.Contractors;

namespace QuickKsef.Domain.Tests.Contractors;

public class ContractorDetailsTests
{
    [Fact]
    public void Creates_details_from_valid_input()
    {
        var result = ContractorDetails.Create(" Nowak Sp. z o.o. ", "PL 768-000-24-66", "ul. Długa 1", "31-147", "Kraków");

        Assert.True(result.IsSuccess);
        Assert.Equal("Nowak Sp. z o.o.", result.Value.Name);
        Assert.Equal("7680002466", result.Value.Nip.Value);
        Assert.Equal("Kraków", result.Value.Address.City);
    }

    [Fact]
    public void Reports_every_invalid_field_at_once()
    {
        var result = ContractorDetails.Create(name: " ", nip: "7680002467", street: null, postalCode: "31147", city: "Kraków");

        Assert.False(result.IsSuccess);
        Assert.Equal("Contractor.Invalid", result.Error!.Code);
        Assert.Equivalent(new[] { "name", "nip", "street", "postalCode" }, result.Error.Details!.Keys);
    }
}
