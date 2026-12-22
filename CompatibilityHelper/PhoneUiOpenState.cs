namespace CompatibilityHelper;

internal sealed class PhoneUiOpenState
{
    internal bool HomeOpen { get; private set; }
    internal bool AppsOpen { get; private set; }
    internal bool IsPhoneOpen => HomeOpen || AppsOpen;

    internal void SetHomeOpen(bool open) => HomeOpen = open;
    internal void SetAppsOpen(bool open) => AppsOpen = open;
    internal void Reset() => HomeOpen = AppsOpen = false;
}
