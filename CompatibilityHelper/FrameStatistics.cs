namespace CompatibilityHelper;

internal sealed class FrameStatistics
{
    private readonly double[] recentFrames;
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

    public void Add(double milliseconds, int threshold)
    {
        if (!double.IsFinite(milliseconds) || milliseconds <= 0)
            return;

        Count++;
        if (milliseconds >= threshold)
            Spikes++;
        TotalMilliseconds += milliseconds;
        MaxMilliseconds = Math.Max(MaxMilliseconds, milliseconds);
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

        return LowFpsFromSorted(SortedRecentFrames(), fraction);
    }

    public (double? OnePercent, double? TenthPercent) LowFpsSummary()
    {
        if (recentCount < 100)
            return (null, null);

        double[] sorted = SortedRecentFrames();
        return (LowFpsFromSorted(sorted, 0.01),
            recentCount >= 1000 ? LowFpsFromSorted(sorted, 0.001) : null);
    }

    private double[] SortedRecentFrames()
    {
        var sorted = new double[recentCount];
        Array.Copy(recentFrames, sorted, recentCount);
        Array.Sort(sorted);
        return sorted;
    }

    private static double LowFpsFromSorted(double[] sorted, double fraction)
    {
        int worstCount = Math.Max(1, (int)Math.Ceiling(sorted.Length * fraction));
        double sum = 0;
        for (int i = sorted.Length - worstCount; i < sorted.Length; i++)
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
    }
}
