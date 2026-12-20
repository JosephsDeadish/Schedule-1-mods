namespace CompatibilityHelper;

internal readonly record struct CameraOffsetVector(float X, float Y, float Z)
{
    internal static CameraOffsetVector Apply(
        CameraOffsetVector position,
        CameraOffsetVector up,
        CameraOffsetVector forward,
        float verticalMeters,
        float forwardMeters)
        => new(
            position.X + up.X * verticalMeters + forward.X * forwardMeters,
            position.Y + up.Y * verticalMeters + forward.Y * forwardMeters,
            position.Z + up.Z * verticalMeters + forward.Z * forwardMeters);
}
