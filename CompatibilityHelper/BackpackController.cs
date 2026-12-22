using System.Reflection;

namespace CompatibilityHelper;

internal static class BackpackController
{
    private const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance;
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;
    private static readonly AssemblyAwareCache<BackpackAccessors> Accessors =
        new(ResolveAccessors);
    private static Action<string>? warningLogger;
    private static bool warningLogged;

    internal static bool IsAvailable(Action<string> logger)
    {
        warningLogger = logger;
        BackpackAccessors? accessors = Accessors.Value;
        if (accessors == null)
            return false;

        try
        {
            object? instance = accessors.Instance.GetValue(null);
            return instance != null && accessors.IsUnlocked.GetValue(instance) is true;
        }
        catch (Exception ex)
        {
            WarnOnce($"Backpack controller action stopped because the verified API could not be read ({ex.GetType().Name}).");
            return false;
        }
    }

    internal static bool TryToggle(Action<string> logger)
    {
        warningLogger = logger;
        BackpackAccessors? accessors = Accessors.Value;
        if (accessors == null || !IsAvailable(logger))
            return false;

        try
        {
            object? instance = accessors.Instance.GetValue(null);
            if (instance == null)
                return false;

            (accessors.IsOpen.GetValue(instance) is true
                ? accessors.Close
                : accessors.Open).Invoke(instance, null);
            return true;
        }
        catch (Exception ex)
        {
            WarnOnce($"Backpack controller action stopped because the verified API call failed ({ex.GetType().Name}).");
            return false;
        }
    }

    private static BackpackAccessors? ResolveAccessors()
    {
        Type? type = FindType("Backpack.PlayerBackpack");
        if (type == null)
            return null;

        AssemblyName assembly = type.Assembly.GetName();
        if (!BackpackControllerPolicy.IsSupportedAssembly(assembly.Name, assembly.Version))
        {
            WarnOnce($"Backpack controller action supports Backpack 1.10.2.0 only; found {assembly.Name} {assembly.Version}.");
            return null;
        }

        PropertyInfo? instance = type.GetProperty("Instance", PublicStatic);
        PropertyInfo? isUnlocked = type.GetProperty("IsUnlocked", PublicInstance);
        PropertyInfo? isOpen = type.GetProperty("IsOpen", PublicInstance);
        MethodInfo? open = type.GetMethod("Open", PublicInstance, null, Type.EmptyTypes, null);
        MethodInfo? close = type.GetMethod("Close", PublicInstance, null, Type.EmptyTypes, null);
        if (instance?.GetMethod?.IsStatic != true || instance.PropertyType != type
            || !IsBooleanGetter(isUnlocked, isStatic: false)
            || !IsBooleanGetter(isOpen, isStatic: false)
            || !IsParameterlessVoid(open) || !IsParameterlessVoid(close))
        {
            WarnOnce("Backpack controller action was not enabled because Backpack 1.10.2.0 does not expose the verified PlayerBackpack API.");
            return null;
        }

        return new BackpackAccessors(instance, isUnlocked!, isOpen!, open!, close!);
    }

    private static bool IsBooleanGetter(PropertyInfo? property, bool isStatic)
        => property?.PropertyType == typeof(bool)
            && property.GetMethod?.IsPublic == true
            && property.GetMethod.IsStatic == isStatic
            && property.GetIndexParameters().Length == 0;

    private static bool IsParameterlessVoid(MethodInfo? method)
        => method?.IsPublic == true
            && !method.IsStatic
            && method.ReturnType == typeof(void)
            && method.GetParameters().Length == 0;

    private static Type? FindType(string fullName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type? type = assembly.GetType(fullName, false);
            if (type != null)
                return type;
        }
        return null;
    }

    private static void WarnOnce(string message)
    {
        if (warningLogged)
            return;
        warningLogged = true;
        warningLogger?.Invoke(message);
    }

    private sealed record BackpackAccessors(
        PropertyInfo Instance,
        PropertyInfo IsUnlocked,
        PropertyInfo IsOpen,
        MethodInfo Open,
        MethodInfo Close);
}
