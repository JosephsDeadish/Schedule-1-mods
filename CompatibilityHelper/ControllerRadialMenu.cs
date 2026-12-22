using System.Reflection;

namespace CompatibilityHelper;

internal sealed class ControllerRadialMenu
{
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;
    private static readonly AssemblyAwareCache<Type> GamepadType =
        new(() => FindType("UnityEngine.InputSystem.Gamepad"));
    private static readonly AssemblyAwareCache<Type> LegacyInputType =
        new(() => FindType("UnityEngine.Input"));
    private static readonly AssemblyAwareCache<Type> KeyCodeType =
        new(() => FindType("UnityEngine.KeyCode"));
    private static readonly AssemblyAwareCache<Type> GuiType =
        new(() => FindType("UnityEngine.GUI"));
    private static readonly AssemblyAwareCache<Type> RectType =
        new(() => FindType("UnityEngine.Rect"));
    private static readonly AssemblyAwareCache<Type> ScreenType =
        new(() => FindType("UnityEngine.Screen"));
    private static readonly Dictionary<(Type, string), PropertyInfo?> ButtonControls = new();
    private static readonly Dictionary<Type, PropertyInfo?> ButtonPressProperties = new();
    private readonly ControllerInputContextRouter contexts;
    private readonly ControllerActionRegistry registry;
    private readonly Action<string> warningLogger;
    private IDisposable? menuContext;
    private ControllerMenuAction[] actions = Array.Empty<ControllerMenuAction>();
    private string? actionContext;
    private long actionVersion = -1;
    private string[] categories = Array.Empty<string>();
    private ControllerMenuAction[][] pages = Array.Empty<ControllerMenuAction[]>();
    private int page;
    private int selected;
    private bool open;
    private bool openWasPressed;
    private bool confirmWasPressed;
    private bool cancelWasPressed;
    private bool previousPageWasPressed;
    private bool nextPageWasPressed;
    private bool warningLogged;

    internal ControllerRadialMenu(Action<string> warningLogger,
        ControllerActionRegistry? registry = null,
        ControllerInputContextRouter? contexts = null)
    {
        this.warningLogger = warningLogger;
        this.registry = registry ?? ControllerActionRegistry.Shared;
        this.contexts = contexts ?? ControllerInputContextRouter.Shared;
    }

    internal bool IsOpen => open;

    internal void Tick(bool enabled, bool contextReady, string activationButton, float deadzone)
    {
        if (!enabled || !contextReady)
        {
            Close();
            openWasPressed = false;
            return;
        }

        bool activationPressed = WasPressed(activationButton) || KeyPressed("F4");
        if (!open)
        {
            if (activationPressed && !openWasPressed
                && string.Equals(contexts.ActiveContext, "gameplay", StringComparison.OrdinalIgnoreCase))
                Open();
            openWasPressed = activationPressed;
            return;
        }

        openWasPressed = activationPressed;
        if (!string.Equals(contexts.ActiveContext, "menu", StringComparison.OrdinalIgnoreCase))
        {
            Close();
            return;
        }

        RefreshActions();
        ReadStick(out float x, out float y);
        float threshold = Math.Clamp(deadzone, 0.1f, 0.9f);
        if (float.IsFinite(x) && float.IsFinite(y) && x * x + y * y >= threshold * threshold)
        {
            int choice = Sector(x, y, Math.Min(8, CurrentPageActions().Length));
            if (choice >= 0)
                selected = choice;
        }

        bool confirm = WasPressed("buttonSouth") || KeyPressed("Return");
        bool cancel = WasPressed("buttonEast") || KeyPressed("Escape");
        bool previous = WasPressed("leftShoulder") || KeyPressed("Q");
        bool next = WasPressed("rightShoulder") || KeyPressed("E");
        if (cancel && !cancelWasPressed)
            Close();
        else if (confirm && !confirmWasPressed)
            InvokeSelected();
        if (previous && !previousPageWasPressed)
            ChangePage(-1);
        if (next && !nextPageWasPressed)
            ChangePage(1);
        confirmWasPressed = confirm;
        cancelWasPressed = cancel;
        previousPageWasPressed = previous;
        nextPageWasPressed = next;
    }

    internal void Draw()
    {
        if (!open)
            return;
        try
        {
            Type gui = GuiType.Value ?? throw new TypeLoadException("UnityEngine.GUI was not found.");
            Type rect = RectType.Value ?? throw new TypeLoadException("UnityEngine.Rect was not found.");
            ConstructorInfo rectConstructor = rect.GetConstructor(new[]
                { typeof(float), typeof(float), typeof(float), typeof(float) })
                ?? throw new MissingMethodException(rect.FullName, ".ctor(float,float,float,float)");
            MethodInfo button = gui.GetMethod("Button", PublicStatic, null,
                new[] { rect, typeof(string) }, null)
                ?? throw new MissingMethodException(gui.FullName, "Button(Rect,string)");
            PropertyInfo enabledProperty = gui.GetProperty("enabled", PublicStatic)
                ?? throw new MissingMemberException(gui.FullName, "enabled");

            float width = ScreenDimension("width", 1280);
            float height = ScreenDimension("height", 720);
            float centerX = width * 0.5f;
            float centerY = height * 0.5f;
            float diameter = Math.Clamp(Math.Min(width, height) * 0.13f, 76f, 132f);

            string category = categories.Length == 0 ? "No actions" : categories[page];
            DrawButton(button, rectConstructor, centerX - 115, centerY - diameter * 0.5f - 74,
                230, 34, $"{category}  {page + 1}/{Math.Max(1, categories.Length)}", enabledProperty, true);
            ControllerMenuAction[] pageActions = CurrentPageActions();
            for (int i = 0; i < pageActions.Length; i++)
            {
                double angle = i * Math.PI * 2 / Math.Max(1, pageActions.Length) - Math.PI / 2;
                float x = centerX + (float)Math.Cos(angle) * diameter - 92;
                float y = centerY + (float)Math.Sin(angle) * diameter - 20;
                ControllerMenuAction action = pageActions[i];
                bool available = registry.IsMenuActionAvailable(action.Owner, action.Context, action.Action);
                string text = $"{(available ? action.Glyph : "×")} {action.Label}";
                if (i == selected)
                    text = "▶ " + text;
                if (DrawButton(button, rectConstructor, x, y, 184, 40, text, enabledProperty, available)
                    && available)
                {
                    selected = i;
                    if (registry.TryInvoke(action.Owner, action.Context, action.Action))
                        Close();
                    RefreshActions();
                }
            }

            DrawButton(button, rectConstructor, centerX - 170, centerY + diameter + 42,
                340, 32, "A / Enter: Confirm    B / Esc: Close    LB/RB: Category", enabledProperty, true);
        }
        catch (Exception ex)
        {
            if (!warningLogged)
            {
                warningLogged = true;
                warningLogger($"Controller radial menu closed because the Unity GUI contract was unavailable ({ex.GetType().Name}: {ex.Message}).");
            }
            Close();
        }
    }

    internal void Close()
    {
        if (!open && menuContext == null)
            return;
        open = false;
        menuContext?.Dispose();
        menuContext = null;
        actionContext = null;
        actionVersion = -1;
        actions = Array.Empty<ControllerMenuAction>();
        categories = Array.Empty<string>();
        pages = Array.Empty<ControllerMenuAction[]>();
        page = selected = 0;
        confirmWasPressed = cancelWasPressed = previousPageWasPressed = nextPageWasPressed = false;
    }

    private void Open()
    {
        actionContext = contexts.ActiveContext;
        menuContext = contexts.Push("menu");
        open = true;
        page = selected = 0;
        RefreshActions();
    }

    private void RefreshActions()
    {
        if (actionContext == null)
            return;
        long version = registry.MenuVersion;
        if (version == actionVersion)
            return;
        actions = registry.GetMenuActions(actionContext);
        var groups = actions.GroupBy(action => action.Category, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.ToArray())
            .ToArray();
        pages = groups.SelectMany(group => Enumerable.Range(0, (group.Length + 7) / 8)
                .Select(index => group.Skip(index * 8).Take(8).ToArray()))
            .ToArray();
        categories = groups.SelectMany(group => Enumerable.Range(0, (group.Length + 7) / 8)
                .Select(index => group[0].Category))
            .ToArray();
        actionVersion = version;
        if (pages.Length == 0)
        {
            page = selected = 0;
            return;
        }
        page = Math.Clamp(page, 0, pages.Length - 1);
        selected = Math.Clamp(selected, 0, Math.Max(0, CurrentPageActions().Length - 1));
    }

    private ControllerMenuAction[] CurrentPageActions()
        => categories.Length == 0
            ? Array.Empty<ControllerMenuAction>()
            : pages[page];

    private void ChangePage(int delta)
    {
        if (categories.Length == 0)
            return;
        page = (page + delta + categories.Length) % categories.Length;
        selected = 0;
    }

    private void InvokeSelected()
    {
        ControllerMenuAction[] pageActions = CurrentPageActions();
        if (selected < 0 || selected >= pageActions.Length || !pageActions[selected].IsAvailable)
            return;
        ControllerMenuAction action = pageActions[selected];
        bool invoked = registry.TryInvoke(action.Owner, action.Context, action.Action);
        if (invoked)
            Close();
        RefreshActions();
    }

    private static int Sector(float x, float y, int count)
    {
        if (count <= 0)
            return -1;
        double angle = Math.Atan2(-y, x) + Math.PI / 2;
        if (angle < 0)
            angle += Math.PI * 2;
        return (int)Math.Round(angle * count / (Math.PI * 2), MidpointRounding.AwayFromZero) % count;
    }

    private static bool DrawButton(MethodInfo button, ConstructorInfo rectConstructor,
        float x, float y, float width, float height, string label, PropertyInfo enabledProperty, bool enabled)
    {
        object area = rectConstructor.Invoke(new object[] { x, y, width, height });
        object? previous = enabledProperty.GetValue(null);
        try
        {
            enabledProperty.SetValue(null, enabled);
            return button.Invoke(null, new[] { area, label }) is true;
        }
        finally
        {
            enabledProperty.SetValue(null, previous);
        }
    }

    private static float ScreenDimension(string name, float fallback)
    {
        Type? screen = ScreenType.Value;
        object? value = screen?.GetProperty(name, PublicStatic)?.GetValue(null)
            ?? screen?.GetField(name, PublicStatic)?.GetValue(null);
        return value is int dimension && dimension > 0 ? dimension : fallback;
    }

    private static bool WasPressed(string controlName)
    {
        try
        {
            Type? gamepadType = GamepadType.Value;
            object? gamepad = gamepadType?.GetProperty("current", PublicStatic)?.GetValue(null);
            if (gamepad == null)
                return false;
            var key = (gamepad.GetType(), controlName);
            if (!ButtonControls.TryGetValue(key, out PropertyInfo? control))
                ButtonControls[key] = control = key.Item1.GetProperty(controlName,
                    BindingFlags.Instance | BindingFlags.Public);
            object? value = control?.GetValue(gamepad);
            if (value == null)
                return false;
            Type type = value.GetType();
            if (!ButtonPressProperties.TryGetValue(type, out PropertyInfo? pressed))
                ButtonPressProperties[type] = pressed = type.GetProperty("wasPressedThisFrame",
                    BindingFlags.Instance | BindingFlags.Public);
            return pressed?.GetValue(value) is true;
        }
        catch { return false; }
    }

    private static void ReadStick(out float x, out float y)
    {
        x = y = 0;
        try
        {
            Type? type = GamepadType.Value;
            object? gamepad = type?.GetProperty("current", PublicStatic)?.GetValue(null);
            object? stick = gamepad?.GetType().GetProperty("leftStick",
                BindingFlags.Instance | BindingFlags.Public)?.GetValue(gamepad);
            object? vector = stick?.GetType().GetMethod("ReadValue", Type.EmptyTypes)?.Invoke(stick, null);
            if (vector == null)
                return;
            x = Convert.ToSingle(vector.GetType().GetField("x")?.GetValue(vector)
                ?? vector.GetType().GetProperty("x")?.GetValue(vector) ?? 0f);
            y = Convert.ToSingle(vector.GetType().GetField("y")?.GetValue(vector)
                ?? vector.GetType().GetProperty("y")?.GetValue(vector) ?? 0f);
        }
        catch { x = y = 0; }
    }

    private static bool KeyPressed(string key)
    {
        try
        {
            Type? input = LegacyInputType.Value;
            Type? keyCode = KeyCodeType.Value;
            MethodInfo? method = input?.GetMethod("GetKeyDown", PublicStatic, null, new[] { keyCode! }, null);
            object? code = keyCode == null ? null : Enum.Parse(keyCode, key, ignoreCase: true);
            return method?.Invoke(null, new[] { code }) is true;
        }
        catch { return false; }
    }

    private static Type? FindType(string name)
        => AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(name, false))
            .FirstOrDefault(type => type != null);
}
