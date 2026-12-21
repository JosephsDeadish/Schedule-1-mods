using CompatibilityHelper;

internal static class ControllerInputConflictPolicyTests
{
    internal static void Run()
    {
        Check(ControllerInputConflictPolicy.IsConsumedByPriorAction(true, "buttonWest", "buttonWest"),
            "A successful earlier action must consume the same configured control.");
        Check(!ControllerInputConflictPolicy.IsConsumedByPriorAction(true, "buttonWest", "leftShoulder")
              && !ControllerInputConflictPolicy.IsConsumedByPriorAction(false, "buttonWest", "buttonWest")
              && !ControllerInputConflictPolicy.IsConsumedByPriorAction(true, null, "buttonWest"),
            "Different controls, untriggered actions, and missing controls must not consume input.");
        Console.WriteLine("Controller input conflict policy checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
