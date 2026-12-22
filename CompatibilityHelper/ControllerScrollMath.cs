namespace CompatibilityHelper;

internal static class ControllerScrollMath
{
    private const float StickDeadZone = 0.25f;
    private const float ScrollSpeed = 1.5f;
    private const float ButtonStep = 0.12f;

    internal static bool HasVerticalInput(float stickY, bool upPressed, bool downPressed)
        => upPressed || downPressed || Math.Abs(stickY) > StickDeadZone;

    internal static bool HasHorizontalInput(float stickX) => Math.Abs(stickX) > StickDeadZone;

    internal static bool HasAnalogInput(float stickX, float stickY)
        => Math.Abs(stickX) > StickDeadZone || Math.Abs(stickY) > StickDeadZone;

    internal static float Advance(float normalizedPosition, float stickY, bool upPressed, bool downPressed, float deltaTime)
    {
        float delta = 0;
        if (upPressed != downPressed)
            delta = upPressed ? ButtonStep : -ButtonStep;
        else if (Math.Abs(stickY) > StickDeadZone && float.IsFinite(deltaTime) && deltaTime > 0)
            delta = Math.Clamp(stickY, -1, 1) * ScrollSpeed * Math.Min(deltaTime, 0.1f);

        return Math.Clamp(normalizedPosition + delta, 0, 1);
    }

    internal static float AdvanceHorizontal(float normalizedPosition, float stickX, float deltaTime)
    {
        if (!HasHorizontalInput(stickX) || !float.IsFinite(deltaTime) || deltaTime <= 0)
            return normalizedPosition;
        float delta = Math.Clamp(stickX, -1, 1) * ScrollSpeed * Math.Min(deltaTime, 0.1f);
        return Math.Clamp(normalizedPosition + delta, 0, 1);
    }
}
