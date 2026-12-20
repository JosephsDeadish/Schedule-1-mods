using System.Reflection;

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
    private static Action<string>? logger;
    private static bool warningLogged;

    internal static void Tick(bool enabled, Action<string> warningLogger)
    {
        logger = warningLogger;
        if (!enabled)
            return;

        try
        {
            Type? gamepadType = GamepadType.Value;
            object? gamepad = gamepadType?.GetProperty("current", PublicStatic)?.GetValue(null);
            if (gamepad == null)
                return;

            PropertyInfo buttonWest = gamepad.GetType().GetProperty("buttonWest", PublicInstance)
                ?? throw new MissingMemberException(gamepad.GetType().FullName, "buttonWest");
            object? button = buttonWest.GetValue(gamepad);
            if (button == null
                || button.GetType().GetProperty("wasPressedThisFrame", PublicInstance)?.GetValue(button) is not true)
                return;

            Type? gameInputType = GameInputType.Value;
            if (gameInputType == null
                || OnFootBodyViewRuntime.ReadMember(gameInputType, null, "IsTyping", isStatic: true) is not false)
                return;

            Type? gameObjectType = GameObjectType.Value;
            MethodInfo? find = gameObjectType?.GetMethod(
                "Find", PublicStatic, null, new[] { typeof(string) }, null);
            object? callButton = find?.Invoke(null, new object[] { ButtonObjectName });
            bool callButtonActive = callButton != null
                && OnFootBodyViewRuntime.ReadMember(
                    callButton.GetType(), callButton, "activeInHierarchy", isStatic: false) is true;
            if (!SimpleCallControllerPolicy.ShouldCall(
                    enabled,
                    buttonPressedThisFrame: true,
                    callButtonActive,
                    isTyping: false))
                return;

            Type? callControllerType = CallControllerType.Value;
            MethodInfo[] candidates = callControllerType?.GetMethods(PublicStatic)
                .Where(method => method.Name == "CallDealerToPlayer"
                    && method.ReturnType == typeof(void)
                    && method.GetParameters().Length == 0)
                .ToArray() ?? Array.Empty<MethodInfo>();
            if (candidates.Length != 1)
            {
                WarnOnce("SimpleCall controller action skipped because its public CallDealerToPlayer API was not recognized.");
                return;
            }

            candidates[0].Invoke(null, null);
        }
        catch (Exception ex)
        {
            WarnOnce($"SimpleCall controller action stopped after an API check failed ({ex.GetType().Name}).");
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
}
