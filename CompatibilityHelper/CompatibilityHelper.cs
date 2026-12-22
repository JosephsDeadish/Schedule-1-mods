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
    private static readonly AssemblyAwareCache<Type> RuntimeGameInputType =
        new(() => AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType("Il2CppScheduleOne.GameInput", false)
                ?? assembly.GetType("ScheduleOne.GameInput", false))
            .FirstOrDefault(type => type != null));
    private MelonPreferences_Entry<bool> stabilitySafeMode = null!;
    private MelonPreferences_Entry<bool> nativeGameInput = null!;
    private MelonPreferences_Entry<bool> nativeUiInput = null!;
    private MelonPreferences_Entry<bool> phoneNavigation = null!;
    private MelonPreferences_Entry<bool> firstPersonRendering = null!;
    private MelonPreferences_Entry<bool> chassisHornEnabled = null!;
    private MelonPreferences_Entry<bool> chassisHazardLightsEnabled = null!;
    private MelonPreferences_Entry<bool> simpleCallEnabled = null!;
    private MelonPreferences_Entry<bool> backpackControllerEnabled = null!;
    private MelonPreferences_Entry<bool> controllerActionRegistryEnabled = null!;
    private MelonPreferences_Entry<bool> controllerRadialMenuEnabled = null!;
    private MelonPreferences_Entry<string> controllerRadialMenuButton = null!;
    private MelonPreferences_Entry<float> controllerRadialMenuDeadzone = null!;
    private MelonPreferences_Entry<bool> controllerVirtualCursorEnabled = null!;
    private MelonPreferences_Entry<float> controllerVirtualCursorSpeed = null!;
    private MelonPreferences_Entry<float> controllerVirtualCursorDeadzone = null!;
    private MelonPreferences_Entry<float> controllerVirtualCursorAcceleration = null!;
    private MelonPreferences_Entry<bool> inkubatorControllerEnabled = null!;
    private MelonPreferences_Entry<string> chassisHornButton = null!;
    private MelonPreferences_Entry<string> chassisHazardLightsButton = null!;
    private MelonPreferences_Entry<string> simpleCallButton = null!;
    private RecoveryModeGate? recoveryMode;
    private MelonPreferences_Entry<bool> capEnabled = null!;
    private MelonPreferences_Entry<int> frameRate = null!;
    private MelonPreferences_Entry<bool> disableVSyncForCap = null!;
    private MelonPreferences_Entry<bool> monitorFrameSpikes = null!;
    private MelonPreferences_Entry<bool> profileOnUpdate = null!;
    private MelonPreferences_Entry<bool> monitorManagedMemory = null!;
    private MelonPreferences_Entry<int> frameSpikeThreshold = null!;
    private MelonPreferences_Entry<bool> monitorSceneInitialization = null!;
    private MelonPreferences_Entry<bool> controllerPhoneScrolling = null!;
    private MelonPreferences_Entry<bool> controllerPhoneLeftStickScrolling = null!;
    private MelonPreferences_Entry<int> controllerPhoneDpadRepeatDelay = null!;
    private MelonPreferences_Entry<int> controllerPhoneDpadRepeatInterval = null!;
    private MelonPreferences_Entry<bool> detectMainThreadStalls = null!;
    private MelonPreferences_Entry<int> mainThreadStallThresholdMs = null!;
    private bool runtimeInitialized;
    private bool frameTimeWarningLogged;
    private bool frameRateWarningLogged;
    private bool frameRateControlFailed;
    private bool vSyncControlFailed;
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
    private readonly ControllerActionRuntime controllerActionRuntime = new();
    private Action<string>? modCallbackWarningLogger;
    private Action<string>? modCallbackActivityReporter;
    private OnFootBodyViewController? onFootBodyView;
    private LocalHeldItemVisibility? localHeldItemVisibility;
    private MainThreadStallWatchdog? mainThreadStallWatchdog;
    private MainThreadWorkScheduler? workScheduler;
    private ControllerRadialMenu? controllerRadialMenu;
    private ControllerVirtualCursor? controllerVirtualCursor;
    private readonly List<IDisposable> radialActionRegistrations = new();
    private bool actionContextAvailableThisUpdate;
    private string currentScene = "unknown";
    private MelonPreferences_Entry<int> schedulerBudgetMilliseconds = null!;
    private readonly HashSet<ControllerInputFinding> controllerInputFindings = new();
    private bool controllerPatternScanComplete;
    private bool controllerPatternScanStarted;
    private long nextMapMarkerMaintenanceAt;

    public override void OnInitializeMelon()
    {
        var legacyPreferences = MelonPreferences.CreateCategory(
            LegacyPreferenceCategoryName, "Compatibility Helper (legacy)", true, false);
        var preferences = MelonPreferences.CreateCategory(PreferenceCategoryName, ModName);
        stabilitySafeMode = preferences.CreateEntry(PreferenceMigration.SafeModeIdentifier, true,
            "Emergency safe mode", "Disables optional S1CORE behavior. Restart after turning it off.");
        recoveryMode = new RecoveryModeGate(stabilitySafeMode.Value);
        nativeGameInput = CreatePreference(preferences, legacyPreferences, "NativeGameInput", false,
            "Experimental native GameInput repair", "Repairs recognized native GameInput interface ownership only.");
        nativeUiInput = CreatePreference(preferences, legacyPreferences, "NativeUiInput", false,
            "Experimental native UI input repair", "Repairs recognized UIScreen and UI focus ownership only.");
        phoneNavigation = CreatePreference(preferences, legacyPreferences, "PhoneNavigation", false,
            "Experimental phone navigation repair", "Uses native UIPanel selection and navigation APIs.");
        firstPersonRendering = CreatePreference(preferences, legacyPreferences, "FirstPersonRendering", false,
            "Experimental first-person rendering repair", "Repairs owned held-item and body-renderer visibility only.");
        chassisHornEnabled = CreatePreference(preferences, legacyPreferences, "ChassisHornController", false,
            "Chassis controller horn", "Adds a gamepad horn action while driving as the local vehicle driver.");
        chassisHazardLightsEnabled = CreatePreference(preferences, legacyPreferences, "ChassisHazardLightsController", false,
            "Chassis controller hazard lights", "Adds a gamepad action to toggle the Chassis hazard indicators.");
        simpleCallEnabled = CreatePreference(preferences, legacyPreferences, "SimpleCallController", false,
            "SimpleCall controller action", "Adds a gamepad action for the verified SimpleCall dealer-call API when available.");
        backpackControllerEnabled = CreatePreference(preferences, legacyPreferences, "BackpackController", false,
            "Backpack controller action", "Adds a radial-menu action for Backpack 1.10.2.0 when its verified public API is available.");
        controllerActionRegistryEnabled = CreatePreference(preferences, legacyPreferences,
            "ControllerActionRegistry", false,
            "Enable shared controller actions", "Polls third-party actions registered with ControllerActionRegistry in the active context.");
        controllerRadialMenuEnabled = CreatePreference(preferences, legacyPreferences,
            "ControllerRadialMenu", false,
            "Controller radial action menu", "Opens a visible radial menu for registered actions; verified native gameplay handlers are suppressed while it owns input.");
        controllerRadialMenuButton = preferences.CreateEntry("ControllerRadialMenuButton", "buttonNorth",
            "Radial menu opening button", "Gamepad control property name; F4 also opens the menu.");
        controllerRadialMenuDeadzone = preferences.CreateEntry("ControllerRadialMenuDeadzone", 0.35f,
            "Radial menu stick deadzone", "Analog-stick magnitude from 0.1 to 0.9.");
        controllerVirtualCursorEnabled = CreatePreference(preferences, legacyPreferences,
            "ControllerVirtualCursor", false,
            "Controller virtual cursor", "Use a software virtual mouse through the active Unity Input System UI module in non-gameplay input contexts.");
        controllerVirtualCursorSpeed = preferences.CreateEntry("ControllerVirtualCursorSpeed", 900f,
            "Virtual cursor speed", "Base movement speed in pixels per second.");
        controllerVirtualCursorDeadzone = preferences.CreateEntry("ControllerVirtualCursorDeadzone", 0.2f,
            "Virtual cursor deadzone", "Analog-stick magnitude from 0.1 to 0.9.");
        controllerVirtualCursorAcceleration = preferences.CreateEntry("ControllerVirtualCursorAcceleration", 1f,
            "Virtual cursor acceleration", "Additional speed multiplier at full stick deflection, from 0 to 4.");
        inkubatorControllerEnabled = CreatePreference(preferences, legacyPreferences,
            "InkubatorControllerRotation", false,
            "Inkubator controller rotation", "Adds radial actions that rotate Inkubator's open tattoo preview using its public RotateAvatar(float) handler.");
        schedulerBudgetMilliseconds = preferences.CreateEntry("RecoveryWorkSchedulerBudgetMs", 2,
            "Cooperative work budget (ms)", "Main-thread budget for deferred optional maintenance; clamped to 1–8 ms.");
        chassisHornButton = preferences.CreateEntry("RecoveryChassisHornButton", "buttonNorth",
            "Chassis horn Gamepad control", "Input System Gamepad control property name.");
        chassisHazardLightsButton = preferences.CreateEntry("RecoveryChassisHazardLightsButton", "buttonWest",
            "Chassis hazards Gamepad control", "Input System Gamepad control property name.");
        simpleCallButton = preferences.CreateEntry("RecoverySimpleCallButton", "buttonSouth",
            "SimpleCall Gamepad control", "Input System Gamepad control property name.");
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
        controllerPhoneScrolling = CreatePreference(preferences, legacyPreferences, "ControllerPhoneScrolling", false,
            "Controller phone scrolling", "Scroll the selected phone list with a connected gamepad's right stick, or D-pad when no phone control is selected.");
        controllerPhoneLeftStickScrolling = CreatePreference(preferences, legacyPreferences, "ControllerPhoneLeftStickScrolling", false,
            "Allow left stick phone scrolling", "Also use the left stick for scrolling; may interfere with native phone navigation.");
        controllerPhoneDpadRepeatDelay = CreatePreference(preferences, legacyPreferences, "ControllerPhoneDpadRepeatDelayMs", 400,
            "Phone D-pad repeat delay (ms)", "Delay before holding D-pad up/down repeats fallback phone-list scrolling.");
        controllerPhoneDpadRepeatInterval = CreatePreference(preferences, legacyPreferences, "ControllerPhoneDpadRepeatIntervalMs", 150,
            "Phone D-pad repeat interval (ms)", "Repeat interval for held D-pad fallback phone-list scrolling.");
        detectMainThreadStalls = CreatePreference(preferences, legacyPreferences, "DetectMainThreadStalls", false,
            "Detect main-thread stalls", "Use a lightweight managed watchdog to detect missed Unity Update heartbeats. Reports are logged after the main thread resumes.");
        mainThreadStallThresholdMs = CreatePreference(preferences, legacyPreferences, "MainThreadStallThresholdMs", 500,
            "Main-thread stall threshold (ms)", "Minimum delay without an S1CORE Update heartbeat before the watchdog records a stall.");
        runtimeInitialized = true;

        if (recoveryMode.IsActive)
        {
            InitializeOptionalRuntime();
            try
            {
                OptionalFeature.TryRun(RegisterSettingsMenu, ReportSettingsUnavailable);
            }
            catch (Exception ex)
            {
                ReportSettingsUnavailable(ex);
            }
        }
        else
            LoggerInstance.Msg($"Emergency safe mode is active: optional behavior and patches are disabled. Edit S1CORE.{PreferenceMigration.SafeModeIdentifier} in MelonLoader/UserData/MelonPreferences.cfg and restart to opt in.");
    }

    private void ScheduleExpansionMapMarkerMaintenance()
    {
        if (workScheduler == null || !ExpansionMapMarkers.HasLandmarks)
            return;
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (now < nextMapMarkerMaintenanceAt)
            return;
        if (workScheduler.Submit("gameplay-maintenance", "expansion-map-markers", currentScene,
            ScheduledWorkPriority.Normal, TimeSpan.FromSeconds(3), TickExpansionMapMarkers()))
            nextMapMarkerMaintenanceAt = now + 2 * System.Diagnostics.Stopwatch.Frequency;
    }

    private static System.Collections.Generic.IEnumerator<object?> TickExpansionMapMarkers()
    {
        ExpansionMapMarkers.Tick();
        yield break;
    }

    private void InitializeOptionalRuntime()
    {
        workScheduler = new MainThreadWorkScheduler(
            ex => LoggerInstance.Warning($"Deferred maintenance work failed: {ex.GetType().Name}: {ex.Message}"));
        ExpansionMapMarkers.Initialize(message => LoggerInstance.Warning(message));
        controllerRadialMenu = new ControllerRadialMenu(message => LoggerInstance.Warning(message));
        controllerVirtualCursor = new ControllerVirtualCursor(message => LoggerInstance.Warning(message));
        RegisterRadialActions();
        ControllerActionRegistry.Shared.SetWarningLogger(message => LoggerInstance.Warning(message));
        ControllerActionRegistry.Shared.SetActivityReporter(
            activity => mainThreadStallWatchdog?.SetActivity(activity));
        modCallbackWarningLogger = message => LoggerInstance.Warning(message);
        modCallbackActivityReporter = activity => mainThreadStallWatchdog?.SetActivity(activity);
        phoneScroller = new ControllerPhoneScroller(message => LoggerInstance.Warning(message));
        localHeldItemVisibility = new LocalHeldItemVisibility(message => LoggerInstance.Warning(message));
        onFootBodyView = new OnFootBodyViewController(OnFootBodyViewRuntime.Capture,
            message => LoggerInstance.Warning(message),
            activity => mainThreadStallWatchdog?.SetActivity(activity));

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
    }

    private void RegisterRadialActions()
    {
        ControllerActionRegistry registry = ControllerActionRegistry.Shared;
        Action<string> warn = message => LoggerInstance.Warning(message);
        radialActionRegistrations.Add(registry.Register(
            "S1CORE", "gameplay", "Chassis horn", static () => false,
            () => ChassisControllerHorn.TryHonk(warn),
            label: "Honk", category: "Vehicle", glyph: "HORN",
            isAvailable: () => chassisHornEnabled.Value && ChassisControllerHorn.IsAvailable()));
        radialActionRegistrations.Add(registry.Register(
            "S1CORE", "gameplay", "Chassis hazard lights", static () => false,
            () => ChassisControllerHazardLights.TryToggle(warn),
            label: "Hazards", category: "Vehicle", glyph: "HAZ",
            isAvailable: () => chassisHazardLightsEnabled.Value && ChassisControllerHazardLights.IsAvailable()));
        radialActionRegistrations.Add(registry.Register(
            "S1CORE", "gameplay", "SimpleCall dealer", static () => false,
            () => SimpleCallController.TryCall(warn),
            label: "Call dealer", category: "Utility", glyph: "CALL",
            isAvailable: () => simpleCallEnabled.Value && SimpleCallController.IsAvailable()));
        radialActionRegistrations.Add(registry.Register(
            "S1CORE", "gameplay", "Backpack toggle", static () => false,
            () => BackpackController.TryToggle(warn),
            label: "Toggle backpack", category: "Utility", glyph: "BAG",
            isAvailable: () => backpackControllerEnabled.Value && BackpackController.IsAvailable(warn)));
        radialActionRegistrations.Add(registry.Register(
            "S1CORE", "gameplay", "Inkubator rotate left", static () => false,
            () => InkubatorControllerRotation.TryRotate(-15f),
            label: "Rotate left", category: "Inkubator", glyph: "L",
            isAvailable: () => inkubatorControllerEnabled.Value && InkubatorControllerRotation.IsAvailable()));
        radialActionRegistrations.Add(registry.Register(
            "S1CORE", "gameplay", "Inkubator rotate right", static () => false,
            () => InkubatorControllerRotation.TryRotate(15f),
            label: "Rotate right", category: "Inkubator", glyph: "R",
            isAvailable: () => inkubatorControllerEnabled.Value && InkubatorControllerRotation.IsAvailable()));
    }

    public override void OnGUI()
    {
        if (runtimeInitialized && recoveryMode?.IsActive == true
            && stabilitySafeMode.Value == false && controllerRadialMenuEnabled.Value)
            controllerRadialMenu?.Draw();
        if (runtimeInitialized && recoveryMode?.IsActive == true
            && stabilitySafeMode.Value == false && controllerVirtualCursorEnabled.Value)
            controllerVirtualCursor?.Draw();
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
        if (typeof(T) == typeof(bool))
            return preferences.CreateEntry(PreferenceMigration.RecoveryBooleanIdentifier(identifier),
                (T)(object)false, displayName, description);
        T? legacyValue = legacyPreferences.GetEntry<T>(identifier)?.Value;
        return preferences.CreateEntry(identifier,
            PreferenceMigration.GetInitialValue(legacyValue, defaultValue), displayName, description);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RegisterSettingsMenu()
    {
        SettingsMenuIntegration.Toggle(ModName, "Emergency safe mode (restart to disable)", stabilitySafeMode);
        SettingsMenuIntegration.Toggle(ModName, "Experimental native GameInput repair", nativeGameInput);
        SettingsMenuIntegration.Toggle(ModName, "Experimental native UI input repair", nativeUiInput);
        SettingsMenuIntegration.Toggle(ModName, "Experimental phone navigation repair", phoneNavigation);
        SettingsMenuIntegration.Toggle(ModName, "Experimental first-person rendering repair", firstPersonRendering);
        SettingsMenuIntegration.Toggle(ModName, "Chassis controller horn", chassisHornEnabled);
        SettingsMenuIntegration.Toggle(ModName, "Chassis controller hazard lights", chassisHazardLightsEnabled);
        SettingsMenuIntegration.Toggle(ModName, "SimpleCall controller action", simpleCallEnabled);
        SettingsMenuIntegration.Toggle(ModName, "Backpack controller action", backpackControllerEnabled);
        SettingsMenuIntegration.Toggle(ModName, "Controller radial action menu", controllerRadialMenuEnabled);
        SettingsMenuIntegration.Toggle(ModName, "Controller virtual cursor", controllerVirtualCursorEnabled);
        SettingsMenuIntegration.Toggle(ModName, "Inkubator controller rotation", inkubatorControllerEnabled);
        SettingsMenuIntegration.Toggle(ModName, "Enable shared controller actions", controllerActionRegistryEnabled);
        SettingsMenuIntegration.Toggle(ModName, "Enable FPS cap", capEnabled);
        SettingsMenuIntegration.Slider(ModName, "FPS cap", frameRate, 30, 240);
        SettingsMenuIntegration.Toggle(ModName, "Disable VSync while FPS cap is enabled", disableVSyncForCap);
        SettingsMenuIntegration.Toggle(ModName, "Monitor frame spikes", monitorFrameSpikes);
        SettingsMenuIntegration.Toggle(ModName, "Profile S1CORE OnUpdate", profileOnUpdate);
        SettingsMenuIntegration.Toggle(ModName, "Monitor managed .NET memory", monitorManagedMemory);
        SettingsMenuIntegration.Slider(ModName, "Frame spike threshold (ms)", frameSpikeThreshold, 16, 1000);
        SettingsMenuIntegration.Toggle(ModName, "Log scene init intervals", monitorSceneInitialization);
        SettingsMenuIntegration.Toggle(ModName, "Controller phone scrolling", controllerPhoneScrolling);
        SettingsMenuIntegration.Toggle(ModName, "Allow left stick phone scrolling", controllerPhoneLeftStickScrolling);
        SettingsMenuIntegration.Slider(ModName, "Phone D-pad repeat delay (ms)", controllerPhoneDpadRepeatDelay, 100, 1500);
        SettingsMenuIntegration.Slider(ModName, "Phone D-pad repeat interval (ms)", controllerPhoneDpadRepeatInterval, 50, 1000);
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
        if (!runtimeInitialized || recoveryMode == null)
            return;
        if (recoveryMode.EnterSafeModeIfRequested(stabilitySafeMode.Value))
            EnterSafeMode();
        if (!recoveryMode.IsActive)
            return;

        UpdateMainThreadStallWatchdog();
        mainThreadStallWatchdog?.SetActivity("S1CORE.OnUpdate");
        bool profileThisUpdate = onUpdateProfiler.Begin(profileOnUpdate.Value, out long startedAt);

        try
        {
            UpdateCore();
            controllerVirtualCursor?.Tick(controllerVirtualCursorEnabled.Value,
                controllerVirtualCursorSpeed.Value, controllerVirtualCursorDeadzone.Value,
                controllerVirtualCursorAcceleration.Value);
            ScheduleExpansionMapMarkerMaintenance();
            mainThreadStallWatchdog?.SetActivity("S1CORE Harmony diagnostics");
            workScheduler?.Tick(TimeSpan.FromMilliseconds(
                    Math.Clamp(schedulerBudgetMilliseconds.Value, 1, 8)),
                maximumSteps: 32, currentScene, IsLoadingScene(currentScene));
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

        bool menuInputRouting = controllerRadialMenuEnabled.Value || controllerVirtualCursorEnabled.Value;
        NativeGameInputIntegration.SetEnabled(nativeGameInput.Value || menuInputRouting);
        NativeUiFocusHooks.SetEnabled(nativeUiInput.Value);
        if (nativeGameInput.Value || menuInputRouting)
        {
            try
            {
                NativeGameInputIntegration.Update(HarmonyInstance,
                    message => LoggerInstance.Warning(message));
                if (NativeGameInputIntegration.TryGetVerifiedAxisClearTransition(out bool shouldClear)
                    && shouldClear)
                    NativeGameInputIntegration.ClearGameplayAxes();
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning($"Native GameInput repair stopped safely after an update error ({ex.GetType().Name}: {ex.Message}); native input remains active.");
                nativeGameInput.Value = false;
            }
        }

        if (nativeUiInput.Value)
        {
            try
            {
                NativeUiFocusHooks.Update(HarmonyInstance,
                    message => LoggerInstance.Warning(message));
                NativeUiFocusHooks.SyncInputContext();
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning($"Native UI input repair stopped safely after an update error ({ex.GetType().Name}: {ex.Message}); native UI navigation remains active.");
                nativeUiInput.Value = false;
                NativeUiFocusHooks.Reset();
            }
        }

        try
        {
            PhoneHomeNavigationHooks.Update(HarmonyInstance, phoneNavigation.Value,
                message => LoggerInstance.Warning(message));
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"Phone navigation repair stopped safely after an update error ({ex.GetType().Name}: {ex.Message}); native navigation remains active.");
            phoneNavigation.Value = false;
        }

        if (firstPersonRendering.Value)
        {
            try
            {
                onFootBodyView?.Tick(true);
                localHeldItemVisibility?.Tick(true, onFootBodyView?.IsApplied == true);
            }
            catch (Exception ex)
            {
                LoggerInstance.Warning($"First-person rendering repair stopped safely after an update error ({ex.GetType().Name}: {ex.Message}); speculative rendering changes are disabled.");
                localHeldItemVisibility?.Restore();
                onFootBodyView?.Reset();
                firstPersonRendering.Value = false;
                chassisHornEnabled.Value = false;
                chassisHazardLightsEnabled.Value = false;
                simpleCallEnabled.Value = false;
                ControllerActionRegistry.Shared.SetActiveContext(null);
                ControllerActionRegistry.Shared.ResetInputState();
            }
        }
        else
        {
            localHeldItemVisibility?.Restore();
            onFootBodyView?.Tick(false);
        }

        float deltaTime = controllerPhoneScrolling.Value || monitorFrameSpikes.Value
            ? GetFrameTimeSafely()
            : 0f;
        bool needsActionContext = nativeGameInput.Value || nativeUiInput.Value || phoneNavigation.Value
            || controllerPhoneScrolling.Value || controllerActionRegistryEnabled.Value
            || controllerRadialMenuEnabled.Value || controllerVirtualCursorEnabled.Value
            || chassisHornEnabled.Value || chassisHazardLightsEnabled.Value || simpleCallEnabled.Value;
        bool actionContextAvailable = false;
        if (needsActionContext)
        {
            actionContextAvailable = PhoneUiInputContext.UpdateContextTracking(HarmonyInstance,
                message => LoggerInstance.Warning(message));
        }
        else
        {
            PhoneUiInputContext.DisableContextTracking();
        }
        actionContextAvailableThisUpdate = actionContextAvailable;
        controllerRadialMenu?.Tick(controllerRadialMenuEnabled.Value,
            actionContextAvailable, controllerRadialMenuButton.Value,
            controllerRadialMenuDeadzone.Value);
        controllerActionRuntime.Tick(
            (controllerActionRegistryEnabled.Value || controllerRadialMenuEnabled.Value)
            && actionContextAvailable);
        if (actionContextAvailable
            && (chassisHornEnabled.Value || chassisHazardLightsEnabled.Value || simpleCallEnabled.Value)
            && ControllerInputConflictPolicy.ShouldRunGameplayActions(
                controllerRadialMenu?.IsOpen == true,
                ControllerInputContextRouter.Shared.ActiveContext)
            && !IsGameInputTyping())
        {
            ChassisControllerHorn.Tick(chassisHornEnabled.Value, chassisHornButton.Value,
                inputConsumedByConflictingAction: false, message => LoggerInstance.Warning(message));
            ChassisControllerHazardLights.Tick(chassisHazardLightsEnabled.Value,
                chassisHazardLightsButton.Value, message => LoggerInstance.Warning(message));
            SimpleCallController.Tick(simpleCallEnabled.Value, simpleCallButton.Value,
                message => LoggerInstance.Warning(message));
        }
        mainThreadStallWatchdog?.SetActivity("S1CORE controller phone scrolling");
        try
        {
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
            if (!frameRateControlFailed)
                frameRateCap?.Update(capIsEnabled, targetFrameRate);
        }
        catch (Exception ex)
        {
            frameRateControlFailed = true;
            try { frameRateCap?.Restore(); }
            catch (Exception restoreException)
            {
                LoggerInstance.Warning($"Could not restore Unity frame-rate target after an error: {restoreException.Message}");
            }
            if (!frameRateWarningLogged)
            {
                frameRateWarningLogged = true;
                LoggerInstance.Warning($"FPS cap disabled after a Unity frame-rate error: {ex.GetType().Name}: {ex.Message}");
            }
        }
        try
        {
            if (!vSyncControlFailed)
                vSyncOverride?.Update(!frameRateControlFailed && capIsEnabled
                    && frameRateCap?.IsApplied == true && disableVSyncForCap.Value);
        }
        catch (Exception ex)
        {
            vSyncControlFailed = true;
            try { vSyncOverride?.Restore(); }
            catch (Exception restoreException)
            {
                LoggerInstance.Warning($"Could not restore Unity VSync after an error: {restoreException.Message}");
            }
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

        if (frameRateCap != null && !frameRateControlFailed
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

    private static bool IsGameInputTyping()
    {
        try
        {
            Type? gameInput = RuntimeGameInputType.Value;
            return gameInput == null
                || OnFootBodyViewRuntime.ReadMember(gameInput, null, "IsTyping", isStatic: true) is not false;
        }
        catch
        {
            return true;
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

    private void EnterSafeMode()
    {
        controllerRadialMenu?.Close();
        controllerVirtualCursor?.Shutdown();
        nativeGameInput.Value = false;
        nativeUiInput.Value = false;
        phoneNavigation.Value = false;
        firstPersonRendering.Value = false;
        chassisHornEnabled.Value = false;
        chassisHazardLightsEnabled.Value = false;
        simpleCallEnabled.Value = false;
        backpackControllerEnabled.Value = false;
        controllerActionRegistryEnabled.Value = false;
        void Cleanup(string operation, Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                LoggerInstance.Warning($"Safe-mode cleanup failed for {operation} ({ex.GetType().Name}); restart the game.");
            }
        }

        Cleanup("mod profiling", () => modCallbackProfiler.Shutdown(HarmonyInstance,
            modCallbackWarningLogger ?? (_ => { }), modCallbackActivityReporter ?? (_ => { })));
        Cleanup("S1CORE Harmony hooks", () => HarmonyInstance.UnpatchSelf());
        Cleanup("focus and input contexts", () =>
        {
            PhoneUiInputContext.Reset();
            ControllerUiFocusManager.Shared.Reset();
            ControllerInputContextRouter.Shared.Reset();
            ControllerActionRegistry.Shared.SetActiveContext(null);
            ControllerActionRegistry.Shared.ResetInputState();
        });
        Cleanup("first-person state", () =>
        {
            FirstPersonSelfImpactGuard.Configure(false);
            OnFootFirstPersonCameraOffset.Configure(false, 0, 0);
            localHeldItemVisibility?.Restore();
            onFootBodyView?.Reset();
        });
        Cleanup("frame-rate settings", RestoreCap);
        Cleanup("diagnostic work", () =>
        {
            workScheduler?.CancelOwner("diagnostic");
            workScheduler?.CancelOwner("gameplay-maintenance");
            ExpansionMapMarkers.Shutdown();
            nextMapMarkerMaintenanceAt = 0;
            mainThreadStallWatchdog?.Dispose();
            mainThreadStallWatchdog = null;
        });
        LoggerInstance.Msg("Emergency safe mode activated. Restart is required to enable optional features again.");
    }

    public override void OnDeinitializeMelon()
    {
        runtimeInitialized = false;
        controllerRadialMenu?.Close();
        controllerVirtualCursor?.Shutdown();
        foreach (IDisposable registration in radialActionRegistrations)
            registration.Dispose();
        radialActionRegistrations.Clear();
        if (recoveryMode?.IsActive != true)
            return;

        modCallbackProfiler.Shutdown(HarmonyInstance,
            modCallbackWarningLogger ?? (_ => { }),
            modCallbackActivityReporter ?? (_ => { }));
        ControllerUiFocusManager.Shared.Reset();
        workScheduler?.CancelOwner("diagnostic");
        workScheduler = null;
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
        controllerRadialMenu?.Close();
        controllerVirtualCursor?.Shutdown();
        if (recoveryMode?.IsActive != true || stabilitySafeMode.Value)
            return;
        if (!string.Equals(currentScene, sceneName, StringComparison.Ordinal))
            workScheduler?.CancelScene(currentScene);
        currentScene = sceneName;
        controllerPatternScanStarted = false;
        controllerPatternScanComplete = false;
        controllerInputFindings.Clear();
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

    private static bool IsLoadingScene(string sceneName)
        => sceneName.Contains("loading", StringComparison.OrdinalIgnoreCase);

    public override void OnSceneWasInitialized(int buildIndex, string sceneName)
    {
        if (recoveryMode?.IsActive != true || stabilitySafeMode.Value)
            return;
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
            if (workScheduler == null
                || !workScheduler.Submit("diagnostic", "controller-input-inventory", currentScene,
                    ScheduledWorkPriority.Low, TimeSpan.FromSeconds(10),
                    CollectControllerInputFindings().GetEnumerator()))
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
        if (workScheduler == null
            || !workScheduler.Submit("diagnostic", $"harmony-{name}", currentScene,
                ScheduledWorkPriority.Low, TimeSpan.FromSeconds(10), scan.GetEnumerator()))
        {
            LoggerInstance.Msg($"Harmony {name} scan not started: S1CORE may be shutting down.");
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
        if (workScheduler?.Snapshot() is { } workSummary)
            LoggerInstance.Msg($"Optional maintenance scheduler: submitted {workSummary.Submitted}, coalesced {workSummary.Coalesced}, completed {workSummary.Completed}, failed {workSummary.Failed}, cancelled {workSummary.Cancelled}, scene-cancelled {workSummary.SceneCancelled}, pending {workSummary.Pending}; last/max tick {workSummary.LastTickMilliseconds:F3}/{workSummary.MaxTickMilliseconds:F3} ms.");
        if (modCallbackProfiler.Enabled)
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
            string[] callbackTimings = modCallbackProfiler.Enabled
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
                    modCallbackProfilingEnabled = modCallbackProfiler.Enabled,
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
