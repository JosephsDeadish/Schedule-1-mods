namespace CompatibilityHelper;

internal static class RecoveryModeTests
{
    internal static void Run()
    {
        var defaultSafe = new RecoveryModeGate(safeModeAtStartup: true);
        Check(!defaultSafe.IsActive && !defaultSafe.EnterSafeModeIfRequested(false),
            "Safe startup must not activate features when the preference changes without a restart.");

        var optedIn = new RecoveryModeGate(safeModeAtStartup: false);
        Check(optedIn.IsActive && !optedIn.EnterSafeModeIfRequested(false),
            "An explicit startup opt-in must remain active until safe mode is requested.");
        Check(optedIn.EnterSafeModeIfRequested(true) && !optedIn.IsActive,
            "A safe-mode request must transition active features to cleanup exactly once.");
        Check(!optedIn.EnterSafeModeIfRequested(true) && !optedIn.EnterSafeModeIfRequested(false)
            && !optedIn.IsActive, "Safe mode must remain latched until restart.");

        Check(PreferenceMigration.RecoveryBooleanIdentifier("ControllerPhoneScrolling")
            == "RecoveryControllerPhoneScrolling", "Recovery settings must not reuse old opt-in keys.");
        Check(PreferenceMigration.RecoveryBooleanIdentifier("ProfileModCallbacks")
            != "ProfileModCallbacks", "Old profiler settings must not silently activate recovery features.");
        Check(PreferenceMigration.SafeModeIdentifier == "EmergencySafeMode"
            && PreferenceMigration.SafeModeIdentifier != "StabilitySafeMode",
            "The pre-recovery safe-mode preference must not silently opt out of the emergency gate.");
        foreach (string feature in new[]
        {
            "NativeGameInput",
            "NativeUiInput",
            "PhoneNavigation",
            "FirstPersonRendering"
        })
        {
            string recoveryName = PreferenceMigration.RecoveryBooleanIdentifier(feature);
            Check(recoveryName != feature && recoveryName.StartsWith("Recovery", StringComparison.Ordinal),
                "Experimental feature settings must use isolated recovery preference names.");
        }

        bool first = true;
        bool second = true;
        var visibility = new ConditionalRendererVisibility();
        try
        {
            visibility.Apply(new object(), new[]
            {
                ((Func<bool>)(() => first), (Action<bool>)(value => first = value)),
                ((Func<bool>)(() => second), (Action<bool>)(value =>
                {
                    if (!value)
                        throw new InvalidOperationException("simulated failure");
                    second = value;
                }))
            });
            throw new InvalidOperationException("Expected a failed renderer write.");
        }
        catch (InvalidOperationException ex) when (ex.Message == "simulated failure") { }
        Check(first && second && !visibility.IsOwned,
            "A failed partial renderer update must attempt to restore already-owned state.");
        Console.WriteLine("Recovery mode and renderer rollback checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
