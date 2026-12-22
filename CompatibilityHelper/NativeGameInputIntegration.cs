using System.Reflection;
using HarmonyLib;

namespace CompatibilityHelper;

internal static class NativeGameInputIntegration
{
    private const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly AssemblyAwareCache<Type> GameInputType =
        new(() => FindType("Il2CppScheduleOne.GameInput", "ScheduleOne.GameInput"));
    private static readonly AssemblyAwareCache<Type> Vector2Type =
        new(() => FindType("UnityEngine.Vector2", "Il2CppUnityEngine.Vector2"));
    private static readonly HashSet<MethodBase> patched = new();
    private static PropertyInfo? motionAxis;
    private static PropertyInfo? cameraAxis;
    private static PropertyInfo? vehicleDriveAxis;
    private static object? zeroVector;
    private static bool axesResolved;
    private static bool axesWarningLogged;
    private static bool actionsWarningLogged;
    private static bool enabled;
    private static Type? attemptedGameInputType;
    private static string? previousOwnedContext;
    private static Action<string>? logger;

    private static readonly (string Name, string[] Parameters)[] GameplayCallbacks =
    {
        ("OnJump", Array.Empty<string>()),
        ("OnSprint", Array.Empty<string>()),
        ("OnPrimaryClick", Array.Empty<string>()),
        ("OnSecondaryClick", Array.Empty<string>()),
        ("OnTertiaryClick", Array.Empty<string>()),
        ("OnInteract", Array.Empty<string>()),
        ("OnReload", Array.Empty<string>()),
        ("OnCrouch", Array.Empty<string>()),
        ("OnControllerCombo", new[] { "UnityEngine.InputSystem.InputValue" }),
        ("OnVehicleHandbrake", Array.Empty<string>()),
        ("OnVehicleResetCamera", Array.Empty<string>()),
        ("OnVehicleToggleLights", Array.Empty<string>()),
        ("OnSkateboardMount", Array.Empty<string>()),
        ("OnSkateboardDismount", Array.Empty<string>())
    };

    internal static void Update(HarmonyLib.Harmony harmony, Action<string> warningLogger)
    {
        enabled = true;
        logger = warningLogger;
        Type? gameInput = GameInputType.Value;
        if (gameInput == null || attemptedGameInputType == gameInput)
            return;

        attemptedGameInputType = gameInput;
        ResolveAxes(gameInput);
        TryPatchAxisCallback(harmony, gameInput, "OnMotion");
        TryPatchAxisCallback(harmony, gameInput, "OnCamera");
        TryPatchAxisCallback(harmony, gameInput, "OnVehicleDrive");
        foreach ((string name, string[] parameters) in GameplayCallbacks)
            TryPatchGameplayCallback(harmony, gameInput, name, parameters);
    }

    internal static void SetEnabled(bool value) => enabled = value;

    internal static void ClearGameplayAxes()
    {
        try
        {
            if (!axesResolved && GameInputType.Value is Type gameInput)
                ResolveAxes(gameInput);
            if (!axesResolved)
                return;
            SetAxis(motionAxis, CreateZeroVector());
            SetAxis(cameraAxis, CreateZeroVector());
            SetAxis(vehicleDriveAxis, 0f);
        }
        catch (Exception ex)
        {
            WarnAxes($"Native gameplay axes could not be cleared safely ({ex.GetType().Name}).");
        }
    }

    internal static bool ShouldSuppressGameplayAction()
        => enabled && ControllerInputContextRouter.Shared.SuppressesNativeGameplayInput;

    internal static bool TryGetVerifiedAxisClearTransition(out bool shouldClear)
    {
        string? previous = previousOwnedContext;
        string current = ControllerInputContextRouter.Shared.ActiveContext;
        bool previousSuppression = NativeInputRoutingPolicy.SuppressesGameplayInput(previous);
        bool currentSuppression = NativeInputRoutingPolicy.SuppressesGameplayInput(current);
        shouldClear = previousSuppression != currentSuppression;
        previousOwnedContext = current;
        return shouldClear;
    }

    private static void TryPatchAxisCallback(HarmonyLib.Harmony harmony, Type gameInput, string name)
    {
        if (!axesResolved)
            return;
        Type? inputValue = FindType("UnityEngine.InputSystem.InputValue");
        if (inputValue == null)
            return;
        MethodInfo? method = FindExactMethod(gameInput, name, typeof(void), new[] { inputValue });
        if (method == null)
        {
            WarnAxes($"Native input hook skipped: {gameInput.FullName}.{name}(InputValue) did not match the exported signature.");
            return;
        }
        PatchOnce(harmony, method, nameof(AxisCallbackPrefix));
    }

    private static void TryPatchGameplayCallback(
        HarmonyLib.Harmony harmony,
        Type gameInput,
        string name,
        string[] parameterNames)
    {
        Type[]? parameters = ResolveParameterTypes(parameterNames);
        if (parameters == null)
            return;
        MethodInfo? method = FindExactMethod(gameInput, name, typeof(void), parameters);
        if (method == null)
        {
            if (!actionsWarningLogged)
            {
                actionsWarningLogged = true;
                logger?.Invoke($"Some native gameplay handlers were not patched because their signatures differ from the exported GameInput API ({gameInput.Assembly.GetName().Version}).");
            }
            return;
        }
        PatchOnce(harmony, method, nameof(GameplayCallbackPrefix));
    }

    private static void ResolveAxes(Type gameInput)
    {
        if (axesResolved)
            return;
        Type? vector2 = Vector2Type.Value;
        if (vector2 == null)
            return;
        motionAxis = FindStaticProperty(gameInput, "MotionAxis", vector2);
        cameraAxis = FindStaticProperty(gameInput, "CameraAxis", vector2);
        vehicleDriveAxis = FindStaticProperty(gameInput, "VehicleDriveAxis", typeof(float));
        if (motionAxis == null || cameraAxis == null || vehicleDriveAxis == null)
        {
            WarnAxes("Native input-axis suppression is unavailable because the exported MotionAxis, CameraAxis, or VehicleDriveAxis property is missing.");
            return;
        }
        zeroVector = Activator.CreateInstance(vector2);
        axesResolved = true;
    }

    private static PropertyInfo? FindStaticProperty(Type type, string name, Type expectedType)
    {
        PropertyInfo? property = type.GetProperty(name, StaticMembers);
        return property?.PropertyType == expectedType && property.GetMethod?.IsStatic == true
            && property.SetMethod?.IsStatic == true ? property : null;
    }

    private static void PatchOnce(HarmonyLib.Harmony harmony, MethodInfo method, string prefixName)
    {
        if (patched.Contains(method))
            return;
        try
        {
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(NativeGameInputIntegration),
                prefixName) { priority = Priority.First });
            patched.Add(method);
        }
        catch (Exception ex)
        {
            if (!actionsWarningLogged)
            {
                actionsWarningLogged = true;
                logger?.Invoke($"Native GameInput hook {method.Name} could not be installed ({ex.GetType().Name}); that action remains native.");
            }
        }
    }

    private static MethodInfo? FindExactMethod(Type type, string name, Type returnType, Type[] parameters)
    {
        MethodInfo[] matches = type.GetMethods(InstanceMembers)
            .Where(method => method.Name == name && method.ReturnType == returnType
                && !method.IsStatic
                && method.GetParameters().Select(parameter => parameter.ParameterType)
                    .SequenceEqual(parameters))
            .ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static Type[]? ResolveParameterTypes(string[] names)
    {
        if (names.Length == 0)
            return Type.EmptyTypes;
        Type[] result = new Type[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            Type? parameter = FindType(names[i], "Il2Cpp" + names[i]);
            if (parameter == null)
                return null;
            result[i] = parameter;
        }
        return result;
    }

    private static bool AxisCallbackPrefix()
    {
        if (!ShouldSuppressGameplayAction())
            return true;
        return false;
    }

    private static bool GameplayCallbackPrefix()
        => !ShouldSuppressGameplayAction();

    private static object? CreateZeroVector()
    {
        return zeroVector;
    }

    private static void SetAxis(PropertyInfo? property, object? value)
    {
        if (property == null || value == null)
            return;
        property.SetValue(null, value);
    }

    private static void WarnAxes(string message)
    {
        if (axesWarningLogged)
            return;
        axesWarningLogged = true;
        logger?.Invoke(message);
    }

    private static Type? FindType(params string[] names)
    {
        foreach (string name in names)
            if (Type.GetType(name, false) is Type type)
                return type;
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            foreach (string name in names)
                if (assembly.GetType(name, false) is Type type)
                    return type;
        return null;
    }
}
