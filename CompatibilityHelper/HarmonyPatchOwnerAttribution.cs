using System.Reflection;

namespace CompatibilityHelper;

internal static class HarmonyPatchOwnerAttribution
{
    internal readonly record struct RegisteredOwner(
        string? Name,
        string? Version,
        string? HarmonyId,
        Assembly? Assembly);

    internal static string Format(
        string harmonyOwnerId,
        Assembly? patchAssembly,
        IEnumerable<RegisteredOwner> registeredOwners)
    {
        RegisteredOwner[] registered = registeredOwners.ToArray();
        var evidence = new List<string>(2);

        string[] loaderMatches = registered
            .Where(owner => string.Equals(owner.HarmonyId, harmonyOwnerId, StringComparison.Ordinal))
            .Select(FormatName)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(name => name, StringComparer.Ordinal)
            .ToArray();
        if (loaderMatches.Length > 0)
            evidence.Add($"loader Harmony ID: {string.Join(", ", loaderMatches)}");

        if (patchAssembly != null)
        {
            string[] assemblyMatches = registered
                .Where(owner => ReferenceEquals(owner.Assembly, patchAssembly))
                .Select(FormatName)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(name => name, StringComparer.Ordinal)
                .ToArray();
            if (assemblyMatches.Length > 0)
                evidence.Add($"registered Melon assembly match: {string.Join(", ", assemblyMatches)}");
        }

        return evidence.Count == 0
            ? harmonyOwnerId
            : $"{harmonyOwnerId} ({string.Join("; ", evidence)})";
    }

    private static string FormatName(RegisteredOwner owner)
    {
        string name = string.IsNullOrWhiteSpace(owner.Name) ? "(unnamed Melon)" : owner.Name.Trim();
        return string.IsNullOrWhiteSpace(owner.Version) ? name : $"{name} {owner.Version.Trim()}";
    }
}
