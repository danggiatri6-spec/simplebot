using CloudSLBot.Core.Sessions;

namespace CloudSLBot.Tests;

public sealed class TeleportOfferPolicyTests
{
    [Fact]
    public void EmptyAllowlistRejectsEverySender()
    {
        var policy = new TeleportOfferPolicy([]);

        Assert.False(policy.ShouldAccept(Guid.NewGuid()));
    }

    [Fact]
    public void AllowlistedHostIsAccepted()
    {
        var hostId = Guid.NewGuid();
        var policy = new TeleportOfferPolicy([hostId]);

        Assert.True(policy.ShouldAccept(hostId));
    }

    [Fact]
    public void UnknownSenderIsRejected()
    {
        var policy = new TeleportOfferPolicy([Guid.NewGuid()]);

        Assert.False(policy.ShouldAccept(Guid.NewGuid()));
    }

    [Fact]
    public void EmptySenderIdIsAlwaysRejected()
    {
        var policy = new TeleportOfferPolicy([Guid.Empty]);

        Assert.False(policy.ShouldAccept(Guid.Empty));
    }
}
