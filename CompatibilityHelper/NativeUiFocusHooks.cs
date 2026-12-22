using System.Collections;
using System.Reflection;
using HarmonyLib;

namespace CompatibilityHelper;

internal static class NativeUiFocusHooks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly AssemblyAwareCache<Type> ScreenType =
        new(() => FindType("Il2CppScheduleOne.UIScreen", "ScheduleOne.UIScreen"));
    private static readonly AssemblyAwareCache<Type> PanelType =
        new(() => FindType("Il2CppScheduleOne.UIPanel", "ScheduleOne.UIPanel"));
    private static readonly AssemblyAwareCache<Type> SelectableType =
        new(() => FindType("Il2CppScheduleOne.UISelectable", "ScheduleOne.UISelectable"));
    private static readonly HashSet<MethodBase> patched = new();
    private static readonly Dictionary<(Type, string), MemberInfo?> members = new();
    private static readonly Dictionary<Type, (MethodInfo? Select, MethodInfo? Scroll)> panelMethods = new();
    private static readonly Dictionary<(Type, string), PropertyInfo?> properties = new();
    private static readonly List<PanelScope> scopes = new();
    private static object? activeScreen;
    private static IDisposable? uiContextScope;
    private static bool installFailed;
    private static bool hooksInstalled;
    private static bool enabled;
    private static bool warningLogged;
    private static Action<string>? logger;

    internal static bool HasActiveScreen => activeScreen != null && scopes.Count > 0;

    internal static string[] GetFocusSnapshot()
        => scopes.Select(scope =>
        {
            object? selection = Read(scope.Panel, "CurrentSelectedSelectable");
            object? gameObject = Read(selection, "gameObject");
            return $"panel={Read(scope.Panel, "name") ?? scope.Panel.GetType().FullName}; selected={Read(gameObject, "name") ?? "(none)"}; selectableType={selection?.GetType().FullName ?? "(none)"}";
        }).Take(32).ToArray();

    internal static void Update(HarmonyLib.Harmony harmony, Action<string> warningLogger)
    {
        enabled = true;
        logger = warningLogger;
        if (installFailed || hooksInstalled)
            return;
        Type? screen = ScreenType.Value, panel = PanelType.Value, selectable = SelectableType.Value;
        if (screen == null || panel == null || selectable == null)
            return;
        try
        {
            Type[] panelSelection = new[] { panel, selectable, typeof(bool), typeof(bool) };
            MethodInfo? setPanel = ExactMethod(screen, "SetCurrentSelectedPanel", typeof(void), panelSelection);
            MethodInfo? setSelection = ExactMethod(screen, "SetCurrentSelectedPanel", typeof(void),
                new[] { selectable, typeof(bool), typeof(bool) });
            MethodInfo? previous = ExactMethod(screen, "SetToPreviousSelectedPanel", typeof(void), Type.EmptyTypes);
            MethodInfo? disable = ExactMethod(screen, "OnDisable", typeof(void), Type.EmptyTypes);
            MethodInfo? destroy = ExactMethod(screen, "OnDestroy", typeof(void), Type.EmptyTypes);
            if (setPanel == null || setSelection == null || previous == null || disable == null || destroy == null)
                throw new MissingMethodException("Exported UIScreen panel-selection lifecycle signatures were not all found.");
            PatchOnce(harmony, setPanel, nameof(PanelSelectionPostfix), postfix: true);
            PatchOnce(harmony, setSelection, nameof(PanelSelectionPostfix), postfix: true);
            PatchOnce(harmony, previous, nameof(PanelSelectionPostfix), postfix: true);
            PatchOnce(harmony, disable, nameof(ScreenDisabledPostfix), postfix: true);
            PatchOnce(harmony, destroy, nameof(ScreenDisabledPostfix), postfix: true);
            hooksInstalled = true;
            warningLogger("Native UI focus integration installed for UIScreen panel selection, previous-panel restore, and screen teardown.");
        }
        catch (Exception ex)
        {
            installFailed = true;
            warningLogger($"Native UI focus integration is unavailable ({ex.GetType().Name}); existing game panel navigation remains active.");
        }
    }

    internal static void SetEnabled(bool value)
    {
        if (enabled == value)
            return;
        enabled = value;
        if (!enabled)
            Reset();
    }

    internal static void Reset()
    {
        ClearActiveScreen(abandonFocus: true);
    }

    private static void PanelSelectionPostfix(object __instance)
    {
        if (!enabled)
            return;
        try
        {
            object? selected = Read(__instance, "IsSelected");
            if (selected is not true)
            {
                if (Same(activeScreen, __instance))
                    ClearActiveScreen(abandonFocus: true);
                return;
            }
            object? panel = Read(__instance, "CurrentSelectedPanel");
            if (panel == null)
            {
                if (Same(activeScreen, __instance))
                    ClearActiveScreen(abandonFocus: true);
                return;
            }
            Track(__instance, panel);
        }
        catch (Exception ex)
        {
            WarnOnce($"Native UI focus tracking stopped safely ({ex.GetType().Name}); native navigation remains active.");
            ClearActiveScreen(abandonFocus: true);
        }
    }

    private static void Track(object screen, object panel)
    {
        if (!Same(activeScreen, screen))
        {
            ClearActiveScreen(abandonFocus: true);
            activeScreen = screen;
            NativeGameInputIntegration.ClearGameplayAxes();
        }

        int existing = scopes.FindLastIndex(frame => Same(frame.Panel, panel));
        if (existing >= 0)
        {
            while (scopes.Count > existing + 1)
            {
                DisposePanelScope(scopes[^1]);
                scopes.RemoveAt(scopes.Count - 1);
            }
            return;
        }

        scopes.Add(new PanelScope(panel, PushPanelFocus(screen, panel)));
        PhoneUiInputContext.SyncActionRegistryContext();
        if (scopes.Count > 32)
        {
            for (int i = scopes.Count - 1; i >= 0; i--)
                DisposePanelScope(scopes[i]);
            scopes.Clear();
            scopes.Add(new PanelScope(panel, PushPanelFocus(screen, panel)));
            WarnOnce("Native UI focus history was reset after 32 panel transitions.");
        }
    }

    private static IDisposable PushPanelFocus(object screen, object panel)
    {
        return ControllerUiFocusManager.Shared.Push(
            panel,
            () => Read(panel, "CurrentSelectedSelectable"),
            candidate => IsValidSelectable(candidate, panel),
            candidate => Select(panel, candidate),
            () => CaptureScrollState(screen),
            state => RestoreScrollState(screen, state),
            () => FindDefault(panel),
            candidate => Same(Read(candidate, "ParentPanel"), panel),
            _ => ScrollToSelection(panel));
    }

    private static bool IsValidSelectable(object candidate, object panel)
        => SelectableType.Value?.IsInstanceOfType(candidate) == true
            && Same(Read(candidate, "ParentPanel"), panel)
            && Read(candidate, "CanBeSelected") is true
            && Read(candidate, "isActiveAndEnabled") is true
            && Read(Read(candidate, "gameObject"), "activeInHierarchy") is true;

    private static object? FindDefault(object panel)
    {
        object? configured = Read(panel, "defaultSelectable");
        if (configured != null && IsValidSelectable(configured, panel))
            return configured;
        object? selectables = Read(panel, "Selectables");
        if (selectables is IEnumerable enumerable)
            foreach (object? item in enumerable)
                if (item != null && IsValidSelectable(item, panel))
                    return item;
        return null;
    }

    private static void Select(object panel, object selectable)
    {
        var methods = GetPanelMethods(panel);
        methods.Select?.Invoke(panel, new object?[] { selectable, true });
    }

    private static void ScrollToSelection(object panel)
    {
        if (!panelMethods.TryGetValue(panel.GetType(), out var methods))
            methods = GetPanelMethods(panel);
        methods.Scroll?.Invoke(panel, null);
    }

    private static (MethodInfo? Select, MethodInfo? Scroll) GetPanelMethods(object panel)
    {
        if (panelMethods.TryGetValue(panel.GetType(), out var methods))
            return methods;
        Type? selectable = SelectableType.Value;
        MethodInfo? select = selectable == null ? null
            : panel.GetType().GetMethod("SelectSelectable", Members, null, new[] { selectable, typeof(bool) }, null);
        MethodInfo? scroll = panel.GetType().GetMethod("ScrollToCurrentSelectedSelectable", Members,
            null, Type.EmptyTypes, null);
        panelMethods[panel.GetType()] = methods = (select, scroll);
        return methods;
    }

    private static object? CaptureScrollState(object screen)
    {
        object? scroll = Read(screen, "activeScrollRect");
        if (scroll == null)
            return null;
        object? horizontal = Read(scroll, "horizontalNormalizedPosition");
        object? vertical = Read(scroll, "verticalNormalizedPosition");
        return horizontal is float x && vertical is float y ? new ScrollPosition(scroll, x, y) : null;
    }

    private static void RestoreScrollState(object screen, object state)
    {
        if (state is not ScrollPosition saved)
            return;
        object? active = Read(screen, "activeScrollRect");
        if (!Same(active, saved.ScrollRect))
            return;
        Write(active, "horizontalNormalizedPosition", saved.Horizontal);
        Write(active, "verticalNormalizedPosition", saved.Vertical);
    }

    private static void ScreenDisabledPostfix(object __instance)
    {
        if (!enabled)
            return;
        if (Same(activeScreen, __instance))
            ClearActiveScreen(abandonFocus: true);
    }

    private static void ClearActiveScreen(bool abandonFocus = false)
    {
        bool hadActiveScreen = activeScreen != null;
        if (abandonFocus)
        {
            for (int i = scopes.Count - 1; i >= 0; i--)
                ControllerUiFocusManager.Shared.Abandon(scopes[i].FocusScope);
            scopes.Clear();
        }
        else
        {
            for (int i = scopes.Count - 1; i >= 0; i--)
                try { DisposePanelScope(scopes[i]); } catch { }
            scopes.Clear();
        }
        uiContextScope?.Dispose();
        uiContextScope = null;
        activeScreen = null;
        if (hadActiveScreen)
        {
            NativeGameInputIntegration.ClearGameplayAxes();
            PhoneUiInputContext.SyncActionRegistryContext();
        }
    }

    internal static void SyncInputContext()
    {
        bool needsUiContext = HasActiveScreen && !PhoneUiInputContext.IsPhoneOpen;
        if (needsUiContext && uiContextScope == null)
            uiContextScope = ControllerInputContextRouter.Shared.Push("ui");
        else if (!needsUiContext && uiContextScope != null)
        {
            uiContextScope.Dispose();
            uiContextScope = null;
        }
    }

    private static void DisposePanelScope(PanelScope scope)
    {
        ControllerUiFocusManager manager = ControllerUiFocusManager.Shared;
        if (Same(manager.ActiveScope, scope.Panel))
            scope.FocusScope.Dispose();
        else
            manager.Abandon(scope.FocusScope);
    }

    private static MethodInfo? ExactMethod(Type type, string name, Type result, Type[] parameters)
    {
        MethodInfo[] matches = type.GetMethods(Members)
            .Where(method => method.Name == name && method.ReturnType == result
                && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(parameters))
            .ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static void PatchOnce(HarmonyLib.Harmony harmony, MethodInfo target, string hook, bool postfix)
    {
        if (!patched.Add(target))
            return;
        try
        {
            var harmonyMethod = new HarmonyMethod(typeof(NativeUiFocusHooks), hook) { priority = Priority.Last };
            if (postfix)
                harmony.Patch(target, postfix: harmonyMethod);
            else
                harmony.Patch(target, prefix: harmonyMethod);
        }
        catch
        {
            patched.Remove(target);
            throw;
        }
    }

    private static object? Read(object? target, string name)
    {
        if (target == null)
            return null;
        var key = (target.GetType(), name);
        if (!members.TryGetValue(key, out MemberInfo? member))
        {
            Type? type = key.Item1;
            while (type != null && member == null)
            {
                member = (MemberInfo?)type.GetProperty(name, Members | BindingFlags.DeclaredOnly)
                    ?? type.GetField(name, Members | BindingFlags.DeclaredOnly);
                type = type.BaseType;
            }
            members[key] = member;
        }
        return member switch
        {
            PropertyInfo property => property.GetValue(target),
            FieldInfo field => field.GetValue(target),
            _ => null
        };
    }

    private static bool Write(object? target, string name, object value)
    {
        if (target == null)
            return false;
        var key = (target.GetType(), name);
        if (!properties.TryGetValue(key, out PropertyInfo? property))
            properties[key] = property = target.GetType().GetProperty(name, Members);
        if (property?.CanWrite != true)
            return false;
        property.SetValue(target, value);
        return true;
    }

    private static void WarnOnce(string message)
    {
        if (warningLogged)
            return;
        warningLogged = true;
        logger?.Invoke(message);
    }

    private static bool Same(object? left, object? right)
        => left != null && right != null && left.Equals(right);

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

    private sealed record PanelScope(object Panel, IDisposable FocusScope);
    private sealed record ScrollPosition(object ScrollRect, float Horizontal, float Vertical);
}
