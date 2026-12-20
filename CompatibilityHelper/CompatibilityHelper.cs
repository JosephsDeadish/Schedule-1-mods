using MelonLoader;
using ModSettings;

[assembly: MelonInfo(typeof(CompatibilityHelper.CompatibilityHelperMod), "S1CORE", "0.2.0", "Schedule-1-mods")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace CompatibilityHelper;

public sealed class CompatibilityHelperMod : MelonMod
{
    private const string ModName = "S1CORE";
    private MelonPreferences_Entry<bool> capEnabled = null!;
    private MelonPreferences_Entry<int> frameRate = null!;
    private MelonPreferences_Entry<bool> monitorFrameSpikes = null!;
    private MelonPreferences_Entry<int> frameSpikeThreshold = null!;
    private MelonPreferences_Entry<bool>? monitorSceneInitialization;
    private bool capApplied;
    private int previousCap;
    private int appliedCap;
    private Func<int>? getFrameRate;
    private Action<int>? setFrameRate;
    private Func<float>? getFrameTime;
    private long monitoredFrames;
    private long frameSpikes;
    private double totalFrameTimeMs;
    private float maxFrameTimeMs;
    private bool wasMonitoring;
    private int sampledThreshold;
    private readonly List<PendingScene> pendingScenes = new();

    public override void OnInitializeMelon()
    {
        var preferences = MelonPreferences.CreateCategory("CompatibilityHelper");
        capEnabled = preferences.CreateEntry("EnableFrameRateCap", false);
        frameRate = preferences.CreateEntry("FrameRateCap", 60);
        monitorFrameSpikes = preferences.CreateEntry("MonitorFrameSpikes", false);
        frameSpikeThreshold = preferences.CreateEntry("FrameSpikeThresholdMs", 100);
        monitorSceneInitialization = preferences.CreateEntry("MonitorSceneInitialization", false);

        try
        {
            var application = Type.GetType("UnityEngine.Application, UnityEngine.CoreModule", throwOnError: true)!;
            var targetFrameRate = application.GetProperty("targetFrameRate")
                ?? throw new MissingMemberException(application.FullName, "targetFrameRate");
            getFrameRate = (Func<int>)targetFrameRate.GetMethod!.CreateDelegate(typeof(Func<int>));
            setFrameRate = (Action<int>)targetFrameRate.SetMethod!.CreateDelegate(typeof(Action<int>));

            var time = Type.GetType("UnityEngine.Time, UnityEngine.CoreModule", throwOnError: true)!;
            var unscaledDeltaTime = time.GetProperty("unscaledDeltaTime")
                ?? throw new MissingMemberException(time.FullName, "unscaledDeltaTime");
            getFrameTime = (Func<float>)unscaledDeltaTime.GetMethod!.CreateDelegate(typeof(Func<float>));
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"Unity frame diagnostics unavailable: {ex.Message}");
        }

        Settings.toggle(ModName, "Enable FPS cap", capEnabled);
        Settings.slider(ModName, "FPS cap", frameRate, 30, 240);
        Settings.toggle(ModName, "Monitor frame spikes", monitorFrameSpikes);
        Settings.slider(ModName, "Frame spike threshold (ms)", frameSpikeThreshold, 16, 1000);
        Settings.toggle(ModName, "Log scene init intervals", monitorSceneInitialization);
        Settings.button(ModName, "Log performance summary", "Report", LogPerformanceSummary);
        Settings.button(ModName, "Log loaded mods and plugins", "Report", LogLoadedMelons);
        Settings.button(ModName, "Log overlapping Harmony patches", "Scan", LogOverlappingPatches);
    }

    public override void OnUpdate()
    {
        if (getFrameRate != null && setFrameRate != null)
        {
            if (!capEnabled.Value)
            {
                RestoreCap();
            }
            else
            {
                int target = Math.Clamp(frameRate.Value, 30, 240);
                if (!capApplied || target != appliedCap)
                {
                    if (!capApplied || getFrameRate() != appliedCap)
                        previousCap = getFrameRate();

                    setFrameRate(target);
                    appliedCap = target;
                    capApplied = true;
                }
            }
        }

        if (!monitorFrameSpikes.Value || getFrameTime == null)
        {
            if (wasMonitoring)
                ResetPerformanceSummary();
            wasMonitoring = false;
            return;
        }

        int threshold = Math.Clamp(frameSpikeThreshold.Value, 16, 1000);
        if (!wasMonitoring || threshold != sampledThreshold)
        {
            ResetPerformanceSummary();
            sampledThreshold = threshold;
            wasMonitoring = true;
        }

        try
        {
            float frameTimeMs = getFrameTime() * 1000f;
            if (!float.IsFinite(frameTimeMs) || frameTimeMs < 0f)
                return;

            monitoredFrames++;
            totalFrameTimeMs += frameTimeMs;
            maxFrameTimeMs = Math.Max(maxFrameTimeMs, frameTimeMs);
            if (frameTimeMs >= threshold)
                frameSpikes++;
        }
        catch (Exception ex)
        {
            monitorFrameSpikes.Value = false;
            LoggerInstance.Warning($"Frame spike monitoring stopped after a Unity timing error: {ex.Message}");
        }
    }

    public override void OnDeinitializeMelon() => RestoreCap();

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        if (monitorSceneInitialization?.Value != true)
        {
            pendingScenes.Clear();
            return;
        }

        if (pendingScenes.Count == 32)
            pendingScenes.RemoveAt(0);

        pendingScenes.Add(new PendingScene(buildIndex, sceneName, System.Diagnostics.Stopwatch.GetTimestamp()));
    }

    public override void OnSceneWasInitialized(int buildIndex, string sceneName)
    {
        if (monitorSceneInitialization?.Value != true)
        {
            pendingScenes.Clear();
            return;
        }

        int pendingIndex = pendingScenes.FindIndex(scene =>
            scene.BuildIndex == buildIndex
            && string.Equals(scene.SceneName, sceneName, StringComparison.Ordinal));
        if (pendingIndex < 0)
            return;

        PendingScene pendingScene = pendingScenes[pendingIndex];
        pendingScenes.RemoveAt(pendingIndex);
        double elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - pendingScene.LoadedAt)
            * 1000d / System.Diagnostics.Stopwatch.Frequency;
        LoggerInstance.Msg($"Scene initialization interval: {sceneName} (build {buildIndex}), {elapsedMs:F1} ms between MelonLoader scene-loaded and scene-initialized callbacks.");
    }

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
        var ownersToMelons = MelonBase.RegisteredMelons
            .Where(melon => melon.HarmonyInstance != null)
            .GroupBy(melon => melon.HarmonyInstance.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key,
                group => string.Join(", ", group.Select(melon => $"{melon.Info.Name} {melon.Info.Version}")),
                StringComparer.Ordinal);
        int count = 0;
        foreach (var method in HarmonyLib.Harmony.GetAllPatchedMethods().ToArray())
        {
            var patches = HarmonyLib.Harmony.GetPatchInfo(method);
            if (patches == null || patches.Owners.Count < 2)
                continue;

            LoggerInstance.Msg($"Shared patch target: {method.DeclaringType?.FullName}.{method}");
            LogPatchOwners("prefix", patches.Prefixes, ownersToMelons);
            LogPatchOwners("postfix", patches.Postfixes, ownersToMelons);
            LogPatchOwners("transpiler", patches.Transpilers, ownersToMelons);
            LogPatchOwners("finalizer", patches.Finalizers, ownersToMelons);
            count++;
        }

        LoggerInstance.Msg($"Harmony scan complete: {count} shared targets. Shared targets are not necessarily conflicts.");
    }

    private void LogPatchOwners(string category, IEnumerable<HarmonyLib.Patch> patches, IReadOnlyDictionary<string, string> ownersToMelons)
    {
        foreach (var group in patches.GroupBy(patch => patch.owner).OrderBy(group => group.Key))
        {
            var names = group.Select(patch => patch.PatchMethod.DeclaringType?.FullName + "." + patch.PatchMethod.Name);
            string owner = ownersToMelons.TryGetValue(group.Key, out string? melonNames)
                ? $"{group.Key} (loader Harmony ID: {melonNames})"
                : group.Key;
            LoggerInstance.Msg($"  {category} | {owner}: {string.Join(", ", names)}");
        }
    }

    private void LogLoadedMelons()
    {
        var melons = MelonBase.RegisteredMelons.OrderBy(melon => melon.Info.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        LoggerInstance.Msg($"Loaded MelonLoader mods and plugins: {melons.Length}. This list excludes mods that failed to load.");
        foreach (var melon in melons)
        {
            string harmonyId = melon.HarmonyInstance?.Id ?? "(not available)";
            LoggerInstance.Msg($"  {melon.MelonTypeName}: {melon.Info.Name} {melon.Info.Version} by {melon.Info.Author} | Loader Harmony ID: {harmonyId}");
        }
    }

    private void LogPerformanceSummary()
    {
        if (getFrameTime == null)
        {
            LoggerInstance.Warning("Performance summary unavailable: Unity frame timing could not be accessed.");
            return;
        }

        if (monitoredFrames == 0)
        {
            LoggerInstance.Msg("Performance summary has no samples. Enable frame spike monitoring and play for a while first.");
            return;
        }

        double averageMs = totalFrameTimeMs / monitoredFrames;
        double averageFps = averageMs > 0 ? 1000d / averageMs : 0d;
        LoggerInstance.Msg($"Performance summary: {monitoredFrames} frames, {frameSpikes} at or above {sampledThreshold} ms, average {averageMs:F1} ms ({averageFps:F1} FPS), longest {maxFrameTimeMs:F1} ms.");
        ResetPerformanceSummary();
    }

    private void ResetPerformanceSummary()
    {
        monitoredFrames = 0;
        frameSpikes = 0;
        totalFrameTimeMs = 0;
        maxFrameTimeMs = 0;
    }

    private readonly record struct PendingScene(int BuildIndex, string SceneName, long LoadedAt);
}
