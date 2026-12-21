using CompatibilityHelper;

internal static class ChassisGamepadControlPolicyTests
{
    internal static void Run()
    {
        Check(ChassisGamepadControlPolicy.IsValidControlName("buttonWest")
              && ChassisGamepadControlPolicy.IsValidControlName("leftShoulder")
              && ChassisGamepadControlPolicy.IsValidControlName("start"),
            "Standard public Gamepad control property names should be accepted.");
        Check(!ChassisGamepadControlPolicy.IsValidControlName(null)
              && !ChassisGamepadControlPolicy.IsValidControlName("")
              && !ChassisGamepadControlPolicy.IsValidControlName(" buttonWest")
              && !ChassisGamepadControlPolicy.IsValidControlName("left/shoulder")
              && !ChassisGamepadControlPolicy.IsValidControlName(new string('a', 65)),
            "Blank, path-like, or unbounded Gamepad property names should be rejected.");
        Console.WriteLine("Chassis controller control-name checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
