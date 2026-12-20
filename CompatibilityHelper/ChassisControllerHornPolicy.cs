namespace CompatibilityHelper;

internal static class ChassisControllerHornPolicy
{
    internal static bool ShouldHonk(
        bool enabled,
        bool buttonPressedThisFrame,
        bool playerIsLocal,
        bool vehiclePresent,
        bool localPlayerIsDriver,
        bool acceptsInput,
        bool isTyping)
        => enabled
            && buttonPressedThisFrame
            && playerIsLocal
            && vehiclePresent
            && localPlayerIsDriver
            && acceptsInput
            && !isTyping;
}
