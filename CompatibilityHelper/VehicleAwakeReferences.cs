using System.Reflection;

namespace CompatibilityHelper;

internal static class VehicleAwakeReferences
{
    private static readonly string[] Names = { "Seats", "boundingBox", "driveWheels", "steerWheels" };

    internal static string Describe(object instance)
    {
        var states = new List<string>(Names.Length);
        Type type = instance.GetType();
        foreach (string name in Names)
        {
            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                PropertyInfo? property = type.GetProperty(name, flags);
                FieldInfo? field = property == null ? type.GetField(name, flags) : null;
                if (field == null && (property?.GetMethod == null || property.GetIndexParameters().Length != 0))
                {
                    states.Add($"{name}=unavailable");
                    continue;
                }

                object? value = property != null ? property.GetValue(instance) : field!.GetValue(instance);
                if (value == null)
                {
                    states.Add($"{name}=null");
                    continue;
                }

                object? length = name == "boundingBox" ? null
                    : value is Array array ? array.Length
                    : value.GetType().GetProperty("Length", BindingFlags.Instance | BindingFlags.Public)?.GetValue(value);
                states.Add(length is int count ? $"{name}=present(length {count})" : $"{name}=present");
            }
            catch
            {
                states.Add($"{name}=unavailable");
            }
        }

        return string.Join(", ", states);
    }
}
