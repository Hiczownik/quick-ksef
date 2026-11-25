using QuickKsef.Infrastructure.VatWhiteList;

namespace QuickKsef.Infrastructure.Tests.VatWhiteList;

public class WhiteListAddressTests
{
    [Theory]
    [InlineData("ŚWIĘTOKRZYSKA 12, 00-916 WARSZAWA", "ŚWIĘTOKRZYSKA 12", "00-916", "WARSZAWA")]
    [InlineData("UL. DŁUGA 1, LOK. 2, 80-831 GDAŃSK", "UL. DŁUGA 1, LOK. 2", "80-831", "GDAŃSK")]
    [InlineData("KRZYWA 5,31-147 KRAKÓW", "KRZYWA 5", "31-147", "KRAKÓW")]
    [InlineData("RYNEK 1, 50-106 WROCŁAW-FABRYCZNA", "RYNEK 1", "50-106", "WROCŁAW-FABRYCZNA")]
    public void Splits_a_one_line_address_into_form_fields(string input, string street, string postalCode, string city)
    {
        var result = WhiteListAddress.Split(input);

        Assert.Equal((street, postalCode, city), result);
    }

    [Fact]
    public void Keeps_an_unknown_format_as_the_street()
    {
        var result = WhiteListAddress.Split("SOMEWHERE WITHOUT POSTAL CODE");

        Assert.Equal(("SOMEWHERE WITHOUT POSTAL CODE", null, null), result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Missing_address_gives_empty_fields(string? input)
    {
        Assert.Equal((null, null, null), WhiteListAddress.Split(input));
    }
}
