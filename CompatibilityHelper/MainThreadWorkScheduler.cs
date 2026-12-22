using System.Diagnostics;

namespace CompatibilityHelper;

internal enum ScheduledWorkPriority
{
    Critical,
    High,
    Normal,
    Low
}

internal readonly record struct WorkSchedulerSnapshot(
    long Submitted,
    long Coalesced,
    long Cancelled,
    long Completed,
    long Failed,
    long SceneCancelled,
    int Pending,
    double LastTickMilliseconds,
    double MaxTickMilliseconds);

internal sealed class MainThreadWorkScheduler
{
    private readonly object sync = new();
    private readonly List<WorkItem>[] priorityQueues =
        Enum.GetValues<ScheduledWorkPriority>().Select(_ => new List<WorkItem>()).ToArray();
    private readonly HashSet<WorkItem> running = new();
    private readonly Dictionary<(string Owner, string Key), WorkItem> coalesced = new();
    private readonly Action<Exception> reportError;
    private readonly Func<long> timestamp;
    private long nextSequence;
    private long submitted;
    private long coalescedCount;
    private long cancelled;
    private long completed;
    private long failed;
    private long sceneCancelled;
    private int pendingCount;
    private double lastTickMilliseconds;
    private double maxTickMilliseconds;

    internal MainThreadWorkScheduler(Action<Exception> reportError, Func<long>? timestamp = null)
    {
        this.reportError = reportError;
        this.timestamp = timestamp ?? Stopwatch.GetTimestamp;
    }

    internal bool Submit(
        string owner,
        string key,
        string scene,
        ScheduledWorkPriority priority,
        TimeSpan maximumLatency,
        IEnumerator<object?> work,
        bool runDuringLoading = false)
    {
        if (string.IsNullOrWhiteSpace(owner))
            throw new ArgumentException("Owner must be provided.", nameof(owner));
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Key must be provided.", nameof(key));
        if (string.IsNullOrWhiteSpace(scene))
            throw new ArgumentException("Scene must be provided.", nameof(scene));
        ArgumentNullException.ThrowIfNull(work);
        if (maximumLatency <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maximumLatency));

        lock (sync)
        {
            var requestKey = (owner, key);
            if (coalesced.TryGetValue(requestKey, out WorkItem? previous))
            {
                RemoveQueued(previous);
                if (!previous.IsRunning)
                    Dispose(previous.Work);
                coalescedCount++;
            }

            var item = new WorkItem(owner, key, scene, priority, maximumLatency,
                timestamp(), ++nextSequence, work, runDuringLoading);
            Enqueue(item);
            coalesced[requestKey] = item;
            submitted++;
            return true;
        }
    }

    internal bool Cancel(string owner, string key)
    {
        lock (sync)
        {
            if (!coalesced.Remove((owner, key), out WorkItem? item))
                return false;
            RemoveQueued(item);
            cancelled++;
            if (!item.IsRunning)
                Dispose(item.Work);
            return true;
        }
    }

    internal int CancelOwner(string owner)
    {
        lock (sync)
            return CancelWhere(item => item.Owner == owner, sceneOnly: false);
    }

    internal int CancelScene(string scene)
    {
        lock (sync)
            return CancelWhere(item => item.Scene == scene, sceneOnly: true);
    }

    internal void Tick(
        TimeSpan budget,
        int maximumSteps,
        string currentScene,
        bool loading)
    {
        if (budget <= TimeSpan.Zero || maximumSteps <= 0)
            throw new ArgumentOutOfRangeException(nameof(budget));

        long start = Stopwatch.GetTimestamp();
        long budgetTicks = Math.Max(1, (long)(budget.TotalSeconds * Stopwatch.Frequency));
        int steps = 0;
        while (steps < maximumSteps && Stopwatch.GetTimestamp() - start < budgetTicks)
        {
            WorkItem? item;
            lock (sync)
            {
                item = TakeNext(currentScene, loading);
                if (item == null)
                    break;
                item.IsRunning = true;
                running.Add(item);
            }

            steps++;
            bool more;
            try
            {
                more = item.Work.MoveNext();
                lock (sync)
                {
                    item.IsRunning = false;
                    running.Remove(item);
                    if (!coalesced.TryGetValue((item.Owner, item.Key), out WorkItem? current)
                        || !ReferenceEquals(current, item))
                    {
                        Dispose(item.Work);
                    }
                    else if (!more)
                    {
                        RemoveCurrent(item);
                        completed++;
                        Dispose(item.Work);
                    }
                    else
                    {
                        Enqueue(item);
                    }
                }
            }
            catch (Exception ex)
            {
                lock (sync)
                {
                    item.IsRunning = false;
                    running.Remove(item);
                    RemoveCurrent(item);
                    failed++;
                }
                Report(ex);
                Dispose(item.Work);
            }
        }

        double elapsed = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
        lock (sync)
        {
            lastTickMilliseconds = elapsed;
            maxTickMilliseconds = Math.Max(maxTickMilliseconds, elapsed);
        }
    }

    internal WorkSchedulerSnapshot Snapshot()
    {
        lock (sync)
            return new WorkSchedulerSnapshot(submitted, coalescedCount, cancelled,
                completed, failed, sceneCancelled, pendingCount, lastTickMilliseconds,
                maxTickMilliseconds);
    }

    private WorkItem? TakeNext(string currentScene, bool loading)
    {
        long now = timestamp();
        WorkItem? selected = null;
        int selectedScore = int.MaxValue;
        foreach (List<WorkItem> priorityQueue in priorityQueues)
        foreach (WorkItem item in priorityQueue)
        {
            if (item.Scene != currentScene || loading && !item.RunDuringLoading)
                continue;

            long age = now - item.EnqueuedAt;
            if (age >= item.MaximumLatencyTicks)
            {
                selected = item;
                break;
            }

            int agePromotions = (int)(age / Math.Max(1, Stopwatch.Frequency));
            int score = Math.Max(0, (int)item.Priority - agePromotions);
            if (selected == null || score < selectedScore
                || score == selectedScore && item.Sequence < selected.Sequence)
            {
                selected = item;
                selectedScore = score;
            }
        }

        if (selected != null)
            RemoveQueued(selected);
        return selected;
    }

    private int CancelWhere(Func<WorkItem, bool> predicate, bool sceneOnly)
    {
        WorkItem[] matches = priorityQueues.SelectMany(priorityQueue => priorityQueue)
            .Concat(running).Where(predicate).Distinct().ToArray();
        foreach (WorkItem item in matches)
        {
            RemoveQueued(item);
            coalesced.Remove((item.Owner, item.Key));
            if (!item.IsRunning)
                Dispose(item.Work);
        }
        if (sceneOnly)
            sceneCancelled += matches.Length;
        else
            cancelled += matches.Length;
        return matches.Length;
    }

    private void Enqueue(WorkItem item)
    {
        priorityQueues[(int)item.Priority].Add(item);
        pendingCount++;
    }

    private bool RemoveQueued(WorkItem item)
    {
        bool removed = priorityQueues[(int)item.Priority].Remove(item);
        if (removed)
            pendingCount--;
        return removed;
    }

    private void RemoveCurrent(WorkItem item)
    {
        RemoveQueued(item);
        if (coalesced.TryGetValue((item.Owner, item.Key), out WorkItem? current)
            && ReferenceEquals(current, item))
            coalesced.Remove((item.Owner, item.Key));
    }

    private void Dispose(IEnumerator<object?> work)
    {
        try { work.Dispose(); }
        catch (Exception ex) { Report(ex); }
    }

    private void Report(Exception exception)
    {
        try { reportError(exception); }
        catch { }
    }

    private sealed class WorkItem
    {
        internal WorkItem(string owner, string key, string scene, ScheduledWorkPriority priority,
            TimeSpan maximumLatency, long enqueuedAt, long sequence, IEnumerator<object?> work,
            bool runDuringLoading)
        {
            Owner = owner;
            Key = key;
            Scene = scene;
            Priority = priority;
            MaximumLatencyTicks = Math.Max(1, (long)(maximumLatency.TotalSeconds * Stopwatch.Frequency));
            EnqueuedAt = enqueuedAt;
            Sequence = sequence;
            Work = work;
            RunDuringLoading = runDuringLoading;
        }

        internal string Owner { get; }
        internal string Key { get; }
        internal string Scene { get; }
        internal ScheduledWorkPriority Priority { get; }
        internal long MaximumLatencyTicks { get; }
        internal long EnqueuedAt { get; }
        internal long Sequence { get; }
        internal IEnumerator<object?> Work { get; }
        internal bool RunDuringLoading { get; }
        internal bool IsRunning { get; set; }
    }
}
