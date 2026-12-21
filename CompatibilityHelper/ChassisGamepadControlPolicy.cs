namespace CompatibilityHelper;

internal static class ChassisGamepadControlPolicy
{
    internal static bool IsValidControlName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 64 || !char.IsLetter(name[0]))
            return false;

        for (int i = 1; i < name.Length; i++)
            if (!char.IsLetterOrDigit(name[i]))
                return false;
        return true;
    }
}
