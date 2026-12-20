using CompatibilityHelper;

internal static class OnUpdateProfilerTests
{
    internal static void Run()
    {
        int calls = 0;
        int allocationReads = 0;
        long timestamp = 0;
        long allocatedBytes = 0;
        bool fail = false;
        var profiler = new OnUpdateProfiler(() =>
        {
            calls++;
            if (fail)
                throw new InvalidOperationException("clock failed");
            return timestamp;
        }, 1000, () =>
        {
            allocationReads++;
            return allocatedBytes;
        });

        Check(!profiler.Begin(false, out _) && calls == 0 && allocationReads == 0,
            "Disabled profiling must not read the clock or allocation counter.");
        Check(profiler.Begin(true, out long start), "Profiling should start.");
        timestamp = 10;
        allocatedBytes = 24;
        profiler.End(start);
        timestamp = 15;
        allocatedBytes = 36;
        Check(profiler.Begin(true, out start), "Profiling should continue.");
        timestamp = 40;
        allocatedBytes = 100;
        profiler.End(start);
        Check(profiler.Count == 2 && profiler.TotalMilliseconds == 35
            && profiler.AverageMilliseconds == 17.5 && profiler.MaxMilliseconds == 25
            && profiler.TotalAllocatedBytes == 88 && profiler.AverageAllocatedBytes == 44
            && profiler.MaxAllocatedBytes == 64,
            "Profiling must aggregate elapsed time and per-invocation allocations.");

        profiler.Reset();
        Check(profiler.Count == 0 && profiler.TotalMilliseconds == 0
            && profiler.AverageMilliseconds == 0 && profiler.MaxMilliseconds == 0
            && profiler.TotalAllocatedBytes == 0 && profiler.AverageAllocatedBytes == 0
            && profiler.MaxAllocatedBytes == 0,
            "Reporting must reset all profiler statistics.");
        Check(profiler.Begin(true, out start), "Profiling must continue after reset.");
        profiler.End(start);
        Check(profiler.Count == 1 && profiler.TotalAllocatedBytes == 0,
            "Zero elapsed time and allocation must still count as an invocation.");
        int callsBeforeDisable = calls;
        int allocationReadsBeforeDisable = allocationReads;
        Check(!profiler.Begin(false, out _) && calls == callsBeforeDisable
            && allocationReads == allocationReadsBeforeDisable && profiler.Count == 0,
            "Disabling must clear samples without reading the clock or allocation counter.");
        Check(!profiler.Begin(false, out _) && calls == callsBeforeDisable
            && allocationReads == allocationReadsBeforeDisable,
            "Repeated disabled updates must not read the clock or allocation counter.");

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
