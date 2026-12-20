using MelonLoader;
using ModSettings;

[assembly: MelonInfo(typeof(CompatibilityHelper.CompatibilityHelperMod), "Compatibility Helper", "0.1.0", "Schedule-1-mods")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace CompatibilityHelper;

public sealed class CompatibilityHelperMod : MelonMod
{
    private const string ModName = "Compatibility Helper";
    private MelonPreferences_Entry<bool> capEnabled = null!;
    private MelonPreferences_Entry<int> frameRate = null!;
    private bool capApplied;
    private int previousCap;
    private int appliedCap;
    private Func<int>? getFrameRate;
    private Action<int>? setFrameRate;

    public override void OnInitializeMelon()
    {
        var preferences = MelonPreferences.CreateCategory("CompatibilityHelper");
        capEnabled = preferences.CreateEntry("EnableFrameRateCap", false);
        frameRate = preferences.CreateEntry("FrameRateCap", 60);

        try
        {
            var application = Type.GetType("UnityEngine.Application, UnityEngine.CoreModule", throwOnError: true)!;
            var targetFrameRate = application.GetProperty("targetFrameRate")
                ?? throw new MissingMemberException(application.FullName, "targetFrameRate");
            getFrameRate = (Func<int>)targetFrameRate.GetMethod!.CreateDelegate(typeof(Func<int>));
            setFrameRate = (Action<int>)targetFrameRate.SetMethod!.CreateDelegate(typeof(Action<int>));
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"FPS cap unavailable: could not access Unity's target frame rate: {ex.Message}");
        }

        Settings.toggle(ModName, "Enable FPS cap", capEnabled);
        Settings.slider(ModName, "FPS cap", frameRate, 30, 240);
        Settings.button(ModName, "Log overlapping Harmony patches", "Scan", LogOverlappingPatches);
    }

    public override void OnUpdate()
    {
        if (getFrameRate == null || setFrameRate == null)
            return;

        if (!capEnabled.Value)
        {
            RestoreCap();
            return;
        }

        int target = Math.Clamp(frameRate.Value, 30, 240);
        if (capApplied && target == appliedCap)
            return;

        if (!capApplied || getFrameRate() != appliedCap)
            previousCap = getFrameRate();

        setFrameRate(target);
        appliedCap = target;
        capApplied = true;
    }

    public override void OnDeinitializeMelon() => RestoreCap();

    private void RestoreCap()
    {
        if (!capApplied)
            return;

        if (getFrameRate != null && setFrameRate != null && getFrameRate() == appliedCap)
            setFrameRate(previousCap);
        capApplied = false;
    }

    private void LogOverlappingPatches()
    {
        int count = 0;
        foreach (var method in HarmonyLib.Harmony.GetAllPatchedMethods().ToArray())
        {
            var owners = HarmonyLib.Harmony.GetPatchInfo(method)?.Owners.Distinct().OrderBy(owner => owner).ToArray();
            if (owners == null || owners.Length < 2)
                continue;

            LoggerInstance.Msg($"Shared patch target: {method.DeclaringType?.FullName}.{method} | Harmony owners: {string.Join(", ", owners)}");
            count++;
        }

        LoggerInstance.Msg($"Harmony scan complete: {count} shared targets. Shared targets are not necessarily conflicts.");
    }
}
