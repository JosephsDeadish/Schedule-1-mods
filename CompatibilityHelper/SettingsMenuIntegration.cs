using System.Reflection;

namespace CompatibilityHelper;

internal static class SettingsMenuIntegration
{
    private static readonly Lazy<Type> SettingsType = new(() =>
        Type.GetType("ModSettings.Settings, ModSettings", throwOnError: true)!);

    internal static void Toggle(string modName, string label, object preference)
        => Invoke("toggle", modName, label, preference);

    internal static void Slider(string modName, string label, object preference, int minimum, int maximum)
        => Invoke("slider", modName, label, preference, minimum, maximum);

    internal static void Button(string modName, string label, string buttonText, Action callback)
        => Invoke("button", modName, label, buttonText, callback);

    private static void Invoke(string methodName, params object[] arguments)
    {
        Invoke(SettingsType.Value, methodName, arguments);
    }

    internal static void Invoke(Type settingsType, string methodName, params object[] arguments)
    {
        MethodInfo? method = settingsType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(candidate =>
            {
                ParameterInfo[] parameters = candidate.GetParameters();
                if (!string.Equals(candidate.Name, methodName, StringComparison.Ordinal)
                    || parameters.Length < arguments.Length
                    || parameters.Skip(arguments.Length).Any(parameter => !parameter.IsOptional))
                    return false;

                for (int index = 0; index < parameters.Length; index++)
                    if (index < arguments.Length
                        && !parameters[index].ParameterType.IsInstanceOfType(arguments[index]))
                        return false;

                return true;
            });

        if (method == null)
            throw new MissingMethodException(settingsType.FullName, methodName);

        ParameterInfo[] parameters = method.GetParameters();
        object?[] completeArguments = new object?[parameters.Length];
        Array.Copy(arguments, completeArguments, arguments.Length);
        for (int index = arguments.Length; index < parameters.Length; index++)
            completeArguments[index] = parameters[index].DefaultValue;
        method.Invoke(null, completeArguments);
    }
}
