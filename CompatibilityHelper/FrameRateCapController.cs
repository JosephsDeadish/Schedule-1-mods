namespace CompatibilityHelper;

internal sealed class FrameRateCapController
{
    private readonly Func<int> getFrameRate;
    private readonly Action<int> setFrameRate;
    private bool isApplied;
    private int previousFrameRate;
    private int appliedFrameRate;

    internal FrameRateCapController(Func<int> getFrameRate, Action<int> setFrameRate)
    {
        this.getFrameRate = getFrameRate;
        this.setFrameRate = setFrameRate;
    }

    internal void Update(bool enabled, int targetFrameRate)
    {
        if (!enabled)
        {
            Restore();
            return;
        }

        if (!isApplied)
        {
            previousFrameRate = getFrameRate();
            isApplied = true;
        }

        appliedFrameRate = targetFrameRate;
        if (getFrameRate() != appliedFrameRate)
            setFrameRate(appliedFrameRate);
    }

    internal void Restore()
    {
        if (!isApplied)
            return;

        if (getFrameRate() == appliedFrameRate)
            setFrameRate(previousFrameRate);
        isApplied = false;
    }
}
