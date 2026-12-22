using CompatibilityHelper;

internal static class FrameStatisticsScratchTests
{
    internal static void Run()
    {
        var stats = new FrameStatistics(1000);
        stats.Add(1000, 100);
        for (int i = 1; i < 1000; i++)
            stats.Add(i, 100);

        var initial = stats.LowFpsSummary();
        Check(initial.OnePercent == 10000d / 9955 && initial.TenthPercent == 1,
            "The summary must calculate lows from the worst recent samples.");
        Check(stats.LowFpsSummary() == initial && stats.LowFps(0.01) == initial.OnePercent,
            "Repeated summaries and individual lows must agree.");

        stats.Add(5, 100);
        var wrapped = stats.LowFpsSummary();
        Check(wrapped.OnePercent == 10000d / 9945 && wrapped.TenthPercent == 1000d / 999,
            "Reporting must not reorder the ring or change the next overwritten sample.");
        Check(stats.Count == 1001 && stats.RecentCount == 1000
            && stats.TotalMilliseconds == 500505 && stats.MaxMilliseconds == 1000
            && stats.Spikes == 901,
            "Reporting and ring wrap must preserve lifetime aggregates.");

        stats.Reset();
        for (int i = 0; i < 99; i++)
            stats.Add(10, 100);
        Check(stats.LowFpsSummary() == (null, null) && stats.LowFps(0.01) == null,
            "A reset must restore the minimum sample gates.");
        stats.Add(20, 100);
        Check(stats.LowFpsSummary() == (50d, null) && stats.LowFps(0.01) == 50
            && stats.LowFps(0.125) == 13000d / 140,
            "A partially filled ring must ignore stale scratch values.");
        for (int i = 100; i < 999; i++)
            stats.Add(10, 100);
        Check(stats.LowFpsSummary().TenthPercent == null,
            "The tenth-percent low must remain gated below 1000 samples.");
        stats.Add(100, 100);
        Check(stats.LowFpsSummary().TenthPercent == 10 && stats.LowFps(0.001) == 10,
            "The tenth-percent low must become available at 1000 samples.");

        for (int i = 0; i < 20; i++)
        {
            stats.LowFpsSummary();
            stats.LowFps(0.01);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            stats.LowFpsSummary();
            stats.LowFps(0.01);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, "Repeated low FPS reports must reuse their sorting storage.");
        Console.WriteLine("Frame statistics scratch storage checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
