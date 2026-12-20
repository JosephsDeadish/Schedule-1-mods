using System.Collections;
using System.Reflection;

namespace CompatibilityHelper;

internal sealed class ControllerPhoneScroller
{
    private readonly Action<string> warningLogger;
    private readonly List<object> scrollRects = new();
    private readonly Lazy<PropertyInfo?> currentGamepad = new(() =>
        FindType("UnityEngine.InputSystem.Gamepad", "Unity.InputSystem")?.GetProperty("current", BindingFlags.Public | BindingFlags.Static));
    private readonly Lazy<Type?> scrollRectType = new(() =>
        FindType("UnityEngine.UI.ScrollRect", "UnityEngine.UI"));
    private readonly Lazy<MethodInfo?> findScrollRects = new(FindObjectSearchMethod);
    private readonly Lazy<Type?> eventSystemType = new(() =>
        FindType("UnityEngine.EventSystems.EventSystem", "UnityEngine.UI"));
    private float rescanTimer;
    private float retryTimer;
    private float retryDelay = 0.5f;
    private bool hasScanned;
    private bool warned;

    internal ControllerPhoneScroller(Action<string> warningLogger)
    {
        this.warningLogger = warningLogger;
    }

    internal void Tick(bool enabled, float deltaTime)
    {
        if (!enabled)
        {
            scrollRects.Clear();
            rescanTimer = 0;
            retryTimer = 0;
            retryDelay = 0.5f;
            hasScanned = false;
            return;
        }

        try
        {
            float elapsed = float.IsFinite(deltaTime) ? Math.Clamp(deltaTime, 0, 0.1f) : 0f;
            rescanTimer -= elapsed;
            if (retryTimer > 0)
            {
                retryTimer -= elapsed;
                if (retryTimer > 0)
                    return;
            }

            object? gamepad = currentGamepad.Value?.GetValue(null);
            if (gamepad == null)
                return;

            ReadScrollInput(gamepad, out float stickY, out bool upPressed, out bool downPressed);
            if (!ControllerScrollMath.HasVerticalInput(stickY, upPressed, downPressed))
                return;

            Scroll(stickY, upPressed, downPressed, elapsed);
            retryDelay = 0.5f;
        }
        catch (Exception ex)
        {
            scrollRects.Clear();
            hasScanned = false;
            retryTimer = retryDelay;
            retryDelay = Math.Min(retryDelay * 2, 4f);
            if (warned)
                return;

            warned = true;
            warningLogger($"Controller phone scrolling is unavailable in this game UI: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void Scroll(float stickY, bool upPressed, bool downPressed, float elapsed)
    {
        object? target = FindSelectedPhoneScrollRect();
        if (target == null)
        {
            if (!hasScanned || rescanTimer <= 0)
                RefreshScrollRects();
            target = FindOnlyPhoneScrollRect();
        }
        if (target == null)
            return;

        PropertyInfo? position = target.GetType().GetProperty("verticalNormalizedPosition");
        if (position?.CanRead != true || position.CanWrite != true
            || position.GetValue(target) is not float currentPosition)
            return;

        float nextPosition = ControllerScrollMath.Advance(currentPosition, stickY, upPressed, downPressed, elapsed);
        if (nextPosition != currentPosition)
            position.SetValue(target, nextPosition);
    }

    private object? FindSelectedPhoneScrollRect()
    {
        Type? eventSystem = eventSystemType.Value;
        object? current = eventSystem?.GetProperty("current", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        object? selected = current?.GetType().GetProperty("currentSelectedGameObject")?.GetValue(current);
        object? transform = selected?.GetType().GetProperty("transform")?.GetValue(selected);
        while (transform != null)
        {
            object? candidate = GetComponent(transform, scrollRectType.Value);
            if (candidate != null && IsPhoneObject(candidate))
                return candidate;
            transform = transform.GetType().GetProperty("parent")?.GetValue(transform);
        }

        return null;
    }

    private bool IsPhoneTransform(object transform)
    {
        for (int depth = 0; transform != null && depth < 32; depth++)
        {
            string? name = transform.GetType().GetProperty("name")?.GetValue(transform) as string;
            if (name?.Contains("phone", StringComparison.OrdinalIgnoreCase) == true
                || name?.Contains("AppsCanvas", StringComparison.OrdinalIgnoreCase) == true)
                return true;
            transform = transform.GetType().GetProperty("parent")?.GetValue(transform)!;
        }
        return false;
    }

    private object? FindOnlyPhoneScrollRect()
    {
        object? result = null;
        foreach (object scrollRect in scrollRects)
        {
            if (!IsPhoneObject(scrollRect))
                continue;
            if (result != null)
                return null;
            result = scrollRect;
        }
        return result;
    }

    private void RefreshScrollRects()
    {
        scrollRects.Clear();
        rescanTimer = 0.5f;
        hasScanned = true;
        Type? type = scrollRectType.Value;
        object? found = type == null ? null : findScrollRects.Value?.Invoke(null, BuildFindObjectsArguments(findScrollRects.Value!, type));
        foreach (object item in Enumerate(found))
            scrollRects.Add(item);
    }

    private bool IsPhoneObject(object scrollRect)
    {
        object? gameObject = scrollRect.GetType().GetProperty("gameObject")?.GetValue(scrollRect);
        if (gameObject?.GetType().GetProperty("activeInHierarchy")?.GetValue(gameObject) is not true)
            return false;
        if (scrollRect.GetType().GetProperty("vertical")?.GetValue(scrollRect) is not true)
            return false;

        object? transform = gameObject.GetType().GetProperty("transform")?.GetValue(gameObject);
        return transform != null && IsPhoneTransform(transform);
    }

    private static void ReadScrollInput(
        object gamepad,
        out float stickY,
        out bool upPressed,
        out bool downPressed)
    {
        object? dpad = gamepad.GetType().GetProperty("dpad")?.GetValue(gamepad);
        upPressed = ReadPressed(dpad?.GetType().GetProperty("up")?.GetValue(dpad));
        downPressed = ReadPressed(dpad?.GetType().GetProperty("down")?.GetValue(dpad));
        object? stick = gamepad.GetType().GetProperty("leftStick")?.GetValue(gamepad);
        object? vector = stick?.GetType().GetMethod("ReadValueAsObject", Type.EmptyTypes)?.Invoke(stick, null);
        object? yValue = ReadVectorComponent(vector, "y");
        stickY = yValue is float value ? value : 0;
    }

    private static object? ReadVectorComponent(object? vector, string component)
        => vector?.GetType().GetField(component, BindingFlags.Public | BindingFlags.Instance)?.GetValue(vector)
            ?? vector?.GetType().GetProperty(component, BindingFlags.Public | BindingFlags.Instance)?.GetValue(vector);

    private static bool ReadPressed(object? control)
        => control?.GetType().GetProperty("wasPressedThisFrame")?.GetValue(control) is true;

    private object? GetComponent(object transform, Type? componentType)
    {
        if (componentType == null)
            return null;

        MethodInfo? typedMethod = transform.GetType().GetMethod("GetComponent", new[] { typeof(Type) });
        if (typedMethod != null)
            return typedMethod.Invoke(transform, new object[] { componentType });

        MethodInfo? genericMethod = transform.GetType().GetMethods()
            .FirstOrDefault(method => method.Name == "GetComponent"
                && method.IsGenericMethodDefinition
                && method.GetGenericArguments().Length == 1
                && method.GetParameters().Length == 0);
        return genericMethod?.MakeGenericMethod(componentType).Invoke(transform, null);
    }

    private static MethodInfo? FindObjectSearchMethod()
    {
        Type? unityObject = FindType("UnityEngine.Object", "UnityEngine.CoreModule");
        return unityObject?.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(method => method.Name == "FindObjectsOfType"
                && method.GetParameters().Length is 1 or 2
                && method.GetParameters()[0].ParameterType == typeof(Type)
                && (method.GetParameters().Length == 1 || method.GetParameters()[1].ParameterType == typeof(bool)));
    }

    private static object?[] BuildFindObjectsArguments(MethodInfo method, Type componentType)
        => method.GetParameters().Length == 1
            ? new object?[] { componentType }
            : new object?[] { componentType, true };

    private static IEnumerable<object> Enumerate(object? items)
    {
        if (items is IEnumerable enumerable)
        {
            foreach (object? item in enumerable)
                if (item != null)
                    yield return item;
        }
    }

    private static Type? FindType(string fullName, string assemblyName)
    {
        Type? type = Type.GetType($"{fullName}, {assemblyName}", false);
        if (type != null)
            return type;
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            type = assembly.GetType(fullName, false);
            if (type != null)
                return type;
        }
        return null;
    }
}
