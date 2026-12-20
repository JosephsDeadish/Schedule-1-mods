namespace CompatibilityHelper;

internal readonly record struct RecentFrameSummary(
    long MinorStutters,
    long MajorHitches,
    long SevereHitches,
    long Freezes,
    long CriticalFreezes,
    double? P95Milliseconds,
    double? P99Milliseconds,
    double? P999Milliseconds,
    double? StandardDeviationMilliseconds);

internal sealed class FrameStatistics
{
    private readonly double[] recentFrames;
    private double[]? sortedFrames;
    private int next;
    private int recentCount;

    public FrameStatistics(int capacity = 6000)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        recentFrames = new double[capacity];
    }

    public long Count { get; private set; }
    public long Spikes { get; private set; }
    public double TotalMilliseconds { get; private set; }
    public double MaxMilliseconds { get; private set; }
    public int RecentCount => recentCount;
    public long RecentMinorStutters { get; private set; }
    public long RecentMajorHitches { get; private set; }
    public long RecentSevereHitches { get; private set; }
    public long RecentFreezes { get; private set; }
    public long RecentCriticalFreezes { get; private set; }

    public void Add(double milliseconds, int threshold)
    {
        if (!double.IsFinite(milliseconds) || milliseconds <= 0)
            return;

        Count++;
        if (milliseconds >= threshold)
            Spikes++;
        TotalMilliseconds += milliseconds;
        MaxMilliseconds = Math.Max(MaxMilliseconds, milliseconds);

        if (recentCount == recentFrames.Length)
            RemoveRecentClassification(recentFrames[next]);
        AddRecentClassification(milliseconds);
        recentFrames[next] = milliseconds;
        next = (next + 1) % recentFrames.Length;
        recentCount = Math.Min(recentCount + 1, recentFrames.Length);
    }

    public double? LowFps(double fraction)
    {
        if (fraction <= 0 || fraction > 1 || !double.IsFinite(fraction))
            throw new ArgumentOutOfRangeException(nameof(fraction));
        if (recentCount < Math.Ceiling(1d / fraction))
            return null;

        return LowFpsFromSorted(SortedRecentFrames(), recentCount, fraction);
    }

    public (double? OnePercent, double? TenthPercent) LowFpsSummary()
    {
        if (recentCount < 100)
            return (null, null);

        double[] sorted = SortedRecentFrames();
        return (LowFpsFromSorted(sorted, recentCount, 0.01),
            recentCount >= 1000 ? LowFpsFromSorted(sorted, recentCount, 0.001) : null);
    }

    public RecentFrameSummary GetRecentSummary()
    {
        double[] sorted = RecentCount == 0 ? Array.Empty<double>() : SortedRecentFrames();
        return new RecentFrameSummary(
            RecentMinorStutters,
            RecentMajorHitches,
            RecentSevereHitches,
            RecentFreezes,
            RecentCriticalFreezes,
            Percentile(sorted, recentCount, 0.95),
            Percentile(sorted, recentCount, 0.99),
            Percentile(sorted, recentCount, 0.999),
            StandardDeviation());
    }

    private double? StandardDeviation()
    {
        if (recentCount < 2)
            return null;

        double scale = 0;
        for (int i = 0; i < recentCount; i++)
            scale = Math.Max(scale, recentFrames[i]);

        double mean = 0;
        double sumSquaredDeviations = 0;
        for (int i = 0; i < recentCount; i++)
        {
            double normalized = recentFrames[i] / scale;
            double delta = normalized - mean;
            mean += delta / (i + 1);
            sumSquaredDeviations += delta * (normalized - mean);
        }

        double variance = sumSquaredDeviations / recentCount;
        return scale * Math.Sqrt(Math.Max(0, variance));
    }

    private static double? Percentile(double[] sorted, int count, double percentile)
    {
        if (count < Math.Ceiling(1d / (1d - percentile)))
            return null;

        int index = Math.Clamp((int)Math.Ceiling(count * percentile) - 1, 0, count - 1);
        return sorted[index];
    }

    private void AddRecentClassification(double milliseconds)
    {
        if (milliseconds >= 1000)
            RecentCriticalFreezes++;
        else if (milliseconds >= 500)
            RecentFreezes++;
        else if (milliseconds >= 100)
            RecentSevereHitches++;
        else if (milliseconds >= 50)
            RecentMajorHitches++;
        else if (milliseconds >= 16.67)
            RecentMinorStutters++;
    }

    private void RemoveRecentClassification(double milliseconds)
    {
        if (milliseconds >= 1000)
            RecentCriticalFreezes--;
        else if (milliseconds >= 500)
            RecentFreezes--;
        else if (milliseconds >= 100)
            RecentSevereHitches--;
        else if (milliseconds >= 50)
            RecentMajorHitches--;
        else if (milliseconds >= 16.67)
            RecentMinorStutters--;
    }

    private double[] SortedRecentFrames()
    {
        sortedFrames ??= new double[recentFrames.Length];
        Array.Copy(recentFrames, sortedFrames, recentCount);
        Array.Sort(sortedFrames, 0, recentCount);
        return sortedFrames;
    }

    private static double LowFpsFromSorted(double[] sorted, int count, double fraction)
    {
        int worstCount = Math.Max(1, (int)Math.Ceiling(count * fraction));
        double sum = 0;
        for (int i = count - worstCount; i < count; i++)
            sum += sorted[i];
        return 1000d * worstCount / sum;
    }

    public void Reset()
    {
        Count = 0;
        Spikes = 0;
        TotalMilliseconds = 0;
        MaxMilliseconds = 0;
        next = 0;
        recentCount = 0;
        RecentMinorStutters = 0;
        RecentMajorHitches = 0;
        RecentSevereHitches = 0;
        RecentFreezes = 0;
        RecentCriticalFreezes = 0;
    }
}
