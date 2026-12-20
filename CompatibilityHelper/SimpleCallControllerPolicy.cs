namespace CompatibilityHelper;

internal static class SimpleCallControllerPolicy
{
    internal static bool ShouldCall(
        bool enabled,
        bool buttonPressedThisFrame,
        bool callButtonActive,
        bool isTyping)
        => enabled && buttonPressedThisFrame && callButtonActive && !isTyping;
}
