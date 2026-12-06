using CloudSLBot.Runtime.Workers;

namespace CloudSLBot.Tests;

public sealed class AccountWorkerRetryTests
{
    [Fact]
    public void RetryDelay_IncreasesExponentiallyUntilMaximum()
    {
        var initial = TimeSpan.FromSeconds(5);
        var maximum = TimeSpan.FromMinutes(2);

        Assert.Equal(initial, AccountWorker.CalculateRetryDelay(1, initial, maximum, jitter: 0));
        Assert.Equal(TimeSpan.FromSeconds(10), AccountWorker.CalculateRetryDelay(2, initial, maximum, jitter: 0));
        Assert.Equal(TimeSpan.FromSeconds(20), AccountWorker.CalculateRetryDelay(3, initial, maximum, jitter: 0));
        Assert.Equal(maximum, AccountWorker.CalculateRetryDelay(10, initial, maximum, jitter: 0));
    }

    [Fact]
    public void RetryDelay_JitterStaysWithinConfiguredRange()
    {
        var initial = TimeSpan.FromSeconds(10);
        var maximum = TimeSpan.FromMinutes(1);

        for (var i = 0; i < 100; i++)
        {
            var delay = AccountWorker.CalculateRetryDelay(1, initial, maximum, jitter: 0.2);
            Assert.InRange(delay.TotalSeconds, 8, 12);
        }
    }

    [Fact]
    public void RetryDelay_RejectsInvalidArguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AccountWorker.CalculateRetryDelay(0, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AccountWorker.CalculateRetryDelay(1, TimeSpan.Zero, TimeSpan.FromSeconds(2)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AccountWorker.CalculateRetryDelay(1, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1)));
    }
}
