using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Tests.Common;

public class NipTests
{
    [Theory]
    [InlineData("5260250274", "5260250274")]
    [InlineData("526-025-02-74", "5260250274")]
    [InlineData("526 025 02 74", "5260250274")]
    [InlineData("PL5260250274", "5260250274")]
    [InlineData(" pl 526-025-02-74 ", "5260250274")]
    [InlineData("7680002466", "7680002466")]
    public void Accepts_valid_nip_in_common_formats_and_stores_digits_only(string input, string expected)
    {
        var result = Nip.Create(input);

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value.Value);
    }

    [Theory]
    [InlineData("5260250275")] // last digit changed
    [InlineData("1234567890")]
    public void Rejects_nip_with_wrong_checksum(string input)
    {
        var result = Nip.Create(input);

        Assert.False(result.IsSuccess);
        Assert.Contains("checksum", result.Error!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0702909538")] // valid checksum, but starts with 0: found by KSeF's FA(3) schema in a live test
    [InlineData("1003000001")] // valid checksum, but tax office prefix "100"
    public void Rejects_nip_with_an_impossible_tax_office_prefix(string input)
    {
        var result = Nip.Create(input);

        Assert.False(result.IsSuccess);
        Assert.Contains("can't start with 0", result.Error!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("526025027")]   // 9 digits
    [InlineData("52602502744")] // 11 digits
    [InlineData("52602502A4")]
    public void Rejects_nip_that_is_not_10_digits(string input)
    {
        Assert.False(Nip.Create(input).IsSuccess);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Rejects_missing_nip(string? input)
    {
        Assert.False(Nip.Create(input).IsSuccess);
    }

    [Fact]
    public void Nips_with_the_same_digits_are_equal()
    {
        Assert.Equal(Nip.Create("526-025-02-74").Value, Nip.Create("5260250274").Value);
    }
}
