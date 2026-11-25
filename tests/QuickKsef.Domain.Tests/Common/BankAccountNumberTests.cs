using QuickKsef.Domain.Common;

namespace QuickKsef.Domain.Tests.Common;

public class BankAccountNumberTests
{
    [Theory]
    [InlineData("61109010140000071219812874")]
    [InlineData("61 1090 1014 0000 0712 1981 2874")]
    [InlineData("PL61 1090 1014 0000 0712 1981 2874")]
    [InlineData("pl61109010140000071219812874")]
    public void Accepts_valid_account_number_and_stores_26_digits(string input)
    {
        var result = BankAccountNumber.Create(input);

        Assert.True(result.IsSuccess);
        Assert.Equal("61109010140000071219812874", result.Value.Value);
    }

    [Fact]
    public void Rejects_account_number_with_wrong_check_digits()
    {
        var result = BankAccountNumber.Create("61109010140000071219812875");

        Assert.False(result.IsSuccess);
        Assert.Contains("check digits", result.Error!.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("6110901014000007121981287")]   // 25 digits
    [InlineData("611090101400000712198128744")] // 27 digits
    [InlineData("DE61109010140000071219812874")] // other country
    [InlineData("")]
    public void Rejects_malformed_account_number(string input)
    {
        Assert.False(BankAccountNumber.Create(input).IsSuccess);
    }
}
