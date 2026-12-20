namespace CompatibilityHelper;

public sealed class ControllerActionRegistry
{
    private readonly object sync = new();
    private readonly Dictionary<RegistrationKey, Entry> entries = new();
    private Action<string>? warningLogger;
    private string? activeContext;

    public static ControllerActionRegistry Shared { get; } = new();

    public IDisposable Register(
        string owner,
        string context,
        string action,
        Func<bool> isPressed,
        Action invoke)
    {
        if (string.IsNullOrWhiteSpace(owner))
            throw new ArgumentException("An owner ID is required.", nameof(owner));
        if (string.IsNullOrWhiteSpace(context))
            throw new ArgumentException("A context ID is required.", nameof(context));
        if (string.IsNullOrWhiteSpace(action))
            throw new ArgumentException("An action ID is required.", nameof(action));
        ArgumentNullException.ThrowIfNull(isPressed);
        ArgumentNullException.ThrowIfNull(invoke);

        var key = new RegistrationKey(owner, context, action);
        var entry = new Entry(key, isPressed, invoke);
        bool added;
        Action<string>? duplicateLogger = null;
        lock (sync)
        {
            added = entries.TryAdd(key, entry);
            if (!added)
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
            activeContext = string.IsNullOrWhiteSpace(context) ? null : context;
    }

    internal void SetWarningLogger(Action<string> logger)
    {
        lock (sync)
            warningLogger = logger;
    }

    internal void Tick()
    {
        Entry[] activeEntries;
        string? context;
        lock (sync)
        {
            context = activeContext;
            if (context == null)
                return;
            activeEntries = entries.Values.Where(entry => entry.Key.Context == context).ToArray();
        }

        foreach (Entry entry in activeEntries)
        {
            lock (sync)
            {
                if (activeContext != context || entry.Faulted
                    || !entries.TryGetValue(entry.Key, out Entry? current)
                    || !ReferenceEquals(current, entry))
                    continue;
            }

            try
            {
                if (entry.IsPressed())
                    entry.Invoke();
            }
            catch (Exception ex)
            {
                Action<string>? logger;
                lock (sync)
                {
                    entry.Faulted = true;
                    logger = warningLogger;
                }
                logger?.Invoke(
                    $"Controller action {entry.Key.Owner}/{entry.Key.Context}/{entry.Key.Action} stopped after an error ({ex.GetType().Name}: {ex.Message}).");
            }
        }
    }

    private void Remove(Entry entry)
    {
        lock (sync)
        {
            if (entries.TryGetValue(entry.Key, out Entry? current) && ReferenceEquals(current, entry))
                entries.Remove(entry.Key);
        }
    }

    private readonly record struct RegistrationKey(string Owner, string Context, string Action);

    private sealed class Entry
    {
        internal Entry(RegistrationKey key, Func<bool> isPressed, Action invoke)
        {
            Key = key;
            IsPressed = isPressed;
            Invoke = invoke;
        }

        internal RegistrationKey Key { get; }
        internal Func<bool> IsPressed { get; }
        internal Action Invoke { get; }
        internal bool Faulted { get; set; }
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
