using System.Reflection;
using HarmonyLib;

namespace CompatibilityHelper;

internal static class InkubatorControllerRotation
{
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;
    private static readonly AssemblyAwareCache<Type> EditorUiType =
        new(() => FindType("Inkubator.Editor.EditorUI"));
    private static readonly AssemblyAwareCache<Type> PreviewType =
        new(() => FindType("Inkubator.Editor.Preview"));
    private static readonly AssemblyAwareCache<Type> GamepadType =
        new(() => FindType("UnityEngine.InputSystem.Gamepad"));
    private static readonly AssemblyAwareCache<Type> TimeType =
        new(() => FindType("UnityEngine.Time"));
    private static MethodInfo? isOpenGetter;
    private static MethodInfo? rotateAvatar;
    private static PropertyInfo? currentGamepadProperty;
    private static PropertyInfo? deltaTimeProperty;
    private static readonly Dictionary<(Type Type, string Name), PropertyInfo?> ControlProperties = new();
    private static bool installAttempted;
    private static bool installed;
    private static bool enabled;
    private static bool warned;
    private static Action<string>? logger;

    internal static void Configure(bool isEnabled) => enabled = isEnabled;

    internal static bool IsAvailable()
    {
        try { return ResolveActionApi() && isOpenGetter?.Invoke(null, null) is true; }
        catch { return false; }
    }

    internal static bool TryRotate(float degrees)
    {
        try
        {
            if (!float.IsFinite(degrees) || degrees == 0
                || !ResolveActionApi() || isOpenGetter?.Invoke(null, null) is not true)
                return false;
            rotateAvatar!.Invoke(null, new object[] { degrees });
            return true;
        }
        catch (Exception ex)
        {
            if (!warned)
            {
                warned = true;
                logger?.Invoke($"Optional Inkubator preview rotation skipped after an API error ({ex.GetType().Name}).");
            }
            return false;
        }
    }

    internal static bool TryInstall(HarmonyLib.Harmony harmony, Action<string> warningLogger)
    {
        logger = warningLogger;
        if (installAttempted)
            return installed;

        Type? editorUi = EditorUiType.Value;
        Type? preview = PreviewType.Value;
        if (editorUi == null || preview == null)
            return false;

        try
        {
            if (!ResolveActionApi())
                throw new MissingMethodException(preview.FullName, "RotateAvatar(float)");
            Type? gamepad = GamepadType.Value;
            if (gamepad == null)
                return false;
            currentGamepadProperty = gamepad.GetProperty("current", PublicStatic);
            if (currentGamepadProperty == null)
                return false;
            Type? time = TimeType.Value;
            deltaTimeProperty = time?.GetProperty("deltaTime", PublicStatic);

            MethodInfo[] ticks = editorUi.GetMethods(PublicStatic)
                .Where(method => method.Name == "Tick" && method.ReturnType == typeof(void)
                    && method.GetParameters().Length == 0)
                .ToArray();
            if (ticks.Length != 1)
                throw new MissingMethodException(editorUi.FullName, "Tick()");
            MethodInfo postfix = typeof(InkubatorControllerRotation).GetMethod(
                nameof(EditorTickPostfix), BindingFlags.Static | BindingFlags.NonPublic)!;
            harmony.Patch(ticks[0], postfix: new HarmonyMethod(postfix) { priority = Priority.Last });
            installAttempted = true;
            installed = true;
            warningLogger("Optional Inkubator controller rotation hook installed; Xbox LB/RB rotate the preview character while Inkubator is open.");
        }
        catch (Exception ex)
        {
            installAttempted = true;
            warningLogger($"Optional Inkubator controller rotation is unavailable ({ex.GetType().Name}: {ex.Message}).");
        }

        return installed;
    }

    private static bool ResolveActionApi()
    {
        if (isOpenGetter != null && rotateAvatar != null)
            return true;
        Type? editorUi = EditorUiType.Value;
        Type? preview = PreviewType.Value;
        if (editorUi == null || preview == null)
            return false;
        PropertyInfo? isOpen = editorUi.GetProperty("IsOpen", PublicStatic);
        isOpenGetter = isOpen?.GetMethod is { IsStatic: true, ReturnType: var resultType }
            && resultType == typeof(bool) ? isOpen.GetMethod : null;
        rotateAvatar = preview.GetMethod("RotateAvatar", PublicStatic, null,
            new[] { typeof(float) }, null);
        return isOpenGetter != null && rotateAvatar != null;
    }

    private static void EditorTickPostfix()
    {
        if (!enabled)
            return;

        try
        {
            if (isOpenGetter?.Invoke(null, null) is not true)
                return;
            object? gamepad = currentGamepadProperty?.GetValue(null);
            if (gamepad == null)
                return;

            bool left = IsPressed(gamepad, "leftShoulder");
            bool right = IsPressed(gamepad, "rightShoulder");
            if (left == right)
                return;

            float deltaTime = deltaTimeProperty?.GetValue(null) is float value
                ? value
                : 0f;
            float degrees = InkubatorRotationMath.DeltaDegrees(left, right, deltaTime);
            if (degrees != 0)
                rotateAvatar?.Invoke(null, new object[] { degrees });
        }
        catch (Exception ex)
        {
            if (warned)
                return;
            warned = true;
            logger?.Invoke($"Optional Inkubator controller rotation stopped after an error ({ex.GetType().Name}: {ex.Message}).");
        }
    }

    private static bool IsPressed(object gamepad, string controlName)
    {
        var controlKey = (gamepad.GetType(), controlName);
        if (!ControlProperties.TryGetValue(controlKey, out PropertyInfo? controlProperty))
            ControlProperties[controlKey] = controlProperty = controlKey.Item1.GetProperty(
                controlName, BindingFlags.Public | BindingFlags.Instance);
        object? control = controlProperty?.GetValue(gamepad);
        PropertyInfo? pressedProperty = null;
        if (control != null)
        {
            var pressedKey = (control.GetType(), "isPressed");
            if (!ControlProperties.TryGetValue(pressedKey, out pressedProperty))
                ControlProperties[pressedKey] = pressedProperty = pressedKey.Item1.GetProperty(
                    pressedKey.Item2, BindingFlags.Public | BindingFlags.Instance);
        }
        return pressedProperty
            ?.GetValue(control) is true;
    }

    private static Type? FindType(string fullName)
    {
        Type? type = Type.GetType(fullName, throwOnError: false);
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
}

