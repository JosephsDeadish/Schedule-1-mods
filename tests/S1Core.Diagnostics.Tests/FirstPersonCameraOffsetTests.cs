using CompatibilityHelper;

internal static class FirstPersonCameraOffsetTests
{
    internal static void Run()
    {
        var position = new CameraOffsetVector(10, 20, 30);
        var up = new CameraOffsetVector(0, 1, 0);
        var forward = new CameraOffsetVector(1, 0, 0);
        CameraOffsetVector result = CameraOffsetVector.Apply(position, up, forward, -0.05f, 0.1f);
        Check(result == new CameraOffsetVector(10.1f, 19.95f, 30),
            "Vertical and camera-forward offsets must use the current camera basis.");
        Check(CameraOffsetVector.Apply(position, up, forward, 0, 0) == position,
            "Zero offsets must preserve the camera position.");
        Console.WriteLine("First-person camera offset checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
