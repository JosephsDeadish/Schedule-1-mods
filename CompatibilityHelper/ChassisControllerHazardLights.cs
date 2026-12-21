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

            if (!ChassisGamepadControlPolicy.IsValidControlName(buttonControlName))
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

            Type? gameInputType = GameInputType.Value;
            if (gameInputType == null
                || OnFootBodyViewRuntime.ReadMember(gameInputType, null, "IsTyping", isStatic: true) is not false)
                return;

            Type? playerType = PlayerType.Value;
            object? player = playerType == null
                ? null
                : OnFootBodyViewRuntime.ReadMember(playerType, null, "Local", isStatic: true);
            if (player == null
                || OnFootBodyViewRuntime.ReadMember(player.GetType(), player, "IsLocalPlayer", false) is not true)
                return;

            object? networkVehicle = OnFootBodyViewRuntime.ReadMember(
                player.GetType(), player, "CurrentVehicle", isStatic: false);
            if (networkVehicle == null)
                return;

            Type? chassisApi = ChassisApiType.Value;
            if (chassisApi == null)
            {
                WarnOnce("Chassis controller hazard lights require the Chassis mod's public API.");
                return;
            }

            MethodInfo[] setCandidates = chassisApi.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(method => method.Name == "SetIndicator"
                    && method.ReturnType == typeof(void)
                    && method.GetParameters() is { Length: 2 } parameters
                    && parameters[0].ParameterType.Name == "LandVehicle"
                    && parameters[1].ParameterType == typeof(int))
                .ToArray();
            MethodInfo[] getCandidates = chassisApi.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(method => method.Name == "Indicator"
                    && method.ReturnType == typeof(int)
                    && method.GetParameters() is { Length: 1 } parameters
                    && parameters[0].ParameterType.Name == "LandVehicle")
                .ToArray();
            if (setCandidates.Length != 1 || getCandidates.Length != 1)
            {
                WarnOnce("Chassis controller hazard lights skipped because the public indicator API was not recognized.");
                return;
            }

            Type vehicleType = setCandidates[0].GetParameters()[0].ParameterType;
            object? vehicle = vehicleType.IsInstanceOfType(networkVehicle)
                ? networkVehicle
                : GetComponent(networkVehicle, vehicleType);
            if (vehicle == null)
                return;

            bool isDriver = OnFootBodyViewRuntime.ReadMember(
                vehicle.GetType(), vehicle, "LocalPlayerIsDriver", isStatic: false) is true;
            object? vehicleState = OnFootBodyViewRuntime.ReadMember(
                vehicle.GetType(), vehicle, "State", isStatic: false);
            bool acceptsInput = vehicleState == null
                || OnFootBodyViewRuntime.ReadMember(
                    vehicleState.GetType(), vehicleState, "IsAcceptingInput", isStatic: false) is true;
            if (!ChassisControllerHazardPolicy.ShouldToggle(
                    enabled,
                    buttonPressedThisFrame: true,
                    playerIsLocal: true,
                    vehiclePresent: true,
                    localPlayerIsDriver: isDriver,
                    acceptsInput,
                    isTyping: false))
                return;

            int side = (int)getCandidates[0].Invoke(null, new[] { vehicle })!;
            setCandidates[0].Invoke(null, new object[] { vehicle, side == 2 ? 0 : 2 });
        }
        catch (Exception ex)
        {
            WarnOnce($"Chassis controller hazard lights stopped after an API check failed ({ex.GetType().Name}).");
        }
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
