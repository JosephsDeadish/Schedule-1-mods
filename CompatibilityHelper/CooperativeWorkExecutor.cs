using System.Diagnostics;

namespace CompatibilityHelper;

// Main-thread only. Each MoveNext is one indivisible unit of cooperative work.
internal sealed class CooperativeWorkExecutor
{
    private readonly int maxSteps;
    private readonly long maxTicks;
    private readonly Action<Exception> reportError;
    private readonly Func<long> timestamp;
    private IEnumerator<object?>? work;
    private bool advancing;
    private bool cancelRequested;

    internal CooperativeWorkExecutor(int maxSteps, TimeSpan budget, Action<Exception> reportError,
        Func<long>? timestamp = null)
    {
        if (maxSteps <= 0 || budget <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maxSteps));
        this.maxSteps = maxSteps;
        maxTicks = Math.Max(1, (long)(budget.TotalSeconds * Stopwatch.Frequency));
        this.reportError = reportError;
        this.timestamp = timestamp ?? Stopwatch.GetTimestamp;
    }

    internal bool TryStart(IEnumerator<object?> next)
    {
        if (work != null || advancing)
        {
            try { next.Dispose(); }
            catch (Exception ex) { Report(ex); }
            return false;
        }

        work = next;
        return true;
    }

    internal void Tick()
    {
        if (work == null || advancing)
            return;

        advancing = true;
        try
        {
            long start = timestamp();
            for (int i = 0; i < maxSteps && work != null; i++)
            {
                bool more = work.MoveNext();
                if (!more || cancelRequested)
                {
                    Finish();
                    break;
                }
                if (timestamp() - start >= maxTicks)
                    break;
            }
        }
        catch (Exception ex)
        {
            Report(ex);
            Finish();
        }
        finally
        {
            advancing = false;
        }
    }

    internal void Cancel()
    {
        if (advancing)
            cancelRequested = true;
        else
            Finish();
    }

    private void Finish()
    {
        var previous = work;
        work = null;
        cancelRequested = false;
        if (previous == null)
            return;
        try { previous.Dispose(); }
        catch (Exception ex) { Report(ex); }
    }

    private void Report(Exception ex)
    {
        try { reportError(ex); }
        catch { /* Reporting must not prevent cleanup. */ }
    }
}

internal sealed class DuplicatePatchCounter<TKey> where TKey : notnull
{
    private readonly Dictionary<TKey, int> counts = new();

    internal void Add(TKey key)
    {
        counts.TryGetValue(key, out int count);
        counts[key] = count + 1;
    }

    internal IEnumerable<KeyValuePair<TKey, int>> Groups => counts;
}
