using System.Reflection;
using System.Threading;
using HarmonyLib;

namespace CompatibilityHelper;

internal static class VehicleAwakeDiagnostics
{
    private static Action<string>? log;
    private static Func<bool>? isEnabled;
    private static int hasLogged;

    internal static bool TryInstall(HarmonyLib.Harmony harmony, Func<bool> enabled, Action<string> logger)
    {
        try
        {
            MethodBase? target = FindTarget();
            if (target == null)
            {
                logger("LandVehicle.Awake diagnostics unavailable: the game method was not found.");
                return false;
            }

            log = logger;
            isEnabled = enabled;
            hasLogged = 0;
            MethodInfo finalizer = typeof(VehicleAwakeDiagnostics).GetMethod(
                nameof(Finalizer), BindingFlags.NonPublic | BindingFlags.Static)!;
            harmony.Patch(target, finalizer: new HarmonyMethod(finalizer));
            logger($"LandVehicle.Awake diagnostic enabled for {target.DeclaringType?.FullName}.{target.Name}; exceptions will be logged and preserved.");
            return true;
        }
        catch (Exception ex)
        {
            log = null;
            isEnabled = null;
            logger($"LandVehicle.Awake diagnostics could not be installed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static MethodBase? FindTarget()
    {
        foreach (string typeName in new[]
        {
            "Il2CppScheduleOne.Vehicles.LandVehicle",
            "ScheduleOne.Vehicles.LandVehicle"
        })
        {
            Type? type = AccessTools.TypeByName(typeName);
            MethodInfo? method = type?.GetMethod("Awake",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, Type.EmptyTypes, null);
            if (method != null)
                return method;
        }

        return null;
    }

    private static Exception? Finalizer(Exception? __exception, object? __instance)
    {
        if (__exception == null || Volatile.Read(ref hasLogged) != 0)
            return __exception;

        try
        {
            if (isEnabled?.Invoke() == true && Interlocked.Exchange(ref hasLogged, 1) == 0)
                log?.Invoke($"LandVehicle.Awake threw {__exception.GetType().Name}: {__exception.Message}; instance: {VehicleAwakeDiagnosticFormatting.Describe(__instance)}. Original exception preserved.");
        }
        catch
        {
            Interlocked.Exchange(ref hasLogged, 1);
        }

        return __exception;
    }
}
