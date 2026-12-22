using System.Diagnostics;

namespace CompatibilityHelper;

internal readonly record struct ManagedMemorySample(
    int? Gen0, int? Gen1, int? Gen2, long? HeapBytes, long? AllocatedBytes,
    long? WorkingSetBytes, long? PrivateBytes);

internal sealed class ManagedMemoryDiagnostics
{
    private readonly Func<ManagedMemorySample> capture;
    private ManagedMemorySample? baseline;

    internal ManagedMemoryDiagnostics() : this(Capture) { }
    internal ManagedMemoryDiagnostics(Func<ManagedMemorySample> capture) => this.capture = capture;

    internal void Update(bool enabled)
    {
        if (!enabled)
            baseline = null;
        else if (!baseline.HasValue)
            baseline = CaptureSafely();
    }

    internal string? Report(bool enabled)
    {
        if (!enabled)
        {
            Update(false);
            return null;
        }

        Update(true);
        ManagedMemorySample current = CaptureSafely();
        ManagedMemorySample previous = baseline!.Value;
        baseline = current;
        return $"Managed .NET GC/process memory (since enabled or previous report): " +
            $"collections gen0 {CounterDelta(previous.Gen0, current.Gen0)}, gen1 {CounterDelta(previous.Gen1, current.Gen1)}, gen2 {CounterDelta(previous.Gen2, current.Gen2)}; " +
            $".NET managed heap estimate {Bytes(current.HeapBytes)} (change {Change(previous.HeapBytes, current.HeapBytes)}); " +
            $"approximate .NET allocated bytes {CounterDelta(previous.AllocatedBytes, current.AllocatedBytes)}; " +
            $"process working set {Bytes(current.WorkingSetBytes)} (change {Change(previous.WorkingSetBytes, current.WorkingSetBytes)}), " +
            $"private memory {Bytes(current.PrivateBytes)} (change {Change(previous.PrivateBytes, current.PrivateBytes)}). " +
            ".NET GC values do not measure Unity IL2CPP's heap or GC; process memory includes managed and native memory but is not a breakdown. These observations do not identify causes, per-mod costs, or GC pause duration.";
    }

    private ManagedMemorySample CaptureSafely()
    {
        try { return capture(); }
        catch { return default; }
    }

    private static ManagedMemorySample Capture()
    {
        long? workingSet = null;
        long? privateBytes = null;
        try
        {
            using Process process = Process.GetCurrentProcess();
            workingSet = Read(() => process.WorkingSet64);
            privateBytes = Read(() => process.PrivateMemorySize64);
        }
        catch { }

        return new ManagedMemorySample(
            Read(() => GC.CollectionCount(0)), Read(() => GC.CollectionCount(1)),
            Read(() => GC.CollectionCount(2)), Read(() => GC.GetTotalMemory(false)),
            Read(() => GC.GetTotalAllocatedBytes(false)), workingSet, privateBytes);
    }

    private static T? Read<T>(Func<T> read) where T : struct
    {
        try { return read(); }
        catch { return null; }
    }

    private static string Bytes(long? value) => value.HasValue ? $"{value.Value} bytes" : "unavailable";
    private static string Change(long? before, long? after) =>
        before.HasValue && after.HasValue ? $"{after.Value - before.Value:+0;-0;0} bytes" : "unavailable";
    private static string CounterDelta(long? before, long? after) =>
        before.HasValue && after.HasValue && after.Value >= before.Value
            ? (after.Value - before.Value).ToString() : "unavailable";
}
