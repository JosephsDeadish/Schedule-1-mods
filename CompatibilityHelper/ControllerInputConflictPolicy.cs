namespace CompatibilityHelper;

internal static class ControllerInputConflictPolicy
{
    internal static bool ShouldRunGameplayActions(bool radialMenuOpen, string? activeContext)
        => !radialMenuOpen
            && string.Equals(activeContext, "gameplay", StringComparison.OrdinalIgnoreCase);

    internal static bool IsConsumedByPriorAction(
        bool priorActionTriggered,
        string? priorControl,
        string? currentControl)
        => priorActionTriggered
            && !string.IsNullOrWhiteSpace(priorControl)
            && string.Equals(priorControl, currentControl, StringComparison.Ordinal);
}
