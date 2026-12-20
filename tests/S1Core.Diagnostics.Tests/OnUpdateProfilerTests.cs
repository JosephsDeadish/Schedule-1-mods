using CompatibilityHelper;

internal static class OnUpdateProfilerTests
{
    internal static void Run()
    {
        int calls = 0;
        long timestamp = 0;
        bool fail = false;
        var profiler = new OnUpdateProfiler(() =>
        {
            calls++;
            if (fail)
                throw new InvalidOperationException("clock failed");
            return timestamp;
        }, 1000);

        Check(!profiler.Begin(false, out _) && calls == 0,
            "Disabled profiling must not read the clock.");
        Check(profiler.Begin(true, out long start), "Profiling should start.");
        timestamp = 10;
        profiler.End(start);
        timestamp = 15;
        Check(profiler.Begin(true, out start), "Profiling should continue.");
        timestamp = 40;
        profiler.End(start);
        Check(profiler.Count == 2 && profiler.TotalMilliseconds == 35
            && profiler.AverageMilliseconds == 17.5 && profiler.MaxMilliseconds == 25,
            "Profiling must aggregate count, total, average and maximum.");

        profiler.Reset();
        Check(profiler.Count == 0 && profiler.TotalMilliseconds == 0
            && profiler.AverageMilliseconds == 0 && profiler.MaxMilliseconds == 0,
            "Reporting must reset all profiler statistics.");
        Check(profiler.Begin(true, out start), "Profiling must continue after reset.");
        profiler.End(start);
        Check(profiler.Count == 1, "Zero elapsed time must still count as an invocation.");
        int callsBeforeDisable = calls;
        Check(!profiler.Begin(false, out _) && calls == callsBeforeDisable && profiler.Count == 0,
            "Disabling must clear samples without reading the clock.");
        Check(!profiler.Begin(false, out _) && calls == callsBeforeDisable,
            "Repeated disabled updates must not read the clock.");

        fail = true;
        Check(!profiler.Begin(true, out _) && profiler.Failed,
            "A start timing error must be contained.");
        int callsAfterFailure = calls;
        Check(!profiler.Begin(true, out _) && calls == callsAfterFailure,
            "A failed profiler must not keep reading the clock.");
        profiler.Begin(false, out _);
        fail = false;
        Check(profiler.Begin(true, out start) && !profiler.Failed,
            "Disabling and re-enabling must allow retry after a timing error.");
        fail = true;
        profiler.End(start);
        Check(profiler.Failed && profiler.Count == 0,
            "An end timing error must be contained without recording a sample.");
        profiler.Begin(false, out _);
        fail = false;
        Check(profiler.Begin(true, out start), "Profiling must restart after an end timing error.");
        timestamp--;
        profiler.End(start);
        Check(profiler.Failed && profiler.Count == 0,
            "A backwards timestamp must not produce an invalid sample.");
        Console.WriteLine("S1CORE OnUpdate profiler checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
