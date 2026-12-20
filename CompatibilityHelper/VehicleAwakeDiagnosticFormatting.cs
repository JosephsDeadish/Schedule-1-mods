using System.Collections;
using System.Reflection;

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

        object? owner = ReadProperty(instance, "gameObject");
        string description = objectName == null ? typeName : $"{typeName} ('{objectName}')";
        string? components = ReadComponentTypes(owner, instance.GetType());
        return components == null ? description : $"{description}; attached components: {components}";
    }

    private static string? ReadComponentTypes(object? gameObject, Type instanceType)
    {
        if (gameObject == null)
            return null;

        try
        {
            MethodInfo? method = gameObject.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(candidate =>
                {
                    ParameterInfo[] parameters = candidate.GetParameters();
                    return candidate.Name == "GetComponents"
                        && parameters.Length == 1
                        && parameters[0].ParameterType == typeof(Type);
                });
            Type componentType = Type.GetType("UnityEngine.Component, UnityEngine.CoreModule", false)
                ?? instanceType;
            if (method?.Invoke(gameObject, new object[] { componentType }) is not IEnumerable components)
                return null;

            var names = new List<string>();
            int count = 0;
            foreach (object? component in components)
            {
                if (component == null)
                    continue;

                count++;
                if (names.Count < 16)
                    names.Add(component.GetType().FullName ?? component.GetType().Name);
            }

            if (count == 0)
                return "(none)";
            if (count > names.Count)
                names.Add($"… +{count - names.Count} more");
            return string.Join(", ", names);
        }
        catch
        {
            return null;
        }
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
