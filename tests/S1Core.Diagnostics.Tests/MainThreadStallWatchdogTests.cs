using CompatibilityHelper;

internal static class MainThreadStallWatchdogTests
{
    internal static void Run()
    {
        long timestamp = 0;
        using var watchdog = new MainThreadStallWatchdog(
            500, () => timestamp, frequency: 1000, startWorker: false, bufferCapacity: 2);
        watchdog.SetActivity("S1CORE test operation");

        timestamp = 49;
        watchdog.SampleNow();
        Check(!watchdog.TryReadNextRecord(out _),
            "The watchdog must not classify intervals shorter than 50 ms.");
        timestamp = 50;
        watchdog.SampleNow();
        timestamp = 100;
        watchdog.SampleNow();
        timestamp = 250;
        watchdog.SampleNow();
        timestamp = 500;
        watchdog.SampleNow();
        timestamp = 1000;
        watchdog.SampleNow();
        timestamp = 3000;
        watchdog.SampleNow();
        timestamp = 3100;
        watchdog.Pulse();

        Check(watchdog.TryReadNextRecord(out MainThreadStallRecord stall),
            "A completed stall must be queued for safe main-thread reporting.");
        Check(watchdog.SnapshotRecords().Length == 1,
            "The bounded diagnostic snapshot must retain a stall after the log reader consumes it.");
        Check(stall.StartedAtTicks == 0 && stall.RecoveredAtTicks == 3100
            && stall.DurationTicks == 3100
            && stall.ThresholdsReached == (MainThreadStallThresholds.Ms50
                | MainThreadStallThresholds.Ms100
                | MainThreadStallThresholds.Ms250
                | MainThreadStallThresholds.Ms500
                | MainThreadStallThresholds.Ms1000
                | MainThreadStallThresholds.Ms3000)
            && stall.LastKnownActivity == "S1CORE test operation",
            "The record must retain monotonic start/recovery times, reached thresholds, and last known activity.");
        Check(MainThreadStallWatchdog.DurationMilliseconds(stall, 1000) == 3100,
            "Stall duration must be derived from the monotonic clock frequency.");

        timestamp = 3149;
        watchdog.Pulse();
        Check(!watchdog.TryReadNextRecord(out _),
            "Sub-threshold intervals must not generate records.");
        timestamp = 3199;
        watchdog.Pulse();
        timestamp = 3249;
        watchdog.Pulse();
        timestamp = 3299;
        watchdog.Pulse();
        Check(watchdog.TryReadNextRecord(out stall) && stall.StartedAtTicks == 3199,
            "The bounded ring must retain the newest records when older entries are overwritten.");
        MainThreadStallRecord[] diagnosticSnapshot = watchdog.SnapshotRecords();
        Check(diagnosticSnapshot.Length == 2
            && diagnosticSnapshot[0].RecoveredAtTicks <= diagnosticSnapshot[1].RecoveredAtTicks
            && diagnosticSnapshot[1].RecoveredAtTicks == 3299,
            "The diagnostic snapshot must retain the latest bounded records in chronological order.");
        Check(watchdog.DroppedRecords == 1,
            "The fixed-capacity ring must count records overwritten before reporting.");

        while (watchdog.TryReadNextRecord(out _))
        {
        }
        watchdog.Dispose();
        timestamp += 1000;
        watchdog.SampleNow();
        watchdog.Pulse();
        Check(!watchdog.TryReadNextRecord(out _),
            "A disposed watchdog must stop detecting stalls.");
        CheckTimestampsAreSerialized();
        CheckGcContext();
        CheckUnavailableGcContext();
        CheckDisposeDoesNotWaitForSample();
        Console.WriteLine("Main-thread stall watchdog checks passed.");
    }

    private static void CheckGcContext()
    {
        long timestamp = 0;
        var counts = new ManagedGcCounts(10, 4, 1);
        int countReads = 0;
        using var watchdog = new MainThreadStallWatchdog(500, () => timestamp, 1000, false,
            captureCounts: () => { countReads++; return counts; });
        Check(countReads == 1, "Creation must capture a heartbeat baseline.");
        timestamp = 10;
        counts = new(12, 4, 1);
        watchdog.Pulse();
        timestamp = 59;
        watchdog.SampleNow();
        Check(countReads == 2, "Watchdog samples must not capture GC context.");
        timestamp = 60;
        counts = new(13, 5, 1);
        watchdog.SampleNow();
        timestamp = 100;
        counts = new(14, 5, 2);
        watchdog.SampleNow();
        Check(countReads == 2, "The worker must not capture GC counts even during a stall.");
        timestamp = 110;
        watchdog.Pulse();
        Check(watchdog.TryReadNextRecord(out MainThreadStallRecord stall), "Recovery must queue GC context.");
        Check(stall.StartedAtTicks == 10 && stall.BaselineCounts == new ManagedGcCounts(12, 4, 1)
            && stall.RecoveryCounts == new ManagedGcCounts(14, 5, 2),
            "The baseline and recovery must belong to the same heartbeat interval.");
        string report = MainThreadStallWatchdog.FormatGcContext(stall);
        Check(report.Contains("collections from heartbeat baseline to recovery gen0 2, gen1 1, gen2 1")
            && report.Contains("baseline [gen0 12, gen1 4, gen2 1]")
            && report.Contains("recovery [gen0 14, gen1 5, gen2 2]")
            && report.Contains("correlation only, not attribution") && report.Contains("Unity IL2CPP"),
            "The report must include counts and interval deltas without attributing the stall.");

        timestamp = 170;
        counts = new(15, 5, 2);
        watchdog.Pulse();
        Check(watchdog.TryReadNextRecord(out stall)
            && stall.BaselineCounts == new ManagedGcCounts(14, 5, 2)
            && stall.RecoveryCounts == new ManagedGcCounts(15, 5, 2),
            "A stall missed by the worker must use the previous recovery as its baseline.");
        int priorCounts = countReads;
        watchdog.Dispose();
        timestamp = 1000;
        watchdog.Pulse();
        watchdog.SampleNow();
        Check(countReads == priorCounts && !watchdog.TryReadNextRecord(out _),
            "A disabled watchdog must perform no further captures.");
    }

    private static void CheckDisposeDoesNotWaitForSample()
    {
        using var sampleInsideClock = new ManualResetEventSlim();
        using var releaseSample = new ManualResetEventSlim();
        using var disposed = new ManualResetEventSlim();
        int calls = 0;
        using var watchdog = new MainThreadStallWatchdog(500, () =>
        {
            if (Interlocked.Increment(ref calls) == 2)
            {
                sampleInsideClock.Set();
                releaseSample.Wait();
            }
            return 0;
        }, 1000, false);
        var sample = new Thread(watchdog.SampleNow) { IsBackground = true };
        var dispose = new Thread(() => { watchdog.Dispose(); disposed.Set(); }) { IsBackground = true };
        bool disposeStarted = false;
        sample.Start();
        try
        {
            Check(sampleInsideClock.Wait(2000), "The sample must hold the watchdog lock.");
            dispose.Start();
            disposeStarted = true;
            Check(disposed.Wait(2000), "Dispose must not wait for an in-flight sample or its lock.");
        }
        finally
        {
            releaseSample.Set();
            sample.Join(2000);
            if (disposeStarted)
                dispose.Join(2000);
        }
    }

    private static void CheckUnavailableGcContext()
    {
        long timestamp = 0;
        int reads = 0;
        using var watchdog = new MainThreadStallWatchdog(500, () => timestamp, 1000, false,
            captureCounts: () => ++reads == 1 ? throw new InvalidOperationException() : new(2, 1, 0));
        timestamp = 50;
        watchdog.SampleNow();
        timestamp = 100;
        watchdog.Pulse();
        Check(watchdog.TryReadNextRecord(out MainThreadStallRecord stall),
            "Unavailable GC metrics must not prevent a stall record.");
        string report = MainThreadStallWatchdog.FormatGcContext(stall);
        Check(report.Contains("gen0 unavailable") && report.Contains("baseline [gen0 unavailable"),
            "Unavailable captures must be explicitly labeled.");
        Check(ManagedGcCounts.Delta(new(int.MaxValue, 4, null), new(0, 3, 5))
            == "gen0 unavailable, gen1 unavailable, gen2 unavailable",
            "Counter resets, overflow and missing readings must not produce misleading deltas.");
    }

    private static void CheckTimestampsAreSerialized()
    {
        using var pulseInsideClock = new ManualResetEventSlim();
        using var releasePulse = new ManualResetEventSlim();
        using var sampleStarted = new ManualResetEventSlim();
        using var sampleInsideClock = new ManualResetEventSlim();
        int calls = 0;
        using var watchdog = new MainThreadStallWatchdog(500, () =>
        {
            int call = Interlocked.Increment(ref calls);
            if (call == 2)
            {
                pulseInsideClock.Set();
                releasePulse.Wait();
                return 100;
            }
            if (call == 3)
            {
                sampleInsideClock.Set();
                return 600;
            }
            return 0;
        }, frequency: 1000, startWorker: false);

        var pulse = new Thread(watchdog.Pulse) { IsBackground = true };
        var sample = new Thread(() =>
        {
            sampleStarted.Set();
            watchdog.SampleNow();
        }) { IsBackground = true };
        bool sampleEnteredBeforePulseCompleted;
        bool sampleWasStarted = false;
        pulse.Start();
        try
        {
            Check(pulseInsideClock.Wait(2000), "Pulse must reach its timestamp read.");
            sample.Start();
            sampleWasStarted = true;
            Check(sampleStarted.Wait(2000), "The concurrent sample must start.");
            sampleEnteredBeforePulseCompleted = sampleInsideClock.Wait(100);
        }
        finally
        {
            releasePulse.Set();
            pulse.Join(2000);
            if (sampleWasStarted)
                sample.Join(2000);
        }

        Check(!sampleEnteredBeforePulseCompleted,
            "Timestamp reads and heartbeat updates must be serialized to avoid mismatched thresholds.");
        Check(watchdog.TryReadNextRecord(out MainThreadStallRecord stall)
            && stall.DurationTicks == 100
            && stall.ThresholdsReached == (MainThreadStallThresholds.Ms50 | MainThreadStallThresholds.Ms100),
            "A concurrent later sample must not add thresholds beyond a recovered stall's duration.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
