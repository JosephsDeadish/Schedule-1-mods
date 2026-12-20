namespace CompatibilityHelper;

internal static class InkubatorRotationMath
{
    private const float DegreesPerSecond = 90f;

    internal static float DeltaDegrees(bool leftShoulderPressed, bool rightShoulderPressed, float deltaTime)
    {
        if (leftShoulderPressed == rightShoulderPressed || !float.IsFinite(deltaTime) || deltaTime <= 0)
            return 0;
        return (leftShoulderPressed ? -1 : 1) * DegreesPerSecond * Math.Min(deltaTime, 0.1f);
    }
}
