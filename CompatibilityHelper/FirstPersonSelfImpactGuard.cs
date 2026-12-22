using System.Reflection;
using HarmonyLib;

namespace CompatibilityHelper;

internal static class FirstPersonSelfImpactGuard
{
    private static readonly string[] PlayerTypeNames =
        { "Il2CppScheduleOne.PlayerScripts.Player", "ScheduleOne.PlayerScripts.Player" };
    private static readonly string[] ImpactTypeNames =
        { "Il2CppScheduleOne.Combat.Impact", "ScheduleOne.Combat.Impact" };
    private static bool installAttempted;
    private static bool installed;
    private static bool enabled;
    private static bool warningLogged;
    private static Action<string>? logger;
    private static Action<string>? reportActivity;

    internal static bool IsInstalled => installed;
    internal static bool IsEnabled => enabled;

    internal static bool TryInstall(HarmonyLib.Harmony harmony, Action<string> warningLogger)
    {
        logger = warningLogger;
        if (installAttempted)
            return installed;

        installAttempted = true;
        try
        {
            Type playerType = OnFootBodyViewRuntime.FindGameType(PlayerTypeNames);
            Type impactType = OnFootBodyViewRuntime.FindGameType(ImpactTypeNames);
            MethodInfo[] candidates = playerType.GetMethods(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(method => method.Name == "SendImpact"
                    && method.ReturnType == typeof(void)
                    && method.GetParameters() is { Length: 1 } parameters
                    && parameters[0].ParameterType == impactType)
                .ToArray();
            if (candidates.Length != 1)
                throw new MissingMethodException(playerType.FullName, "SendImpact(Impact)");

            MethodInfo prefix = typeof(FirstPersonSelfImpactGuard).GetMethod(
                nameof(SendImpactPrefix), BindingFlags.Static | BindingFlags.NonPublic)!;
            harmony.Patch(candidates[0], prefix: new HarmonyMethod(prefix)
            {
                priority = Priority.First
            });
            installed = true;
            warningLogger("First-person body view installed a local self-impact guard.");
        }
        catch (Exception ex)
        {
            warningLogger($"First-person self-impact guard unavailable ({ex.GetType().Name}: {ex.Message}); no impact handling was changed.");
        }

        return installed;
    }

    internal static void Configure(bool bodyViewActive, Action<string>? activityReporter = null)
    {
        enabled = bodyViewActive;
        reportActivity = activityReporter;
    }

    private static bool SendImpactPrefix(object __instance, object __0)
    {
        if (!enabled)
            return true;

        reportActivity?.Invoke("S1CORE self-impact guard callback");
        try
        {
            if (OnFootBodyViewRuntime.Capture()?.Eligible != true)
                return true;

            Type playerType = OnFootBodyViewRuntime.FindGameType(PlayerTypeNames);
            object? localPlayer = OnFootBodyViewRuntime.ReadMember(playerType, null, "Local", isStatic: true);
            if (localPlayer == null || !ReadBoolean(__instance, "IsLocalPlayer")
                || OnFootBodyViewRuntime.GetInstanceId(__instance)
                    != OnFootBodyViewRuntime.GetInstanceId(localPlayer))
                return true;

            object? localNetworkObject = OnFootBodyViewRuntime.ReadMember(
                localPlayer.GetType(), localPlayer, "NetworkObject", isStatic: false);
            object? impactSource = OnFootBodyViewRuntime.ReadMember(
                __0.GetType(), __0, "ImpactSource", isStatic: false);
            if (localNetworkObject == null || impactSource == null)
                return true;

            bool suppress = FirstPersonSelfImpactGuardMath.ShouldSuppress(
                bodyViewActive: true,
                targetIsLocalPlayer: true,
                sourceIsLocalPlayer: OnFootBodyViewRuntime.GetInstanceId(impactSource)
                    == OnFootBodyViewRuntime.GetInstanceId(localNetworkObject));
            return !suppress;
        }
        catch (Exception ex)
        {
            if (!warningLogged)
            {
                warningLogged = true;
                logger?.Invoke($"First-person melee self-impact guard skipped an impact after a state check failed ({ex.GetType().Name}); impact was allowed.");
            }
            return true;
        }
        finally
        {
            reportActivity?.Invoke("outside S1CORE update");
        }
    }

    private static bool ReadBoolean(object instance, string name)
        => OnFootBodyViewRuntime.ReadMember(instance.GetType(), instance, name, isStatic: false) is true;
}
