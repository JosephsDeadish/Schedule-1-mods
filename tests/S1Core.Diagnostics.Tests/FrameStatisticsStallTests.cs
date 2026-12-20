using CompatibilityHelper;

internal static class FrameStatisticsStallTests
{
    internal static void Run()
    {
        var stats = new FrameStatistics(10);
        foreach (double frame in new[] { 16.66, 16.67, 49.99, 50, 99.99, 100, 499.99, 500, 999.99, 1000 })
            stats.Add(frame, 100);

        RecentFrameSummary summary = stats.GetRecentSummary();
        Check(summary.MinorStutters == 2 && summary.MajorHitches == 2
            && summary.SevereHitches == 2 && summary.Freezes == 2
            && summary.CriticalFreezes == 1,
            "Recent classifications must use the requested frame-time boundaries.");
        Check(stats.RecentCount == 10,
            "The rolling summary must only count samples retained in its bounded window.");

        var percentiles = new FrameStatistics(1000);
        for (int i = 1; i <= 1000; i++)
            percentiles.Add(i, 100);
        summary = percentiles.GetRecentSummary();
        Check(summary.P95Milliseconds == 950 && summary.P99Milliseconds == 990
            && summary.P999Milliseconds == 999,
            "High percentiles must use nearest-rank values and only use recent samples.");

        stats.Reset();
        Check(stats.GetRecentSummary() == new RecentFrameSummary(0, 0, 0, 0, 0, null, null, null),
            "Reset must clear rolling counts and percentile sample gates.");
        var gates = new FrameStatistics(1000);
        for (int i = 0; i < 19; i++)
            gates.Add(20, 100);
        Check(gates.GetRecentSummary().P95Milliseconds == null,
            "P95 must remain unavailable until 20 recent samples exist.");
        gates.Add(40, 100);
        summary = gates.GetRecentSummary();
        Check(summary.P95Milliseconds == 20 && summary.P99Milliseconds == null,
            "P95 should become available at 20 samples while P99 remains gated.");
        for (int i = 0; i < 80; i++)
            gates.Add(20, 100);
        summary = gates.GetRecentSummary();
        Check(summary.P99Milliseconds == 20 && summary.P999Milliseconds == null,
            "P99 should become available at 100 samples while P99.9 remains gated.");
        for (int i = 0; i < 900; i++)
            gates.Add(20, 100);
        Check(gates.GetRecentSummary().P999Milliseconds == 20,
            "P99.9 should become available at 1000 samples.");

        for (int i = 0; i < 10; i++)
            stats.Add(20, 100);
        Check(stats.GetRecentSummary().MinorStutters == 10,
            "Rolling severity counts must track new samples after reset.");

        Console.WriteLine("Frame stall classification checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
