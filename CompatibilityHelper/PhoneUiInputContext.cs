using System.Reflection;
using HarmonyLib;

namespace CompatibilityHelper;

internal static class PhoneUiInputContext
{
    private static readonly AssemblyAwareCache<Type> HomeType = new(() => FindType("Il2CppScheduleOne.UI.Phone.HomeScreen"));
    private static readonly AssemblyAwareCache<Type> AppsType = new(() => FindType("Il2CppScheduleOne.UI.Phone.AppsCanvas"));
    private static readonly AssemblyAwareCache<Type> UiSelectableType = new(() => FindType("Il2CppScheduleOne.UISelectable"));
    private static readonly AssemblyAwareCache<Type> EventDataType = new(() => FindType("UnityEngine.EventSystems.BaseEventData"));
    private static readonly AssemblyAwareCache<Type> ScrollRectType = new(() => FindType("UnityEngine.UI.ScrollRect"));
    private static readonly AssemblyAwareCache<Type> RectTransformType = new(() => FindType("UnityEngine.RectTransform"));
    private static readonly AssemblyAwareCache<Type> Vector3Type = new(() => FindType("UnityEngine.Vector3"));
    private static readonly PhoneUiOpenState state = new();
    private static bool installed;
    private static bool contextHooksInstalled;
    private static bool contextHooksFailed;
    private static bool contextTrackingEnabled;
    private static bool failed;
    private static Action<string>? logger;
    private static bool registryContextApplied;
    private static string? previousRegistryContext;
    private static IDisposable? phoneContextScope;
    private static bool nestedScrollInstalled;
    private static bool nestedScrollFailed;
    private static NestedScrollToSelection? nestedScroll;

    internal static bool IsPhoneOpen => state.IsPhoneOpen;

    internal static void SyncActionRegistryContext()
    {
        NativeUiFocusHooks.SyncInputContext();
        ControllerActionRegistry registry = ControllerActionRegistry.Shared;
        bool applyContext = state.IsPhoneOpen || NativeUiFocusHooks.HasActiveScreen;
        if (applyContext && !registryContextApplied)
        {
            previousRegistryContext = registry.ActiveContext;
            registryContextApplied = true;
        }
        if (state.IsPhoneOpen && phoneContextScope == null)
            phoneContextScope = ControllerInputContextRouter.Shared.Push("phone");
        else if (!state.IsPhoneOpen && phoneContextScope != null)
        {
            phoneContextScope?.Dispose();
            phoneContextScope = null;
        }

        if (applyContext)
            registry.SetActiveContext(ControllerInputContextRouter.Shared.ActiveContext);
        else if (registryContextApplied)
        {
            registry.SetActiveContext(previousRegistryContext);
            previousRegistryContext = null;
            registryContextApplied = false;
        }
    }

    internal static void Reset()
    {
        NativeUiFocusHooks.Reset();
        state.Reset();
        SyncActionRegistryContext();
    }

    internal static bool UpdateContextTracking(HarmonyLib.Harmony harmony, Action<string> warningLogger)
    {
        logger = warningLogger;
        if (contextHooksFailed)
            return false;
        if (contextHooksInstalled)
        {
            contextTrackingEnabled = true;
            return true;
        }

        Type? home = HomeType.Value, apps = AppsType.Value;
        if (home == null || apps == null)
            return false;
        try
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo? homeSetOpen = home.GetMethod("SetIsOpen", flags, null, new[] { typeof(bool) }, null);
            MethodInfo? appsSetOpen = apps.GetMethod("SetIsOpen", flags, null, new[] { typeof(bool) }, null);
            if (homeSetOpen == null || appsSetOpen == null)
                throw new MissingMethodException("HomeScreen/AppsCanvas.SetIsOpen(bool) was not found.");
            harmony.Patch(homeSetOpen, postfix: new HarmonyMethod(typeof(PhoneUiInputContext),
                nameof(HomeSetOpenPostfix)) { priority = Priority.Last });
            harmony.Patch(appsSetOpen, postfix: new HarmonyMethod(typeof(PhoneUiInputContext),
                nameof(AppsSetOpenPostfix)) { priority = Priority.Last });
            contextHooksInstalled = true;
            contextTrackingEnabled = true;
            warningLogger("Phone input ownership tracking installed for HomeScreen and AppsCanvas lifecycle.");
            return true;
        }
        catch (Exception ex)
        {
            contextHooksFailed = true;
            contextTrackingEnabled = false;
            warningLogger($"Phone input ownership tracking is unavailable ({ex.GetType().Name}: {ex.Message}); controller actions remain context-gated.");
            return false;
        }
    }

    internal static void DisableContextTracking()
    {
        if (!contextTrackingEnabled && !state.IsPhoneOpen && phoneContextScope == null)
            return;
        contextTrackingEnabled = false;
        Reset();
    }

    internal static void Update(HarmonyLib.Harmony harmony, Action<string> warningLogger)
    {
        logger = warningLogger;
        contextTrackingEnabled = true;
        NativeGameInputIntegration.Update(harmony, warningLogger);
        NativeUiFocusHooks.Update(harmony, warningLogger);
        SyncActionRegistryContext();
        TryInstallNestedScrollHook(harmony, warningLogger);
        if (installed || failed)
            return;

        Type? home = HomeType.Value, apps = AppsType.Value;
        if (home == null || apps == null)
            return;
        try
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo? homeSetOpen = home.GetMethod("SetIsOpen", flags, null, new[] { typeof(bool) }, null);
            MethodInfo? appsSetOpen = apps.GetMethod("SetIsOpen", flags, null, new[] { typeof(bool) }, null);
            if (homeSetOpen == null || appsSetOpen == null)
                throw new MissingMethodException("HomeScreen/AppsCanvas.SetIsOpen(bool) was not found.");
            harmony.Patch(homeSetOpen, postfix: new HarmonyMethod(typeof(PhoneUiInputContext),
                nameof(HomeSetOpenPostfix)) { priority = Priority.Last });
            harmony.Patch(appsSetOpen, postfix: new HarmonyMethod(typeof(PhoneUiInputContext),
                nameof(AppsSetOpenPostfix)) { priority = Priority.Last });
            installed = true;
            warningLogger("Phone controller context hooks installed for HomeScreen and AppsCanvas.");
        }
        catch (Exception ex)
        {
            failed = true;
            warningLogger($"Phone controller context is unavailable ({ex.GetType().Name}: {ex.Message}); S1CORE gamepad actions remain enabled.");
        }
    }

    private static void TryInstallNestedScrollHook(HarmonyLib.Harmony harmony, Action<string> warningLogger)
    {
            if (nestedScrollInstalled || nestedScrollFailed)
                return;
            Type? selectable = UiSelectableType.Value, eventData = EventDataType.Value;
            Type? scrollRect = ScrollRectType.Value, rectTransform = RectTransformType.Value, vector3 = Vector3Type.Value;
            if (selectable == null || eventData == null || scrollRect == null || rectTransform == null || vector3 == null)
                return;
            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                MethodInfo? onSelect = selectable.GetMethod("OnSelect", flags, null, new[] { eventData }, null);
                if (onSelect == null)
                    throw new MissingMethodException(selectable.FullName, "OnSelect(BaseEventData)");
                nestedScroll = new NestedScrollToSelection(scrollRect, vector3, rectTransform);
                harmony.Patch(onSelect, postfix: new HarmonyMethod(typeof(PhoneUiInputContext),
                    nameof(SelectableOnSelectPostfix)) { priority = Priority.Last });
                nestedScrollInstalled = true;
                warningLogger("Nested controller scroll-to-selection hook installed for UISelectable.OnSelect.");
            }
            catch (Exception ex)
            {
                nestedScrollFailed = true;
                nestedScroll = null;
                warningLogger($"Nested scroll-to-selection is unavailable ({ex.GetType().Name}: {ex.Message}); native UI scrolling remains active.");
            }
    }

    private static void SelectableOnSelectPostfix(object __instance)
    {
        try { nestedScroll?.OnSelected(__instance); }
        catch (Exception ex)
        {
            nestedScroll = null;
            if (!nestedScrollFailed)
            {
                nestedScrollFailed = true;
                logger?.Invoke($"Nested scroll-to-selection stopped safely ({ex.GetType().Name}); native UI selection remains active.");
            }
        }
    }

    private static void HomeSetOpenPostfix(bool __0)
    {
        if (!contextTrackingEnabled)
            return;
        state.SetHomeOpen(__0);
        SyncActionRegistryContext();
    }

    private static void AppsSetOpenPostfix(bool __0)
    {
        if (!contextTrackingEnabled)
            return;
        state.SetAppsOpen(__0);
        SyncActionRegistryContext();
    }

    private static Type? FindType(string fullName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            if (assembly.GetType(fullName, false) is Type type)
                return type;
        return null;
    }
}
