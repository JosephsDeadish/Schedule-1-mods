using CompatibilityHelper;

internal static class ControllerActionRuntimeTests
{
    internal static void Run()
    {
        var contexts = new ControllerInputContextRouter();
        var registry = new ControllerActionRegistry();
        var runtime = new ControllerActionRuntime(registry, contexts);
        bool pressed = false;
        int calls = 0;
        using IDisposable registration = registry.Register(
            "test-mod", "gameplay", "test-action", () => pressed, () => calls++);

        runtime.Tick();
        pressed = true;
        runtime.Tick();
        Check(calls == 1, "The runtime bridge must dispatch a registered gameplay action.");

        using IDisposable phone = contexts.Push("phone");
        pressed = false;
        runtime.Tick();
        pressed = true;
        runtime.Tick();
        Check(calls == 1 && registry.ActiveContext == "phone",
            "An interface context must disable gameplay actions without consuming native input.");

        phone.Dispose();
        pressed = false;
        runtime.Tick();
        pressed = true;
        runtime.Tick();
        Check(calls == 2 && registry.ActiveContext == "gameplay",
            "Closing the interface must restore gameplay action dispatch.");

        contexts.SetBaseContext("unknown-context");
        pressed = false;
        runtime.Tick();
        pressed = true;
        runtime.Tick();
        Check(calls == 2 && registry.ActiveContext == "unknown-context",
            "Unknown contexts must not accidentally dispatch gameplay actions.");

        contexts.Reset();
        pressed = false;
        runtime.Tick();
        pressed = true;
        runtime.Tick(allowDispatch: false);
        Check(calls == 2 && registry.ActiveContext == null,
            "Unavailable UI ownership must fail closed instead of dispatching controller actions.");
        pressed = false;
        runtime.Tick();
        pressed = true;
        runtime.Tick();
        Check(calls == 3, "Controller action dispatch must recover after context ownership is validated.");
        Console.WriteLine("Controller action runtime checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
