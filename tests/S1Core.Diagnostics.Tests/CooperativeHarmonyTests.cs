using CompatibilityHelper;

internal static class CooperativeHarmonyTests
{
public static void Run()
{
static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

var errors = new List<Exception>();
var executor = new CooperativeWorkExecutor(3, TimeSpan.FromDays(1), errors.Add);
var output = new List<int>();
bool disposed = false;
IEnumerable<object?> Emit()
{
    try
    {
        for (int i = 0; i < 10; i++)
        {
            output.Add(i);
            yield return null;
        }
    }
    finally { disposed = true; }
}

Check(executor.TryStart(Emit().GetEnumerator()), "First scan should start.");
executor.Tick();
Check(output.SequenceEqual(new[] { 0, 1, 2 }), "Each tick must cap work and output.");
bool rejectedDisposed = false;
IEnumerable<object?> Rejected()
{
    try { yield return null; }
    finally { rejectedDisposed = true; }
}
var rejected = Rejected().GetEnumerator();
rejected.MoveNext();
Check(!executor.TryStart(rejected) && rejectedDisposed, "A concurrent request must be rejected and disposed.");
executor.Tick();
Check(output.Count == 6, "A later tick must resume incremental output.");
executor.Cancel();
Check(disposed && output.Count == 6, "Cancellation must dispose the active scan without further output.");
executor.Tick();
Check(output.Count == 6, "Cancelled work must not resume.");

var counts = new DuplicatePatchCounter<(string Owner, string Method)>();
foreach (var entry in new[] { ("a", "p"), ("a", "p"), ("b", "p"), ("a", "q") })
    counts.Add(entry);
var duplicates = counts.Groups.Where(pair => pair.Value > 1).ToArray();
Check(duplicates.Length == 1 && duplicates[0].Key == ("a", "p") && duplicates[0].Value == 2,
    "Duplicate registrations must group by owner and patch, not count unrelated registrations.");

bool failedDisposed = false;
IEnumerable<object?> Failing()
{
    try
    {
        yield return null;
        throw new InvalidOperationException("scan failed");
    }
    finally { failedDisposed = true; }
}
Check(executor.TryStart(Failing().GetEnumerator()), "A scan should start after cancellation.");
executor.Tick();
Check(failedDisposed && errors.Count == 1 && errors[0].Message == "scan failed",
    "An exception must report failure and dispose the scan.");
Check(executor.TryStart(Emit().GetEnumerator()), "A failed scan must not block later requests.");
executor.Cancel();

IEnumerable<object?> CancelDuringStep()
{
    try
    {
        executor.Cancel();
        yield return null;
        throw new InvalidOperationException("Cancelled work continued.");
    }
    finally { disposed = true; }
}
disposed = false;
Check(executor.TryStart(CancelDuringStep().GetEnumerator()), "Reentrant cancellation scan should start.");
executor.Tick();
Check(disposed && errors.Count == 1, "Cancellation during a step must dispose after the step returns.");

long clock = 0;
var timed = new CooperativeWorkExecutor(100, TimeSpan.FromSeconds(1), errors.Add, () => clock);
int timedSteps = 0;
IEnumerable<object?> SlowSteps()
{
    while (true)
    {
        timedSteps++;
        clock += System.Diagnostics.Stopwatch.Frequency * 2;
        yield return null;
    }
}
Check(timed.TryStart(SlowSteps().GetEnumerator()), "Timed scan should start.");
timed.Tick();
Check(timedSteps == 1, "A single expensive step may overrun the budget but must stop further work.");
timed.Cancel();

var cleanupErrors = new List<Exception>();
var cleanup = new CooperativeWorkExecutor(1, TimeSpan.FromDays(1), ex =>
{
    cleanupErrors.Add(ex);
    throw new InvalidOperationException("reporting failed");
});
Check(cleanup.TryStart(new ThrowingDispose()), "Cleanup test should start.");
cleanup.Cancel();
Check(cleanupErrors.Count == 1 && cleanupErrors[0].Message == "dispose failed",
    "Disposal errors must be reported without allowing reporting errors to escape.");
Check(cleanup.TryStart(Emit().GetEnumerator()), "Disposal failures must not block later scans.");
cleanup.Cancel();
Console.WriteLine("Cooperative Harmony diagnostics checks passed.");
}

private sealed class ThrowingDispose : IEnumerator<object?>
{
    public object? Current => null;
    object? System.Collections.IEnumerator.Current => Current;
    public bool MoveNext() => true;
    public void Reset() => throw new NotSupportedException();
    public void Dispose() => throw new InvalidOperationException("dispose failed");
}
}
