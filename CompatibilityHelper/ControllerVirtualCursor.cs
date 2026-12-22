using System.Reflection;

namespace CompatibilityHelper;

internal sealed class ControllerVirtualCursor
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly AssemblyAwareCache<Type> EventSystemType = new(() => FindType("UnityEngine.EventSystems.EventSystem"));
    private static readonly AssemblyAwareCache<Type> VirtualMouseType = new(() => FindType("UnityEngine.InputSystem.UI.VirtualMouseInput"));
    private static readonly AssemblyAwareCache<Type> GameObjectType = new(() => FindType("UnityEngine.GameObject", "Il2CppUnityEngine.GameObject"));
    private static readonly AssemblyAwareCache<Type> InputActionType = new(() => FindType("UnityEngine.InputSystem.InputAction"));
    private static readonly AssemblyAwareCache<Type> InputActionPropertyType = new(() => FindType("UnityEngine.InputSystem.InputActionProperty"));
    private static readonly AssemblyAwareCache<Type> InputActionKindType = new(() => FindType("UnityEngine.InputSystem.InputActionType"));
    private static readonly AssemblyAwareCache<Type> UnityObjectType = new(() => FindType("UnityEngine.Object", "Il2CppUnityEngine.Object"));
    private static readonly AssemblyAwareCache<Type> GamepadType = new(() => FindType("UnityEngine.InputSystem.Gamepad"));
    private static readonly AssemblyAwareCache<Type> GuiType = new(() => FindType("UnityEngine.GUI"));
    private static readonly AssemblyAwareCache<Type> RectType = new(() => FindType("UnityEngine.Rect"));
    private static readonly AssemblyAwareCache<Type> ScreenType = new(() => FindType("UnityEngine.Screen"));
    private static readonly Dictionary<(Type Type, string Name, BindingFlags Flags), PropertyInfo?> Properties = new();
    private static PropertyInfo? currentGamepadProperty;
    private static bool currentGamepadPropertyResolved;
    private readonly ControllerInputContextRouter contexts;
    private readonly Action<string> warningLogger;
    private object? gameObject;
    private object? virtualMouse;
    private object[] actions = Array.Empty<object>();
    private PropertyInfo? cursorSpeed;
    private PropertyInfo? virtualMouseDevice;
    private float baseSpeed;
    private bool warningLogged;
    private bool active;
    private bool requested;
    private bool cancelWasPressed;
    private bool activationStateKnown;
    private string? previousContext;

    internal ControllerVirtualCursor(Action<string> warningLogger, ControllerInputContextRouter? contexts = null)
    {
        this.warningLogger = warningLogger;
        this.contexts = contexts ?? ControllerInputContextRouter.Shared;
    }

    internal bool IsActive => active && virtualMouse != null;

    internal void Tick(bool enabled, float movementSpeed, float deadzone, float acceleration)
    {
        if (!enabled)
        {
            if (active || requested || previousContext != null)
            {
                Deactivate();
                requested = false;
                previousContext = null;
                cancelWasPressed = false;
            }
            return;
        }

        string context = contexts.ActiveContext;
        if (string.Equals(context, "gameplay", StringComparison.OrdinalIgnoreCase)
            || string.Equals(context, "menu", StringComparison.OrdinalIgnoreCase))
        {
            Deactivate();
            requested = false;
            previousContext = null;
            cancelWasPressed = false;
            return;
        }

        if (previousContext != context)
        {
            previousContext = context;
            requested = true;
            cancelWasPressed = false;
        }

        bool cancel = WasPressed("rightStickPress");
        if (cancel && !cancelWasPressed)
            requested = !requested;
        cancelWasPressed = cancel;
        if (!requested)
        {
            Deactivate();
            return;
        }

        try
        {
            object? eventSystem = GetProperty(EventSystemType.Value, "current", Static)?.GetValue(null);
            object? module = GetProperty(eventSystem?.GetType(), "currentInputModule", Instance)?.GetValue(eventSystem);
            if (module?.GetType().FullName != "UnityEngine.InputSystem.UI.InputSystemUIInputModule")
            {
                Deactivate();
                requested = false;
                return;
            }

            if (virtualMouse == null)
                Create(movementSpeed, deadzone);
            SetActive(true);
            baseSpeed = Math.Clamp(movementSpeed, 100f, 2000f);
            float magnitude = ReadStickMagnitude();
            float deadzoneClamped = Math.Clamp(deadzone, 0.1f, 0.9f);
            float normalized = Math.Clamp((magnitude - deadzoneClamped) / (1f - deadzoneClamped), 0f, 1f);
            cursorSpeed?.SetValue(virtualMouse, baseSpeed * (1f + Math.Clamp(acceleration, 0f, 4f) * normalized));
        }
        catch (Exception ex)
        {
            WarnOnce($"Controller virtual cursor disabled because the verified UI input module could not be initialized ({ex.GetType().Name}: {ex.Message}).");
            Deactivate();
            requested = false;
        }
    }

    internal void Draw()
    {
        if (!IsActive || virtualMouseDevice == null)
            return;
        try
        {
            object? mouse = virtualMouseDevice.GetValue(virtualMouse);
            object? positionControl = GetProperty(mouse?.GetType(), "position", Instance)?.GetValue(mouse);
            object? position = positionControl?.GetType().GetMethod("ReadValue", Type.EmptyTypes)?.Invoke(positionControl, null);
            if (position == null)
                return;
            float x = ReadFloat(position, "x"), y = ReadFloat(position, "y");
            Type gui = GuiType.Value ?? throw new TypeLoadException("UnityEngine.GUI unavailable.");
            Type rect = RectType.Value ?? throw new TypeLoadException("UnityEngine.Rect unavailable.");
            ConstructorInfo rectConstructor = rect.GetConstructor(new[] { typeof(float), typeof(float), typeof(float), typeof(float) })
                ?? throw new MissingMethodException(rect.FullName, ".ctor(float,float,float,float)");
            MethodInfo box = gui.GetMethod("Box", Static, null, new[] { rect, typeof(string) }, null)
                ?? throw new MissingMethodException(gui.FullName, "Box(Rect,string)");
            float height = ScreenHeight();
            object area = rectConstructor.Invoke(new object[] { x - 10f, height - y - 10f, 20f, 20f });
            box.Invoke(null, new[] { area, "◎" });
        }
        catch { }
    }

    internal void Deactivate()
    {
        SetActive(false);
    }

    internal void Shutdown()
    {
        SetActive(false);
        DestroyGameObject(gameObject);
        foreach (object action in actions)
        {
            try { action.GetType().GetMethod("Dispose", Instance)?.Invoke(action, null); }
            catch { }
        }
        gameObject = virtualMouse = null;
        actions = Array.Empty<object>();
        cursorSpeed = virtualMouseDevice = null;
        active = false;
        activationStateKnown = false;
        requested = false;
        previousContext = null;
    }

    private void Create(float speed, float deadzone)
    {
        var createdActions = new List<object>();
        try
        {
            Type gameObjectType = GameObjectType.Value ?? throw new TypeLoadException("UnityEngine.GameObject unavailable.");
            Type virtualMouseType = VirtualMouseType.Value ?? throw new TypeLoadException("VirtualMouseInput unavailable.");
            gameObject = Activator.CreateInstance(gameObjectType, "S1CORE Controller Virtual Cursor")
                ?? throw new InvalidOperationException("Could not create the virtual cursor GameObject.");
            SetActive(false);
            MethodInfo addComponent = gameObjectType.GetMethod("AddComponent", Instance, null, new[] { typeof(Type) }, null)
                ?? throw new MissingMethodException(gameObjectType.FullName, "AddComponent(Type)");
            virtualMouse = addComponent.Invoke(gameObject, new object[] { virtualMouseType })
                ?? throw new InvalidOperationException("Could not add VirtualMouseInput.");
            object stick = CreateInputAction("S1CORE cursor stick", "Value", "<Gamepad>/rightStick",
                $"stickDeadzone(min={Math.Clamp(deadzone, 0.1f, 0.9f):0.00},max=1)");
            createdActions.Add(stick);
            object left = CreateInputAction("S1CORE cursor primary click", "Button", "<Gamepad>/buttonSouth", null);
            createdActions.Add(left);
            object right = CreateInputAction("S1CORE cursor secondary click", "Button", "<Gamepad>/buttonEast", null);
            createdActions.Add(right);
            object scroll = CreateInputAction("S1CORE cursor scroll", "Value", "<Gamepad>/dpad", null);
            createdActions.Add(scroll);
            object back = CreateInputAction("S1CORE cursor cancel", "Button", "<Gamepad>/rightStickPress", null);
            createdActions.Add(back);
            actions = createdActions.ToArray();
            SetInputAction(virtualMouse, "stickAction", stick);
            SetInputAction(virtualMouse, "leftButtonAction", left);
            SetInputAction(virtualMouse, "rightButtonAction", right);
            SetInputAction(virtualMouse, "scrollWheelAction", scroll);
            SetInputAction(virtualMouse, "backButtonAction", back);
            cursorSpeed = virtualMouseType.GetProperty("cursorSpeed", Instance);
            virtualMouseDevice = virtualMouseType.GetProperty("virtualMouse", Instance);
            cursorSpeed?.SetValue(virtualMouse, Math.Clamp(speed, 100f, 2000f));
            PropertyInfo? cursorMode = virtualMouseType.GetProperty("cursorMode", Instance);
            if (cursorMode != null)
            {
                object software = Enum.Parse(cursorMode.PropertyType, "SoftwareCursor", true);
                cursorMode.SetValue(virtualMouse, software);
            }
            SetActive(true);
        }
        catch
        {
            foreach (object action in createdActions)
            {
                try { action.GetType().GetMethod("Dispose", Instance)?.Invoke(action, null); }
                catch { }
            }
            DestroyGameObject(gameObject);
            gameObject = virtualMouse = null;
            actions = Array.Empty<object>();
            cursorSpeed = virtualMouseDevice = null;
            active = false;
            activationStateKnown = false;
            throw;
        }
    }

    private static void DestroyGameObject(object? target)
    {
        if (target == null)
            return;
        try
        {
            Type? unityObject = UnityObjectType.Value;
            MethodInfo? destroy = unityObject?.GetMethod("Destroy", Static, null,
                new[] { unityObject }, null);
            destroy?.Invoke(null, new[] { target });
        }
        catch { }
    }

    private static object CreateInputAction(string name, string kind, string binding, string? processors)
    {
        Type actionType = InputActionType.Value ?? throw new TypeLoadException("InputAction unavailable.");
        Type kindType = InputActionKindType.Value ?? throw new TypeLoadException("InputActionType unavailable.");
        Type propertyType = InputActionPropertyType.Value ?? throw new TypeLoadException("InputActionProperty unavailable.");
        ConstructorInfo constructor = actionType.GetConstructor(new[]
            { typeof(string), kindType, typeof(string), typeof(string), typeof(string), typeof(string) })
            ?? throw new MissingMethodException(actionType.FullName, ".ctor(name,type,binding,interactions,processors,expectedControlType)");
        object actionKind = Enum.Parse(kindType, kind, true);
        return constructor.Invoke(new object?[] { name, actionKind, binding, null, processors, null });
    }

    private static void SetInputAction(object mouse, string name, object action)
    {
        Type propertyType = InputActionPropertyType.Value
            ?? throw new TypeLoadException("InputActionProperty unavailable.");
        ConstructorInfo constructor = propertyType.GetConstructor(new[] { InputActionType.Value! })
            ?? throw new MissingMethodException(propertyType.FullName, ".ctor(InputAction)");
        object actionProperty = constructor.Invoke(new[] { action });
        PropertyInfo property = mouse.GetType().GetProperty(name, Instance)
            ?? throw new MissingMemberException(mouse.GetType().FullName, name);
        property.SetValue(mouse, actionProperty);
    }

    private void SetActive(bool active)
    {
        if (gameObject == null || activationStateKnown && this.active == active)
            return;
        this.active = active;
        activationStateKnown = true;
        try { gameObject?.GetType().GetMethod("SetActive", Instance, null, new[] { typeof(bool) }, null)
                ?.Invoke(gameObject, new object[] { active }); }
        catch { }
    }

    private static bool WasPressed(string name)
    {
        try
        {
            Type? gamepadType = GamepadType.Value;
            if (gamepadType == null)
                return false;
            if (!currentGamepadPropertyResolved)
            {
                currentGamepadProperty = GetProperty(gamepadType, "current", Static);
                currentGamepadPropertyResolved = true;
            }
            object? gamepad = currentGamepadProperty?.GetValue(null);
            object? control = GetProperty(gamepad?.GetType(), name, Instance)?.GetValue(gamepad);
            return GetProperty(control?.GetType(), "wasPressedThisFrame", Instance)?.GetValue(control) is true;
        }
        catch { return false; }
    }

    private static float ReadStickMagnitude()
    {
        try
        {
            Type? gamepadType = GamepadType.Value;
            if (gamepadType == null)
                return 0;
            if (!currentGamepadPropertyResolved)
            {
                currentGamepadProperty = GetProperty(gamepadType, "current", Static);
                currentGamepadPropertyResolved = true;
            }
            object? gamepad = currentGamepadProperty?.GetValue(null);
            object? stick = GetProperty(gamepad?.GetType(), "rightStick", Instance)?.GetValue(gamepad);
            object? vector = stick?.GetType().GetMethod("ReadValue", Type.EmptyTypes)?.Invoke(stick, null);
            if (vector == null)
                return 0;
            float x = ReadFloat(vector, "x"), y = ReadFloat(vector, "y");
            return MathF.Sqrt(x * x + y * y);
        }
        catch { return 0; }
    }

    private static float ReadFloat(object value, string name)
        => Convert.ToSingle(value.GetType().GetField(name, Instance)?.GetValue(value)
            ?? value.GetType().GetProperty(name, Instance)?.GetValue(value) ?? 0f);

    private static float ScreenHeight()
    {
        Type? screen = ScreenType.Value;
        return Convert.ToSingle(GetProperty(screen, "height", Static)?.GetValue(null) ?? 0f);
    }

    private static PropertyInfo? GetProperty(Type? type, string name, BindingFlags flags)
    {
        if (type == null)
            return null;
        var key = (type, name, flags);
        if (!Properties.TryGetValue(key, out PropertyInfo? property))
            Properties[key] = property = type.GetProperty(name, flags);
        return property;
    }

    private void WarnOnce(string message)
    {
        if (warningLogged)
            return;
        warningLogged = true;
        warningLogger(message);
    }

    private static Type? FindType(params string[] names)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            foreach (string name in names)
            {
                Type? type = assembly.GetType(name, false);
                if (type != null)
                    return type;
            }
        return null;
    }
}
