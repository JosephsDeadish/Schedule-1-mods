namespace CompatibilityHelper;

internal static class NativeInputRoutingPolicy
{
    internal static bool SuppressesGameplayInput(string? context)
    {
        if (string.IsNullOrWhiteSpace(context))
            return false;

        ReadOnlySpan<char> normalized = context.AsSpan().Trim();
        return normalized.Equals("phone", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("ui", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("modal", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("menu", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("inventory", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsVerifiedAxisClearTransition(string? previousContext, string? currentContext)
        => SuppressesGameplayInput(previousContext) != SuppressesGameplayInput(currentContext);
}
