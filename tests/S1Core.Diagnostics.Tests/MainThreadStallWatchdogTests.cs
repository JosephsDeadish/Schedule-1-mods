using CompatibilityHelper;

internal static class MainThreadStallWatchdogTests
{
    internal static void Run()
    {
        long timestamp = 0;
        using var watchdog = new MainThreadStallWatchdog(
            500, () => timestamp, frequency: 1000, startWorker: false);

        timestamp = 499;
        Check(!watchdog.TryDetectStall() && !watchdog.TryTakeStall(out _),
            "The watchdog must not report before the threshold.");
        timestamp = 500;
        Check(watchdog.TryDetectStall(), "The watchdog must detect the threshold.");
        Check(!watchdog.TryDetectStall(),
            "A single missing heartbeat must only be reported once.");
        Check(watchdog.TryTakeStall(out double elapsed) && elapsed == 500,
            "The watchdog must preserve the detected interval for deferred reporting.");
        Check(!watchdog.TryTakeStall(out _),
            "A detected stall must only be consumed once.");

        timestamp = 1200;
        watchdog.Pulse();
        Check(!watchdog.TryDetectStall(),
            "A new heartbeat must begin a fresh monitoring interval.");
        timestamp = 1699;
        Check(!watchdog.TryDetectStall(), "The next interval must honor its threshold.");
        timestamp = 1700;
        Check(watchdog.TryDetectStall() && watchdog.TryTakeStall(out elapsed) && elapsed == 500,
            "The watchdog must detect a second stall after a recovered heartbeat.");

        watchdog.Dispose();
        timestamp += 1000;
        Check(!watchdog.TryDetectStall(),
            "A disposed watchdog must stop detecting stalls.");
        Console.WriteLine("Main-thread stall watchdog checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
