using System.Reflection;
using System.Collections.Concurrent;

namespace CompatibilityHelper;

internal static class SimpleCallController
{
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;
    private const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance;
    private const string ButtonObjectName = "CallDealerButton";
    private static readonly AssemblyAwareCache<Type> GamepadType =
        new(() => FindType("UnityEngine.InputSystem.Gamepad"));
    private static readonly AssemblyAwareCache<Type> GameObjectType =
        new(() => FindType("UnityEngine.GameObject", "Il2CppUnityEngine.GameObject"));
    private static readonly AssemblyAwareCache<Type> GameInputType =
        new(() => FindType("ScheduleOne.GameInput", "Il2CppScheduleOne.GameInput"));
    private static readonly AssemblyAwareCache<Type> CallControllerType =
        new(() => FindType("SimpleCall.Controllers.DealerCallController"));
    private static readonly AssemblyAwareCache<MethodInfo> GameObjectFindMethod =
        new(ResolveGameObjectFindMethod);
    private static readonly AssemblyAwareCache<MethodInfo> DealerCallMethod =
        new(ResolveDealerCallMethod);
    private static readonly ConcurrentDictionary<(Type Type, string ControlName), GamepadButtonAccessorsResult>
        GamepadButtonAccessorsByTypeAndControl = new();
    private static Action<string>? logger;
    private static bool warningLogged;

    internal static bool Tick(bool enabled, string buttonControlName, Action<string> warningLogger)
    {
        logger = warningLogger;
        if (!enabled)
            return false;

        try
        {
            Type? gamepadType = GamepadType.Value;
            object? gamepad = gamepadType?.GetProperty("current", PublicStatic)?.GetValue(null);
            if (gamepad == null)
                return false;

            if (!GamepadControlNamePolicy.IsValidControlName(buttonControlName))
            {
                WarnOnce("SimpleCall controller button must be a public Gamepad control name such as buttonWest or leftShoulder.");
                return false;
            }

            GamepadButtonAccessorsResult accessors = GamepadButtonAccessorsByTypeAndControl.GetOrAdd(
                (gamepad.GetType(), buttonControlName),
                key => ResolveGamepadButtonAccessors(key.Type, key.ControlName));
            if (accessors.Button == null)
            {
                WarnOnce($"SimpleCall controller cannot read Gamepad control '{buttonControlName}'.");
                return false;
            }
            object? button = accessors.Button.GetValue(gamepad);
            if (button == null
                || accessors.WasPressedThisFrame!.GetValue(button) is not true)
                return false;

            Type? gameInputType = GameInputType.Value;
            if (gameInputType == null
                || OnFootBodyViewRuntime.ReadMember(gameInputType, null, "IsTyping", isStatic: true) is not false)
                return false;

            MethodInfo? find = GameObjectFindMethod.Value;
            object? callButton = find?.Invoke(null, new object[] { ButtonObjectName });
            bool callButtonActive = callButton != null
                && OnFootBodyViewRuntime.ReadMember(
                    callButton.GetType(), callButton, "activeInHierarchy", isStatic: false) is true;
            if (!SimpleCallControllerPolicy.ShouldCall(
                    enabled,
                    buttonPressedThisFrame: true,
                    callButtonActive,
                    isTyping: false))
                return false;

            return TryCall(warningLogger);
        }
        catch (Exception ex)
        {
            WarnOnce($"SimpleCall controller action stopped after an API check failed ({ex.GetType().Name}).");
            return false;
        }
    }

    internal static bool IsAvailable()
    {
        try
        {
            Type? input = GameInputType.Value;
            object? button = GameObjectFindMethod.Value?.Invoke(null, new object[] { ButtonObjectName });
            return input != null
                && OnFootBodyViewRuntime.ReadMember(input, null, "IsTyping", true) is false
                && button != null
                && OnFootBodyViewRuntime.ReadMember(button.GetType(), button, "activeInHierarchy", false) is true
                && DealerCallMethod.Value != null;
        }
        catch { return false; }
    }

    internal static bool TryCall(Action<string> warningLogger)
    {
        logger = warningLogger;
        try
        {
            if (!IsAvailable())
                return false;
            DealerCallMethod.Value!.Invoke(null, null);
            return true;
        }
        catch (Exception ex)
        {
            WarnOnce($"SimpleCall controller action stopped after an API check failed ({ex.GetType().Name}).");
            return false;
        }
    }

    private static MethodInfo? ResolveGameObjectFindMethod()
        => GameObjectType.Value?.GetMethod("Find", PublicStatic, null, new[] { typeof(string) }, null);

    private static MethodInfo? ResolveDealerCallMethod()
    {
        MethodInfo[] candidates = CallControllerType.Value?.GetMethods(PublicStatic)
            .Where(method => method.Name == "CallDealerToPlayer"
                && method.ReturnType == typeof(void)
                && method.GetParameters().Length == 0)
            .ToArray() ?? Array.Empty<MethodInfo>();
        return candidates.Length == 1 ? candidates[0] : null;
    }

    private static GamepadButtonAccessorsResult ResolveGamepadButtonAccessors(Type type, string controlName)
    {
        try
        {
            PropertyInfo button = type.GetProperty(controlName, PublicInstance)
                ?? throw new MissingMemberException(type.FullName, controlName);
            PropertyInfo pressed = button.PropertyType.GetProperty("wasPressedThisFrame", PublicInstance)
                ?? throw new MissingMemberException(button.PropertyType.FullName, "wasPressedThisFrame");
            if (button.GetMethod == null || pressed.PropertyType != typeof(bool))
                throw new MissingMemberException(type.FullName, $"{controlName}.wasPressedThisFrame");
            return new GamepadButtonAccessorsResult(button, pressed);
        }
        catch
        {
            return new GamepadButtonAccessorsResult(null, null);
        }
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

    private sealed record GamepadButtonAccessorsResult(
        PropertyInfo? Button,
        PropertyInfo? WasPressedThisFrame);
}
