using System.Diagnostics;

namespace CompatibilityHelper;

internal sealed class MainThreadStallWatchdog : IDisposable
{
    private readonly Func<long> getTimestamp;
    private readonly long frequency;
    private readonly long thresholdTicks;
    private readonly int thresholdMilliseconds;
    private readonly AutoResetEvent stopSignal = new(false);
    private readonly Thread? worker;
    private long lastHeartbeat;
    private long heartbeatGeneration = 1;
    private long reportedGeneration;
    private long pendingStallTicks;
    private int hasPendingStall;
    private int stopped;

    internal MainThreadStallWatchdog(int thresholdMilliseconds)
        : this(thresholdMilliseconds, Stopwatch.GetTimestamp, Stopwatch.Frequency, startWorker: true)
    {
    }

    internal MainThreadStallWatchdog(
        int thresholdMilliseconds,
        Func<long> getTimestamp,
        long frequency,
        bool startWorker)
    {
        if (thresholdMilliseconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(thresholdMilliseconds));
        if (frequency <= 0)
            throw new ArgumentOutOfRangeException(nameof(frequency));

        this.getTimestamp = getTimestamp ?? throw new ArgumentNullException(nameof(getTimestamp));
        this.frequency = frequency;
        this.thresholdMilliseconds = thresholdMilliseconds;
        thresholdTicks = Math.Max(1, (long)Math.Ceiling(thresholdMilliseconds * (double)frequency / 1000d));
        lastHeartbeat = getTimestamp();

        if (startWorker)
        {
            worker = new Thread(Watch)
            {
                IsBackground = true,
                Name = "S1CORE main-thread stall watchdog"
            };
            worker.Start();
        }
    }

    internal int ThresholdMilliseconds => thresholdMilliseconds;

    internal void Pulse()
    {
        Interlocked.Exchange(ref lastHeartbeat, getTimestamp());
        Interlocked.Increment(ref heartbeatGeneration);
    }

    internal bool TryDetectStall()
    {
        if (Volatile.Read(ref stopped) != 0)
            return false;

        long generation = Interlocked.Read(ref heartbeatGeneration);
        long elapsed = getTimestamp() - Interlocked.Read(ref lastHeartbeat);
        if (elapsed < thresholdTicks
            || Interlocked.Read(ref reportedGeneration) == generation)
            return false;

        if (Interlocked.CompareExchange(ref reportedGeneration, generation, generation - 1) != generation - 1)
            return false;

        Interlocked.Exchange(ref pendingStallTicks, elapsed);
        Volatile.Write(ref hasPendingStall, 1);
        return true;
    }

    internal bool TryTakeStall(out double elapsedMilliseconds)
    {
        if (Interlocked.Exchange(ref hasPendingStall, 0) == 0)
        {
            elapsedMilliseconds = 0;
            return false;
        }

        elapsedMilliseconds = Interlocked.Read(ref pendingStallTicks) * 1000d / frequency;
        return true;
    }

    private void Watch()
    {
        while (Volatile.Read(ref stopped) == 0)
        {
            if (stopSignal.WaitOne(100))
                return;
            TryDetectStall();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref stopped, 1) == 0)
        {
            stopSignal.Set();
            if (worker == null || worker.Join(250))
                stopSignal.Dispose();
        }
    }
}
