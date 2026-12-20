using System.Diagnostics;

namespace CompatibilityHelper;

internal sealed class OnUpdateProfiler
{
    private readonly Func<long> getTimestamp;
    private readonly Func<long> getAllocatedBytes;
    private readonly long frequency;
    private bool active;
    private bool failed;
    private long startedAllocatedBytes;

    public OnUpdateProfiler() : this(
        Stopwatch.GetTimestamp,
        Stopwatch.Frequency,
        GC.GetAllocatedBytesForCurrentThread) { }

    internal OnUpdateProfiler(Func<long> getTimestamp, long frequency)
        : this(getTimestamp, frequency, GC.GetAllocatedBytesForCurrentThread) { }

    internal OnUpdateProfiler(Func<long> getTimestamp, long frequency, Func<long> getAllocatedBytes)
    {
        this.getTimestamp = getTimestamp;
        this.frequency = frequency;
        this.getAllocatedBytes = getAllocatedBytes;
    }

    public long Count { get; private set; }
    public double TotalMilliseconds { get; private set; }
    public double MaxMilliseconds { get; private set; }
    public double AverageMilliseconds => Count == 0 ? 0 : TotalMilliseconds / Count;
    public long TotalAllocatedBytes { get; private set; }
    public long MaxAllocatedBytes { get; private set; }
    public double AverageAllocatedBytes => Count == 0 ? 0 : (double)TotalAllocatedBytes / Count;
    public bool Failed => failed;

    public bool Begin(bool enabled, out long startedAt)
    {
        startedAt = 0;
        if (!enabled)
        {
            if (active)
            {
                Reset();
                active = false;
                failed = false;
            }
            return false;
        }

        if (!active)
        {
            Reset();
            active = true;
        }
        if (failed)
            return false;

        try
        {
            startedAt = getTimestamp();
            startedAllocatedBytes = getAllocatedBytes();
            return true;
        }
        catch
        {
            failed = true;
            return false;
        }
    }

    public void End(long startedAt)
    {
        try
        {
            long elapsedTicks = getTimestamp() - startedAt;
            long allocatedBytes = getAllocatedBytes() - startedAllocatedBytes;
            if (elapsedTicks < 0 || frequency <= 0 || allocatedBytes < 0)
                throw new InvalidOperationException("Invalid profiler timing.");

            double elapsedMilliseconds = elapsedTicks * 1000d / frequency;
            Count++;
            TotalMilliseconds += elapsedMilliseconds;
            MaxMilliseconds = Math.Max(MaxMilliseconds, elapsedMilliseconds);
            TotalAllocatedBytes += allocatedBytes;
            MaxAllocatedBytes = Math.Max(MaxAllocatedBytes, allocatedBytes);
        }
        catch
        {
            failed = true;
        }
    }

    public void Reset()
    {
        Count = 0;
        TotalMilliseconds = 0;
        MaxMilliseconds = 0;
        TotalAllocatedBytes = 0;
        MaxAllocatedBytes = 0;
    }
}
