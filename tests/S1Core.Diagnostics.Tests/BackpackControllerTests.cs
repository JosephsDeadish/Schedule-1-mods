using CompatibilityHelper;

internal static class BackpackControllerTests
{
    internal static void Run()
    {
        Check(BackpackControllerPolicy.IsSupportedAssembly("Backpack", new Version(1, 10, 2, 0)),
            "The verified Backpack metadata version must be accepted.");
        Check(!BackpackControllerPolicy.IsSupportedAssembly("Backpack", new Version(1, 10, 3, 0))
            && !BackpackControllerPolicy.IsSupportedAssembly("OtherBackpack", new Version(1, 10, 2, 0))
            && !BackpackControllerPolicy.IsSupportedAssembly("Backpack", null),
            "Unknown Backpack assemblies and versions must fail closed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
