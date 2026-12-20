using MelonLoader;
using System.Runtime.CompilerServices;

[assembly: MelonInfo(typeof(CompatibilityHelper.CompatibilityHelperMod), "S1CORE", "0.2.0", "Schedule-1-mods")]
[assembly: MelonGame("TVGS", "Schedule I")]
[assembly: MelonOptionalDependencies("ModSettings", "ModManager&PhoneApp")]

namespace CompatibilityHelper;

public sealed class CompatibilityHelperMod : MelonMod
{
    private const string ModName = "S1CORE";
    private const string PreferenceCategoryName = "S1CORE";
    private const string LegacyPreferenceCategoryName = "CompatibilityHelper";
    private MelonPreferences_Entry<bool> capEnabled = null!;
    private MelonPreferences_Entry<int> frameRate = null!;
    private MelonPreferences_Entry<bool> monitorFrameSpikes = null!;
    private MelonPreferences_Entry<int> frameSpikeThreshold = null!;
    private MelonPreferences_Entry<bool> monitorSceneInitialization = null!;
    private MelonPreferences_Entry<bool> controllerPhoneScrolling = null!;
    private MelonPreferences_Entry<bool> diagnoseVehicleAwake = null!;
    private MelonPreferences_Entry<bool> startInFirstPerson = null!;
    private bool runtimeInitialized;
    private bool vehicleDiagnosticAttempted;
    private bool frameTimeWarningLogged;
    private bool frameRateWarningLogged;
    private bool controllerWarningLogged;
    private bool firstPersonWarningLogged;
    private bool? lastFirstPersonRequested;
    private float firstPersonRetryTimer;
    private bool? lastLoggedCapEnabled;
    private int lastLoggedFrameRate;
    private Func<int>? getFrameRate;
    private Action<int>? setFrameRate;
    private FrameRateCapController? frameRateCap;
    private OptionalPreferenceBridge? firstPersonBridge;
    private Func<float>? getFrameTime;
    private readonly FrameStatistics frameStatistics = new();
    private int[] collectionBaseline = new int[3];
    private bool wasMonitoring;
    private int sampledThreshold;
    private readonly List<PendingScene> pendingScenes = new();
    private ControllerPhoneScroller? phoneScroller;

    public override void OnInitializeMelon()
    {
        var legacyPreferences = MelonPreferences.CreateCategory(
            LegacyPreferenceCategoryName, "Compatibility Helper (legacy)", true, false);
        var preferences = MelonPreferences.CreateCategory(PreferenceCategoryName, ModName);
        bool hasFirstPersonPreference = preferences.GetEntry<bool>("StartVehiclesInFirstPerson") != null;
        bool initialFirstPersonValue = FindChassisFirstPersonPreference()?.Value ?? false;
        capEnabled = CreatePreference(preferences, legacyPreferences, "EnableFrameRateCap", false,
            "Enable FPS cap", "Request the configured frame rate while enabled; may conflict with other frame-rate mods.");
        frameRate = CreatePreference(preferences, legacyPreferences, "FrameRateCap", 60,
            "FPS cap", "Target frame rate when the FPS cap is enabled.");
        monitorFrameSpikes = CreatePreference(preferences, legacyPreferences, "MonitorFrameSpikes", false,
            "Monitor frame spikes", "Collect frame-interval statistics while enabled.");
        frameSpikeThreshold = CreatePreference(preferences, legacyPreferences, "FrameSpikeThresholdMs", 100,
            "Frame spike threshold (ms)", "Count frame intervals at or above this threshold.");
        monitorSceneInitialization = CreatePreference(preferences, legacyPreferences, "MonitorSceneInitialization", false,
            "Log scene init intervals", "Log time between MelonLoader scene callbacks.");
        controllerPhoneScrolling = CreatePreference(preferences, legacyPreferences, "ControllerPhoneScrolling", true,
            "Controller phone scrolling", "Scroll the selected phone list with a connected gamepad's D-pad or left stick.");
        diagnoseVehicleAwake = CreatePreference(preferences, legacyPreferences, "DiagnoseVehicleAwake", false,
            "Diagnose LandVehicle.Awake errors", "Log the first vehicle Awake exception and instance name without suppressing it.");
        startInFirstPerson = preferences.CreateEntry("StartVehiclesInFirstPerson", initialFirstPersonValue,
            "Start vehicles in first person", "Mirrors Chassis's StartInFirstPerson preference when Chassis is installed.");
        firstPersonBridge = new OptionalPreferenceBridge(
            () => FindChassisFirstPersonPreference()?.Value,
            value =>
            {
                MelonPreferences_Entry<bool>? entry = FindChassisFirstPersonPreference();
                if (entry != null)
                    entry.Value = value;
            },
            hasFirstPersonPreference,
            startInFirstPerson.Value);
        runtimeInitialized = true;
        phoneScroller = new ControllerPhoneScroller(message => LoggerInstance.Warning(message));
        TryEnableVehicleDiagnostics();

        try
        {
            var application = Type.GetType("UnityEngine.Application, UnityEngine.CoreModule", throwOnError: true)!;
            var targetFrameRate = application.GetProperty("targetFrameRate")
                ?? throw new MissingMemberException(application.FullName, "targetFrameRate");
            getFrameRate = (Func<int>)targetFrameRate.GetMethod!.CreateDelegate(typeof(Func<int>));
            setFrameRate = (Action<int>)targetFrameRate.SetMethod!.CreateDelegate(typeof(Action<int>));
            frameRateCap = new FrameRateCapController(getFrameRate, setFrameRate);
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"Unity frame-rate cap unavailable: {ex.Message}");
        }
        try
        {
            var time = Type.GetType("UnityEngine.Time, UnityEngine.CoreModule", throwOnError: true)!;
            var unscaledDeltaTime = time.GetProperty("unscaledDeltaTime")
                ?? throw new MissingMemberException(time.FullName, "unscaledDeltaTime");
            getFrameTime = (Func<float>)unscaledDeltaTime.GetMethod!.CreateDelegate(typeof(Func<float>));
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"Unity frame timing unavailable: {ex.Message}");
        }

        try
        {
            OptionalFeature.TryRun(RegisterSettingsMenu, ReportSettingsUnavailable);
        }
        catch (Exception ex)
        {
            ReportSettingsUnavailable(ex);
        }
    }

    private static MelonPreferences_Entry<T> CreatePreference<T>(
        MelonPreferences_Category preferences,
        MelonPreferences_Category legacyPreferences,
        string identifier,
        T defaultValue,
        string displayName,
        string description)
        where T : struct
    {
        T? legacyValue = legacyPreferences.GetEntry<T>(identifier)?.Value;
        return preferences.CreateEntry(identifier,
            PreferenceMigration.GetInitialValue(legacyValue, defaultValue), displayName, description);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RegisterSettingsMenu()
    {
        SettingsMenuIntegration.Toggle(ModName, "Enable FPS cap", capEnabled);
        SettingsMenuIntegration.Slider(ModName, "FPS cap", frameRate, 30, 240);
        SettingsMenuIntegration.Toggle(ModName, "Monitor frame spikes", monitorFrameSpikes);
        SettingsMenuIntegration.Slider(ModName, "Frame spike threshold (ms)", frameSpikeThreshold, 16, 1000);
        SettingsMenuIntegration.Toggle(ModName, "Log scene init intervals", monitorSceneInitialization);
        SettingsMenuIntegration.Toggle(ModName, "Controller phone scrolling", controllerPhoneScrolling);
        SettingsMenuIntegration.Toggle(ModName, "Diagnose LandVehicle.Awake errors", diagnoseVehicleAwake);
        SettingsMenuIntegration.Toggle(ModName, "Start vehicles in first person", startInFirstPerson);
        SettingsMenuIntegration.Button(ModName, "Log performance summary", "Report", LogPerformanceSummary);
        SettingsMenuIntegration.Button(ModName, "Log loaded mods and plugins", "Report", LogLoadedMelons);
        SettingsMenuIntegration.Button(ModName, "Log overlapping Harmony patches", "Scan", LogOverlappingPatches);
        SettingsMenuIntegration.Button(ModName, "Log duplicate Harmony patches", "Scan", LogDuplicatePatches);
        SettingsMenuIntegration.Button(ModName, "Log all Harmony patches", "Snapshot", LogPatchSnapshot);
    }

    private void ReportSettingsUnavailable(Exception ex)
    {
        LoggerInstance.Msg($"Optional ModSettings menu was not registered; S1CORE preferences and diagnostics remain active. ({ex.GetType().Name}: {ex.Message})");
    }

    public override void OnUpdate()
    {
        if (!runtimeInitialized)
            return;

        TryEnableVehicleDiagnostics();
        float deltaTime = GetFrameTimeSafely();
        try
        {
            phoneScroller?.Tick(controllerPhoneScrolling.Value, deltaTime);
        }
        catch (Exception ex)
        {
            if (!controllerWarningLogged)
            {
                controllerWarningLogged = true;
                LoggerInstance.Warning($"Controller phone scrolling stopped after an update error: {ex.GetType().Name}: {ex.Message}");
            }
        }

        bool firstPersonRequested = startInFirstPerson.Value;
        firstPersonRetryTimer -= Math.Clamp(deltaTime, 0, 0.1f);
        if (firstPersonBridge != null
            && (lastFirstPersonRequested != firstPersonRequested || firstPersonRetryTimer <= 0))
        {
            firstPersonRetryTimer = 2f;
            lastFirstPersonRequested = firstPersonRequested;
            try
            {
                bool? initialValue = firstPersonBridge.Synchronize(firstPersonRequested);
                if (initialValue.HasValue)
                    startInFirstPerson.Value = initialValue.Value;
            }
            catch (Exception ex)
            {
                firstPersonBridge = null;
                if (!firstPersonWarningLogged)
                {
                    firstPersonWarningLogged = true;
                    LoggerInstance.Warning($"Chassis first-person preference integration unavailable: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        bool capIsEnabled = capEnabled.Value;
        int targetFrameRate = Math.Clamp(frameRate.Value, 30, 240);
        try
        {
            frameRateCap?.Update(capIsEnabled, targetFrameRate);
        }
        catch (Exception ex)
        {
            frameRateCap = null;
            if (!frameRateWarningLogged)
            {
                frameRateWarningLogged = true;
                LoggerInstance.Warning($"FPS cap disabled after a Unity frame-rate error: {ex.GetType().Name}: {ex.Message}");
            }
        }
        if (frameRateCap != null
            && (lastLoggedCapEnabled != capIsEnabled
                || capIsEnabled && lastLoggedFrameRate != targetFrameRate))
        {
            LoggerInstance.Msg(capIsEnabled
                ? $"FPS cap requested: {targetFrameRate} FPS via Unity Application.targetFrameRate."
                : "FPS cap disabled.");
            lastLoggedCapEnabled = capIsEnabled;
            lastLoggedFrameRate = targetFrameRate;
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
            frameStatistics.Add(deltaTime * 1000d, threshold);
        }
        catch (Exception ex)
        {
            monitorFrameSpikes.Value = false;
            getFrameTime = null;
            LoggerInstance.Warning($"Frame spike monitoring stopped after a Unity timing error: {ex.Message}");
        }
    }

    private float GetFrameTimeSafely()
    {
        if (getFrameTime == null)
            return 1f / 60f;

        try
        {
            return getFrameTime();
        }
        catch (Exception ex)
        {
            getFrameTime = null;
            monitorFrameSpikes.Value = false;
            if (!frameTimeWarningLogged)
            {
                frameTimeWarningLogged = true;
                LoggerInstance.Warning($"Unity frame timing disabled after an update error: {ex.GetType().Name}: {ex.Message}");
            }
            return 1f / 60f;
        }
    }

    private static MelonPreferences_Entry<bool>? FindChassisFirstPersonPreference()
        => MelonPreferences.Categories
            .FirstOrDefault(category => string.Equals(category.Identifier, "Chassis", StringComparison.Ordinal))
            ?.GetEntry<bool>("StartInFirstPerson");

    private void TryEnableVehicleDiagnostics()
    {
        if (vehicleDiagnosticAttempted || diagnoseVehicleAwake?.Value != true)
            return;

        vehicleDiagnosticAttempted = true;
        VehicleAwakeDiagnostics.TryInstall(HarmonyInstance,
            () => diagnoseVehicleAwake.Value,
            message => LoggerInstance.Msg(message));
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

    private void RestoreCap() => frameRateCap?.Restore();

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

    private void LogDuplicatePatches()
    {
        int duplicates = 0;
        foreach (var method in HarmonyLib.Harmony.GetAllPatchedMethods().ToArray())
        {
            var patches = HarmonyLib.Harmony.GetPatchInfo(method);
            if (patches == null)
                continue;

            duplicates += LogDuplicates(method, "prefix", patches.Prefixes);
            duplicates += LogDuplicates(method, "postfix", patches.Postfixes);
            duplicates += LogDuplicates(method, "transpiler", patches.Transpilers);
            duplicates += LogDuplicates(method, "finalizer", patches.Finalizers);
        }

        LoggerInstance.Msg($"Duplicate Harmony scan complete: {duplicates} repeated registrations. Repeats may be intentional; no patches were changed.");
    }

    private void LogPatchSnapshot()
    {
        LoggerInstance.Msg("Harmony patch snapshot: current registrations only; a listed patch is not necessarily faulty. No patches are changed.");
        int targets = 0;
        int errors = 0;
        try
        {
            foreach (var target in HarmonyLib.Harmony.GetAllPatchedMethods().ToArray())
            {
                try
                {
                    var patches = HarmonyLib.Harmony.GetPatchInfo(target);
                    if (patches == null)
                        continue;

                    targets++;
                    LoggerInstance.Msg($"  Target: {target.DeclaringType?.FullName}.{target} | assembly: {target.DeclaringType?.Assembly.GetName().Name ?? "(unknown)"}");
                    LogSnapshotPatches("prefix", patches.Prefixes);
                    LogSnapshotPatches("postfix", patches.Postfixes);
                    LogSnapshotPatches("transpiler", patches.Transpilers);
                    LogSnapshotPatches("finalizer", patches.Finalizers);
                    LogSnapshotPatches("IL manipulator", patches.ILManipulators);
                }
                catch (Exception ex)
                {
                    errors++;
                    LoggerInstance.Warning($"Could not inspect a Harmony target: {ex.GetType().Name}: {ex.Message}");
                }
            }
            LoggerInstance.Msg($"Harmony patch snapshot complete: {targets} targets, {errors} inspection errors. Registrations may change during capture; non-Harmony detours are not included.");
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"Harmony patch snapshot incomplete: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void LogSnapshotPatches(string category, IEnumerable<HarmonyLib.Patch> patches)
    {
        foreach (var patch in patches)
        {
            var method = patch.PatchMethod;
            LoggerInstance.Msg(PatchSnapshotFormatting.Format(category, patch.owner, method, patch.priority, patch.index, patch.before, patch.after));
        }
    }

    private int LogDuplicates(System.Reflection.MethodBase target, string category, IEnumerable<HarmonyLib.Patch> patches)
    {
        int duplicates = 0;
        foreach (var group in patches.GroupBy(patch => (patch.owner, patch.PatchMethod)).Where(group => group.Count() > 1))
        {
            LoggerInstance.Msg($"Possible duplicate {category}: target {target.DeclaringType?.FullName}.{target} | owner {group.Key.owner} | patch {group.Key.PatchMethod} | registrations {group.Count()}");
            duplicates++;
        }
        return duplicates;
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

        if (frameStatistics.Count == 0)
        {
            LoggerInstance.Msg("Performance summary has no samples. Enable frame spike monitoring and play for a while first.");
            return;
        }

        double averageMs = frameStatistics.TotalMilliseconds / frameStatistics.Count;
        double averageFps = averageMs > 0 ? 1000d / averageMs : 0d;
        LoggerInstance.Msg($"Performance summary: {frameStatistics.Count} frames, {frameStatistics.Spikes} at or above {sampledThreshold} ms, average {averageMs:F1} ms ({averageFps:F1} FPS), longest {frameStatistics.MaxMilliseconds:F1} ms.");
        var (lowOne, lowTenth) = frameStatistics.LowFpsSummary();
        LoggerInstance.Msg($"Recent frame window: {frameStatistics.RecentCount} frames; 1% low FPS: {FormatLow(lowOne)}; 0.1% low FPS: {FormatLow(lowTenth)}.");
        LoggerInstance.Msg($"Managed GC collections during monitoring: gen0 {GC.CollectionCount(0) - collectionBaseline[0]}, gen1 {GC.CollectionCount(1) - collectionBaseline[1]}, gen2 {GC.CollectionCount(2) - collectionBaseline[2]}; managed heap estimate: {GC.GetTotalMemory(false) / (1024d * 1024d):F1} MiB. These are process-wide, not per-mod or pause timings.");
        ResetPerformanceSummary();
    }

    private static string FormatLow(double? value) => value.HasValue ? value.Value.ToString("F1") : "insufficient samples";

    private void ResetPerformanceSummary()
    {
        frameStatistics.Reset();
        for (int generation = 0; generation < collectionBaseline.Length; generation++)
            collectionBaseline[generation] = GC.CollectionCount(generation);
    }

    private readonly record struct PendingScene(int BuildIndex, string SceneName, long LoadedAt);
}
