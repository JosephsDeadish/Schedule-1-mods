namespace CompatibilityHelper;

internal sealed class FrameRateCapController
{
    private readonly Func<int> getFrameRate;
    private readonly Action<int> setFrameRate;
    private bool isApplied;
    private bool yielded;
    private int previousFrameRate;
    private int appliedFrameRate;

    internal bool IsApplied => isApplied;
    internal bool YieldedToExternalChange => yielded;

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
            yielded = false;
            return;
        }

        int currentFrameRate = getFrameRate();
        if (isApplied && currentFrameRate != appliedFrameRate)
        {
            isApplied = false;
            yielded = true;
        }

        if (yielded)
        {
            if (targetFrameRate == appliedFrameRate)
                return;
            yielded = false;
        }

        if (!isApplied)
        {
            previousFrameRate = currentFrameRate;
            isApplied = true;
        }

        appliedFrameRate = targetFrameRate;
        if (currentFrameRate != appliedFrameRate)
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
