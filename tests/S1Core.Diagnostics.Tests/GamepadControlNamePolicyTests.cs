using CompatibilityHelper;

internal static class GamepadControlNamePolicyTests
{
    internal static void Run()
    {
        Check(GamepadControlNamePolicy.IsValidControlName("buttonWest")
              && GamepadControlNamePolicy.IsValidControlName("leftShoulder")
              && GamepadControlNamePolicy.IsValidControlName("start"),
            "Standard public Gamepad control property names should be accepted.");
        Check(!GamepadControlNamePolicy.IsValidControlName(null)
              && !GamepadControlNamePolicy.IsValidControlName("")
              && !GamepadControlNamePolicy.IsValidControlName(" buttonWest")
              && !GamepadControlNamePolicy.IsValidControlName("left/shoulder")
              && !GamepadControlNamePolicy.IsValidControlName(new string('a', 65)),
            "Blank, path-like, or unbounded Gamepad property names should be rejected.");
        Console.WriteLine("Chassis controller control-name checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
