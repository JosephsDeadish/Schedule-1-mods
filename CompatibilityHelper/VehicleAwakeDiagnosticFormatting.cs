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
        string components = ReadComponentTypes(owner);
        return $"{description}; attached components: {components}";
    }

    private static string ReadComponentTypes(object? gameObject)
    {
        if (gameObject == null)
            return "(unavailable: no game object)";

        try
        {
            Type? componentType = Type.GetType("UnityEngine.Component, UnityEngine.CoreModule", false)
                ?? AppDomain.CurrentDomain.GetAssemblies()
                    .Select(assembly => assembly.GetType("UnityEngine.Component", false))
                    .FirstOrDefault(type => type != null);
            if (componentType == null)
                return "(unavailable: Unity component type not found)";

            MethodInfo[] methods = gameObject.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance);
            MethodInfo? method = methods
                .FirstOrDefault(candidate =>
                {
                    ParameterInfo[] parameters = candidate.GetParameters();
                    return candidate.Name == "GetComponents"
                        && !candidate.IsGenericMethod
                        && parameters.Length == 1
                        && parameters[0].ParameterType == typeof(Type);
                });
            object? result;
            if (method != null)
                result = method.Invoke(gameObject, new object[] { componentType });
            else
            {
                MethodInfo? il2CppMethod = methods.FirstOrDefault(candidate =>
                    candidate.Name == "GetComponents" && !candidate.IsGenericMethod
                    && candidate.GetParameters().Length == 1
                    && candidate.GetParameters()[0].ParameterType.FullName == "Il2CppSystem.Type");
                Type? il2CppType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(assembly => assembly.GetType("Il2CppInterop.Runtime.Il2CppType", false))
                    .FirstOrDefault(type => type != null);
                MethodInfo? convert = il2CppType?.GetMethod("From", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(Type) }, null);
                if (il2CppMethod != null && convert != null)
                {
                    object? convertedType = convert.Invoke(null, new object[] { componentType });
                    if (convertedType == null || !il2CppMethod.GetParameters()[0].ParameterType.IsInstanceOfType(convertedType))
                        return "(unavailable: Unity component type conversion failed)";
                    result = il2CppMethod.Invoke(gameObject, new[] { convertedType });
                }
                else
                {
                    MethodInfo? generic = methods.FirstOrDefault(candidate =>
                        candidate.Name == "GetComponents" && candidate.IsGenericMethodDefinition
                        && candidate.GetGenericArguments().Length == 1 && candidate.GetParameters().Length == 0);
                    if (generic == null)
                        return "(unavailable: component enumeration API not found)";
                    result = generic.MakeGenericMethod(componentType).Invoke(gameObject, null);
                }
            }
            if (result is not IEnumerable components)
                return "(unavailable: unsupported component collection)";

            var names = new List<string>();
            int count = 0;
            foreach (object? component in components)
            {
                if (component == null)
                    continue;

                count++;
                if (names.Count < 16)
                    names.Add(ReadComponentTypeName(component));
            }

            private static string ReadComponentTypeName(object component)
            {
                try
                {
                    object? nativeType = component.GetType()
                        .GetMethod("GetIl2CppType", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null)
                        ?.Invoke(component, null);
                    if (nativeType != null)
                    {
                        string? nativeName = ReadProperty(nativeType, "FullName") as string
                            ?? ReadProperty(nativeType, "Name") as string;
                        if (!string.IsNullOrEmpty(nativeName))
                            return nativeName;
                    }
                }
                catch
                {
                }

                return component.GetType().FullName ?? component.GetType().Name;
            }

            if (count == 0)
                return "(none)";
            if (count > names.Count)
                names.Add($"… +{count - names.Count} more");
            return string.Join(", ", names);
        }
        catch (Exception ex)
        {
            Exception failure = ex is TargetInvocationException { InnerException: not null } invocation
                ? invocation.InnerException : ex;
            return $"(unavailable: {failure.GetType().Name})";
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
