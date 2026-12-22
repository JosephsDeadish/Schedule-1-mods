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

internal readonly record struct ManagedGcCounts(int? Gen0, int? Gen1, int? Gen2)
{
    internal static ManagedGcCounts Capture()
    {
        try { return new(GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)); }
        catch { return default; }
    }

    internal static string Delta(ManagedGcCounts before, ManagedGcCounts after)
        => $"gen0 {Delta(before.Gen0, after.Gen0)}, gen1 {Delta(before.Gen1, after.Gen1)}, gen2 {Delta(before.Gen2, after.Gen2)}";

    public override string ToString()
        => $"gen0 {Value(Gen0)}, gen1 {Value(Gen1)}, gen2 {Value(Gen2)}";

    private static string Value(int? value) => value.HasValue ? value.Value.ToString() : "unavailable";
    private static string Delta(int? before, int? after)
        => before.HasValue && after.HasValue && after.Value >= before.Value
            ? ((long)after.Value - before.Value).ToString() : "unavailable";
}

internal readonly record struct MainThreadStallRecord(
    long StartedAtTicks,
    long RecoveredAtTicks,
    long DurationTicks,
    MainThreadStallThresholds ThresholdsReached,
    string LastKnownActivity,
    ManagedGcCounts BaselineCounts,
    ManagedGcCounts RecoveryCounts);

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
    private readonly Func<ManagedGcCounts> captureCounts;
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
    private ManagedGcCounts lastHeartbeatCounts;
    private ManagedGcCounts stallBaselineCounts;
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
        int bufferCapacity = DefaultBufferCapacity,
        Func<ManagedGcCounts>? captureCounts = null)
    {
        if (alertThresholdMilliseconds < 50)
            throw new ArgumentOutOfRangeException(nameof(alertThresholdMilliseconds));
        if (frequency <= 0)
            throw new ArgumentOutOfRangeException(nameof(frequency));
        if (bufferCapacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(bufferCapacity));

        AlertThresholdMilliseconds = alertThresholdMilliseconds;
        this.getTimestamp = getTimestamp ?? throw new ArgumentNullException(nameof(getTimestamp));
        this.captureCounts = captureCounts ?? ManagedGcCounts.Capture;
        this.frequency = frequency;
        records = new MainThreadStallRecord[bufferCapacity];
        for (int i = 0; i < Thresholds.Length; i++)
            thresholdTicks[i] = Math.Max(1, (long)Math.Ceiling(Thresholds[i].Milliseconds * (double)frequency / 1000d));
        lastHeartbeatCounts = CaptureCountsSafely();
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
            if (Volatile.Read(ref stopped) != 0)
                return;
            ManagedGcCounts counts = CaptureCountsSafely();
            long now = getTimestamp();
            long elapsed = now - lastHeartbeat;
            if (elapsed < 0)
                elapsed = 0;

            UpdateActiveStall(elapsed);
            if (stallActive)
                CompleteStall(now, elapsed, counts);

            lastHeartbeatCounts = counts;
            lastHeartbeat = now;
        }
    }

    internal void SampleNow()
    {
        if (Volatile.Read(ref stopped) != 0)
            return;

        lock (sync)
        {
            if (Volatile.Read(ref stopped) != 0)
                return;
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

    internal MainThreadStallRecord[] SnapshotRecords()
    {
        lock (sync)
        {
            long first = Math.Max(0, recordCount - records.Length);
            int count = (int)(recordCount - first);
            var snapshot = new MainThreadStallRecord[count];
            for (int i = 0; i < count; i++)
                snapshot[i] = records[(int)((first + i) % records.Length)];
            return snapshot;
        }
    }

    internal static double DurationMilliseconds(MainThreadStallRecord record, long frequency)
        => frequency <= 0 ? 0 : record.DurationTicks * 1000d / frequency;

    internal static string FormatGcContext(MainThreadStallRecord record)
    {
        return $"Managed .NET GC context (correlation only, not attribution): collections from heartbeat baseline to recovery " +
            $"{ManagedGcCounts.Delta(record.BaselineCounts, record.RecoveryCounts)}; " +
            $"baseline [{record.BaselineCounts}], recovery [{record.RecoveryCounts}]. " +
            "Counts are process-wide, sampled near the interval boundaries, and do not measure GC pause time or Unity IL2CPP GC.";
    }

    private ManagedGcCounts CaptureCountsSafely()
    {
        try { return captureCounts(); }
        catch { return default; }
    }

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
            stallBaselineCounts = lastHeartbeatCounts;
            activeThresholds = MainThreadStallThresholds.None;
        }

        for (int i = 0; i < Thresholds.Length; i++)
        {
            if (elapsedTicks >= thresholdTicks[i])
                activeThresholds |= Thresholds[i].Flag;
        }
    }

    private void CompleteStall(long recoveredAt, long elapsedTicks, ManagedGcCounts recoveryCounts)
    {
        var record = new MainThreadStallRecord(
            stallStartedAt,
            recoveredAt,
            elapsedTicks,
            activeThresholds,
            stallActivity,
            stallBaselineCounts,
            recoveryCounts);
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
