namespace CompatibilityHelper;

internal static class BackpackControllerPolicy
{
    private static readonly Version SupportedVersion = new(1, 10, 2, 0);

    internal static bool IsSupportedAssembly(string? name, Version? version)
        => string.Equals(name, "Backpack", StringComparison.Ordinal)
            && version == SupportedVersion;
}
