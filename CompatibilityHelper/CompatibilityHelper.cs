using MelonLoader;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.CompilerServices;

[assembly: MelonInfo(typeof(CompatibilityHelper.CompatibilityHelperMod), "S1CORE", "0.2.0", "Schedule-1-mods")]
[assembly: MelonGame("TVGS", "Schedule I")]
[assembly: MelonOptionalDependencies("ModSettings", "ModManager&PhoneApp")]

namespace CompatibilityHelper;

public sealed class CompatibilityHelperMod : MelonMod
{
    private static readonly Regex PrivateRendererNames = new(
        @"(?i)(path|object|camera|objects)=([^;]*)(;|$)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private const string ModName = "S1CORE";
    private const string PreferenceCategoryName = "S1CORE";
    private const string LegacyPreferenceCategoryName = "CompatibilityHelper";
    private MelonPreferences_Entry<bool> capEnabled = null!;
    private MelonPreferences_Entry<int> frameRate = null!;
    private MelonPreferences_Entry<bool> disableVSyncForCap = null!;
    private MelonPreferences_Entry<bool> monitorFrameSpikes = null!;
    private MelonPreferences_Entry<bool> profileOnUpdate = null!;
    private MelonPreferences_Entry<bool> profileModCallbacks = null!;
    private MelonPreferences_Entry<string> profileModCallbackScope = null!;
    private MelonPreferences_Entry<bool> monitorManagedMemory = null!;
    private MelonPreferences_Entry<int> frameSpikeThreshold = null!;
    private MelonPreferences_Entry<bool> monitorSceneInitialization = null!;
    private MelonPreferences_Entry<bool> controllerPhoneScrolling = null!;
    private MelonPreferences_Entry<bool> controllerPhoneHomeNavigation = null!;
    private MelonPreferences_Entry<bool> controllerPhoneLeftStickScrolling = null!;
    private MelonPreferences_Entry<int> controllerPhoneDpadRepeatDelay = null!;
    private MelonPreferences_Entry<int> controllerPhoneDpadRepeatInterval = null!;
    private MelonPreferences_Entry<bool> controllerInkubatorRotation = null!;
    private MelonPreferences_Entry<bool> controllerChassisHorn = null!;
    private MelonPreferences_Entry<bool> controllerChassisHazard = null!;
    private MelonPreferences_Entry<string> controllerChassisHornButton = null!;
    private MelonPreferences_Entry<string> controllerChassisHazardButton = null!;
    private MelonPreferences_Entry<bool> controllerSimpleCall = null!;
    private MelonPreferences_Entry<string> controllerSimpleCallButton = null!;
    private MelonPreferences_Entry<bool> diagnoseVehicleAwake = null!;
    private MelonPreferences_Entry<bool> onFootFirstPersonBodyView = null!;
    private MelonPreferences_Entry<int> firstPersonCameraVerticalOffset = null!;
    private MelonPreferences_Entry<int> firstPersonCameraForwardOffset = null!;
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
    private readonly ModCallbackProfiler modCallbackProfiler = new();
    private readonly ManagedMemoryDiagnostics managedMemoryDiagnostics = new();
    private int[] collectionBaseline = new int[3];
    private bool wasMonitoring;
    private int sampledThreshold;
    private long reportedDroppedStallRecords;
    private readonly List<PendingScene> pendingScenes = new();
    private ControllerPhoneScroller? phoneScroller;
    private Action<string>? phoneNavigationLogger;
    private Action<string>? phoneInputContextLogger;
    private Action<string>? modCallbackWarningLogger;
    private Action<string>? modCallbackActivityReporter;
    private OnFootBodyViewController? onFootBodyView;
    private LocalHeldItemVisibility? localHeldItemVisibility;
    private MainThreadStallWatchdog? mainThreadStallWatchdog;
    private Action<int?>? beforeVehicleEntry;
    private Action<string>? onFootHandoffLogger;
    private CooperativeWorkExecutor? harmonyScan;
    private CooperativeWorkExecutor? controllerPatternScan;
    private readonly HashSet<ControllerInputFinding> controllerInputFindings = new();
    private bool controllerPatternScanComplete;
    private bool controllerPatternScanStarted;
    private bool? lastControllerConnected;

    public override void OnInitializeMelon()
    {
        harmonyScan = new CooperativeWorkExecutor(32, TimeSpan.FromMilliseconds(2),
            ex => LoggerInstance.Warning($"Harmony scan incomplete: {ex.GetType().Name}: {ex.Message}"));
        controllerPatternScan = new CooperativeWorkExecutor(24, TimeSpan.FromMilliseconds(2),
            ex => LoggerInstance.Warning($"Controller input inventory incomplete: {ex.GetType().Name}: {ex.Message}"));
        ControllerActionRegistry.Shared.SetWarningLogger(message => LoggerInstance.Warning(message));
        ControllerActionRegistry.Shared.SetActivityReporter(
            activity => mainThreadStallWatchdog?.SetActivity(activity));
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
        profileModCallbacks = CreatePreference(preferences, legacyPreferences, "ProfileModCallbacks", false,
            "Profile mod callbacks (experimental)", "Opt-in timing of direct MelonLoader callbacks and registered Harmony prefix, postfix, and finalizer methods. Reports include inclusive/exclusive time and current-thread managed allocations.");
        profileModCallbackScope = preferences.CreateEntry("ProfileModCallbackScope", "*",
            "Profiler mod scope",
            "Comma-separated exact Melon names, Harmony IDs, or assembly names. Use * for all registered third-party callbacks; empty disables callback instrumentation.");
        monitorManagedMemory = CreatePreference(preferences, legacyPreferences, "MonitorManagedMemory", false,
            "Monitor managed .NET memory", "Capture .NET GC and process memory at enable and performance reports; excludes Unity IL2CPP GC.");
        frameSpikeThreshold = CreatePreference(preferences, legacyPreferences, "FrameSpikeThresholdMs", 100,
            "Frame spike threshold (ms)", "Count frame intervals at or above this threshold.");
        monitorSceneInitialization = CreatePreference(preferences, legacyPreferences, "MonitorSceneInitialization", false,
            "Log scene init intervals", "Log time between MelonLoader scene callbacks.");
        controllerPhoneScrolling = CreatePreference(preferences, legacyPreferences, "ControllerPhoneScrolling", true,
            "Controller phone scrolling", "Scroll the selected phone list with a connected gamepad's right stick, or D-pad when no phone control is selected.");
        controllerPhoneHomeNavigation = CreatePreference(preferences, legacyPreferences, "ControllerPhoneHomeNavigation", false,
            "Phone home navigation repair (experimental)", "Use phone icon positions for native controller navigation; reopen the phone after changing this setting.");
        controllerPhoneLeftStickScrolling = CreatePreference(preferences, legacyPreferences, "ControllerPhoneLeftStickScrolling", false,
            "Allow left stick phone scrolling", "Also use the left stick for scrolling; may interfere with native phone navigation.");
        controllerPhoneDpadRepeatDelay = CreatePreference(preferences, legacyPreferences, "ControllerPhoneDpadRepeatDelayMs", 400,
            "Phone D-pad repeat delay (ms)", "Delay before holding D-pad up/down repeats fallback phone-list scrolling.");
        controllerPhoneDpadRepeatInterval = CreatePreference(preferences, legacyPreferences, "ControllerPhoneDpadRepeatIntervalMs", 150,
            "Phone D-pad repeat interval (ms)", "Repeat interval for held D-pad fallback phone-list scrolling.");
        controllerInkubatorRotation = CreatePreference(preferences, legacyPreferences, "ControllerInkubatorRotation", false,
            "Inkubator controller rotation", "Use Xbox LB/RB to rotate Inkubator's preview character while its editor is open.");
        controllerChassisHorn = CreatePreference(preferences, legacyPreferences, "ControllerChassisHorn", false,
            "Chassis controller horn", "Use the Xbox X / PlayStation Square button for a one-shot Chassis horn while driving.");
        controllerChassisHazard = CreatePreference(preferences, legacyPreferences, "ControllerChassisHazard", false,
            "Chassis controller hazard lights", "Use Xbox LB / PlayStation L1 to toggle Chassis hazard lights while driving.");
        controllerChassisHornButton = preferences.CreateEntry("ControllerChassisHornButton", "buttonWest",
            "Chassis horn gamepad control",
            "Public Unity Input System Gamepad property name. Default buttonWest (Xbox X / PlayStation Square).");
        controllerChassisHazardButton = preferences.CreateEntry("ControllerChassisHazardButton", "leftShoulder",
            "Chassis hazard gamepad control",
            "Public Unity Input System Gamepad property name. Default leftShoulder (Xbox LB / PlayStation L1).");
        controllerSimpleCall = CreatePreference(preferences, legacyPreferences, "ControllerSimpleCall", false,
            "SimpleCall controller action", "Use the Xbox X / PlayStation Square button to call the selected dealer while SimpleCall's button is active.");
        controllerSimpleCallButton = preferences.CreateEntry("ControllerSimpleCallButton", "buttonWest",
            "SimpleCall gamepad control",
            "Public Unity Input System Gamepad property name. Default buttonWest; configure separately from Chassis horn if both are enabled.");
        diagnoseVehicleAwake = CreatePreference(preferences, legacyPreferences, "DiagnoseVehicleAwake", false,
            "Diagnose LandVehicle.Awake errors", "Log the first vehicle Awake exception and instance name without suppressing it.");
        onFootFirstPersonBodyView = CreatePreference(preferences, legacyPreferences, "OnFootFirstPersonBodyView", false,
            "On-foot first-person body view (experimental)",
            "Show the local avatar body and hide its head only on foot in the default camera mode. Off by default; restores only state it still owns.");
        firstPersonCameraVerticalOffset = CreatePreference(preferences, legacyPreferences, "FirstPersonCameraVerticalOffsetCm", 0,
            "First-person camera height offset (cm)", "Move the rendered camera up or down while the experimental on-foot body view is active.");
        firstPersonCameraForwardOffset = CreatePreference(preferences, legacyPreferences, "FirstPersonCameraForwardOffsetCm", 0,
            "First-person camera forward offset (cm)", "Move the rendered camera forward or backward while the experimental on-foot body view is active.");
        detectMainThreadStalls = CreatePreference(preferences, legacyPreferences, "DetectMainThreadStalls", false,
            "Detect main-thread stalls", "Use a lightweight managed watchdog to detect missed Unity Update heartbeats. Reports are logged after the main thread resumes.");
        mainThreadStallThresholdMs = CreatePreference(preferences, legacyPreferences, "MainThreadStallThresholdMs", 500,
            "Main-thread stall threshold (ms)", "Minimum delay without an S1CORE Update heartbeat before the watchdog records a stall.");
        runtimeInitialized = true;
        modCallbackWarningLogger = message => LoggerInstance.Warning(message);
        modCallbackActivityReporter = activity => mainThreadStallWatchdog?.SetActivity(activity);
        ExpansionMapMarkers.Initialize(message => LoggerInstance.Warning(message));
        phoneScroller = new ControllerPhoneScroller(message => LoggerInstance.Warning(message));
        phoneNavigationLogger = message => LoggerInstance.Warning(message);
        phoneInputContextLogger = message => LoggerInstance.Msg(message);
        localHeldItemVisibility = new LocalHeldItemVisibility(message => LoggerInstance.Warning(message));
        onFootBodyView = new OnFootBodyViewController(OnFootBodyViewRuntime.Capture,
            message => LoggerInstance.Warning(message),
            activity => mainThreadStallWatchdog?.SetActivity(activity));
        beforeVehicleEntry = playerKey =>
        {
            onFootBodyView?.BeforeVehicleEntry(playerKey);
            localHeldItemVisibility?.Restore();
        };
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
        SettingsMenuIntegration.Toggle(ModName, "Profile mod callbacks (experimental)", profileModCallbacks);
        SettingsMenuIntegration.Toggle(ModName, "Monitor managed .NET memory", monitorManagedMemory);
        SettingsMenuIntegration.Slider(ModName, "Frame spike threshold (ms)", frameSpikeThreshold, 16, 1000);
        SettingsMenuIntegration.Toggle(ModName, "Log scene init intervals", monitorSceneInitialization);
        SettingsMenuIntegration.Toggle(ModName, "Controller phone scrolling", controllerPhoneScrolling);
        SettingsMenuIntegration.Toggle(ModName, "Phone home navigation repair (experimental)", controllerPhoneHomeNavigation);
        SettingsMenuIntegration.Toggle(ModName, "Allow left stick phone scrolling", controllerPhoneLeftStickScrolling);
        SettingsMenuIntegration.Slider(ModName, "Phone D-pad repeat delay (ms)", controllerPhoneDpadRepeatDelay, 100, 1500);
        SettingsMenuIntegration.Slider(ModName, "Phone D-pad repeat interval (ms)", controllerPhoneDpadRepeatInterval, 50, 1000);
        SettingsMenuIntegration.Toggle(ModName, "Inkubator controller rotation", controllerInkubatorRotation);
        SettingsMenuIntegration.Toggle(ModName, "Chassis controller horn", controllerChassisHorn);
        SettingsMenuIntegration.Toggle(ModName, "Chassis controller hazard lights", controllerChassisHazard);
        SettingsMenuIntegration.Toggle(ModName, "SimpleCall controller action", controllerSimpleCall);
        SettingsMenuIntegration.Toggle(ModName, "Diagnose LandVehicle.Awake errors", diagnoseVehicleAwake);
        SettingsMenuIntegration.Toggle(ModName, "On-foot first-person body view (experimental)", onFootFirstPersonBodyView);
        SettingsMenuIntegration.Slider(ModName, "First-person camera height offset (cm)", firstPersonCameraVerticalOffset, -25, 25);
        SettingsMenuIntegration.Slider(ModName, "First-person camera forward offset (cm)", firstPersonCameraForwardOffset, -25, 25);
        SettingsMenuIntegration.Toggle(ModName, "Detect main-thread stalls", detectMainThreadStalls);
        SettingsMenuIntegration.Slider(ModName, "Main-thread stall threshold (ms)", mainThreadStallThresholdMs, 250, 5000);
        SettingsMenuIntegration.Button(ModName, "Log performance summary", "Report", LogPerformanceSummary);
        SettingsMenuIntegration.Button(ModName, "Export runtime diagnostics", "Export", ExportRuntimeDiagnostics);
        SettingsMenuIntegration.Button(ModName, "Log loaded mods and plugins", "Report", LogLoadedMelons);
        SettingsMenuIntegration.Button(ModName, "Log compatibility frameworks", "Report", LogCompatibilityFrameworks);
        SettingsMenuIntegration.Button(ModName, "Log controller input patterns", "Report", LogControllerInputPatterns);
        SettingsMenuIntegration.Button(ModName, "Log first-person renderers", "Report",
            () => FirstPersonRendererDiagnostics.Report(message => LoggerInstance.Msg(message)));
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
            modCallbackProfiler.Update(HarmonyInstance, profileModCallbacks.Value,
                MelonBase.RegisteredMelons, profileModCallbackScope.Value,
                modCallbackWarningLogger!, modCallbackActivityReporter!);
            PhoneUiInputContext.SyncActionRegistryContext();
            bool controllerConnected = ControllerCompatibility.IsControllerConnected;
            if (lastControllerConnected != controllerConnected)
            {
                lastControllerConnected = controllerConnected;
                ControllerActionRegistry.Shared.ResetInputState();
            }
            mainThreadStallWatchdog?.SetActivity("S1CORE Harmony diagnostics");
            harmonyScan?.Tick();
            controllerPatternScan?.Tick();
            ControllerActionRegistry.Shared.Tick();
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
        ExpansionMapMarkers.Tick();
        PhoneUiInputContext.Update(HarmonyInstance, phoneInputContextLogger!);
        bool gameplayControllerActionsAllowed = !PhoneUiInputContext.IsPhoneOpen;
        if (gameplayControllerActionsAllowed)
            ChassisControllerHazardLights.Tick(controllerChassisHazard.Value, controllerChassisHazardButton.Value,
                message => LoggerInstance.Warning(message));
        bool simpleCallActionTriggered = SimpleCallController.Tick(
            controllerSimpleCall.Value && gameplayControllerActionsAllowed,
            controllerSimpleCallButton.Value,
            message => LoggerInstance.Warning(message));
        bool sharedSimpleCallHornButton = ControllerInputConflictPolicy.IsConsumedByPriorAction(
            simpleCallActionTriggered,
            controllerSimpleCallButton.Value,
            controllerChassisHornButton.Value);
        if (gameplayControllerActionsAllowed)
            ChassisControllerHorn.Tick(controllerChassisHorn.Value, controllerChassisHornButton.Value,
                sharedSimpleCallHornButton,
                message => LoggerInstance.Warning(message));
        InkubatorControllerRotation.Configure(controllerInkubatorRotation.Value);
        if (controllerInkubatorRotation.Value)
            InkubatorControllerRotation.TryInstall(HarmonyInstance, message => LoggerInstance.Warning(message));
        managedMemoryDiagnostics.Update(monitorManagedMemory.Value);
        mainThreadStallWatchdog?.SetActivity("S1CORE vehicle diagnostics");
        TryEnableVehicleDiagnostics();
        if (onFootFirstPersonBodyView.Value
            && !OnFootBodyViewVehicleHandoff.TryInstall(
                HarmonyInstance,
                beforeVehicleEntry!,
                onFootHandoffLogger!))
            onFootFirstPersonBodyView.Value = false;

        onFootBodyView?.Tick(onFootFirstPersonBodyView.Value);
        if (onFootBodyView?.HasFailed == true && onFootFirstPersonBodyView.Value)
            onFootFirstPersonBodyView.Value = false;
        bool cameraOffsetActive = onFootFirstPersonBodyView.Value && onFootBodyView?.IsApplied == true;
        mainThreadStallWatchdog?.SetActivity("S1CORE self-impact guard configuration");
        FirstPersonSelfImpactGuard.Configure(
            cameraOffsetActive,
            activity => mainThreadStallWatchdog?.SetActivity(activity));
        if (onFootFirstPersonBodyView.Value)
        {
            mainThreadStallWatchdog?.SetActivity("S1CORE self-impact Harmony hook installation");
            FirstPersonSelfImpactGuard.TryInstall(HarmonyInstance, message => LoggerInstance.Warning(message));
        }
        mainThreadStallWatchdog?.SetActivity("S1CORE held-item visibility adjustment");
        localHeldItemVisibility?.Tick(cameraOffsetActive);
        mainThreadStallWatchdog?.SetActivity("S1CORE camera-offset configuration");
        OnFootFirstPersonCameraOffset.Configure(
            cameraOffsetActive,
            firstPersonCameraVerticalOffset.Value,
            firstPersonCameraForwardOffset.Value,
            activity => mainThreadStallWatchdog?.SetActivity(activity));
        if (cameraOffsetActive)
        {
            mainThreadStallWatchdog?.SetActivity("S1CORE camera-offset Harmony hook installation");
            OnFootFirstPersonCameraOffset.TryInstall(HarmonyInstance, message => LoggerInstance.Warning(message));
        }

        float deltaTime = controllerPhoneScrolling.Value || monitorFrameSpikes.Value
            ? GetFrameTimeSafely()
            : 0f;
        mainThreadStallWatchdog?.SetActivity("S1CORE controller phone scrolling");
        try
        {
            PhoneHomeNavigationHooks.Update(HarmonyInstance, controllerPhoneHomeNavigation.Value, phoneNavigationLogger!);
            phoneScroller?.Tick(controllerPhoneScrolling.Value, deltaTime,
                controllerPhoneLeftStickScrolling.Value,
                controllerPhoneDpadRepeatDelay.Value,
                controllerPhoneDpadRepeatInterval.Value);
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
        modCallbackProfiler.Shutdown(HarmonyInstance,
            modCallbackWarningLogger ?? (_ => { }),
            modCallbackActivityReporter ?? (_ => { }));
        runtimeInitialized = false;
        ControllerUiFocusManager.Shared.Reset();
        harmonyScan?.Cancel();
        harmonyScan = null;
        controllerPatternScan?.Cancel();
        controllerPatternScan = null;
        ExpansionMapMarkers.Shutdown();
        InkubatorControllerRotation.Configure(false);
        mainThreadStallWatchdog?.Dispose();
        mainThreadStallWatchdog = null;
        onFootBodyView?.Reset();
        localHeldItemVisibility?.Restore();
        OnFootBodyViewVehicleHandoff.Clear();
        OnFootBodyViewRuntime.SetGameplaySceneLoaded(false);
        RestoreCap();
    }

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        ControllerUiFocusManager.Shared.Reset();
        ControllerInputContextRouter.Shared.Reset();
        PhoneUiInputContext.Reset();
        ControllerActionRegistry.Shared.SetActiveContext(null);
        ControllerActionRegistry.Shared.ResetInputState();
        OnFootBodyViewRuntime.SetGameplaySceneLoaded(
            string.Equals(sceneName, "Main", StringComparison.Ordinal));
        onFootBodyView?.Reset();
        localHeldItemVisibility?.Restore();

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

    private void LogOverlappingPatches() => StartHarmonyScan("overlap", ScanHarmony("overlap"));
    private void LogDuplicatePatches() => StartHarmonyScan("duplicate", ScanHarmony("duplicate"));
    private void LogPatchSnapshot() => StartHarmonyScan("snapshot", ScanHarmony("snapshot"));

    private IEnumerable<object?> CollectControllerInputFindings()
    {
        var sources = MelonBase.RegisteredMelons
            .Select(melon => (Assembly: melon.MelonAssembly?.Assembly,
                Owner: string.IsNullOrWhiteSpace(melon.Info?.Name) ? "(unnamed Melon)" : melon.Info.Name.Trim()))
            .Where(source => source.Assembly != null)
            .GroupBy(source => source.Assembly!)
            .Select(group => (Assembly: group.Key,
                Owner: string.Join(", ", group.Select(source => source.Owner).Distinct(StringComparer.Ordinal)))
            )
            .ToArray();

        foreach (object? item in ControllerInputPatternScanner.Scan(sources))
        {
            if (item is ControllerInputFinding finding)
                controllerInputFindings.Add(finding);
            else if (item is ControllerPatternScanComplete)
            {
                controllerPatternScanComplete = true;
                LoggerInstance.Msg($"Controller input pattern inventory completed: {controllerInputFindings.Count} method/pattern findings across {sources.Length} registered mod assemblies. Findings are advisory; S1CORE does not patch these calls automatically.");
            }
            yield return null;
        }
    }

    private void LogControllerInputPatterns()
    {
        if (!controllerPatternScanStarted)
        {
            if (controllerPatternScan == null
                || !controllerPatternScan.TryStart(CollectControllerInputFindings().GetEnumerator()))
            {
                LoggerInstance.Msg("Controller input pattern inventory could not start; S1CORE may be shutting down.");
                return;
            }

            controllerPatternScanStarted = true;
            LoggerInstance.Msg("Controller input pattern inventory started on demand; results will be collected over multiple frames.");
            return;
        }

        if (!controllerPatternScanComplete)
        {
            LoggerInstance.Msg("Controller input pattern inventory is still running over registered mod assemblies.");
            return;
        }
        if (controllerInputFindings.Count == 0)
        {
            LoggerInstance.Msg("Controller input pattern inventory found no recognized input/UI patterns in registered mod assemblies.");
            return;
        }

        const int maximumLoggedFindings = 500;
        foreach (ControllerInputFinding finding in controllerInputFindings
            .OrderBy(finding => finding.Owner, StringComparer.OrdinalIgnoreCase)
            .ThenBy(finding => finding.TypeName, StringComparer.Ordinal)
            .ThenBy(finding => finding.MethodName, StringComparer.Ordinal)
            .ThenBy(finding => finding.Pattern, StringComparer.Ordinal)
            .Take(maximumLoggedFindings))
            LoggerInstance.Msg($"Controller pattern | mod: {finding.Owner} | {finding.Pattern} | {finding.TypeName}.{finding.MethodName}");
        if (controllerInputFindings.Count > maximumLoggedFindings)
            LoggerInstance.Msg($"Controller input inventory output limited to the first {maximumLoggedFindings} findings of {controllerInputFindings.Count} total.");
    }

    private void StartHarmonyScan(string name, IEnumerable<object?> scan)
    {
        if (harmonyScan == null || !harmonyScan.TryStart(scan.GetEnumerator()))
        {
            LoggerInstance.Msg($"Harmony {name} scan not started: another Harmony scan is already running or S1CORE is shutting down.");
            return;
        }
        LoggerInstance.Msg($"Harmony {name} scan started; results will be logged over multiple frames.");
    }

    private IEnumerable<object?> ScanHarmony(string mode)
    {
        var ownersById = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var ownersByAssembly = new Dictionary<System.Reflection.Assembly, HashSet<string>>();
        if (mode == "overlap")
        {
            var melons = MelonBase.RegisteredMelons.ToArray();
            yield return null;
            foreach (var melon in melons)
            {
                string name = string.IsNullOrWhiteSpace(melon.Info?.Name) ? "(unnamed Melon)" : melon.Info.Name.Trim();
                if (!string.IsNullOrWhiteSpace(melon.Info?.Version))
                    name += " " + melon.Info.Version.Trim();
                string? id = melon.HarmonyInstance?.Id;
                var assembly = melon.MelonAssembly?.Assembly;
                if (id != null)
                {
                    if (!ownersById.TryGetValue(id, out var names))
                        ownersById[id] = names = new HashSet<string>(StringComparer.Ordinal);
                    names.Add(name);
                }
                if (assembly != null)
                {
                    if (!ownersByAssembly.TryGetValue(assembly, out var names))
                        ownersByAssembly[assembly] = names = new HashSet<string>(StringComparer.Ordinal);
                    names.Add(name);
                }
                yield return null;
            }
        }
        if (mode == "snapshot")
        {
            LoggerInstance.Msg("Harmony patch snapshot: current registrations only; a listed patch is not necessarily faulty. No patches are changed.");
            yield return null;
        }

        int count = 0;
        int errors = 0;
        var targets = HarmonyLib.Harmony.GetAllPatchedMethods().ToArray();
        yield return null;
        foreach (var target in targets)
        {
            HarmonyLib.Patches? patches = null;
            try { patches = HarmonyLib.Harmony.GetPatchInfo(target); }
            catch (Exception ex)
            {
                errors++;
                LoggerInstance.Warning($"Could not inspect a Harmony target: {ex.GetType().Name}: {ex.Message}");
            }
            yield return null;
            if (patches == null)
                continue;

            if (mode == "snapshot")
            {
                count++;
                LoggerInstance.Msg($"  Target: {target.DeclaringType?.FullName}.{target} | assembly: {target.DeclaringType?.Assembly.GetName().Name ?? "(unknown)"}");
                yield return null;
                foreach (var (category, entries) in PatchCategories(patches, true))
                    foreach (var patch in entries)
                    {
                        LoggerInstance.Msg(PatchSnapshotFormatting.Format(category, patch.owner, patch.PatchMethod, patch.priority, patch.index, patch.before, patch.after));
                        yield return null;
                    }
            }
            else if (mode == "duplicate")
            {
                foreach (var (category, entries) in PatchCategories(patches, false))
                {
                    var groups = new DuplicatePatchCounter<(string, System.Reflection.MethodInfo)>();
                    foreach (var patch in entries)
                    {
                        var key = (patch.owner, patch.PatchMethod);
                        groups.Add(key);
                        yield return null;
                    }
                    foreach (var group in groups.Groups)
                    {
                        if (group.Value > 1)
                        {
                            LoggerInstance.Msg($"Possible duplicate {category}: target {target.DeclaringType?.FullName}.{target} | owner {group.Key.Item1} | patch {group.Key.Item2} | registrations {group.Value}");
                            count++;
                        }
                        yield return null;
                    }
                }
            }
            else
            {
                var owners = new HashSet<string>();
                var registrations = new List<(string Category, HarmonyLib.Patch Patch)>();
                foreach (var (category, entries) in PatchCategories(patches, true))
                    foreach (var patch in entries)
                    {
                        owners.Add(patch.owner);
                        if (category != "IL manipulator")
                            registrations.Add((category, patch));
                        yield return null;
                    }
                if (owners.Count < 2)
                    continue;

                count++;
                LoggerInstance.Msg($"Shared patch target: {target.DeclaringType?.FullName}.{target}");
                yield return null;
                foreach (var (category, patch) in registrations)
                {
                    var method = patch.PatchMethod;
                    LoggerInstance.Msg($"  {category} | {patch.owner}: {method.DeclaringType?.FullName}.{method.Name}");
                    yield return null;
                    if (patch.owner != null && ownersById.TryGetValue(patch.owner, out var idMatches))
                    {
                        foreach (var name in idMatches)
                        {
                            LoggerInstance.Msg($"    loader Harmony ID: {name}");
                            yield return null;
                        }
                    }
                    var assembly = method.DeclaringType?.Assembly;
                    if (assembly != null && ownersByAssembly.TryGetValue(assembly, out var assemblyMatches))
                    {
                        foreach (var name in assemblyMatches)
                        {
                            LoggerInstance.Msg($"    registered Melon assembly match: {name}");
                            yield return null;
                        }
                    }
                }
            }
        }

        if (mode == "snapshot")
            LoggerInstance.Msg($"Harmony patch snapshot complete: {count} targets, {errors} inspection errors. Registrations may change during capture; non-Harmony detours are not included.");
        else if (mode == "duplicate")
            LoggerInstance.Msg($"Duplicate Harmony scan complete: {count} repeated registrations, {errors} inspection errors. Repeats may be intentional; no patches were changed.");
        else
            LoggerInstance.Msg($"Harmony scan complete: {count} shared targets, {errors} inspection errors. Shared targets are not necessarily conflicts.");
    }

    private static IEnumerable<(string Category, IEnumerable<HarmonyLib.Patch> Entries)> PatchCategories(HarmonyLib.Patches patches, bool includeManipulators)
    {
        yield return ("prefix", patches.Prefixes);
        yield return ("postfix", patches.Postfixes);
        yield return ("transpiler", patches.Transpilers);
        yield return ("finalizer", patches.Finalizers);
        if (includeManipulators)
            yield return ("IL manipulator", patches.ILManipulators);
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
        if (profileModCallbacks.Value)
            modCallbackProfiler.LogReport(message => LoggerInstance.Msg(message));
        string? memoryReport = managedMemoryDiagnostics.Report(monitorManagedMemory.Value);
        if (memoryReport != null)
            LoggerInstance.Msg(memoryReport);
        ControllerPhoneSearchDiagnostics phoneSearch = phoneScroller?.GetSearchDiagnostics(reset: true) ?? default;
        LoggerInstance.Msg($"Controller phone fallback searches since last report: {phoneSearch.SearchCount}, failed {phoneSearch.FailedSearchCount}, total {phoneSearch.TotalMilliseconds:F3} ms, max {phoneSearch.MaxMilliseconds:F3} ms. These measurements cover only S1CORE's active-object ScrollRect discovery, not phone UI work or other mods.");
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

    private void ExportRuntimeDiagnostics()
    {
        try
        {
            var rendererLines = new List<string>(64);
            try { FirstPersonRendererDiagnostics.Report(rendererLines.Add); }
            catch (Exception ex) { rendererLines.Add($"Renderer inventory unavailable ({ex.GetType().Name})."); }
            string[] sanitizedRendererLines = rendererLines
                .Take(512)
                .Select(line => PrivateRendererNames.Replace(line, "$1=[redacted]$3"))
                .ToArray();

            var mods = MelonBase.RegisteredMelons
                .Take(256)
                .Select(melon =>
                {
                    try
                    {
                        AssemblyName assembly = melon.MelonAssembly?.Assembly.GetName()
                            ?? melon.GetType().Assembly.GetName();
                        return new
                        {
                            name = melon.Info?.Name ?? melon.MelonTypeName,
                            version = melon.Info?.Version.ToString() ?? "(unavailable)",
                            kind = melon.MelonTypeName,
                            assembly = assembly.Name,
                            assemblyVersion = assembly.Version?.ToString()
                        };
                    }
                    catch
                    {
                        return new
                        {
                            name = "(metadata unavailable)",
                            version = "(unavailable)",
                            kind = "(unavailable)",
                            assembly = (string?)null,
                            assemblyVersion = (string?)null
                        };
                    }
                })
                .ToArray();

            MainThreadStallRecord[] stalls = mainThreadStallWatchdog?.SnapshotRecords()
                ?? Array.Empty<MainThreadStallRecord>();
            string[] callbackTimings = profileModCallbacks.Value
                ? modCallbackProfiler.GetReportLines(50)
                : new[] { "Callback profiling is disabled; no callback samples are collected." };
            var document = new
            {
                schemaVersion = 1,
                capturedUtc = DateTime.UtcNow,
                runtime = new
                {
                    productVersion = ReadUnityApplicationProperty("version"),
                    unityEngineVersion = ReadUnityApplicationProperty("unityVersion"),
                    melonLoaderVersion = typeof(MelonBase).Assembly.GetName().Version?.ToString()
                },
                installedMods = mods,
                uiAndInput = new
                {
                    phoneOpen = PhoneUiInputContext.IsPhoneOpen,
                    nativeScreenActive = NativeUiFocusHooks.HasActiveScreen,
                    activePanelFocus = NativeUiFocusHooks.GetFocusSnapshot(),
                    activeInputContext = ControllerInputContextRouter.Shared.ActiveContext,
                    controllerActions = ControllerActionRegistry.Shared.GetDiagnosticSnapshot()
                },
                harmony = CaptureHarmonyDiagnosticInventory(),
                firstPerson = new
                {
                    rendererInventory = sanitizedRendererLines,
                    selfImpactGuardInstalled = FirstPersonSelfImpactGuard.IsInstalled,
                    selfImpactGuardEnabled = FirstPersonSelfImpactGuard.IsEnabled,
                    hitCandidateOwnership = "Not captured: no verified runtime melee/projectile candidate ownership hook is installed."
                },
                performance = new
                {
                    modCallbackProfilingEnabled = profileModCallbacks.Value,
                    modCallbackProfilingScope = profileModCallbackScope.Value,
                    callbackTimings,
                    recentStalls = stalls.Select(stall => new
                    {
                        durationMs = MainThreadStallWatchdog.DurationMilliseconds(
                            stall, System.Diagnostics.Stopwatch.Frequency),
                        stall.ThresholdsReached,
                        stall.LastKnownActivity,
                        managedGc = MainThreadStallWatchdog.FormatGcContext(stall)
                    }),
                    managedGcCollections = new[]
                    {
                        GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)
                    },
                    managedHeapBytes = GC.GetTotalMemory(false),
                    unsupportedOperationTimings = new[]
                    {
                        "Unity/IL2CPP GC pause duration",
                        "Synchronous asset loads",
                        "Save and disk operations",
                        "NPC pathfinding request duration",
                        "Scene enumeration",
                        "Camera and reflection workload"
                    }
                }
            };

            string directory = Path.Combine(AppContext.BaseDirectory, "MelonLoader", "UserData");
            Directory.CreateDirectory(directory);
            string filename = $"S1CORE-diagnostics-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json";
            File.WriteAllText(Path.Combine(directory, filename),
                JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true }));
            LoggerInstance.Msg($"Runtime diagnostics exported to MelonLoader/UserData/{filename}. Renderer names and hierarchy paths were redacted; mod/version, API, and runtime measurements are included.");
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"Runtime diagnostic export failed ({ex.GetType().Name}); no diagnostic file was written.");
        }
    }

    private static string? ReadUnityApplicationProperty(string propertyName)
    {
        try
        {
            Type? application = Type.GetType(
                "UnityEngine.Application, UnityEngine.CoreModule", throwOnError: false);
            return application?.GetProperty(propertyName)?.GetValue(null)?.ToString();
        }
        catch { return null; }
    }

    private static object CaptureHarmonyDiagnosticInventory()
    {
        const int maximumRegistrations = 1000;
        var registrations = new List<object>(128);
        int targets = 0;
        int errors = 0;
        int registrationCount = 0;
        bool truncated = false;
        try
        {
            foreach (System.Reflection.MethodBase target in HarmonyLib.Harmony.GetAllPatchedMethods())
            {
                targets++;
                HarmonyLib.Patches? patches;
                try { patches = HarmonyLib.Harmony.GetPatchInfo(target); }
                catch { errors++; continue; }
                if (patches == null)
                    continue;

                foreach ((string category, IEnumerable<HarmonyLib.Patch> entries) in PatchCategories(patches, true))
                {
                    foreach (HarmonyLib.Patch patch in entries)
                    {
                        registrationCount++;
                        if (registrations.Count >= maximumRegistrations)
                        {
                            truncated = true;
                            continue;
                        }
                        System.Reflection.MethodInfo method = patch.PatchMethod;
                        AssemblyName? patchAssembly = method.DeclaringType?.Assembly.GetName();
                        registrations.Add(new
                        {
                            targetAssembly = target.DeclaringType?.Assembly.GetName().Name,
                            targetType = target.DeclaringType?.FullName,
                            targetMethod = target.ToString(),
                            category,
                            harmonyOwner = patch.owner,
                            patchAssembly = patchAssembly?.Name,
                            patchAssemblyVersion = patchAssembly?.Version?.ToString(),
                            patchType = method.DeclaringType?.FullName,
                            patchMethod = method.Name
                        });
                    }
                }
            }
        }
        catch { errors++; }
        return new { targetCount = targets, registrationCount, errors, truncated, registrations };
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
