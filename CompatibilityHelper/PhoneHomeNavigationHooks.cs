using System.Reflection;
using HarmonyLib;

namespace CompatibilityHelper;

internal static class PhoneHomeNavigationHooks
{
    private static readonly AssemblyAwareCache<Type> HomeType = new(() => FindType(
        "Il2CppScheduleOne.UI.Phone.HomeScreen", "ScheduleOne.UI.Phone.HomeScreen"));
    private static readonly AssemblyAwareCache<Type> PanelType = new(() => FindType(
        "Il2CppScheduleOne.UIContentPanel", "ScheduleOne.UIContentPanel"));
    private static readonly AssemblyAwareCache<Type> SelectableType = new(() => FindType(
        "Il2CppScheduleOne.UISelectable", "ScheduleOne.UISelectable"));
    private static readonly AssemblyAwareCache<Type> ButtonType = new(() => FindType("UnityEngine.UI.Button"));
    private static readonly AssemblyAwareCache<Type> ScrollRectType = new(() => FindType("UnityEngine.UI.ScrollRect"));
    private static readonly AssemblyAwareCache<Type> CanvasGroupType = new(() => FindType("UnityEngine.CanvasGroup"));
    private static PhoneHomeNavigation? navigation;
    private static bool installed;
    private static bool failed;
    private static bool enabled;
    private static Action<string>? logger;
    private static object? activeHome;

    internal static void Update(HarmonyLib.Harmony harmony, bool isEnabled, Action<string> warningLogger)
    {
        bool wasEnabled = enabled;
        if (enabled && !isEnabled)
            navigation?.Clear();
        enabled = isEnabled;
        logger = warningLogger;
        if (!wasEnabled && enabled && installed && navigation != null && activeHome != null)
        {
            try { navigation.SetHome(activeHome, true); }
            catch (Exception ex) { Disable(ex); }
        }
        if (!enabled || installed || failed)
            return;
        Type? home = HomeType.Value, panel = PanelType.Value, selectable = SelectableType.Value,
            button = ButtonType.Value, scrollRect = ScrollRectType.Value, canvasGroup = CanvasGroupType.Value;
        if (home == null || panel == null || selectable == null || button == null || scrollRect == null)
            return;
        try
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo? activate = home.GetMethod("SetCanvasActive", flags, null, new[] { typeof(bool) }, null);
            MethodInfo[] navigate = panel.GetMethods(flags).Where(m => m.Name == "Navigate"
                && m.ReturnType == typeof(bool) && m.GetParameters().Length == 1
                && m.GetParameters()[0].ParameterType.FullName == "UnityEngine.Vector2").ToArray();
            if (activate == null || navigate.Length != 1)
                throw new MissingMethodException("Phone home-screen navigation API was not found.");
            if (!navigate[0].IsVirtual || navigate[0].GetBaseDefinition().Name != "Navigate"
                || navigate[0].GetBaseDefinition().DeclaringType?.Name != "UIPanel")
                throw new MissingMethodException("UIContentPanel.Navigate is not the expected UIPanel override.");
            navigation = new PhoneHomeNavigation(panel, selectable, button, scrollRect, canvasGroup);
            harmony.Patch(activate, postfix: new HarmonyMethod(typeof(PhoneHomeNavigationHooks),
                nameof(HomeActivePostfix)) { priority = Priority.Last });
            harmony.Patch(navigate[0], prefix: new HarmonyMethod(typeof(PhoneHomeNavigationHooks),
                nameof(NavigatePrefix)) { priority = Priority.First });
            installed = true;
            warningLogger("Experimental phone home navigation hooks installed for HomeScreen.SetCanvasActive and UIContentPanel.Navigate.");
        }
        catch (Exception ex)
        {
            failed = true;
            navigation = null;
            warningLogger($"Phone home navigation repair unavailable ({ex.GetType().Name}: {ex.Message}); native navigation remains active.");
        }
    }

    private static void HomeActivePostfix(object __instance, bool __0)
    {
        if (__0)
            activeHome = __instance;
        else if (activeHome?.Equals(__instance) == true)
            activeHome = null;
        if (!enabled || navigation == null)
            return;
        try { navigation.SetHome(__instance, __0); }
        catch (Exception ex) { Disable(ex); }
    }

    private static bool NavigatePrefix(object __instance, object __0, ref bool __result)
    {
        if (!enabled || navigation == null)
            return true;
        try
        {
            if (!navigation.TryNavigate(__instance, __0, out bool moved))
                return true;
            __result = moved;
            return false;
        }
        catch (Exception ex)
        {
            Disable(ex);
            return true;
        }
    }

    private static void Disable(Exception ex)
    {
        try { navigation?.Clear(); } catch { }
        navigation = null;
        failed = true;
        logger?.Invoke($"Phone home navigation repair stopped ({ex.GetType().Name}: {ex.Message}); native navigation remains active.");
    }

    private static Type? FindType(params string[] names)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            foreach (string name in names)
                if (assembly.GetType(name, false) is Type type)
                    return type;
        return null;
    }
}
