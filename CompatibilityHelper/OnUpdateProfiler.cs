using System.Diagnostics;

namespace CompatibilityHelper;

internal sealed class OnUpdateProfiler
{
    private readonly Func<long> getTimestamp;
    private readonly long frequency;
    private bool active;
    private bool failed;

    public OnUpdateProfiler() : this(Stopwatch.GetTimestamp, Stopwatch.Frequency) { }

    internal OnUpdateProfiler(Func<long> getTimestamp, long frequency)
    {
        this.getTimestamp = getTimestamp;
        this.frequency = frequency;
    }

    public long Count { get; private set; }
    public double TotalMilliseconds { get; private set; }
    public double MaxMilliseconds { get; private set; }
    public double AverageMilliseconds => Count == 0 ? 0 : TotalMilliseconds / Count;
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
            if (elapsedTicks < 0 || frequency <= 0)
                throw new InvalidOperationException("Invalid profiler timing.");

            double elapsedMilliseconds = elapsedTicks * 1000d / frequency;
            Count++;
            TotalMilliseconds += elapsedMilliseconds;
            MaxMilliseconds = Math.Max(MaxMilliseconds, elapsedMilliseconds);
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
    }
}
