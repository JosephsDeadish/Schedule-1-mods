using CompatibilityHelper;
using System.Reflection;

internal static class HarmonyPatchOwnerAttributionTests
{
    internal static void Run()
    {
        Assembly patchAssembly = typeof(HarmonyPatchOwnerAttributionTests).Assembly;
        var registeredOwners = new[]
        {
            new HarmonyPatchOwnerAttribution.RegisteredOwner(
                "Loader Mod", "1.2", "loader.mod", patchAssembly),
            new HarmonyPatchOwnerAttribution.RegisteredOwner(
                "Second Mod", "2.0", "separate.id", patchAssembly),
            new HarmonyPatchOwnerAttribution.RegisteredOwner(
                "Other Mod", "3.0", "loader.mod", typeof(string).Assembly)
        };

        string assemblyMatched = HarmonyPatchOwnerAttribution.Format(
            "unknown.id", patchAssembly, registeredOwners);
        Check(assemblyMatched.Contains(
                "registered Melon assembly match: Loader Mod 1.2, Second Mod 2.0",
                StringComparison.Ordinal),
            "An exact patch assembly match must identify every registered Melon in that assembly.");
        Check(!assemblyMatched.Contains("loader Harmony ID:", StringComparison.Ordinal),
            "An unrelated loader ID must not be attributed from assembly evidence.");

        string loaderMatched = HarmonyPatchOwnerAttribution.Format(
            "loader.mod", typeof(HarmonyPatchOwnerAttributionTests).Assembly, registeredOwners);
        Check(loaderMatched.Contains(
                "loader Harmony ID: Loader Mod 1.2, Other Mod 3.0",
                StringComparison.Ordinal),
            "Loader-ID matches must remain visible even when owners are multiple.");
        Check(loaderMatched.Contains(
                "registered Melon assembly match: Loader Mod 1.2, Second Mod 2.0",
                StringComparison.Ordinal),
            "Assembly evidence must remain separately labeled when loader-ID evidence also exists.");

        Check(HarmonyPatchOwnerAttribution.Format("unmapped.id", null, registeredOwners) == "unmapped.id",
            "Unknown owners and missing patch assemblies must be reported without invented attribution.");
        Check(HarmonyPatchOwnerAttribution.Format("unmapped.id", typeof(string).Assembly, registeredOwners)
                .Contains("registered Melon assembly match: Other Mod 3.0", StringComparison.Ordinal),
            "Assembly attribution must work even when no loader Harmony ID matches.");

        Console.WriteLine("S1CORE Harmony patch owner attribution checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
