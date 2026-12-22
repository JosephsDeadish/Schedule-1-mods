using CompatibilityHelper;
using System.Diagnostics;

internal static class MainThreadWorkSchedulerTests
{
    internal static void Run()
    {
        long now = 0;
        var errors = new List<Exception>();
        var scheduler = new MainThreadWorkScheduler(errors.Add, () => now);
        var ran = new List<string>();
        scheduler.Submit("test", "low", "scene", ScheduledWorkPriority.Low,
            TimeSpan.FromSeconds(1), Record(ran, "low"));
        scheduler.Submit("test", "high", "scene", ScheduledWorkPriority.High,
            TimeSpan.FromSeconds(1), Record(ran, "high"));
        scheduler.Tick(TimeSpan.FromSeconds(1), 1, "scene", loading: false);
        Check(ran.SequenceEqual(new[] { "high" }), "High-priority work must run before lower-priority work.");

        now = Stopwatch.Frequency * 2L;
        scheduler.Tick(TimeSpan.FromSeconds(1), 1, "scene", loading: false);
        Check(ran[^1] == "low", "Work that reaches maximum latency must be promoted.");
        scheduler.Tick(TimeSpan.FromSeconds(1), 4, "scene", loading: false);
        Check(scheduler.Snapshot().Completed == 2, "Yielded work must eventually complete.");

        scheduler.Submit("test", "coalesce", "scene", ScheduledWorkPriority.Normal,
            TimeSpan.FromSeconds(1), Record(ran, "old"));
        scheduler.Submit("test", "coalesce", "scene", ScheduledWorkPriority.Normal,
            TimeSpan.FromSeconds(1), Record(ran, "new"));
        scheduler.Tick(TimeSpan.FromSeconds(1), 2, "scene", loading: false);
        Check(!ran.Contains("old") && ran.Contains("new"),
            "A duplicate request must replace the older queued work.");

        scheduler.Submit("test", "cancel", "scene", ScheduledWorkPriority.Normal,
            TimeSpan.FromSeconds(1), Record(ran, "cancelled"));
        Check(scheduler.Cancel("test", "cancel"), "Cancellation must find queued work.");
        scheduler.Submit("test", "scene-cancel", "old-scene", ScheduledWorkPriority.Normal,
            TimeSpan.FromSeconds(1), Record(ran, "old-scene"));
        Check(scheduler.CancelScene("old-scene") == 1, "Scene cleanup must cancel scene-owned work.");
        scheduler.Submit("test", "loading", "scene", ScheduledWorkPriority.Normal,
            TimeSpan.FromSeconds(1), Record(ran, "loading"));
        scheduler.Tick(TimeSpan.FromSeconds(1), 1, "scene", loading: true);
        Check(!ran.Contains("loading"), "Non-loading work must remain queued during loading.");
        scheduler.Tick(TimeSpan.FromSeconds(1), 2, "scene", loading: false);
        Check(ran.Contains("loading"), "Queued work must resume after loading.");

        scheduler.Submit("test", "throw", "scene", ScheduledWorkPriority.Normal,
            TimeSpan.FromSeconds(1), Throw());
        scheduler.Submit("test", "after-throw", "scene", ScheduledWorkPriority.Normal,
            TimeSpan.FromSeconds(1), Record(ran, "after-throw"));
        scheduler.Tick(TimeSpan.FromSeconds(1), 4, "scene", loading: false);
        Check(errors.Count == 1 && scheduler.Snapshot().Failed == 1 && ran.Contains("after-throw"),
            "Exceptions must be isolated so later scheduled work still runs.");
    }

    private static IEnumerator<object?> Record(List<string> ran, string value)
    {
        ran.Add(value);
        yield return null;
    }

    private static IEnumerator<object?> Throw()
    {
        if (Environment.TickCount >= 0)
            throw new InvalidOperationException("expected");
        yield return null;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
