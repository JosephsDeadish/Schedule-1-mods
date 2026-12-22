using System.Collections.Concurrent;
using System.Reflection;

namespace CompatibilityHelper;

internal static class ChassisControllerHazardLights
{
    private static readonly AssemblyAwareCache<Type> GamepadType =
        new(() => FindType("UnityEngine.InputSystem.Gamepad"));
    private static readonly AssemblyAwareCache<Type> PlayerType =
        new(() => FindType("ScheduleOne.PlayerScripts.Player", "Il2CppScheduleOne.PlayerScripts.Player"));
    private static readonly AssemblyAwareCache<Type> GameInputType =
        new(() => FindType("ScheduleOne.GameInput", "Il2CppScheduleOne.GameInput"));
    private static readonly AssemblyAwareCache<Type> ChassisApiType =
        new(() => FindType("Chassis.Api.ChassisApi"));
    private static readonly AssemblyAwareCache<MethodInfo> SetIndicatorMethod =
        new(() => FindIndicatorMethod("SetIndicator", typeof(void), 2));
    private static readonly AssemblyAwareCache<MethodInfo> IndicatorMethod =
        new(() => FindIndicatorMethod("Indicator", typeof(int), 1));
    private static readonly ConcurrentDictionary<(Type Type, string ControlName), GamepadAccessorsResult>
        GamepadAccessorsByTypeAndControl = new();
    private static Action<string>? logger;
    private static bool warningLogged;

    internal static void Tick(bool enabled, string buttonControlName, Action<string> warningLogger)
    {
        logger = warningLogger;
        if (!enabled)
            return;

        try
        {
            Type? gamepadType = GamepadType.Value;
            object? gamepad = gamepadType?.GetProperty("current", BindingFlags.Public | BindingFlags.Static)
                ?.GetValue(null);
            if (gamepad == null)
                return;

            if (!GamepadControlNamePolicy.IsValidControlName(buttonControlName))
            {
                WarnOnce("Chassis controller hazard button must be a public Gamepad control name such as buttonWest or leftShoulder.");
                return;
            }

            GamepadAccessorsResult result = GamepadAccessorsByTypeAndControl.GetOrAdd(
                (gamepad.GetType(), buttonControlName), key => ResolveGamepadAccessors(key.Type, key.ControlName));
            if (result.Accessors == null)
            {
                WarnOnce($"Chassis controller hazard lights cannot read Gamepad control '{buttonControlName}'.");
                return;
            }
            object? shoulder = result.Accessors.Button.GetValue(gamepad);
            if (shoulder == null || result.Accessors.WasPressedThisFrame.GetValue(shoulder) is not true)
                return;

            TryToggle(warningLogger);
        }
        catch (Exception ex)
        {
            WarnOnce($"Chassis controller hazard lights stopped after an API check failed ({ex.GetType().Name}).");
        }
    }

    internal static bool IsAvailable()
    {
        try
        {
            Type? playerType = PlayerType.Value;
            object? player = playerType == null ? null
                : OnFootBodyViewRuntime.ReadMember(playerType, null, "Local", true);
            object? networkVehicle = player == null ? null
                : OnFootBodyViewRuntime.ReadMember(player.GetType(), player, "CurrentVehicle", false);
            if (player == null || networkVehicle == null || GameInputType.Value == null
                || OnFootBodyViewRuntime.ReadMember(GameInputType.Value, null, "IsTyping", true) is not false
                || OnFootBodyViewRuntime.ReadMember(player.GetType(), player, "IsLocalPlayer", false) is not true
                || SetIndicatorMethod.Value == null || IndicatorMethod.Value == null)
                return false;
            object? vehicle = ResolveVehicle(networkVehicle);
            if (vehicle == null)
                return false;
            object? state = OnFootBodyViewRuntime.ReadMember(vehicle.GetType(), vehicle, "State", false);
            return OnFootBodyViewRuntime.ReadMember(vehicle.GetType(), vehicle, "LocalPlayerIsDriver", false) is true
                && (state == null || OnFootBodyViewRuntime.ReadMember(state.GetType(), state, "IsAcceptingInput", false) is true);
        }
        catch { return false; }
    }

    internal static bool TryToggle(Action<string> warningLogger)
    {
        logger = warningLogger;
        try
        {
            if (!IsAvailable())
                return false;
            Type? playerType = PlayerType.Value;
            object? player = playerType == null ? null : OnFootBodyViewRuntime.ReadMember(playerType, null, "Local", true);
            object? networkVehicle = player == null ? null : OnFootBodyViewRuntime.ReadMember(player.GetType(), player, "CurrentVehicle", false);
            object? vehicle = networkVehicle == null ? null : ResolveVehicle(networkVehicle);
            MethodInfo? setIndicator = SetIndicatorMethod.Value;
            MethodInfo? indicator = IndicatorMethod.Value;
            if (vehicle == null || setIndicator == null || indicator == null)
                return false;
            int side = (int)indicator.Invoke(null, new[] { vehicle })!;
            setIndicator.Invoke(null, new object[] { vehicle, side == 2 ? 0 : 2 });
            return true;
        }
        catch (Exception ex)
        {
            WarnOnce($"Chassis controller hazard lights stopped after an API check failed ({ex.GetType().Name}).");
            return false;
        }
    }

    private static object? ResolveVehicle(object networkVehicle)
    {
        MethodInfo? method = SetIndicatorMethod.Value;
        if (method == null)
            return null;
        Type type = method.GetParameters()[0].ParameterType;
        return type.IsInstanceOfType(networkVehicle) ? networkVehicle : GetComponent(networkVehicle, type);
    }

    private static MethodInfo? FindIndicatorMethod(string name, Type returnType, int parameterCount)
    {
        Type? chassisApi = ChassisApiType.Value;
        MethodInfo[] candidates = chassisApi?.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => method.Name == name
                && method.ReturnType == returnType
                && method.GetParameters() is var parameters
                && parameters.Length == parameterCount
                && parameters[0].ParameterType.Name == "LandVehicle"
                && (parameterCount == 1 || parameters[1].ParameterType == typeof(int)))
            .ToArray() ?? Array.Empty<MethodInfo>();
        return candidates.Length == 1 ? candidates[0] : null;
    }

    private static GamepadAccessorsResult ResolveGamepadAccessors(Type type, string controlName)
    {
        try
        {
            PropertyInfo button = type.GetProperty(controlName, BindingFlags.Public | BindingFlags.Instance)
                ?? throw new MissingMemberException(type.FullName, controlName);
            PropertyInfo wasPressedThisFrame = button.PropertyType.GetProperty(
                    "wasPressedThisFrame", BindingFlags.Public | BindingFlags.Instance)
                ?? throw new MissingMemberException(button.PropertyType.FullName, "wasPressedThisFrame");
            if (button.GetMethod == null || wasPressedThisFrame.PropertyType != typeof(bool))
                throw new MissingMemberException(type.FullName, $"{controlName}.wasPressedThisFrame");
            return new GamepadAccessorsResult(new GamepadAccessors(button, wasPressedThisFrame));
        }
        catch
        {
            return new GamepadAccessorsResult(null);
        }
    }

    private static object? GetComponent(object instance, Type componentType)
    {
        MethodInfo? method = instance.GetType().GetMethod("GetComponent",
            BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(Type) }, null);
        return method?.Invoke(instance, new object[] { componentType });
    }

    private static Type? FindType(params string[] names)
    {
        foreach (string name in names)
        {
            Type? type = Type.GetType(name, throwOnError: false);
            if (type != null)
                return type;
        }

        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            foreach (string name in names)
            {
                Type? type = assembly.GetType(name, throwOnError: false);
                if (type != null)
                    return type;
            }
        }

        return null;
    }

    private static void WarnOnce(string message)
    {
        if (warningLogged)
            return;
        warningLogged = true;
        logger?.Invoke(message);
    }

    private sealed record GamepadAccessors(PropertyInfo Button, PropertyInfo WasPressedThisFrame);
    private sealed record GamepadAccessorsResult(GamepadAccessors? Accessors);
}
