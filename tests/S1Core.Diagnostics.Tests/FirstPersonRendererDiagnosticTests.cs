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
        string camera = FirstPersonRendererDiagnostics.FormatCamera(
            "PhonePreview",
            "True",
            "True",
            "UI",
            "-1",
            "2",
            "Game");
        Check(camera.Contains("camera=PhonePreview", StringComparison.Ordinal)
              && camera.Contains("cullingMask=-1", StringComparison.Ordinal)
              && camera.Contains("depth=2", StringComparison.Ordinal),
            "Camera inventory must report active state, layer, culling mask and depth.");
        string hierarchy = FirstPersonRendererDiagnostics.FormatHierarchyObject(
            "local held item",
            "Player/Avatar/RightHand/Weapon",
            "True",
            "Player");
        Check(hierarchy.Contains("source=local held item", StringComparison.Ordinal)
              && hierarchy.Contains("RightHand/Weapon", StringComparison.Ordinal)
              && hierarchy.Contains("layer=Player", StringComparison.Ordinal),
            "Hierarchy inventory must retain equipment ancestry, source and layer.");
        Console.WriteLine("First-person renderer diagnostic formatting checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
