namespace CompatibilityHelper;

internal sealed class VSyncOverride
{
    private readonly FrameRateCapController setting;

    internal VSyncOverride(Func<int> getVSyncCount, Action<int> setVSyncCount)
    {
        setting = new FrameRateCapController(getVSyncCount, setVSyncCount);
    }

    internal bool YieldedToExternalChange => setting.YieldedToExternalChange;

    internal void Update(bool enabled) => setting.Update(enabled, 0);

    internal void Restore() => setting.Restore();
}
