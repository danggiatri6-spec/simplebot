using System.Diagnostics;

namespace CloudSLBot.Runtime.Diagnostics;

/// <summary>
/// Emits low-frequency process resource snapshots without forcing garbage collection
/// or enumerating per-account protocol state.
/// </summary>
public static class RuntimeDiagnostics
{
    public static async Task RunAsync(
        TimeSpan interval,
        Action<string> log,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval));
        }

        using var process = Process.GetCurrentProcess();
        using var timer = new PeriodicTimer(interval);
        var previousCpu = process.TotalProcessorTime;
        var previousTimestamp = Stopwatch.GetTimestamp();

        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            process.Refresh();
            var currentCpu = process.TotalProcessorTime;
            var currentTimestamp = Stopwatch.GetTimestamp();
            var elapsed = Stopwatch.GetElapsedTime(previousTimestamp, currentTimestamp);
            var cpu = CalculateCpuPercent(
                currentCpu - previousCpu,
                elapsed,
                Math.Max(1, Environment.ProcessorCount));

            var workingSetMb = process.WorkingSet64 / 1024d / 1024d;
            var privateMb = process.PrivateMemorySize64 / 1024d / 1024d;
            var managedMb = GC.GetTotalMemory(forceFullCollection: false) / 1024d / 1024d;
            ThreadPool.GetAvailableThreads(out var availableWorkers, out var availableIo);
            ThreadPool.GetMaxThreads(out var maximumWorkers, out var maximumIo);

            log(
                $"[runtime] cpu={cpu:F1}% working_set={workingSetMb:F1}MiB " +
                $"private={privateMb:F1}MiB managed={managedMb:F1}MiB " +
                $"threads={process.Threads.Count} " +
                $"threadpool_workers={maximumWorkers - availableWorkers}/{maximumWorkers} " +
                $"threadpool_io={maximumIo - availableIo}/{maximumIo} " +
                $"gc_collections={GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}");

            previousCpu = currentCpu;
            previousTimestamp = currentTimestamp;
        }
    }

    public static double CalculateCpuPercent(
        TimeSpan cpuTime,
        TimeSpan elapsed,
        int processorCount)
    {
        if (cpuTime < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(cpuTime));
        }

        if (elapsed <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(elapsed));
        }

        if (processorCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(processorCount));
        }

        var percent = cpuTime.TotalMilliseconds / elapsed.TotalMilliseconds / processorCount * 100d;
        return Math.Clamp(percent, 0d, 100d);
    }
}
