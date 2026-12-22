using System.Diagnostics;

namespace CompatibilityHelper;

public enum ControllerActionTrigger
{
    Press,
    Hold,
    Release,
    DoubleTap
}

public sealed class ControllerActionRegistry
{
    private readonly object sync = new();
    private readonly Dictionary<RegistrationKey, Entry> entries = new();
    private Action<string>? warningLogger;
    private Action<string>? activityReporter;
    private string? activeContext;
    private long contextGeneration;
    private Entry[] activeEntries = Array.Empty<Entry>();
    private long lastTickTimestamp;
    private double elapsedSeconds;

    public static ControllerActionRegistry Shared { get; } = new();
    public string? ActiveContext
    {
        get { lock (sync) return activeContext; }
    }

    public IDisposable Register(
        string owner,
        string context,
        string action,
        Func<bool> isPressed,
        Action invoke,
        ControllerActionTrigger trigger = ControllerActionTrigger.Press,
        double doubleTapWindowSeconds = 0.3)
    {
        if (string.IsNullOrWhiteSpace(owner))
            throw new ArgumentException("An owner ID is required.", nameof(owner));
        if (string.IsNullOrWhiteSpace(context))
            throw new ArgumentException("A context ID is required.", nameof(context));
        if (string.IsNullOrWhiteSpace(action))
            throw new ArgumentException("An action ID is required.", nameof(action));
        ArgumentNullException.ThrowIfNull(isPressed);
        ArgumentNullException.ThrowIfNull(invoke);
        if (!Enum.IsDefined(typeof(ControllerActionTrigger), trigger))
            throw new ArgumentOutOfRangeException(nameof(trigger));
        if (trigger == ControllerActionTrigger.DoubleTap
            && (double.IsNaN(doubleTapWindowSeconds) || double.IsInfinity(doubleTapWindowSeconds)
                || doubleTapWindowSeconds <= 0))
            throw new ArgumentOutOfRangeException(nameof(doubleTapWindowSeconds));

        var key = new RegistrationKey(owner, context, action);
        var entry = new Entry(key, isPressed, invoke, trigger, doubleTapWindowSeconds);
        bool added;
        Action<string>? duplicateLogger = null;
        lock (sync)
        {
            added = entries.TryAdd(key, entry);
            if (added)
                RefreshActiveEntries();
            else
                duplicateLogger = warningLogger;
        }

        if (!added)
        {
            duplicateLogger?.Invoke(
                $"Controller action registration ignored because {owner}/{context}/{action} is already registered.");
            return EmptyRegistration.Instance;
        }

        return new Registration(this, entry);
    }

    public void SetActiveContext(string? context)
    {
        lock (sync)
        {
            string? nextContext = string.IsNullOrWhiteSpace(context) ? null : context;
            if (activeContext == nextContext)
                return;

            activeContext = nextContext;
            contextGeneration++;
            foreach (Entry entry in entries.Values)
                entry.ResetInputState();
            RefreshActiveEntries();
        }
    }

    internal void ResetInputState()
    {
        lock (sync)
        {
            foreach (Entry entry in entries.Values)
                entry.ResetInputState();
            lastTickTimestamp = 0;
        }
    }

    internal void SetWarningLogger(Action<string> logger)
    {
        lock (sync)
            warningLogger = logger;
    }

    internal void SetActivityReporter(Action<string>? reporter)
    {
        lock (sync)
            activityReporter = reporter;
    }

    internal ControllerActionSummary[] GetDiagnosticSnapshot()
    {
        lock (sync)
            return entries.Values
                .Select(entry => new ControllerActionSummary(
                    entry.Key.Owner, entry.Key.Context, entry.Key.Action, entry.Trigger, entry.Faulted))
                .OrderBy(entry => entry.Owner, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.Context, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.Action, StringComparer.OrdinalIgnoreCase)
                .ToArray();
    }

    internal void Tick()
    {
        long now = Stopwatch.GetTimestamp();
        long previous = Interlocked.Exchange(ref lastTickTimestamp, now);
        float deltaTime = previous == 0
            ? 0f
            : (float)((now - previous) / (double)Stopwatch.Frequency);
        Tick(deltaTime);
    }

    internal readonly record struct ControllerActionSummary(
        string Owner,
        string Context,
        string Action,
        ControllerActionTrigger Trigger,
        bool Faulted);

    internal void Tick(float deltaTime)
    {
        Entry[] activeEntries;
        string? context;
        long generation;
        lock (sync)
        {
            if (!float.IsNaN(deltaTime) && !float.IsInfinity(deltaTime) && deltaTime > 0)
                elapsedSeconds += deltaTime;
            context = activeContext;
            if (context == null)
                return;
            generation = contextGeneration;
            activeEntries = this.activeEntries;
        }

        foreach (Entry entry in activeEntries)
        {
            Action<string>? reportActivity;
            lock (sync)
            {
                if (contextGeneration != generation || entry.Faulted
                    || !entries.TryGetValue(entry.Key, out Entry? current)
                    || !ReferenceEquals(current, entry))
                    continue;
                reportActivity = activityReporter;
            }

            try
            {
                ReportActivity(reportActivity, entry.InputActivity);
                bool isPressed = entry.IsPressed();
                bool invoke = false;
                lock (sync)
                {
                    if (contextGeneration != generation || entry.Faulted
                        || !entries.TryGetValue(entry.Key, out Entry? current)
                        || !ReferenceEquals(current, entry))
                        continue;

                    if (!entry.HasSampled)
                    {
                        entry.HasSampled = true;
                        entry.WasPressed = isPressed;
                        entry.ResetTap();
                        continue;
                    }

                    bool pressedThisTick = isPressed && !entry.WasPressed;
                    bool releasedThisTick = !isPressed && entry.WasPressed;
                    entry.WasPressed = isPressed;

                    switch (entry.Trigger)
                    {
                        case ControllerActionTrigger.Press:
                            invoke = pressedThisTick;
                            break;
                        case ControllerActionTrigger.Hold:
                            invoke = isPressed;
                            break;
                        case ControllerActionTrigger.Release:
                            invoke = releasedThisTick;
                            break;
                        case ControllerActionTrigger.DoubleTap:
                            if (entry.TapPending
                                && elapsedSeconds - entry.LastTapAt > entry.DoubleTapWindowSeconds)
                                entry.ResetTap();
                            if (pressedThisTick)
                            {
                                invoke = entry.TapPending;
                                if (invoke)
                                    entry.ResetTap();
                                else
                                {
                                    entry.TapPending = true;
                                    entry.LastTapAt = elapsedSeconds;
                                }
                            }
                            break;
                    }
                }

                if (invoke)
                {
                    ReportActivity(reportActivity, entry.CallbackActivity);
                    entry.Invoke();
                }
            }
            catch (Exception ex)
            {
                Action<string>? logger;
                lock (sync)
                {
                    entry.Faulted = true;
                    logger = warningLogger;
                }
                try
                {
                    logger?.Invoke(
                        $"Controller action {entry.Key.Owner}/{entry.Key.Context}/{entry.Key.Action} stopped after an error ({ex.GetType().Name}: {ex.Message}).");
                }
                catch { }
            }
        }
    }

    private static void ReportActivity(Action<string>? reporter, string activity)
    {
        try { reporter?.Invoke(activity); }
        catch { }
    }

    private void Remove(Entry entry)
    {
        lock (sync)
        {
            if (entries.TryGetValue(entry.Key, out Entry? current) && ReferenceEquals(current, entry))
            {
                entries.Remove(entry.Key);
                RefreshActiveEntries();
            }
        }
    }

    private void RefreshActiveEntries()
    {
        activeEntries = activeContext == null
            ? Array.Empty<Entry>()
            : entries.Values.Where(entry => entry.Key.Context == activeContext).ToArray();
    }

    private readonly record struct RegistrationKey(string Owner, string Context, string Action);

    private sealed class Entry
    {
        internal Entry(
            RegistrationKey key,
            Func<bool> isPressed,
            Action invoke,
            ControllerActionTrigger trigger,
            double doubleTapWindowSeconds)
        {
            Key = key;
            IsPressed = isPressed;
            Invoke = invoke;
            Trigger = trigger;
            DoubleTapWindowSeconds = doubleTapWindowSeconds;
            InputActivity = $"S1CORE controller input poll: {key.Owner}/{key.Context}/{key.Action}";
            CallbackActivity = $"S1CORE controller callback: {key.Owner}/{key.Context}/{key.Action}";
        }

        internal RegistrationKey Key { get; }
        internal Func<bool> IsPressed { get; }
        internal Action Invoke { get; }
        internal ControllerActionTrigger Trigger { get; }
        internal double DoubleTapWindowSeconds { get; }
        internal string InputActivity { get; }
        internal string CallbackActivity { get; }
        internal bool HasSampled { get; set; }
        internal bool WasPressed { get; set; }
        internal bool TapPending { get; set; }
        internal double LastTapAt { get; set; }
        internal bool Faulted { get; set; }

        internal void ResetTap()
        {
            TapPending = false;
            LastTapAt = 0;
        }

        internal void ResetInputState()
        {
            HasSampled = false;
            WasPressed = false;
            ResetTap();
        }
    }

    private sealed class Registration : IDisposable
    {
        private ControllerActionRegistry? owner;
        private readonly Entry entry;

        internal Registration(ControllerActionRegistry registry, Entry entry)
        {
            owner = registry;
            this.entry = entry;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref owner, null)?.Remove(entry);
        }
    }

    private sealed class EmptyRegistration : IDisposable
    {
        internal static readonly EmptyRegistration Instance = new();
        public void Dispose() { }
    }
}
