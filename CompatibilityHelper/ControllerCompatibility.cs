using System.Collections.Concurrent;
using System.Reflection;

namespace CompatibilityHelper;

public static class ControllerCompatibility
{
    private const string InputSystemAssemblyName = "Unity.InputSystem";
    private static readonly ConcurrentDictionary<Type, ActionAccessors> ActionAccessorsByType = new();
    private static readonly Lazy<PropertyInfo?> CurrentGamepadProperty = new(FindCurrentGamepadProperty);
    private static readonly Lazy<Type?> GamepadType = new(() =>
        FindInputSystemType("UnityEngine.InputSystem.Gamepad"));
    private static readonly Lazy<Type?> RebindingExtensionsType = new(FindRebindingExtensionsType);

    public static bool IsControllerConnected
    {
        get
        {
            try
            {
                return CurrentGamepadProperty.Value?.GetValue(null) != null;
            }
            catch
            {
                return false;
            }
        }
    }

    public static bool WasActionPressedThisFrame(object? actionOrReference)
    {
        try
        {
            object? action = GetAction(actionOrReference);
            if (action == null)
                return false;

            MethodInfo? method = ActionAccessorsByType.GetOrAdd(action.GetType(), FindActionAccessors).WasPressedThisFrame;
            return method?.Invoke(action, null) is true;
        }
        catch
        {
            return false;
        }
    }

    public static bool WasGamepadActionPressedThisFrame(object? actionOrReference)
    {
        try
        {
            object? action = GetAction(actionOrReference);
            if (action == null)
                return false;

            ActionAccessors accessors = ActionAccessorsByType.GetOrAdd(action.GetType(), FindActionAccessors);
            if (accessors.WasPressedThisFrame?.Invoke(action, null) is not true)
                return false;

            object? control = accessors.ActiveControl?.GetValue(action);
            object? device = control?.GetType().GetProperty("device", BindingFlags.Public | BindingFlags.Instance)
                ?.GetValue(control);
            return device != null && GamepadType.Value?.IsInstanceOfType(device) == true;
        }
        catch
        {
            return false;
        }
    }

    public static string? GetBindingDisplayString(object? actionOrReference, string controlScheme = "Gamepad")
    {
        if (string.IsNullOrWhiteSpace(controlScheme))
            return null;

        try
        {
            object? action = GetAction(actionOrReference);
            if (action == null)
                return null;

            Type actionType = action.GetType();
            MethodInfo? extension = FindBindingDisplayExtension(actionType);
            if (extension != null)
            {
                ParameterInfo[] parameters = extension.GetParameters();
                object?[] arguments =
                {
                    action,
                    Enum.ToObject(parameters[1].ParameterType, 0),
                    controlScheme
                };
                return extension.Invoke(null, arguments) as string;
            }

            MethodInfo? instanceMethod = ActionAccessorsByType.GetOrAdd(actionType, FindActionAccessors).GetBindingDisplayString;
            if (instanceMethod == null)
                return null;

            object?[] instanceArguments = instanceMethod.GetParameters().Length == 0
                ? Array.Empty<object?>()
                : new object?[] { controlScheme };
            return instanceMethod.Invoke(action, instanceArguments) as string;
        }
        catch
        {
            return null;
        }
    }

    public static string? GetBindingDisplayStringForCurrentInput(
        object? actionOrReference,
        string keyboardControlScheme = "Keyboard&Mouse")
        => GetBindingDisplayString(actionOrReference,
            IsControllerConnected ? "Gamepad" : keyboardControlScheme);

    private static object? GetAction(object? actionOrReference)
    {
        if (actionOrReference == null)
            return null;

        PropertyInfo? actionProperty = ActionAccessorsByType
            .GetOrAdd(actionOrReference.GetType(), FindActionAccessors)
            .Action;
        return actionProperty?.GetValue(actionOrReference) ?? actionOrReference;
    }

    private static ActionAccessors FindActionAccessors(Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
        return new ActionAccessors(
            type.GetProperty("action", flags),
            type.GetMethod("WasPressedThisFrame", flags, null, Type.EmptyTypes, null),
            type.GetProperty("activeControl", flags),
            type.GetMethod("GetBindingDisplayString", flags, null, new[] { typeof(string) }, null)
                ?? type.GetMethod("GetBindingDisplayString", flags, null, Type.EmptyTypes, null));
    }

    private static MethodInfo? FindBindingDisplayExtension(Type actionType)
    {
        Type? extensions = RebindingExtensionsType.Value;
        return extensions?.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(method =>
            {
                if (method.Name != "GetBindingDisplayString")
                    return false;
                ParameterInfo[] parameters = method.GetParameters();
                return parameters.Length == 3
                    && parameters[0].ParameterType.IsAssignableFrom(actionType)
                    && parameters[1].ParameterType.IsEnum
                    && parameters[2].ParameterType == typeof(string);
            });
    }

    private static PropertyInfo? FindCurrentGamepadProperty()
    {
        Type? gamepadType = FindInputSystemType("UnityEngine.InputSystem.Gamepad");
        return gamepadType?.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
    }

    private static Type? FindRebindingExtensionsType()
        => FindInputSystemType("UnityEngine.InputSystem.InputActionRebindingExtensions");

    private static Type? FindInputSystemType(string fullName)
    {
        Type? type = Type.GetType($"{fullName}, {InputSystemAssemblyName}", throwOnError: false);
        if (type != null)
            return type;

        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            type = assembly.GetType(fullName, throwOnError: false);
            if (type != null)
                return type;
        }

        return null;
    }

    private sealed record ActionAccessors(
        PropertyInfo? Action,
        MethodInfo? WasPressedThisFrame,
        PropertyInfo? ActiveControl,
        MethodInfo? GetBindingDisplayString);
}
