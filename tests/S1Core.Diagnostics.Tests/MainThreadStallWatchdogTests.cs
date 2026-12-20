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
        Console.WriteLine("Main-thread stall watchdog checks passed.");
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
