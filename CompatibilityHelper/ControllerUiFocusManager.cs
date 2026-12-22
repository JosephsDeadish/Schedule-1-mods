namespace CompatibilityHelper;

public sealed class ControllerUiFocusManager
{
    private readonly List<Frame> stack = new();
    private long nextId;

    public static ControllerUiFocusManager Shared { get; } = new();

    public IDisposable Push(
        object scope,
        Func<object?> readSelection,
        Func<object, bool> isValid,
        Action<object> select,
        Func<object?>? readScrollState = null,
        Action<object>? restoreScrollState = null,
        Func<object?>? findDefault = null,
        Func<object, bool>? contains = null,
        Action<object>? scrollToSelection = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(readSelection);
        ArgumentNullException.ThrowIfNull(isValid);
        ArgumentNullException.ThrowIfNull(select);
        Frame? previous = stack.Count == 0 ? null : stack[^1];
        if (previous != null)
            Capture(previous);
        var frame = new Frame(++nextId, scope, readSelection, isValid, select,
            readScrollState, restoreScrollState, findDefault, contains, scrollToSelection);
        stack.Add(frame);
        try { EnsureFocus(frame); }
        catch
        {
            stack.Remove(frame);
            throw;
        }
        return new Scope(this, frame.Id);
    }

    public object? ActiveScope => stack.Count == 0 ? null : stack[^1].Scope;

    public void RememberCurrent()
    {
        if (stack.Count > 0)
            Capture(stack[^1]);
    }

    public bool AllowsSelection(object? candidate)
    {
        if (candidate == null || stack.Count == 0)
            return true;
        Frame active = stack[^1];
        return active.Contains?.Invoke(candidate) ?? ReferenceEquals(candidate, active.Scope);
    }

    public void Reset()
    {
        stack.Clear();
        nextId++;
    }

    internal void Abandon(IDisposable scope)
    {
        if (scope is Scope token)
            token.Abandon(this);
    }

    private void Abandon(long id)
    {
        int index = stack.FindLastIndex(frame => frame.Id == id);
        if (index >= 0)
            stack.RemoveAt(index);
    }

    private static void Capture(Frame frame)
    {
        try
        {
            object? selected = frame.ReadSelection();
            if (selected != null && frame.IsValid(selected))
                frame.Selected = selected;
            frame.ScrollState = frame.ReadScrollState?.Invoke();
        }
        catch { }
    }

    private static void EnsureFocus(Frame frame)
    {
        try
        {
            object? current = frame.ReadSelection();
            if (current != null && frame.IsValid(current))
            {
                frame.Selected = current;
                frame.ScrollState = frame.ReadScrollState?.Invoke();
                return;
            }
            object? candidate = frame.Selected;
            if (candidate == null || !frame.IsValid(candidate))
                candidate = frame.FindDefault?.Invoke();
            if (candidate != null && frame.IsValid(candidate))
            {
                frame.Select(candidate);
                frame.Selected = candidate;
                frame.ScrollToSelection?.Invoke(candidate);
            }
        }
        catch { }
    }

    private void Pop(long id)
    {
        int index = stack.FindLastIndex(frame => frame.Id == id);
        if (index < 0)
            return;
        bool wasTop = index == stack.Count - 1;
        stack.RemoveRange(index, stack.Count - index);
        if (!wasTop || stack.Count == 0)
            return;
        Frame previous = stack[^1];
        EnsureFocus(previous);
        if (previous.ScrollState != null && previous.RestoreScrollState != null)
        {
            try { previous.RestoreScrollState(previous.ScrollState); } catch { }
        }
        if (previous.Selected != null)
        {
            try { previous.ScrollToSelection?.Invoke(previous.Selected); } catch { }
        }
    }

    private sealed class Frame
    {
        internal Frame(
            long id, object scope, Func<object?> readSelection, Func<object, bool> isValid,
            Action<object> select, Func<object?>? readScrollState, Action<object>? restoreScrollState,
            Func<object?>? findDefault, Func<object, bool>? contains, Action<object>? scrollToSelection)
        {
            Id = id;
            Scope = scope;
            ReadSelection = readSelection;
            IsValid = isValid;
            Select = select;
            ReadScrollState = readScrollState;
            RestoreScrollState = restoreScrollState;
            FindDefault = findDefault;
            Contains = contains;
            ScrollToSelection = scrollToSelection;
        }

        internal long Id { get; }
        internal object Scope { get; }
        internal Func<object?> ReadSelection { get; }
        internal Func<object, bool> IsValid { get; }
        internal Action<object> Select { get; }
        internal Func<object?>? ReadScrollState { get; }
        internal Action<object>? RestoreScrollState { get; }
        internal Func<object?>? FindDefault { get; }
        internal Func<object, bool>? Contains { get; }
        internal Action<object>? ScrollToSelection { get; }
        internal object? Selected { get; set; }
        internal object? ScrollState { get; set; }
    }

    private sealed class Scope : IDisposable
    {
        private ControllerUiFocusManager? owner;
        private readonly long id;
        internal Scope(ControllerUiFocusManager owner, long id) { this.owner = owner; this.id = id; }
        public void Dispose() => Interlocked.Exchange(ref owner, null)?.Pop(id);
        internal void Abandon(ControllerUiFocusManager expectedOwner)
        {
            if (ReferenceEquals(owner, expectedOwner))
                Interlocked.Exchange(ref owner, null)?.Abandon(id);
        }
    }
}
