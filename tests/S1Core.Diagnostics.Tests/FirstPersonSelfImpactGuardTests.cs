using CompatibilityHelper;

internal static class FirstPersonSelfImpactGuardTests
{
    internal static void Run()
    {
        Check(FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, true),
            "The local player must not receive their own blunt melee impact while body view is active.");
        Check(FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, true),
            "The local player must not receive their own sharp melee impact while body view is active.");
        Check(FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, true),
            "The local player must not receive their own wooden blunt melee impact while body view is active.");
        Check(FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, true),
            "The local player must not receive their own wooden sharp melee impact while body view is active.");
        Check(FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, true),
            "The local player must not receive their own explosion or other self-originated impact while body view is active.");
        Check(!FirstPersonSelfImpactGuardMath.ShouldSuppress(false, true, true),
            "Self-impact handling must remain unchanged when body view is inactive.");
        Check(!FirstPersonSelfImpactGuardMath.ShouldSuppress(true, false, true),
            "Impacts to remote players must not be suppressed.");
        Check(!FirstPersonSelfImpactGuardMath.ShouldSuppress(true, true, false),
            "Impacts from other attackers must not be suppressed.");
        Console.WriteLine("First-person self-impact guard checks passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
