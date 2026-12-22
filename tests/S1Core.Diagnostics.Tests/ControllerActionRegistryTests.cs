using CompatibilityHelper;

internal static class ControllerActionRegistryTests
{
    internal static void Run()
    {
        var registry = new ControllerActionRegistry();
        bool pressed = true;
        int calls = 0;
        int warnings = 0;
        registry.SetWarningLogger(_ => warnings++);
        using IDisposable registration = registry.Register(
            "Fixture Mod", "Driving", "Accelerate", () => pressed, () => calls++);

        pressed = false;
        registry.Tick(0.01f);
        registry.SetActiveContext("Building");
        registry.Tick(0.01f);
        Check(calls == 0, "Actions must remain inactive until their context is selected.");

        registry.SetActiveContext("Driving");
        registry.Tick(0.01f);
        pressed = true;
        registry.Tick(0.01f);
        Check(calls == 1, "A press edge in the active context must dispatch once.");

        using IDisposable duplicate = registry.Register(
            "Fixture Mod", "Driving", "Accelerate", () => pressed, () => calls += 100);
        registry.Tick(0.01f);
        Check(calls == 1 && warnings == 1, "Held input must not repeat a press action or dispatch duplicate IDs.");

        registration.Dispose();
        registry.Tick(0.01f);
        Check(calls == 1, "Disposing a registration must remove its action.");

        bool failurePressed = false;
        using IDisposable failing = registry.Register(
            "Fixture Mod", "Driving", "Failing", () => failurePressed,
            () => throw new InvalidOperationException("stubbed action failure"));
        using IDisposable following = registry.Register(
            "Fixture Mod", "Driving", "Following", () => failurePressed, () => calls++);
        registry.Tick(0.01f);
        failurePressed = true;
        registry.Tick(0.01f);
        registry.Tick(0.01f);
        Check(calls == 2 && warnings == 2,
            "A failing action must be disabled and must not block other registered actions.");

        bool gesturePressed = false;
        using IDisposable held = registry.Register(
            "Fixture Mod", "Driving", "Held", () => gesturePressed, () => calls++, ControllerActionTrigger.Hold);
        using IDisposable released = registry.Register(
            "Fixture Mod", "Driving", "Released", () => gesturePressed, () => calls++, ControllerActionTrigger.Release);
        using IDisposable doubleTap = registry.Register(
            "Fixture Mod", "Driving", "DoubleTap", () => gesturePressed, () => calls++,
            ControllerActionTrigger.DoubleTap, 0.25);
        registry.Tick(0.01f);
        gesturePressed = true;
        registry.Tick(0.01f);
        registry.Tick(0.01f);
        Check(calls == 4, "Hold actions must repeat while pressed.");
        gesturePressed = false;
        registry.Tick(0.01f);
        Check(calls == 5, "Release actions must dispatch on release and held actions must stop.");
        gesturePressed = true;
        registry.Tick(0.01f);
        Check(calls == 7, "Double-tap actions must dispatch only after two presses within the configured window.");

        registry.SetActiveContext("Building");
        registry.Tick(0.01f);
        registry.SetActiveContext("Driving");
        registry.Tick(0.01f);
        Check(calls == 7, "Changing context must reset gesture state without synthesizing input.");

        var faultRegistry = new ControllerActionRegistry();
        bool faultPressed = false;
        int followingCalls = 0;
        faultRegistry.SetWarningLogger(_ => throw new InvalidOperationException("logger failure"));
        using IDisposable faulting = faultRegistry.Register("Test", "Phone", "Fault",
            () => faultPressed, () => throw new InvalidOperationException("action failure"));
        using IDisposable unaffected = faultRegistry.Register("Test", "Phone", "Following",
            () => faultPressed, () => followingCalls++);
        faultRegistry.SetActiveContext("Phone");
        faultRegistry.Tick(0.01f);
        faultPressed = true;
        faultRegistry.Tick(0.01f);
        Check(followingCalls == 1,
            "A failing warning logger must not stop other controller actions.");

        var contextRegistry = new ControllerActionRegistry();
        bool contextPressed = false;
        bool switchContext = false;
        int staleCalls = 0;
        using IDisposable switching = contextRegistry.Register("Test", "Phone", "Switch",
            () =>
            {
                if (switchContext)
                {
                    switchContext = false;
                    contextRegistry.SetActiveContext("Dialog");
                    contextRegistry.SetActiveContext("Phone");
                }
                return contextPressed;
            }, () => staleCalls++);
        using IDisposable stale = contextRegistry.Register("Test", "Phone", "Stale",
            () => contextPressed, () => staleCalls++);
        contextRegistry.SetActiveContext("Phone");
        contextRegistry.Tick(0.01f);
        contextPressed = true;
        switchContext = true;
        contextRegistry.Tick(0.01f);
        Check(staleCalls == 0,
            "An old input snapshot must not dispatch after leaving and re-entering the same context.");
        contextRegistry.Tick(0.01f);
        Check(staleCalls == 0,
            "The restored context must sample held input without synthesizing presses.");

        var allocationRegistry = new ControllerActionRegistry();
        bool allocationPressed = false;
        var activities = new List<string>();
        allocationRegistry.SetActivityReporter(activities.Add);
        using IDisposable allocationRegistration = allocationRegistry.Register(
            "Allocation Fixture", "Phone", "Navigate",
            () => allocationPressed,
            () => allocationPressed = false);
        allocationRegistry.SetActiveContext("Phone");
        for (int i = 0; i < 10; i++)
            allocationRegistry.Tick(0.01f);
        Check(activities.Any(activity => activity.Contains(
                "controller input poll: Allocation Fixture/Phone/Navigate", StringComparison.Ordinal)),
            "The freeze watchdog activity must identify the owning mod and action during input polling.");
        allocationPressed = false;
        allocationRegistry.Tick(0.01f);
        allocationPressed = true;
        allocationRegistry.Tick(0.01f);
        Check(activities.Any(activity => activity.Contains(
                "controller callback: Allocation Fixture/Phone/Navigate", StringComparison.Ordinal)),
            "The freeze watchdog activity must identify the owning mod and action during callback execution.");
        allocationRegistry.SetActivityReporter(static _ => { });
        allocationPressed = false;
        allocationRegistry.Tick(0.01f);
        for (int i = 0; i < 10; i++)
            allocationRegistry.Tick(0.01f);
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
            allocationRegistry.Tick(0.01f);
        long steadyStateAllocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        Check(steadyStateAllocated == 0,
            $"Steady-state controller action dispatch must not allocate per frame (allocated {steadyStateAllocated} bytes).");

        var reconnectRegistry = new ControllerActionRegistry();
        bool reconnectPressed = false;
        int reconnectCalls = 0;
        using IDisposable reconnect = reconnectRegistry.Register("Reconnect", "Gameplay", "Jump",
            () => reconnectPressed, () => reconnectCalls++);
        reconnectRegistry.SetActiveContext("Gameplay");
        reconnectRegistry.Tick(0.01f);
        reconnectPressed = true;
        reconnectRegistry.Tick(0.01f);
        reconnectRegistry.ResetInputState();
        reconnectRegistry.Tick(0.01f);
        Check(reconnectCalls == 1,
            "A held control after disconnect/reconnect must not synthesize a duplicate press.");
        reconnectPressed = false;
        reconnectRegistry.Tick(0.01f);
        reconnectPressed = true;
        reconnectRegistry.Tick(0.01f);
        Check(reconnectCalls == 2, "A fresh press after reconnect should dispatch normally.");

        var menuRegistry = new ControllerActionRegistry();
        bool menuAvailable = false;
        int menuInvocations = 0;
        using IDisposable menuAction = menuRegistry.Register("Menu fixture", "gameplay", "Toggle",
            static () => false, () => menuInvocations++, label: "Toggle light",
            category: "Building", glyph: "X", isAvailable: () => menuAvailable);
        long menuVersion = menuRegistry.MenuVersion;
        ControllerMenuAction menuEntry = menuRegistry.GetMenuActions("gameplay").Single();
        Check(menuEntry.Label == "Toggle light" && menuEntry.Category == "Building"
            && menuEntry.Glyph == "X" && !menuEntry.IsAvailable,
            "The radial menu must expose labeled unavailable actions as disabled entries.");
        Check(!menuRegistry.TryInvoke("Menu fixture", "gameplay", "Toggle") && menuInvocations == 0,
            "Unavailable menu actions must not execute.");
        menuAvailable = true;
        Check(menuRegistry.GetMenuActions("gameplay").Single().IsAvailable
            && menuRegistry.MenuVersion == menuVersion
            && menuRegistry.IsMenuActionAvailable("Menu fixture", "gameplay", "Toggle")
            && menuRegistry.TryInvoke("Menu fixture", "gameplay", "Toggle")
            && menuInvocations == 1,
            "Availability changes must be visible without rebuilding the registered menu structure.");
        using IDisposable addedAction = menuRegistry.Register("Menu fixture", "gameplay", "Added",
            static () => false, static () => { }, label: "New action", category: "Building");
        Check(menuRegistry.MenuVersion > menuVersion,
            "Adding an action must invalidate cached radial menu structure.");
        Console.WriteLine("Controller action registry checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
