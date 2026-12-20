namespace CompatibilityHelper;

internal static class CompatibilityFrameworkInventory
{
    private static readonly (string Name, string Prefix)[] Frameworks =
    {
        ("Polyfill", "polyfill"),
        ("S1API", "s1api"),
        ("S1MAPI", "s1mapi"),
        ("Personnel", "personnel"),
        ("SideHustle", "sidehustle"),
        ("MeshVault", "meshvault"),
        ("Based", "based"),
        ("Fortify Your Base", "fortifyyourbase"),
        ("House Builder", "housebuilder"),
        ("Chassis", "chassis")
    };

    internal static IReadOnlyList<string> Format(
        IEnumerable<(string Name, string? Version, bool IsRegisteredMod)> components)
    {
        var available = components
            .Where(component => !string.IsNullOrWhiteSpace(component.Name))
            .Select(component => (Name: component.Name.Trim(), component.Version, component.IsRegisteredMod))
            .ToArray();

        return Frameworks.Select(framework =>
        {
            var matches = available
                .Where(component => Normalize(component.Name).StartsWith(framework.Prefix, StringComparison.Ordinal))
                .GroupBy(component => Normalize(component.Name), StringComparer.Ordinal)
                .Select(group =>
                {
                    var mod = group.FirstOrDefault(component => component.IsRegisteredMod);
                    return string.IsNullOrEmpty(mod.Name) ? group.First() : mod;
                })
                .Select(component => FormatVersion(component))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return matches.Length == 0
                ? $"{framework.Name}: not detected in loaded assemblies or registered MelonLoader mods/plugins."
                : $"{framework.Name}: detected ({string.Join(", ", matches)}).";
        }).ToArray();
    }

    private static string FormatVersion((string Name, string? Version, bool IsRegisteredMod) component)
    {
        string source = component.IsRegisteredMod ? "mod version" : "assembly version";
        return string.IsNullOrWhiteSpace(component.Version)
            ? $"{component.Name} ({source} unavailable)"
            : $"{component.Name} ({source} {component.Version})";
    }

    private static string Normalize(string value)
        => new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
