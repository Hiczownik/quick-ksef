using QuickKsef.Domain.Invoices;

namespace QuickKsef.Domain.Tests.Invoices;

public class KsefNumberTests
{
    [Fact]
    public void Accepts_the_example_from_the_official_documentation()
    {
        var result = KsefNumber.Create("5265877635-20250826-0100001AF629-AF");

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData("5265877635-20250826-0100001AF629-AE")] // wrong checksum
    [InlineData("5265877635-20250826-0100001AF628-AF")] // data changed
    [InlineData("5265877635-20250826-0100001AF629")] // too short
    [InlineData("")]
    public void Rejects_invalid_numbers(string value)
    {
        Assert.False(KsefNumber.Create(value).IsSuccess);
    }

    [Fact]
    public void Numbers_built_from_data_are_valid()
    {
        var number = KsefNumber.FromData("5260250274-20261126-0123456789AB");

        Assert.True(KsefNumber.Create(number.Value).IsSuccess);
    }
}
