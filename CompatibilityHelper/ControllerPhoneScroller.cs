using System.Collections;
using System.Diagnostics;
using System.Reflection;

namespace CompatibilityHelper;

internal readonly record struct ControllerPhoneSearchDiagnostics(
    long SearchCount,
    long FailedSearchCount,
    double TotalMilliseconds,
    double MaxMilliseconds);

internal sealed class ControllerPhoneScroller
{
    private readonly Action<string> warningLogger;
    private readonly List<object> scrollRects = new();
    private readonly Dictionary<(Type Type, string Name, bool InstanceOnly), PropertyInfo?> properties = new();
    private readonly Dictionary<Type, MethodInfo?> stickReadMethods = new();
    private readonly Dictionary<Type, FieldInfo?> vectorXFields = new();
    private readonly Dictionary<Type, FieldInfo?> vectorYFields = new();
    private readonly Dictionary<(Type Transform, Type Component), (MethodInfo? Method, object[]? Arguments)> getComponentMethods = new();
    private readonly AssemblyAwareCache<PropertyInfo> currentGamepad;
    private readonly AssemblyAwareCache<Type> scrollRectType;
    private readonly AssemblyAwareCache<MethodInfo> findScrollRects;
    private readonly AssemblyAwareCache<Type> eventSystemType;
    private float rescanTimer;
    private float retryTimer;
    private float retryDelay = 0.5f;
    private float emptySearchDelay = 0.5f;
    private bool dpadUpWasHeld;
    private bool dpadDownWasHeld;
    private float dpadUpRepeatRemaining;
    private float dpadDownRepeatRemaining;
    private bool hasScanned;
    private bool hadVerticalInput;
    private bool fallbackHasNoTarget;
    private bool warned;
    private long fallbackSearchCount;
    private long fallbackSearchFailures;
    private long fallbackSearchTotalTicks;
    private long fallbackSearchMaxTicks;
    private PropertyInfo? eventSystemCurrent;
    private bool eventSystemCurrentResolved;

    internal ControllerPhoneScroller(Action<string> warningLogger, Type? objectSearchType = null,
        Func<string, string, Type?>? typeResolver = null)
    {
        this.warningLogger = warningLogger;
        typeResolver ??= FindType;
        currentGamepad = new(() =>
            typeResolver("UnityEngine.InputSystem.Gamepad", "Unity.InputSystem")?.GetProperty("current", BindingFlags.Public | BindingFlags.Static));
        scrollRectType = new(() => typeResolver("UnityEngine.UI.ScrollRect", "UnityEngine.UI"));
        eventSystemType = new(() => typeResolver("UnityEngine.EventSystems.EventSystem", "UnityEngine.UI"));
        findScrollRects = new(() => FindObjectSearchMethod(
            objectSearchType ?? typeResolver("UnityEngine.Object", "UnityEngine.CoreModule")));
    }

    internal void Tick(
        bool enabled,
        float deltaTime,
        bool leftStickScrolling = true,
        int dpadRepeatDelayMilliseconds = 400,
        int dpadRepeatIntervalMilliseconds = 150)
    {
        if (!enabled)
        {
            scrollRects.Clear();
            rescanTimer = 0;
            retryTimer = 0;
            retryDelay = 0.5f;
            emptySearchDelay = 0.5f;
            hasScanned = false;
            hadVerticalInput = false;
            fallbackHasNoTarget = false;
            ResetDpadRepeat();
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
            {
                EndVerticalInput();
                ResetDpadRepeat();
                return;
            }

            ReadScrollInput(gamepad, leftStickScrolling, out float stickX, out float stickY,
                out bool upHeld, out bool downHeld, out bool upPressed, out bool downPressed);
            bool upActive = upHeld || upPressed;
            bool downActive = downHeld || downPressed;
            float repeatDelay = Math.Clamp(dpadRepeatDelayMilliseconds, 100, 1500) / 1000f;
            float repeatInterval = Math.Clamp(dpadRepeatIntervalMilliseconds, 50, 1000) / 1000f;
            upPressed = AdvanceDpadRepeat(upHeld, upPressed, elapsed, repeatDelay, repeatInterval,
                ref dpadUpWasHeld, ref dpadUpRepeatRemaining);
            downPressed = AdvanceDpadRepeat(downHeld, downPressed, elapsed, repeatDelay, repeatInterval,
                ref dpadDownWasHeld, ref dpadDownRepeatRemaining);
            if (upActive && downActive)
            {
                upPressed = false;
                downPressed = false;
            }
            bool verticalInput = ControllerScrollMath.HasVerticalInput(stickY, upPressed, downPressed);
            bool horizontalInput = ControllerScrollMath.HasHorizontalInput(stickX);
            if (!verticalInput && !horizontalInput)
            {
                if (upActive || downActive)
                    hadVerticalInput = true;
                else
                    EndVerticalInput();
                return;
            }

            hadVerticalInput = true;
            Scroll(stickX, stickY, upPressed, downPressed, elapsed);
            retryDelay = 0.5f;
        }
        catch (Exception ex)
        {
            scrollRects.Clear();
            hasScanned = false;
            ResetDpadRepeat();
            retryTimer = retryDelay;
            retryDelay = Math.Min(retryDelay * 2, 4f);
            if (warned)
                return;

            warned = true;
            warningLogger($"Controller phone scrolling is unavailable in this game UI: {ex.GetType().Name}: {ex.Message}");
        }
    }

    internal ControllerPhoneSearchDiagnostics GetSearchDiagnostics(bool reset)
    {
        var result = new ControllerPhoneSearchDiagnostics(
            fallbackSearchCount,
            fallbackSearchFailures,
            fallbackSearchTotalTicks * 1000d / Stopwatch.Frequency,
            fallbackSearchMaxTicks * 1000d / Stopwatch.Frequency);
        if (reset)
        {
            fallbackSearchCount = 0;
            fallbackSearchFailures = 0;
            fallbackSearchTotalTicks = 0;
            fallbackSearchMaxTicks = 0;
        }
        return result;
    }

    private void EndVerticalInput()
    {
        if (hadVerticalInput && fallbackHasNoTarget)
        {
            rescanTimer = 0;
            emptySearchDelay = 0.5f;
        }
        hadVerticalInput = false;
    }

    private static bool AdvanceDpadRepeat(
        bool held,
        bool pressedThisFrame,
        float elapsed,
        float delay,
        float interval,
        ref bool wasHeld,
        ref float repeatRemaining)
    {
        if (!held && !pressedThisFrame)
        {
            wasHeld = false;
            repeatRemaining = 0;
            return false;
        }

        if (pressedThisFrame || !wasHeld)
        {
            wasHeld = true;
            repeatRemaining = delay;
            return true;
        }

        repeatRemaining -= elapsed;
        if (repeatRemaining > 0)
            return false;

        repeatRemaining = interval;
        return true;
    }

    private void ResetDpadRepeat()
    {
        dpadUpWasHeld = false;
        dpadDownWasHeld = false;
        dpadUpRepeatRemaining = 0;
        dpadDownRepeatRemaining = 0;
    }

    private void Scroll(float stickX, float stickY, bool upPressed, bool downPressed, float elapsed)
    {
        object? selectedTransform = GetSelectedPhoneTransform(out bool selectionInPhone);
        bool verticalAnalog = ControllerScrollMath.HasVerticalInput(stickY, false, false);
        bool horizontalAnalog = ControllerScrollMath.HasHorizontalInput(stickX);
        if (selectionInPhone && !verticalAnalog && !horizontalAnalog
            && upPressed != downPressed)
            return;

        object? target = null;
        bool useHorizontal = false;
        if (selectedTransform != null && (verticalAnalog || horizontalAnalog))
        {
            bool preferHorizontal = horizontalAnalog
                && (!verticalAnalog || Math.Abs(stickX) > Math.Abs(stickY));
            if (preferHorizontal)
            {
                target = FindScrollableSelectedPhoneScrollRect(
                    selectedTransform, horizontal: true,
                    ControllerScrollMath.AdvanceHorizontal(0.5f, stickX, elapsed) - 0.5f);
                useHorizontal = target != null;
            }
            if (target == null && verticalAnalog)
            {
                target = FindScrollableSelectedPhoneScrollRect(
                    selectedTransform, horizontal: false,
                    ControllerScrollMath.Advance(0.5f, stickY, false, false, elapsed) - 0.5f);
                useHorizontal = false;
            }
            if (target == null && !preferHorizontal && horizontalAnalog)
            {
                target = FindScrollableSelectedPhoneScrollRect(
                    selectedTransform, horizontal: true,
                    ControllerScrollMath.AdvanceHorizontal(0.5f, stickX, elapsed) - 0.5f);
                useHorizontal = target != null;
            }

            if (target != null)
            {
                if (fallbackHasNoTarget)
                    rescanTimer = 0;
                fallbackHasNoTarget = false;
                emptySearchDelay = 0.5f;
                if (useHorizontal)
                    ScrollHorizontal(target, stickX, elapsed);
                else
                    ScrollVertical(target, stickY, false, false, elapsed);
                return;
            }
        }

        if (selectionInPhone && !verticalAnalog)
            return;
        if (!verticalAnalog && upPressed == downPressed)
            return;
        if (selectionInPhone)
        {
            upPressed = false;
            downPressed = false;
        }

        bool refreshed = false;
        if (!hasScanned || rescanTimer <= 0)
        {
            RefreshScrollRects();
            refreshed = true;
        }
        target = FindOnlyPhoneScrollRect();
        fallbackHasNoTarget = target == null;
        if (refreshed && fallbackHasNoTarget)
        {
            rescanTimer = emptySearchDelay;
            emptySearchDelay = Math.Min(emptySearchDelay * 2, 2f);
        }
        if (target != null)
            emptySearchDelay = 0.5f;
        if (target == null)
            return;

        ScrollVertical(target, stickY, upPressed, downPressed, elapsed);
    }

    private void ScrollVertical(object target, float stickY, bool upPressed, bool downPressed, float elapsed)
    {
        PropertyInfo? position = GetProperty(target.GetType(), "verticalNormalizedPosition");
        if (position?.CanRead != true || position.CanWrite != true
            || position.GetValue(target) is not float currentPosition)
            return;

        float nextPosition = ControllerScrollMath.Advance(currentPosition, stickY, upPressed, downPressed, elapsed);
        if (nextPosition != currentPosition)
            position.SetValue(target, nextPosition);
    }

    private void ScrollHorizontal(object target, float stickX, float elapsed)
    {
        if (!ControllerScrollMath.HasHorizontalInput(stickX))
            return;
        PropertyInfo? position = GetProperty(target.GetType(), "horizontalNormalizedPosition");
        if (position?.CanRead != true || position.CanWrite != true
            || position.GetValue(target) is not float currentPosition)
            return;
        float nextPosition = ControllerScrollMath.AdvanceHorizontal(currentPosition, stickX, elapsed);
        if (nextPosition != currentPosition)
            position.SetValue(target, nextPosition);
    }

    private object? GetSelectedPhoneTransform(out bool selectionInPhone)
    {
        Type? eventSystem = eventSystemType.Value;
        object? current = eventSystem == null ? null : GetEventSystemCurrent(eventSystem)?.GetValue(null);
        object? selected = ReadProperty(current, "currentSelectedGameObject");
        object? transform = ReadProperty(selected, "transform");
        selectionInPhone = transform != null && IsPhoneTransform(transform);
        return transform;
    }

    private object? FindScrollableSelectedPhoneScrollRect(object transform, bool horizontal, float delta)
    {
        while (transform != null)
        {
            object? candidate = GetComponent(transform, scrollRectType.Value);
            if (candidate != null && IsPhoneObject(candidate)
                && CanScroll(candidate, horizontal, delta))
                return candidate;
            object? parent = ReadProperty(transform, "parent");
            if (parent == null)
                break;
            transform = parent;
        }

        return null;
    }

    private bool CanScroll(object scrollRect, bool horizontal, float delta)
    {
        if (Math.Abs(delta) < float.Epsilon
            || ReadProperty(scrollRect, horizontal ? "horizontal" : "vertical") is not true)
            return false;
        PropertyInfo? position = GetProperty(scrollRect.GetType(),
            horizontal ? "horizontalNormalizedPosition" : "verticalNormalizedPosition");
        if (position?.CanRead != true || position.GetValue(scrollRect) is not float current)
            return false;
        float next = horizontal
            ? ControllerScrollMath.AdvanceHorizontal(current, delta > 0 ? 1 : -1, 0.1f)
            : Math.Clamp(current + delta, 0, 1);
        return next != current;
    }

    private bool IsPhoneTransform(object transform)
    {
        while (transform != null)
        {
            string? name = ReadProperty(transform, "name") as string;
            if (name?.Contains("phone", StringComparison.OrdinalIgnoreCase) == true
                || name?.Contains("AppsCanvas", StringComparison.OrdinalIgnoreCase) == true)
                return true;
            transform = ReadProperty(transform, "parent")!;
        }
        return false;
    }

    private object? FindOnlyPhoneScrollRect()
    {
        object? result = null;
        foreach (object scrollRect in scrollRects)
        {
            if (!IsPhoneObject(scrollRect) || ReadProperty(scrollRect, "vertical") is not true)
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
        long startedAt = Stopwatch.GetTimestamp();
        bool failed = false;
        try
        {
            Type? type = scrollRectType.Value;
            object? found = type == null ? null : findScrollRects.Value?.Invoke(null, BuildFindObjectsArguments(findScrollRects.Value!, type));
            foreach (object item in Enumerate(found))
                scrollRects.Add(item);
        }
        catch
        {
            failed = true;
            throw;
        }
        finally
        {
            long elapsedTicks = Math.Max(0, Stopwatch.GetTimestamp() - startedAt);
            fallbackSearchCount++;
            fallbackSearchTotalTicks += elapsedTicks;
            fallbackSearchMaxTicks = Math.Max(fallbackSearchMaxTicks, elapsedTicks);
            if (failed)
                fallbackSearchFailures++;
        }
    }

    private bool IsPhoneObject(object scrollRect)
    {
        if (ReadProperty(scrollRect, "isActiveAndEnabled") is not true)
            return false;
        object? gameObject = ReadProperty(scrollRect, "gameObject");
        if (ReadProperty(gameObject, "activeInHierarchy") is not true)
            return false;
        if (ReadProperty(scrollRect, "vertical") is not true
            && ReadProperty(scrollRect, "horizontal") is not true)
            return false;

        object? transform = ReadProperty(gameObject, "transform");
        return transform != null && IsPhoneTransform(transform);
    }

    private void ReadScrollInput(
        object gamepad,
        bool leftStickScrolling,
        out float stickX,
        out float stickY,
        out bool upHeld,
        out bool downHeld,
        out bool upPressed,
        out bool downPressed)
    {
        object? dpad = ReadProperty(gamepad, "dpad");
        object? up = ReadProperty(dpad, "up");
        object? down = ReadProperty(dpad, "down");
        upPressed = ReadPressed(up);
        downPressed = ReadPressed(down);
        upHeld = ReadHeld(up);
        downHeld = ReadHeld(down);
        float rightStickY = ReadStickY(ReadProperty(gamepad, "rightStick"));
        float leftStickY = leftStickScrolling ? ReadStickY(ReadProperty(gamepad, "leftStick")) : 0f;
        stickY = Math.Abs(rightStickY) > Math.Abs(leftStickY) ? rightStickY : leftStickY;
        stickX = ReadStickX(ReadProperty(gamepad, "rightStick"));
    }

    private float ReadStickX(object? stick)
    {
        if (stick == null)
            return 0;
        Type type = stick.GetType();
        if (!stickReadMethods.TryGetValue(type, out MethodInfo? method))
            stickReadMethods[type] = method = type.GetMethod("ReadValueAsObject", Type.EmptyTypes);
        object? vector = method?.Invoke(stick, null);
        if (vector == null)
            return 0;
        Type vectorType = vector.GetType();
        if (!vectorXFields.TryGetValue(vectorType, out FieldInfo? field))
            vectorXFields[vectorType] = field = vectorType.GetField("x", BindingFlags.Public | BindingFlags.Instance);
        object? value = field?.GetValue(vector) ?? ReadProperty(vector, "x", instanceOnly: true);
        return value is float x ? x : 0;
    }

    private float ReadStickY(object? stick)
    {
        if (stick == null)
            return 0;

        Type type = stick.GetType();
        if (!stickReadMethods.TryGetValue(type, out MethodInfo? method))
            stickReadMethods[type] = method = type.GetMethod("ReadValueAsObject", Type.EmptyTypes);
        object? vector = method?.Invoke(stick, null);
        object? yValue = ReadVectorY(vector);
        return yValue is float value ? value : 0;
    }

    private object? ReadVectorY(object? vector)
    {
        if (vector == null)
            return null;
        Type type = vector.GetType();
        if (!vectorYFields.TryGetValue(type, out FieldInfo? field))
            vectorYFields[type] = field = type.GetField("y", BindingFlags.Public | BindingFlags.Instance);
        return field?.GetValue(vector) ?? ReadProperty(vector, "y", instanceOnly: true);
    }

    private object? ReadProperty(object? target, string name, bool instanceOnly = false)
    {
        if (target == null)
            return null;
        return GetProperty(target.GetType(), name, instanceOnly)?.GetValue(target);
    }

    private PropertyInfo? GetProperty(Type type, string name, bool instanceOnly = false)
    {
        var key = (type, name, instanceOnly);
        if (!properties.TryGetValue(key, out PropertyInfo? property))
            properties[key] = property = instanceOnly
                ? type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
                : type.GetProperty(name);
        return property;
    }

    private bool ReadPressed(object? control)
        => ReadProperty(control, "wasPressedThisFrame") is true;

    private bool ReadHeld(object? control)
        => ReadProperty(control, "isPressed") is true;

    private PropertyInfo? GetEventSystemCurrent(Type type)
    {
        if (!eventSystemCurrentResolved)
        {
            eventSystemCurrent = type.GetProperty("current", BindingFlags.Public | BindingFlags.Static);
            eventSystemCurrentResolved = true;
        }
        return eventSystemCurrent;
    }

    private object? GetComponent(object transform, Type? componentType)
    {
        if (componentType == null)
            return null;

        Type type = transform.GetType();
        var key = (type, componentType);
        if (!getComponentMethods.TryGetValue(key, out var accessor))
        {
            MethodInfo? method = type.GetMethod("GetComponent", new[] { typeof(Type) });
            object[]? arguments = method == null ? null : new object[] { componentType };
            if (method == null)
            {
                MethodInfo? genericMethod = type.GetMethods()
                    .FirstOrDefault(candidate => candidate.Name == "GetComponent"
                        && candidate.IsGenericMethodDefinition
                        && candidate.GetGenericArguments().Length == 1
                        && candidate.GetParameters().Length == 0);
                method = genericMethod?.MakeGenericMethod(componentType);
            }
            getComponentMethods[key] = accessor = (method, arguments);
        }

        return accessor.Method?.Invoke(transform, accessor.Arguments);
    }

    internal static MethodInfo? FindObjectSearchMethod(Type? unityObject)
    {
        MethodInfo[] methods = unityObject?.GetMethods(BindingFlags.Public | BindingFlags.Static)
            ?? Array.Empty<MethodInfo>();
        bool IsSearchMethod(MethodInfo method)
        {
            ParameterInfo[] parameters = method.GetParameters();
            return method.Name == "FindObjectsOfType" && !method.ContainsGenericParameters
                && parameters.Length is 1 or 2
                && (parameters.Length == 1 || parameters[1].ParameterType == typeof(bool));
        }

        return methods.FirstOrDefault(method => IsSearchMethod(method)
                && method.GetParameters()[0].ParameterType == typeof(Type))
            ?? methods.FirstOrDefault(method => IsSearchMethod(method)
                && method.GetParameters()[0].ParameterType.FullName == "Il2CppSystem.Type");
    }

    private static object?[] BuildFindObjectsArguments(MethodInfo method, Type componentType)
    {
        ParameterInfo[] parameters = method.GetParameters();
        object? argument = componentType;
        if (parameters[0].ParameterType != typeof(Type))
        {
            Type? il2CppType = FindType("Il2CppInterop.Runtime.Il2CppType", "Il2CppInterop.Runtime");
            MethodInfo? convert = il2CppType?.GetMethod("From", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(Type) }, null);
            argument = convert?.Invoke(null, new object[] { componentType });
            if (argument == null || !parameters[0].ParameterType.IsInstanceOfType(argument))
                throw new InvalidOperationException("Unity scroll rect type conversion failed.");
        }
        return parameters.Length == 1 ? new[] { argument } : new[] { argument, false };
    }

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
