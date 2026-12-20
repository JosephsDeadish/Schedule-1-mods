namespace CompatibilityHelper;

internal static class ChassisControllerHazardPolicy
{
    internal static bool ShouldToggle(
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
