namespace CompatibilityHelper;

internal static class FirstPersonSelfImpactGuardMath
{
    internal static bool ShouldSuppress(
        bool bodyViewActive,
        bool targetIsLocalPlayer,
        bool sourceIsLocalPlayer,
        string? impactType)
        => bodyViewActive
            && targetIsLocalPlayer
            && sourceIsLocalPlayer
            && (string.Equals(impactType, "BluntMetal", StringComparison.Ordinal)
                || string.Equals(impactType, "BluntWood", StringComparison.Ordinal)
                || string.Equals(impactType, "SharpMetal", StringComparison.Ordinal)
                || string.Equals(impactType, "SharpWood", StringComparison.Ordinal));
}
