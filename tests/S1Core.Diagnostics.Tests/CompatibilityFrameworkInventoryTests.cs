using CompatibilityHelper;

internal static class CompatibilityFrameworkInventoryTests
{
    internal static void Run()
    {
        var components = new (string Name, string? Version, bool IsRegisteredMod)[]
        {
            ("Polyfill", "0.14.2", false),
            ("Polyfill.Boot", "0.14.1", false),
            ("Polyfill", "0.14.1", true),
            ("S1API (Forked by Bars)", "1.2.3", true),
            ("S1MAPI_Il2Cpp", "2.0.0", false),
            ("Personnel", "1.0", true),
            ("Side-Hustle", "3.4", true),
            ("MeshVault.Il2Cpp", "5.6", false),
            ("MeshVault", null, false),
            ("Based", "1.7.3", true),
            ("Fortify_Your_Base", "9.8.0", true),
            ("House Builder", "1.2", true),
            ("Chassis", "1.15.2", true),
            ("Unrelated Mod", "9.9", true)
        };
        string[] report = CompatibilityFrameworkInventory.Format(components).ToArray();

        Check(report.Length == 10, "The inventory must report only the recognized frameworks.");
        Check(report[0].Contains("Polyfill (mod version 0.14.1)", StringComparison.Ordinal)
            && !report[0].Contains("Polyfill (assembly version 0.14.2)", StringComparison.Ordinal)
            && report[0].Contains("Polyfill.Boot (assembly version 0.14.1)", StringComparison.Ordinal),
            "The registered mod version must take precedence for the same identity while separate assemblies remain listed.");
        Check(report[1].Contains("S1API (Forked by Bars) (mod version 1.2.3)", StringComparison.Ordinal),
            "Punctuated framework names must be recognized.");
        Check(report[2].Contains("S1MAPI_Il2Cpp (assembly version 2.0.0)", StringComparison.Ordinal),
            "Assembly versions must be labeled as assembly metadata.");
        Check(report[3].Contains("Personnel (mod version 1.0)", StringComparison.Ordinal),
            "Registered mods with recognized names must include their version.");
        Check(report[4].Contains("Side-Hustle (mod version 3.4)", StringComparison.Ordinal),
            "Punctuated mod names must be recognized.");
        Check(report[5].Contains("MeshVault.Il2Cpp (assembly version 5.6)", StringComparison.Ordinal)
            && report[5].Contains("MeshVault (assembly version unavailable)", StringComparison.Ordinal),
            "Plugin assembly versions must be labeled and unavailable versions must be explicit.");
        Check(report[6].Contains("Based (mod version 1.7.3)", StringComparison.Ordinal),
            "The Based mod and version must be recognized.");
        Check(report[7].Contains("Fortify_Your_Base (mod version 9.8.0)", StringComparison.Ordinal),
            "Fortify's loader name must be recognized.");
        Check(report[8].Contains("House Builder (mod version 1.2)", StringComparison.Ordinal),
            "House Builder's name must be recognized.");
        Check(report[9].Contains("Chassis (mod version 1.15.2)", StringComparison.Ordinal),
            "The Chassis mod and version must be recognized.");

        string[] empty = CompatibilityFrameworkInventory.Format(Array.Empty<(string, string?, bool)>()).ToArray();
        Check(empty.Length == 10 && empty.All(line => line.Contains("not detected", StringComparison.Ordinal)),
            "An absent framework must be reported as not detected, not as a missing dependency.");
        Console.WriteLine("Compatibility framework inventory checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
