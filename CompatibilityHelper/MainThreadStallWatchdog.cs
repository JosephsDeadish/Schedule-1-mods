using System.Diagnostics;

namespace CompatibilityHelper;

[Flags]
internal enum MainThreadStallThresholds
{
    None = 0,
    Ms50 = 1 << 0,
    Ms100 = 1 << 1,
    Ms250 = 1 << 2,
    Ms500 = 1 << 3,
    Ms1000 = 1 << 4,
    Ms3000 = 1 << 5
}

internal readonly record struct MainThreadStallRecord(
    long StartedAtTicks,
    long RecoveredAtTicks,
    long DurationTicks,
    MainThreadStallThresholds ThresholdsReached,
    string LastKnownActivity);

internal sealed class MainThreadStallWatchdog : IDisposable
{
    private const int DefaultBufferCapacity = 16;
    private static readonly (long Milliseconds, MainThreadStallThresholds Flag)[] Thresholds =
    {
        (50, MainThreadStallThresholds.Ms50),
        (100, MainThreadStallThresholds.Ms100),
        (250, MainThreadStallThresholds.Ms250),
        (500, MainThreadStallThresholds.Ms500),
        (1000, MainThreadStallThresholds.Ms1000),
        (3000, MainThreadStallThresholds.Ms3000)
    };

    private readonly object sync = new();
    private readonly MainThreadStallRecord[] records;
    private readonly Func<long> getTimestamp;
    private readonly long frequency;
    private readonly long[] thresholdTicks = new long[Thresholds.Length];
    private readonly Thread? worker;
    private long lastHeartbeat;
    private long recordCount;
    private long nextRecordToRead;
    private long droppedRecords;
    private bool stallActive;
    private long stallStartedAt;
    private MainThreadStallThresholds activeThresholds;
    private string activity = "outside S1CORE update";
    private string stallActivity = "outside S1CORE update";
    private int stopped;

    internal MainThreadStallWatchdog(int alertThresholdMilliseconds)
        : this(alertThresholdMilliseconds, Stopwatch.GetTimestamp, Stopwatch.Frequency, startWorker: true)
    {
    }

    internal MainThreadStallWatchdog(
        int alertThresholdMilliseconds,
        Func<long> getTimestamp,
        long frequency,
        bool startWorker,
        int bufferCapacity = DefaultBufferCapacity)
    {
        if (alertThresholdMilliseconds < 50)
            throw new ArgumentOutOfRangeException(nameof(alertThresholdMilliseconds));
        if (frequency <= 0)
            throw new ArgumentOutOfRangeException(nameof(frequency));
        if (bufferCapacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(bufferCapacity));

        AlertThresholdMilliseconds = alertThresholdMilliseconds;
        this.getTimestamp = getTimestamp ?? throw new ArgumentNullException(nameof(getTimestamp));
        this.frequency = frequency;
        records = new MainThreadStallRecord[bufferCapacity];
        for (int i = 0; i < Thresholds.Length; i++)
            thresholdTicks[i] = Math.Max(1, (long)Math.Ceiling(Thresholds[i].Milliseconds * (double)frequency / 1000d));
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

    internal int AlertThresholdMilliseconds { get; }
    internal long DroppedRecords => Interlocked.Read(ref droppedRecords);

    internal void SetActivity(string knownS1CoreActivity)
    {
        Volatile.Write(ref activity,
            string.IsNullOrWhiteSpace(knownS1CoreActivity) ? "outside S1CORE update" : knownS1CoreActivity);
    }

    internal void Pulse()
    {
        if (Volatile.Read(ref stopped) != 0)
            return;

        lock (sync)
        {
            long now = getTimestamp();
            long elapsed = now - lastHeartbeat;
            if (elapsed < 0)
                elapsed = 0;

            UpdateActiveStall(elapsed);
            if (stallActive)
                CompleteStall(now, elapsed);

            lastHeartbeat = now;
        }
    }

    internal void SampleNow()
    {
        if (Volatile.Read(ref stopped) != 0)
            return;

        lock (sync)
        {
            long now = getTimestamp();
            long elapsed = now - lastHeartbeat;
            if (elapsed < 0)
                return;
            UpdateActiveStall(elapsed);
        }
    }

    internal bool TryReadNextRecord(out MainThreadStallRecord record)
    {
        lock (sync)
        {
            long available = recordCount - nextRecordToRead;
            if (available <= 0)
            {
                record = default;
                return false;
            }

            if (available > records.Length)
            {
                long lost = available - records.Length;
                nextRecordToRead += lost;
                Interlocked.Add(ref droppedRecords, lost);
            }

            int index = (int)(nextRecordToRead % records.Length);
            record = records[index];
            nextRecordToRead++;
            return true;
        }
    }

    internal static double DurationMilliseconds(MainThreadStallRecord record, long frequency)
        => frequency <= 0 ? 0 : record.DurationTicks * 1000d / frequency;

    private void UpdateActiveStall(long elapsedTicks)
    {
        bool crossedFirstThreshold = elapsedTicks >= thresholdTicks[0];
        if (!stallActive && !crossedFirstThreshold)
            return;

        if (!stallActive)
        {
            stallActive = true;
            stallStartedAt = lastHeartbeat;
            stallActivity = Volatile.Read(ref activity);
            activeThresholds = MainThreadStallThresholds.None;
        }

        for (int i = 0; i < Thresholds.Length; i++)
        {
            if (elapsedTicks >= thresholdTicks[i])
                activeThresholds |= Thresholds[i].Flag;
        }
    }

    private void CompleteStall(long recoveredAt, long elapsedTicks)
    {
        var record = new MainThreadStallRecord(
            stallStartedAt,
            recoveredAt,
            elapsedTicks,
            activeThresholds,
            stallActivity);
        records[(int)(recordCount % records.Length)] = record;
        recordCount++;
        stallActive = false;
        activeThresholds = MainThreadStallThresholds.None;
    }

    private void Watch()
    {
        while (Volatile.Read(ref stopped) == 0)
        {
            Thread.Sleep(10);
            SampleNow();
        }
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref stopped, 1);
    }
}
