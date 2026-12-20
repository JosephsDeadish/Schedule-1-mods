using HarmonyLib;
using MelonLoader;
using ModSettings;
using UnityEngine;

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

    public override void OnInitializeMelon()
    {
        var preferences = MelonPreferences.CreateCategory("CompatibilityHelper");
        capEnabled = preferences.CreateEntry("EnableFrameRateCap", false);
        frameRate = preferences.CreateEntry("FrameRateCap", 60);

        Settings.toggle(ModName, "Enable FPS cap", capEnabled);
        Settings.slider(ModName, "FPS cap", frameRate, 30, 240);
        Settings.button(ModName, "Log overlapping Harmony patches", "Scan", LogOverlappingPatches);
    }

    public override void OnUpdate()
    {
        if (!capEnabled.Value)
        {
            RestoreCap();
            return;
        }

        int target = Math.Clamp(frameRate.Value, 30, 240);
        if (capApplied && target == appliedCap)
            return;

        if (!capApplied || Application.targetFrameRate != appliedCap)
            previousCap = Application.targetFrameRate;

        Application.targetFrameRate = target;
        appliedCap = target;
        capApplied = true;
    }

    public override void OnDeinitializeMelon() => RestoreCap();

    private void RestoreCap()
    {
        if (!capApplied)
            return;

        if (Application.targetFrameRate == appliedCap)
            Application.targetFrameRate = previousCap;
        capApplied = false;
    }

    private void LogOverlappingPatches()
    {
        int count = 0;
        foreach (var method in Harmony.GetAllPatchedMethods().ToArray())
        {
            var owners = Harmony.GetPatchInfo(method)?.Owners.Distinct().OrderBy(owner => owner).ToArray();
            if (owners == null || owners.Length < 2)
                continue;

            LoggerInstance.Msg($"Shared patch target: {method.DeclaringType?.FullName}.{method} | Harmony owners: {string.Join(", ", owners)}");
            count++;
        }

        LoggerInstance.Msg($"Harmony scan complete: {count} shared targets. Shared targets are not necessarily conflicts.");
    }
}
