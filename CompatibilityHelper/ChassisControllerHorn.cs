using System.Collections.Concurrent;
using System.Reflection;

namespace CompatibilityHelper;

internal static class ChassisControllerHorn
{
    private static readonly AssemblyAwareCache<Type> GamepadType =
        new(() => FindType("UnityEngine.InputSystem.Gamepad"));
    private static readonly AssemblyAwareCache<Type> PlayerType =
        new(() => FindType("ScheduleOne.PlayerScripts.Player", "Il2CppScheduleOne.PlayerScripts.Player"));
    private static readonly AssemblyAwareCache<Type> GameInputType =
        new(() => FindType("ScheduleOne.GameInput", "Il2CppScheduleOne.GameInput"));
    private static readonly AssemblyAwareCache<Type> ChassisApiType =
        new(() => FindType("Chassis.Api.ChassisApi"));
    private static readonly AssemblyAwareCache<MethodInfo> HonkMethod = new(FindHonkMethod);
    private static readonly ConcurrentDictionary<(Type Type, string ControlName), GamepadAccessorsResult>
        GamepadAccessorsByTypeAndControl = new();
    private static Action<string>? logger;
    private static bool warningLogged;

    internal static void Tick(
        bool enabled,
        string buttonControlName,
        bool inputConsumedByConflictingAction,
        Action<string> warningLogger)
    {
        logger = warningLogger;
        if (!enabled || inputConsumedByConflictingAction)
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
                WarnOnce("Chassis controller horn button must be a public Gamepad control name such as buttonWest or leftShoulder.");
                return;
            }

            GamepadAccessorsResult result = GamepadAccessorsByTypeAndControl.GetOrAdd(
                (gamepad.GetType(), buttonControlName), key => ResolveGamepadAccessors(key.Type, key.ControlName));
            if (result.Accessors == null)
            {
                WarnOnce($"Chassis controller horn cannot read Gamepad control '{buttonControlName}'.");
                return;
            }
            object? button = result.Accessors.Button.GetValue(gamepad);
            if (button == null || result.Accessors.WasPressedThisFrame.GetValue(button) is not true)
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

            MethodInfo? honk = HonkMethod.Value;
            if (honk == null)
            {
                WarnOnce("Chassis controller horn skipped because the public ChassisApi.Honk signature was not recognized.");
                return;
            }

            Type vehicleType = honk.GetParameters()[0].ParameterType;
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
            if (!ChassisControllerHornPolicy.ShouldHonk(
                    enabled,
                    buttonPressedThisFrame: true,
                    playerIsLocal: true,
                    vehiclePresent: true,
                    localPlayerIsDriver: isDriver,
                    acceptsInput: acceptsInput,
                    isTyping: false))
                return;

            honk.Invoke(null, new[] { vehicle, (object)false });
        }
        catch (Exception ex)
        {
            WarnOnce($"Chassis controller horn stopped after an API check failed ({ex.GetType().Name}).");
        }
    }

    private static MethodInfo? FindHonkMethod()
    {
        Type? chassisApi = ChassisApiType.Value;
        MethodInfo[] candidates = chassisApi?.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => method.Name == "Honk"
                && method.ReturnType == typeof(void)
                && method.GetParameters() is { Length: 2 } parameters
                && parameters[0].ParameterType.Name == "LandVehicle"
                && parameters[1].ParameterType == typeof(bool))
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
