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
    private MelonPreferences_Entry<bool> disableVSyncForCap = null!;
    private MelonPreferences_Entry<bool> monitorFrameSpikes = null!;
    private MelonPreferences_Entry<bool> profileOnUpdate = null!;
    private MelonPreferences_Entry<bool> monitorManagedMemory = null!;
    private MelonPreferences_Entry<int> frameSpikeThreshold = null!;
    private MelonPreferences_Entry<bool> monitorSceneInitialization = null!;
    private MelonPreferences_Entry<bool> controllerPhoneScrolling = null!;
    private MelonPreferences_Entry<bool> diagnoseVehicleAwake = null!;
    private MelonPreferences_Entry<bool> onFootFirstPersonBodyView = null!;
    private MelonPreferences_Entry<bool> detectMainThreadStalls = null!;
    private MelonPreferences_Entry<int> mainThreadStallThresholdMs = null!;
    private bool runtimeInitialized;
    private bool vehicleDiagnosticAttempted;
    private bool frameTimeWarningLogged;
    private bool frameRateWarningLogged;
    private bool controllerWarningLogged;
    private bool stallWatchdogWarningLogged;
    private bool capYieldLogged;
    private bool vSyncYieldLogged;
    private bool? lastLoggedCapEnabled;
    private int lastLoggedFrameRate;
    private Func<int>? getFrameRate;
    private Action<int>? setFrameRate;
    private FrameRateCapController? frameRateCap;
    private VSyncOverride? vSyncOverride;
    private Func<float>? getFrameTime;
    private readonly FrameStatistics frameStatistics = new();
    private readonly OnUpdateProfiler onUpdateProfiler = new();
    private readonly ManagedMemoryDiagnostics managedMemoryDiagnostics = new();
    private int[] collectionBaseline = new int[3];
    private bool wasMonitoring;
    private int sampledThreshold;
    private long reportedDroppedStallRecords;
    private readonly List<PendingScene> pendingScenes = new();
    private ControllerPhoneScroller? phoneScroller;
    private OnFootBodyViewController? onFootBodyView;
    private MainThreadStallWatchdog? mainThreadStallWatchdog;
    private Action<int?>? beforeVehicleEntry;
    private Action<string>? onFootHandoffLogger;

    public override void OnInitializeMelon()
    {
        var legacyPreferences = MelonPreferences.CreateCategory(
            LegacyPreferenceCategoryName, "Compatibility Helper (legacy)", true, false);
        var preferences = MelonPreferences.CreateCategory(PreferenceCategoryName, ModName);
        capEnabled = CreatePreference(preferences, legacyPreferences, "EnableFrameRateCap", false,
            "Enable FPS cap", "Request the configured frame rate while enabled; may conflict with other frame-rate mods.");
        frameRate = CreatePreference(preferences, legacyPreferences, "FrameRateCap", 60,
            "FPS cap", "Target frame rate when the FPS cap is enabled.");
        disableVSyncForCap = CreatePreference(preferences, legacyPreferences, "DisableVSyncForFrameRateCap", false,
            "Disable VSync while FPS cap is enabled", "Allow the FPS cap to control frame rate by temporarily disabling Unity VSync.");
        monitorFrameSpikes = CreatePreference(preferences, legacyPreferences, "MonitorFrameSpikes", false,
            "Monitor frame spikes", "Collect frame-interval statistics while enabled.");
        profileOnUpdate = CreatePreference(preferences, legacyPreferences, "ProfileOnUpdate", false,
            "Profile S1CORE OnUpdate", "Measure elapsed time spent in S1CORE's own OnUpdate.");
        monitorManagedMemory = CreatePreference(preferences, legacyPreferences, "MonitorManagedMemory", false,
            "Monitor managed .NET memory", "Capture .NET GC and process memory at enable and performance reports; excludes Unity IL2CPP GC.");
        frameSpikeThreshold = CreatePreference(preferences, legacyPreferences, "FrameSpikeThresholdMs", 100,
            "Frame spike threshold (ms)", "Count frame intervals at or above this threshold.");
        monitorSceneInitialization = CreatePreference(preferences, legacyPreferences, "MonitorSceneInitialization", false,
            "Log scene init intervals", "Log time between MelonLoader scene callbacks.");
        controllerPhoneScrolling = CreatePreference(preferences, legacyPreferences, "ControllerPhoneScrolling", true,
            "Controller phone scrolling", "Scroll the selected phone list with a connected gamepad's D-pad or left stick.");
        diagnoseVehicleAwake = CreatePreference(preferences, legacyPreferences, "DiagnoseVehicleAwake", false,
            "Diagnose LandVehicle.Awake errors", "Log the first vehicle Awake exception and instance name without suppressing it.");
        onFootFirstPersonBodyView = CreatePreference(preferences, legacyPreferences, "OnFootFirstPersonBodyView", false,
            "On-foot first-person body view (experimental)",
            "Show the local avatar body and hide its head only on foot in the default camera mode. Off by default; restores only state it still owns.");
        detectMainThreadStalls = CreatePreference(preferences, legacyPreferences, "DetectMainThreadStalls", false,
            "Detect main-thread stalls", "Use a lightweight managed watchdog to detect missed Unity Update heartbeats. Reports are logged after the main thread resumes.");
        mainThreadStallThresholdMs = CreatePreference(preferences, legacyPreferences, "MainThreadStallThresholdMs", 500,
            "Main-thread stall threshold (ms)", "Minimum delay without an S1CORE Update heartbeat before the watchdog records a stall.");
        runtimeInitialized = true;
        phoneScroller = new ControllerPhoneScroller(message => LoggerInstance.Warning(message));
        onFootBodyView = new OnFootBodyViewController(OnFootBodyViewRuntime.Capture,
            message => LoggerInstance.Warning(message));
        beforeVehicleEntry = playerKey => onFootBodyView?.BeforeVehicleEntry(playerKey);
        onFootHandoffLogger = message => LoggerInstance.Warning(message);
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
            var qualitySettings = Type.GetType("UnityEngine.QualitySettings, UnityEngine.CoreModule", throwOnError: true)!;
            var vSyncCount = qualitySettings.GetProperty("vSyncCount")
                ?? throw new MissingMemberException(qualitySettings.FullName, "vSyncCount");
            var getVSyncCount = (Func<int>)vSyncCount.GetMethod!.CreateDelegate(typeof(Func<int>));
            var setVSyncCount = (Action<int>)vSyncCount.SetMethod!.CreateDelegate(typeof(Action<int>));
            vSyncOverride = new VSyncOverride(getVSyncCount, setVSyncCount);
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"Unity VSync override unavailable: {ex.Message}");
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
        SettingsMenuIntegration.Toggle(ModName, "Disable VSync while FPS cap is enabled", disableVSyncForCap);
        SettingsMenuIntegration.Toggle(ModName, "Monitor frame spikes", monitorFrameSpikes);
        SettingsMenuIntegration.Toggle(ModName, "Profile S1CORE OnUpdate", profileOnUpdate);
        SettingsMenuIntegration.Toggle(ModName, "Monitor managed .NET memory", monitorManagedMemory);
        SettingsMenuIntegration.Slider(ModName, "Frame spike threshold (ms)", frameSpikeThreshold, 16, 1000);
        SettingsMenuIntegration.Toggle(ModName, "Log scene init intervals", monitorSceneInitialization);
        SettingsMenuIntegration.Toggle(ModName, "Controller phone scrolling", controllerPhoneScrolling);
        SettingsMenuIntegration.Toggle(ModName, "Diagnose LandVehicle.Awake errors", diagnoseVehicleAwake);
        SettingsMenuIntegration.Toggle(ModName, "On-foot first-person body view (experimental)", onFootFirstPersonBodyView);
        SettingsMenuIntegration.Toggle(ModName, "Detect main-thread stalls", detectMainThreadStalls);
        SettingsMenuIntegration.Slider(ModName, "Main-thread stall threshold (ms)", mainThreadStallThresholdMs, 250, 5000);
        SettingsMenuIntegration.Button(ModName, "Log performance summary", "Report", LogPerformanceSummary);
        SettingsMenuIntegration.Button(ModName, "Log loaded mods and plugins", "Report", LogLoadedMelons);
        SettingsMenuIntegration.Button(ModName, "Log compatibility frameworks", "Report", LogCompatibilityFrameworks);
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

        UpdateMainThreadStallWatchdog();
        mainThreadStallWatchdog?.SetActivity("S1CORE.OnUpdate");
        bool profileThisUpdate = onUpdateProfiler.Begin(profileOnUpdate.Value, out long startedAt);

        try
        {
            UpdateCore();
        }
        finally
        {
            if (profileThisUpdate)
                onUpdateProfiler.End(startedAt);
            mainThreadStallWatchdog?.SetActivity("outside S1CORE update");
        }
    }

    private void UpdateCore()
    {
        managedMemoryDiagnostics.Update(monitorManagedMemory.Value);
        mainThreadStallWatchdog?.SetActivity("S1CORE vehicle diagnostics");
        TryEnableVehicleDiagnostics();
        if (onFootFirstPersonBodyView.Value
            && !OnFootBodyViewVehicleHandoff.TryInstall(
                HarmonyInstance,
                beforeVehicleEntry!,
                onFootHandoffLogger!))
            onFootFirstPersonBodyView.Value = false;

        mainThreadStallWatchdog?.SetActivity("S1CORE on-foot body view");
        onFootBodyView?.Tick(onFootFirstPersonBodyView.Value);
        if (onFootBodyView?.HasFailed == true && onFootFirstPersonBodyView.Value)
            onFootFirstPersonBodyView.Value = false;

        float deltaTime = controllerPhoneScrolling.Value || monitorFrameSpikes.Value
            ? GetFrameTimeSafely()
            : 0f;
        mainThreadStallWatchdog?.SetActivity("S1CORE controller phone scrolling");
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

        bool capIsEnabled = capEnabled.Value;
        int targetFrameRate = Math.Clamp(frameRate.Value, 30, 240);
        mainThreadStallWatchdog?.SetActivity("S1CORE frame-rate and VSync controls");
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
        try
        {
            vSyncOverride?.Update(capIsEnabled && frameRateCap?.IsApplied == true && disableVSyncForCap.Value);
        }
        catch (Exception ex)
        {
            try { vSyncOverride?.Restore(); }
            catch (Exception restoreException)
            {
                LoggerInstance.Warning($"Could not restore Unity VSync after an error: {restoreException.Message}");
            }
            vSyncOverride = null;
            LoggerInstance.Warning($"VSync override disabled after a Unity settings error: {ex.GetType().Name}: {ex.Message}");
        }
        bool capYielded = frameRateCap?.YieldedToExternalChange == true;
        if (capYielded && !capYieldLogged)
            LoggerInstance.Warning("FPS cap yielded because another component changed Unity's frame-rate target. Disable and re-enable the cap, or select a different target, to take control again.");
        capYieldLogged = capYielded;

        bool vSyncYielded = vSyncOverride?.YieldedToExternalChange == true;
        if (vSyncYielded && !vSyncYieldLogged)
            LoggerInstance.Warning("VSync override yielded because another component changed Unity's VSync setting. Toggle the override to take control again.");
        vSyncYieldLogged = vSyncYielded;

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
        mainThreadStallWatchdog?.SetActivity("S1CORE frame statistics");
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

    private void UpdateMainThreadStallWatchdog()
    {
        if (!detectMainThreadStalls.Value)
        {
            mainThreadStallWatchdog?.Dispose();
            mainThreadStallWatchdog = null;
            reportedDroppedStallRecords = 0;
            return;
        }

        int threshold = Math.Clamp(mainThreadStallThresholdMs.Value, 250, 5000);
        if (mainThreadStallWatchdog == null
            || mainThreadStallWatchdog.AlertThresholdMilliseconds != threshold)
        {
            mainThreadStallWatchdog?.Dispose();
            mainThreadStallWatchdog = null;
            reportedDroppedStallRecords = 0;
            try
            {
                mainThreadStallWatchdog = new MainThreadStallWatchdog(threshold);
            }
            catch (Exception ex)
            {
                detectMainThreadStalls.Value = false;
                if (!stallWatchdogWarningLogged)
                {
                    stallWatchdogWarningLogged = true;
                    LoggerInstance.Warning($"Main-thread stall watchdog unavailable: {ex.GetType().Name}: {ex.Message}");
                }
                return;
            }
        }

        mainThreadStallWatchdog.Pulse();
        while (mainThreadStallWatchdog.TryReadNextRecord(out MainThreadStallRecord stall))
        {
            double elapsedMilliseconds = MainThreadStallWatchdog.DurationMilliseconds(
                stall, System.Diagnostics.Stopwatch.Frequency);
            if (elapsedMilliseconds < threshold)
                continue;

            LoggerInstance.Warning($"Main-thread stall recovered: began at monotonic tick {stall.StartedAtTicks}, recovered at {stall.RecoveredAtTicks}, duration {elapsedMilliseconds:F0} ms; thresholds reached: {stall.ThresholdsReached}; last known S1CORE activity: {stall.LastKnownActivity}. Heartbeats are monitored by a managed worker without Unity/game API access; the recovery heartbeat can also detect missed intervals. This is correlated activity, not root-cause attribution; GPU stalls, frame limiting, loading and intentional pauses are not distinguished.");
            LoggerInstance.Warning(MainThreadStallWatchdog.FormatGcContext(stall));
        }

        long droppedRecords = mainThreadStallWatchdog.DroppedRecords;
        if (droppedRecords > reportedDroppedStallRecords)
        {
            LoggerInstance.Warning($"Main-thread stall diagnostic buffer overwrote {droppedRecords - reportedDroppedStallRecords} older records before they could be reported.");
            reportedDroppedStallRecords = droppedRecords;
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

    private void TryEnableVehicleDiagnostics()
    {
        if (vehicleDiagnosticAttempted || diagnoseVehicleAwake?.Value != true)
            return;

        vehicleDiagnosticAttempted = true;
        VehicleAwakeDiagnostics.TryInstall(HarmonyInstance,
            () => diagnoseVehicleAwake.Value,
            message => LoggerInstance.Msg(message));
    }

    public override void OnDeinitializeMelon()
    {
        mainThreadStallWatchdog?.Dispose();
        mainThreadStallWatchdog = null;
        onFootBodyView?.Reset();
        OnFootBodyViewVehicleHandoff.Clear();
        RestoreCap();
    }

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        onFootBodyView?.Reset();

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
        try { frameRateCap?.Restore(); }
        finally { vSyncOverride?.Restore(); }
    }

    private void LogOverlappingPatches()
    {
        var registeredOwners = MelonBase.RegisteredMelons
            .Select(melon => new HarmonyPatchOwnerAttribution.RegisteredOwner(
                melon.Info?.Name,
                melon.Info?.Version,
                melon.HarmonyInstance?.Id,
                melon.MelonAssembly?.Assembly))
            .ToArray();
        int count = 0;
        foreach (var method in HarmonyLib.Harmony.GetAllPatchedMethods().ToArray())
        {
            var patches = HarmonyLib.Harmony.GetPatchInfo(method);
            if (patches == null || patches.Owners.Count < 2)
                continue;

            LoggerInstance.Msg($"Shared patch target: {method.DeclaringType?.FullName}.{method}");
            LogPatchOwners("prefix", patches.Prefixes, registeredOwners);
            LogPatchOwners("postfix", patches.Postfixes, registeredOwners);
            LogPatchOwners("transpiler", patches.Transpilers, registeredOwners);
            LogPatchOwners("finalizer", patches.Finalizers, registeredOwners);
            count++;
        }

        LoggerInstance.Msg($"Harmony scan complete: {count} shared targets. Shared targets are not necessarily conflicts.");
    }

    private void LogPatchOwners(
        string category,
        IEnumerable<HarmonyLib.Patch> patches,
        IReadOnlyCollection<HarmonyPatchOwnerAttribution.RegisteredOwner> registeredOwners)
    {
        foreach (var group in patches
            .GroupBy(patch => (Owner: patch.owner, Assembly: patch.PatchMethod.DeclaringType?.Assembly))
            .OrderBy(group => group.Key.Owner, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Assembly?.FullName, StringComparer.Ordinal))
        {
            var names = group.Select(patch => patch.PatchMethod.DeclaringType?.FullName + "." + patch.PatchMethod.Name);
            string owner = HarmonyPatchOwnerAttribution.Format(group.Key.Owner, group.Key.Assembly, registeredOwners);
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

    private void LogCompatibilityFrameworks()
    {
        LoggerInstance.Msg("Compatibility framework inventory: presence only; this does not verify compatibility, dependencies, or apply fixes.");
        var components = new List<(string Name, string? Version, bool IsRegisteredMod)>();
        foreach (var melon in MelonBase.RegisteredMelons)
        {
            try
            {
                components.Add((melon.Info.Name, melon.Info.Version.ToString(), true));
            }
            catch
            {
                // Continue collecting available framework metadata.
            }
        }

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                string? name = assembly.GetName().Name;
                if (!string.IsNullOrWhiteSpace(name))
                    components.Add((name, assembly.GetName().Version?.ToString(), false));
            }
            catch
            {
                // Some dynamic or partially loaded assemblies have no readable identity.
            }
        }

        foreach (string line in CompatibilityFrameworkInventory.Format(components))
            LoggerInstance.Msg($"  {line}");
    }

    private void LogPerformanceSummary()
    {
        LogOnUpdateSummary();
        string? memoryReport = managedMemoryDiagnostics.Report(monitorManagedMemory.Value);
        if (memoryReport != null)
            LoggerInstance.Msg(memoryReport);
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
        RecentFrameSummary recent = frameStatistics.GetRecentSummary();
        LoggerInstance.Msg($"Recent hitch window (thresholds: 16.67, 50, 100, 500, 1000 ms): minor {recent.MinorStutters}, major {recent.MajorHitches}, severe {recent.SevereHitches}, freezes {recent.Freezes}, critical freezes {recent.CriticalFreezes}; P95/P99/P99.9 frame time: {FormatMilliseconds(recent.P95Milliseconds)}/{FormatMilliseconds(recent.P99Milliseconds)}/{FormatMilliseconds(recent.P999Milliseconds)}.");
        LoggerInstance.Msg($"Recent frame-time standard deviation: {FormatMilliseconds(recent.StandardDeviationMilliseconds)} (population, at least two samples).");
        LoggerInstance.Msg("Hitch measurements are frame intervals observed by Unity Update; a freeze is recorded only after the main thread resumes. They do not identify the cause or provide a live watchdog.");
        LoggerInstance.Msg($".NET GC collections during monitoring: gen0 {GC.CollectionCount(0) - collectionBaseline[0]}, gen1 {GC.CollectionCount(1) - collectionBaseline[1]}, gen2 {GC.CollectionCount(2) - collectionBaseline[2]}; .NET managed heap estimate: {GC.GetTotalMemory(false) / (1024d * 1024d):F1} MiB. These are process-wide, not per-mod or pause timings, and do not measure Unity IL2CPP GC.");
        ResetPerformanceSummary();
    }

    private void LogOnUpdateSummary()
    {
        if (!profileOnUpdate.Value)
            return;

        if (onUpdateProfiler.Failed)
            LoggerInstance.Warning("S1CORE OnUpdate profiling stopped after a timing error; disable and re-enable it to retry.");
        if (onUpdateProfiler.Count == 0)
        {
            LoggerInstance.Msg("S1CORE OnUpdate profile has no samples. Enable profiling and play for a while first.");
            return;
        }

        LoggerInstance.Msg($"S1CORE OnUpdate: {onUpdateProfiler.Count} invocations, elapsed total {onUpdateProfiler.TotalMilliseconds:F3} ms, average {onUpdateProfiler.AverageMilliseconds:F3} ms, max {onUpdateProfiler.MaxMilliseconds:F3} ms; managed allocations total {onUpdateProfiler.TotalAllocatedBytes} bytes, average {onUpdateProfiler.AverageAllocatedBytes:F1} bytes, max {onUpdateProfiler.MaxAllocatedBytes} bytes per invocation. Allocations are measured on the current managed thread during S1CORE's callback; elapsed time can include scheduling and GC pauses. This does not identify other mods, native allocations, GPU time, or GC pause duration.");
        onUpdateProfiler.Reset();
    }

    private static string FormatLow(double? value) => value.HasValue ? value.Value.ToString("F1") : "insufficient samples";
    private static string FormatMilliseconds(double? value) => value.HasValue ? $"{value.Value:F1} ms" : "insufficient samples";

    private void ResetPerformanceSummary()
    {
        frameStatistics.Reset();
        for (int generation = 0; generation < collectionBaseline.Length; generation++)
            collectionBaseline[generation] = GC.CollectionCount(generation);
    }

    private readonly record struct PendingScene(int BuildIndex, string SceneName, long LoadedAt);
}
