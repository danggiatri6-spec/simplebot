using CloudSLBot.Runtime.Diagnostics;

namespace CloudSLBot.Tests;

public sealed class RuntimeDiagnosticsTests
{
    [Fact]
    public void CalculateCpuPercent_NormalizesByProcessorCount()
    {
        var result = RuntimeDiagnostics.CalculateCpuPercent(
            TimeSpan.FromMilliseconds(500),
            TimeSpan.FromSeconds(1),
            processorCount: 2);

        Assert.Equal(25d, result, precision: 5);
    }

    [Fact]
    public void CalculateCpuPercent_ClampsToOneHundredPercent()
    {
        var result = RuntimeDiagnostics.CalculateCpuPercent(
            TimeSpan.FromSeconds(2),
            TimeSpan.FromSeconds(1),
            processorCount: 1);

        Assert.Equal(100d, result);
    }

    [Fact]
    public void CalculateCpuPercent_RejectsInvalidIntervalsAndProcessorCounts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RuntimeDiagnostics.CalculateCpuPercent(TimeSpan.Zero, TimeSpan.Zero, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RuntimeDiagnostics.CalculateCpuPercent(TimeSpan.Zero, TimeSpan.FromSeconds(1), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RuntimeDiagnostics.CalculateCpuPercent(TimeSpan.FromSeconds(-1), TimeSpan.FromSeconds(1), 1));
    }
}
