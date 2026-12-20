namespace CompatibilityHelper;

internal static class OptionalFeature
{
    internal static bool TryRun(Action action, Action<Exception> onFailure)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex)
        {
            onFailure(ex);
            return false;
        }
    }
}
