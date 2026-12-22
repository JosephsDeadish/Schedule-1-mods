using System.Reflection;
using HarmonyLib;

namespace CompatibilityHelper;

internal static class PhoneUiInputContext
{
    private static readonly AssemblyAwareCache<Type> HomeType = new(() => FindType("Il2CppScheduleOne.UI.Phone.HomeScreen"));
    private static readonly AssemblyAwareCache<Type> AppsType = new(() => FindType("Il2CppScheduleOne.UI.Phone.AppsCanvas"));
    private static readonly PhoneUiOpenState state = new();
    private static bool installed;
    private static bool failed;
    private static Action<string>? logger;

    internal static bool IsPhoneOpen => state.IsPhoneOpen;

    internal static void Update(HarmonyLib.Harmony harmony, Action<string> warningLogger)
    {
        logger = warningLogger;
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

    private static void HomeSetOpenPostfix(bool __0) => state.SetHomeOpen(__0);
    private static void AppsSetOpenPostfix(bool __0) => state.SetAppsOpen(__0);

    private static Type? FindType(string fullName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            if (assembly.GetType(fullName, false) is Type type)
                return type;
        return null;
    }
}
