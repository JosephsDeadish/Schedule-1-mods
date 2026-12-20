namespace CompatibilityHelper;

internal static class VehicleAwakeDiagnosticFormatting
{
    internal static string Describe(object? instance)
    {
        if (instance == null)
            return "(unknown instance)";

        string typeName = instance.GetType().FullName ?? instance.GetType().Name;
        string? objectName = ReadName(instance);
        if (objectName == null)
        {
            object? gameObject = ReadProperty(instance, "gameObject");
            objectName = gameObject == null ? null : ReadName(gameObject);
        }

        return objectName == null ? typeName : $"{typeName} ('{objectName}')";
    }

    private static string? ReadName(object instance)
        => ReadProperty(instance, "name") as string;

    private static object? ReadProperty(object instance, string name)
    {
        try
        {
            return instance.GetType().GetProperty(name)?.GetValue(instance);
        }
        catch
        {
            return null;
        }
    }
}
