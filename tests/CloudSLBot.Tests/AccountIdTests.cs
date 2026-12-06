using CloudSLBot.Core.Accounts;

namespace CloudSLBot.Tests;

public sealed class AccountIdTests
{
    [Fact]
    public void Create_TrimsValue() =>
        Assert.Equal("bot-01", AccountId.Create("  bot-01  ").Value);

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void Create_RejectsBlankValue(string value) =>
        Assert.Throws<ArgumentException>(() => AccountId.Create(value));
}
