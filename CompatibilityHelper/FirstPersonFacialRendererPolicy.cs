namespace CompatibilityHelper;

internal static class FirstPersonFacialRendererPolicy
{
    internal const double MaximumHeadDistance = 0.25;
    internal const double MaximumBoundsExtent = 0.35;

    internal static bool IsFacialRenderer(
        double boundsCenterX,
        double boundsCenterY,
        double boundsCenterZ,
        double boundsExtentX,
        double boundsExtentY,
        double boundsExtentZ,
        double headX,
        double headY,
        double headZ)
    {
        double dx = boundsCenterX - headX;
        double dy = boundsCenterY - headY;
        double dz = boundsCenterZ - headZ;
        double extentSquared = boundsExtentX * boundsExtentX
            + boundsExtentY * boundsExtentY
            + boundsExtentZ * boundsExtentZ;
        return dx * dx + dy * dy + dz * dz <= MaximumHeadDistance * MaximumHeadDistance
            && extentSquared <= MaximumBoundsExtent * MaximumBoundsExtent;
    }
}
