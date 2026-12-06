using CloudSLBot.Core.Accounts;

namespace CloudSLBot.Tests;

public sealed class AccountShardTests
{
    [Fact]
    public void SameAccountAlwaysMapsToSameShard()
    {
        var first = AccountShard.GetIndex("Resident-01", 7);
        var second = AccountShard.GetIndex("resident-01", 7);

        Assert.Equal(first, second);
    }

    [Fact]
    public void EveryAccountMapsInsideConfiguredRange()
    {
        for (var i = 0; i < 500; i++)
        {
            var shard = AccountShard.GetIndex($"account-{i}", 11);
            Assert.InRange(shard, 0, 10);
        }
    }

    [Fact]
    public void OneShardKeepsEveryAccountOnShardZero()
    {
        Assert.Equal(0, AccountShard.GetIndex("any-account", 1));
    }

    [Theory]
    [InlineData("", 2)]
    [InlineData("account", 0)]
    [InlineData("account", -1)]
    public void InvalidInputsAreRejected(string accountId, int shardCount)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            AccountShard.GetIndex(accountId, shardCount));
    }
}
