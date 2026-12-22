namespace CompatibilityHelper;

internal static class FirstPersonSelfImpactGuardMath
{
    internal static bool ShouldSuppress(
        bool bodyViewActive,
        bool targetIsLocalPlayer,
        bool sourceIsLocalPlayer)
        => bodyViewActive
            && targetIsLocalPlayer
            && sourceIsLocalPlayer;
}
