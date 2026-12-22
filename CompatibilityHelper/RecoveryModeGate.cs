namespace CompatibilityHelper;

internal sealed class RecoveryModeGate
{
    private bool active;

    internal RecoveryModeGate(bool safeModeAtStartup)
    {
        active = !safeModeAtStartup;
    }

    internal bool IsActive => active;

    internal bool EnterSafeModeIfRequested(bool safeMode)
    {
        if (!active || !safeMode)
            return false;
        active = false;
        return true;
    }
}
