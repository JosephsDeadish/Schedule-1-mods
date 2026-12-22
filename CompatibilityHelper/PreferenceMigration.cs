namespace CompatibilityHelper;

internal static class PreferenceMigration
{
    internal const string SafeModeIdentifier = "EmergencySafeMode";

    internal static T GetInitialValue<T>(T? legacyValue, T defaultValue)
        where T : struct
        => legacyValue ?? defaultValue;

    internal static string RecoveryBooleanIdentifier(string identifier)
        => "Recovery" + identifier;
}
