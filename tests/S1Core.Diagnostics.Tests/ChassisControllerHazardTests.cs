using CompatibilityHelper;

internal static class ChassisControllerHazardTests
{
    internal static void Run()
    {
        Check(ChassisControllerHazardPolicy.ShouldToggle(true, true, true, true, true, true, false),
            "An enabled gamepad press by the local driver should toggle hazard lights.");
        Check(!ChassisControllerHazardPolicy.ShouldToggle(false, true, true, true, true, true, false),
            "The optional controller adapter must remain inactive by default.");
        Check(!ChassisControllerHazardPolicy.ShouldToggle(true, false, true, true, true, true, false),
            "A held button without a press edge must not repeat a toggle.");
        Check(!ChassisControllerHazardPolicy.ShouldToggle(true, true, false, true, true, true, false),
            "Non-local players must not trigger the local adapter.");
        Check(!ChassisControllerHazardPolicy.ShouldToggle(true, true, true, false, false, true, false),
            "Hazard lights must not toggle outside a vehicle.");
        Check(!ChassisControllerHazardPolicy.ShouldToggle(true, true, true, true, false, true, false),
            "Passengers must not toggle the driver's hazard lights.");
        Check(!ChassisControllerHazardPolicy.ShouldToggle(true, true, true, true, true, false, false),
            "Hazard lights must not toggle when the vehicle does not accept input.");
        Check(!ChassisControllerHazardPolicy.ShouldToggle(true, true, true, true, true, true, true),
            "Typing must suppress the controller action.");
        Console.WriteLine("Chassis controller hazard checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
