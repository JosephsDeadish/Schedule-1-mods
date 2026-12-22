namespace CompatibilityHelper;

internal static class ProfilerScopeMatcherTests
{
    internal static void Run()
    {
        Check(ProfilerScopeMatcher.Parse("*").Includes("Based", "Based.Harmony"),
            "The wildcard scope must include all identities.");
        Check(ProfilerScopeMatcher.Parse("Based, Personnel").Includes("based"),
            "Configured scopes must match exact identities case-insensitively.");
        Check(ProfilerScopeMatcher.Parse("com.example.mod").Includes("Other", "com.example.mod"),
            "Any listed identity may select a callback.");
        Check(!ProfilerScopeMatcher.Parse("Base").Includes("Based"),
            "Scopes must not match partial identities.");
        Check(!ProfilerScopeMatcher.Parse(" ").Includes("Based"),
            "An empty scope must disable callback instrumentation.");
        Console.WriteLine("Profiler scope matcher checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
