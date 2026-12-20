namespace CompatibilityHelper;

internal sealed class OptionalPreferenceBridge(
    Func<bool?> readExternalValue,
    Action<bool> writeExternalValue,
    bool preferenceAlreadyConfigured,
    bool initialRequestedValue)
{
    private bool initialized;
    private bool lastRequestedValue;

    internal bool? Synchronize(bool requestedValue)
    {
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
        else if (requestedValue == lastRequestedValue)
        {
            return null;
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
