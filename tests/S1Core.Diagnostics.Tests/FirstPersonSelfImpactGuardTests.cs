using CompatibilityHelper;

internal static class FirstPersonSelfImpactGuardTests
{
    internal static void Run()
    {
        Check(FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, true, "BluntMetal"),
            "The local player must not receive their own blunt melee impact while body view is active.");
        Check(FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, true, "SharpMetal"),
            "The local player must not receive their own sharp melee impact while body view is active.");
        Check(FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, true, "BluntWood"),
            "The local player must not receive their own wooden blunt melee impact while body view is active.");
        Check(FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, true, "SharpWood"),
            "The local player must not receive their own wooden sharp melee impact while body view is active.");
        Check(!FirstPersonSelfImpactGuardMath.ShouldSuppress(false, true, true, "BluntMetal"),
            "Self-impact handling must remain unchanged when body view is inactive.");
        Check(!FirstPersonSelfImpactGuardMath.ShouldSuppress(true, false, true, "BluntMetal"),
            "Impacts to remote players must not be suppressed.");
        Check(!FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, false, "BluntMetal"),
            "Impacts from other attackers must not be suppressed.");
        Check(!FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, true, "Explosion"),
            "Non-melee self-impacts must not be suppressed.");
        Check(!FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, true, null),
            "Unknown impact types must fail open.");
        Console.WriteLine("First-person self-impact guard checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
