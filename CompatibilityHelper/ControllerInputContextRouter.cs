namespace CompatibilityHelper;

public sealed class ControllerInputContextRouter
{
    private readonly List<ContextFrame> overrides = new();
    private long nextId;
    private string baseContext = "gameplay";

    public static ControllerInputContextRouter Shared { get; } = new();

    public string ActiveContext => overrides.Count == 0 ? baseContext : overrides[^1].Context;

    public bool SuppressesNativeGameplayInput
        => NativeInputRoutingPolicy.SuppressesGameplayInput(ActiveContext);

    public bool TryGetOwnedContextTransition(string? previousContext, out bool suppressNativeGameplayInput)
    {
        bool previous = NativeInputRoutingPolicy.SuppressesGameplayInput(previousContext);
        suppressNativeGameplayInput = SuppressesNativeGameplayInput;
        return previous != suppressNativeGameplayInput;
    }

    public void SetBaseContext(string context)
    {
        if (string.IsNullOrWhiteSpace(context))
            throw new ArgumentException("An input context is required.", nameof(context));
        baseContext = context;
    }

    public IDisposable Push(string context)
    {
        if (string.IsNullOrWhiteSpace(context))
            throw new ArgumentException("An input context is required.", nameof(context));
        var frame = new ContextFrame(++nextId, context);
        overrides.Add(frame);
        return new Scope(this, frame.Id);
    }

    public void Reset(string context = "gameplay")
    {
        SetBaseContext(context);
        overrides.Clear();
        nextId++;
    }

    private void Pop(long id)
    {
        int index = overrides.FindLastIndex(frame => frame.Id == id);
        if (index >= 0)
            overrides.RemoveAt(index);
    }

    private readonly record struct ContextFrame(long Id, string Context);

    private sealed class Scope : IDisposable
    {
        private ControllerInputContextRouter? owner;
        private readonly long id;
        internal Scope(ControllerInputContextRouter owner, long id) { this.owner = owner; this.id = id; }
        public void Dispose() => Interlocked.Exchange(ref owner, null)?.Pop(id);
    }
}
