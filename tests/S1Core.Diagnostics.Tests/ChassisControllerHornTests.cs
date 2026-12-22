using CompatibilityHelper;

internal static class ChassisControllerHornTests
{
    internal static void Run()
    {
        Check(ChassisControllerHornPolicy.ShouldHonk(true, true, true, true, true, true, false),
            "An enabled gamepad press by the local driver should honk.");
        Check(!ChassisControllerHornPolicy.ShouldHonk(false, true, true, true, true, true, false),
            "The optional controller adapter must remain inactive by default.");
        Check(!ChassisControllerHornPolicy.ShouldHonk(true, false, true, true, true, true, false),
            "A held button without a press edge must not repeat a one-shot honk.");
        Check(!ChassisControllerHornPolicy.ShouldHonk(true, true, false, true, true, true, false),
            "Non-local players must not trigger the local adapter.");
        Check(!ChassisControllerHornPolicy.ShouldHonk(true, true, true, false, false, true, false),
            "The horn must not trigger outside a vehicle.");
        Check(!ChassisControllerHornPolicy.ShouldHonk(true, true, true, true, false, true, false),
            "Passengers must not trigger the driver's horn binding.");
        Check(!ChassisControllerHornPolicy.ShouldHonk(true, true, true, true, true, false, false),
            "The horn must not trigger when the vehicle does not accept input.");
        Check(!ChassisControllerHornPolicy.ShouldHonk(true, true, true, true, true, true, true),
            "Typing must suppress the controller horn.");
        Check(!ChassisControllerHornPolicy.ShouldHonk(
                true, true, true, true, true, true, false, inputConsumedByConflictingAction: true),
            "The horn must not repeat a press consumed by another configured action.");
        Console.WriteLine("Chassis controller horn checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
