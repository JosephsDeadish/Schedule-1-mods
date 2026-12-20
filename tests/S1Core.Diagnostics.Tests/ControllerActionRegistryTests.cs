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

        registry.Tick();
        registry.SetActiveContext("Building");
        registry.Tick();
        Check(calls == 0, "Actions must remain inactive until their context is selected.");

        registry.SetActiveContext("Driving");
        registry.Tick();
        Check(calls == 1, "The active context must dispatch its pressed action.");

        using IDisposable duplicate = registry.Register(
            "Fixture Mod", "Driving", "Accelerate", () => pressed, () => calls += 100);
        registry.Tick();
        Check(calls == 2 && warnings == 1, "Duplicate action IDs must not register twice.");

        registration.Dispose();
        registry.Tick();
        Check(calls == 2, "Disposing a registration must remove its action.");

        using IDisposable failing = registry.Register(
            "Fixture Mod", "Driving", "Failing", () => true,
            () => throw new InvalidOperationException("stubbed action failure"));
        using IDisposable following = registry.Register(
            "Fixture Mod", "Driving", "Following", () => true, () => calls++);
        registry.Tick();
        registry.Tick();
        Check(calls == 4 && warnings == 2,
            "A failing action must be disabled and must not block other registered actions.");
        Console.WriteLine("Controller action registry checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
