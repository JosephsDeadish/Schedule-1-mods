using CompatibilityHelper;

internal static class FirstPersonRendererDiagnosticTests
{
    internal static void Run()
    {
        string line = FirstPersonRendererDiagnostics.FormatRenderer(
            "viewmodel,viewmodel avatar",
            "ArmMesh",
            "SkinnedMeshRenderer",
            "True",
            "True",
            "Viewmodel",
            "AvatarArms",
            "LeftHand,RightHand",
            "center=(0, 0, 0), extents=(1, 1, 1)");

        Check(line.Contains("sources=viewmodel,viewmodel avatar", StringComparison.Ordinal),
            "Renderer report must retain all source roots.");
        Check(line.Contains("mesh=AvatarArms", StringComparison.Ordinal)
              && line.Contains("bones=LeftHand,RightHand", StringComparison.Ordinal),
            "Renderer report must include mesh and bone clues for distinguishing arm-only meshes.");
        Check(line.Contains("enabled=True; active=True; layer=Viewmodel", StringComparison.Ordinal),
            "Renderer report must include visibility and layer state.");
        Console.WriteLine("First-person renderer diagnostic formatting checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
