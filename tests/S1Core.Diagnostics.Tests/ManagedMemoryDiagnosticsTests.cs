using CompatibilityHelper;

internal static class ManagedMemoryDiagnosticsTests
{
    internal static void Run()
    {
        int captures = 0;
        var sample = new ManagedMemorySample(1, 2, 3, 100, 1000, 500, 300);
        var diagnostic = new ManagedMemoryDiagnostics(() => { captures++; return sample; });
        diagnostic.Update(false);
        Check(diagnostic.Report(false) == null && captures == 0, "Disabled diagnostics must not sample.");

        diagnostic.Update(true);
        diagnostic.Update(true);
        Check(captures == 1, "The baseline must be sampled only once when enabled.");
        sample = new ManagedMemorySample(4, 3, 3, 80, 1200, 550, 290);
        string report = diagnostic.Report(true)!;
        Check(report.Contains("gen0 3, gen1 1, gen2 0")
            && report.Contains("heap estimate 80 bytes (change -20 bytes)")
            && report.Contains("approximate .NET allocated bytes 200")
            && report.Contains("working set 550 bytes (change +50 bytes)")
            && report.Contains("private memory 290 bytes (change -10 bytes)"),
            "Report must describe deltas from the enable baseline.");
        Check(report.Contains("Unity IL2CPP") && report.Contains("do not identify causes"),
            "Report must state scope and attribution limitations.");

        sample = new ManagedMemorySample(5, 3, 3, 90, 1300, null, 300);
        report = diagnostic.Report(true)!;
        Check(report.Contains("gen0 1") && report.Contains("approximate .NET allocated bytes 100")
            && report.Contains("working set unavailable (change unavailable)"),
            "Reports must reset their baseline and handle unavailable readings.");

        diagnostic.Update(false);
        sample = new ManagedMemorySample(20, 20, 20, 100, 5000, 500, 500);
        diagnostic.Update(true);
        sample = new ManagedMemorySample(21, 20, 20, 100, 5100, 500, 500);
        Check(diagnostic.Report(true)!.Contains("gen0 1"),
            "Re-enabling must discard the previous baseline.");

        var errors = new ManagedMemoryDiagnostics(() => throw new InvalidOperationException());
        Check(errors.Report(true)!.Contains("unavailable"), "Capture errors must not escape reporting.");
        var reset = new ManagedMemoryDiagnostics(() => sample);
        reset.Update(true);
        sample = new ManagedMemorySample(0, 0, 0, 0, 0, 0, 0);
        Check(reset.Report(true)!.Contains("gen0 unavailable"), "Decreasing counters must not report negative collections.");

        var real = new ManagedMemoryDiagnostics();
        real.Update(true);
        Check(real.Report(true)!.Contains(".NET managed heap estimate"), "Runtime capture must produce a report.");
        Console.WriteLine("Managed memory diagnostics checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
