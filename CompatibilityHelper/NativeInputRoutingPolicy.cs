namespace CompatibilityHelper;

internal static class NativeInputRoutingPolicy
{
    internal static bool SuppressesGameplayInput(string? context)
    {
        if (string.IsNullOrWhiteSpace(context))
            return false;

        return context.Trim().ToLowerInvariant() switch
        {
            "phone" or "ui" or "modal" or "menu" or "inventory" => true,
            _ => false
        };
    }

    internal static bool IsVerifiedAxisClearTransition(string? previousContext, string? currentContext)
        => SuppressesGameplayInput(previousContext) != SuppressesGameplayInput(currentContext);
}
