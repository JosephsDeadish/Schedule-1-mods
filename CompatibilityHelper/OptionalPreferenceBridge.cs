namespace CompatibilityHelper;

internal sealed class OptionalPreferenceBridge
{
    private readonly Func<bool?> readExternalValue;
    private readonly Action<bool> writeExternalValue;
    private readonly bool preferenceAlreadyConfigured;
    private readonly bool initialRequestedValue;
    private bool initialized;
    private bool lastRequestedValue;

    internal OptionalPreferenceBridge(
        Func<bool?> readExternalValue,
        Action<bool> writeExternalValue,
        bool preferenceAlreadyConfigured,
        bool initialRequestedValue)
    {
        this.readExternalValue = readExternalValue;
        this.writeExternalValue = writeExternalValue;
        this.preferenceAlreadyConfigured = preferenceAlreadyConfigured;
        this.initialRequestedValue = initialRequestedValue;
    }

    internal bool? Synchronize(bool requestedValue)
    {
        if (initialized && requestedValue == lastRequestedValue)
            return null;

        bool? externalValue = readExternalValue();
        if (!externalValue.HasValue)
            return null;

        if (!initialized)
        {
            initialized = true;
            lastRequestedValue = requestedValue;
            if (!preferenceAlreadyConfigured && requestedValue == initialRequestedValue)
                return externalValue;
        }
        else
        {
            lastRequestedValue = requestedValue;
        }

        if (externalValue.Value != requestedValue)
            writeExternalValue(requestedValue);
        return null;
    }
}
