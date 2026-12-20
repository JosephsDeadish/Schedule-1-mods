using CompatibilityHelper;

internal static class CompatibilityFrameworkInventoryTests
{
    internal static void Run()
    {
        string[] report = CompatibilityFrameworkInventory.Format(new[]
        {
            ("Polyfill.Boot", "0.14.1"),
            ("Polyfill", "0.14.1"),
            ("S1API (Forked by Bars)", "1.2.3"),
            ("S1MAPI_Il2Cpp", "2.0.0"),
            ("Personnel", "1.0"),
            ("Side-Hustle", "3.4"),
            ("MeshVault.Il2Cpp", "5.6"),
            ("Based", "1.7.3"),
            ("Fortify_Your_Base", "9.8.0"),
            ("House Builder", "1.2"),
            ("Chassis", "1.15.2"),
            ("Unrelated Mod", "9.9")
        }).ToArray();

        Check(report.Length == 10, "The inventory must report only the recognized frameworks.");
        Check(report[0].Contains("Polyfill.Boot", StringComparison.Ordinal)
            && report[0].Contains("Polyfill 0.14.1", StringComparison.Ordinal),
            "Polyfill loader and framework assemblies must both be reported.");
        Check(report[1].Contains("S1API (Forked by Bars) 1.2.3", StringComparison.Ordinal),
            "Punctuated framework names must be recognized.");
        Check(report[2].Contains("S1MAPI_Il2Cpp 2.0.0", StringComparison.Ordinal),
            "IL2CPP framework assemblies must be recognized.");
        Check(report[3].Contains("Personnel 1.0", StringComparison.Ordinal),
            "Registered mods with recognized names must include their version.");
        Check(report[4].Contains("Side-Hustle 3.4", StringComparison.Ordinal),
            "Punctuated mod names must be recognized.");
        Check(report[5].Contains("MeshVault.Il2Cpp 5.6", StringComparison.Ordinal),
            "Plugin assemblies must be recognized.");
        Check(report[6].Contains("Based 1.7.3", StringComparison.Ordinal),
            "The Based mod and version must be recognized.");
        Check(report[7].Contains("Fortify_Your_Base 9.8.0", StringComparison.Ordinal),
            "Fortify's loader name must be recognized.");
        Check(report[8].Contains("House Builder 1.2", StringComparison.Ordinal),
            "House Builder's name must be recognized.");
        Check(report[9].Contains("Chassis 1.15.2", StringComparison.Ordinal),
            "The Chassis mod and version must be recognized.");

        string[] empty = CompatibilityFrameworkInventory.Format(Array.Empty<(string, string)>()).ToArray();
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
