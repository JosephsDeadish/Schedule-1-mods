using System.Reflection;
using HarmonyLib;

namespace CompatibilityHelper;

internal static class OnFootBodyViewVehicleHandoff
{
    private static Action<int?>? beforeVehicleEntry;
    private static bool patchInstalled;

    internal static bool TryInstall(HarmonyLib.Harmony harmony, Action<int?> callback, Action<string> logger)
    {
        beforeVehicleEntry = callback;
        if (patchInstalled)
            return true;

        try
        {
            Type playerType = OnFootBodyViewRuntime.FindGameType(
                "Il2CppScheduleOne.PlayerScripts.Player",
                "ScheduleOne.PlayerScripts.Player");
            MethodInfo[] candidates = playerType.GetMethods(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(method => method.Name == "EnterVehicle"
                    && method.ReturnType == typeof(void)
                    && method.GetParameters() is { Length: 2 } parameters
                    && parameters[0].ParameterType.Name == "LandVehicle"
                    && parameters[1].ParameterType.Name == "VehicleSeat")
                .ToArray();
            if (candidates.Length != 1)
                throw new MissingMethodException(playerType.FullName, "EnterVehicle(LandVehicle, VehicleSeat)");

            MethodInfo prefix = typeof(OnFootBodyViewVehicleHandoff).GetMethod(
                nameof(VehicleEntryPrefix), BindingFlags.Static | BindingFlags.NonPublic)!;
            harmony.Patch(candidates[0], prefix: new HarmonyMethod(prefix)
            {
                priority = Priority.First
            });
            patchInstalled = true;
            logger("On-foot body view installed a pre-vehicle handoff; vehicle-owned body/head state is left to the game and other mods.");
            return true;
        }
        catch (Exception ex)
        {
            beforeVehicleEntry = null;
            logger($"On-foot body view unavailable because its vehicle handoff could not be installed ({ex.GetType().Name}: {ex.Message}).");
            return false;
        }
    }

    internal static void Clear() => beforeVehicleEntry = null;

    private static void VehicleEntryPrefix(object __instance)
    {
        Action<int?>? callback = beforeVehicleEntry;
        if (callback == null)
            return;

        try
        {
            Type playerType = OnFootBodyViewRuntime.FindGameType(
                "Il2CppScheduleOne.PlayerScripts.Player",
                "ScheduleOne.PlayerScripts.Player");
            object? localPlayer = OnFootBodyViewRuntime.ReadMember(
                playerType, null, "Local", isStatic: true);
            if (localPlayer == null)
            {
                callback(null);
                return;
            }

            int instanceId = OnFootBodyViewRuntime.GetInstanceId(__instance);
            if (instanceId == OnFootBodyViewRuntime.GetInstanceId(localPlayer))
                callback(instanceId);
        }
        catch
        {
            callback(null);
        }
    }
}
