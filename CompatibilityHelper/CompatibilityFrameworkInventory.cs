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

    internal static IReadOnlyList<string> Format(IEnumerable<(string Name, string Version)> components)
    {
        var available = components
            .Where(component => !string.IsNullOrWhiteSpace(component.Name))
            .Select(component => (Name: component.Name.Trim(), component.Version))
            .ToArray();

        return Frameworks.Select(framework =>
        {
            string[] matches = available
                .Where(component => Normalize(component.Name).StartsWith(framework.Prefix, StringComparison.Ordinal))
                .Select(component => string.IsNullOrWhiteSpace(component.Version)
                    ? component.Name
                    : $"{component.Name} {component.Version}")
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return matches.Length == 0
                ? $"{framework.Name}: not detected in loaded assemblies or registered MelonLoader mods/plugins."
                : $"{framework.Name}: detected ({string.Join(", ", matches)}).";
        }).ToArray();
    }

    private static string Normalize(string value)
        => new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
