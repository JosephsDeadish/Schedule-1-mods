using CompatibilityHelper;

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

var stats = new FrameStatistics(1000);
stats.Add(double.NaN, 100);
stats.Add(double.PositiveInfinity, 100);
stats.Add(0, 100);
stats.Add(-1, 100);
Check(stats.Count == 0, "Invalid frame times must be ignored.");
for (int i = 0; i < 999; i++)
    stats.Add(10, 100);
stats.Add(100, 100);
Check(stats.Count == 1000 && stats.Spikes == 1, "Threshold counting failed.");
Check(stats.TotalMilliseconds == 10090 && stats.MaxMilliseconds == 100, "Frame aggregation failed.");
Check(Math.Abs(stats.LowFps(0.001)!.Value - 10) < 0.0001, "0.1% low calculation failed.");
Check(Math.Abs(stats.LowFps(0.01)!.Value - (10000d / 190)) < 0.0001, "1% low calculation failed.");
var lows = stats.LowFpsSummary();
Check(lows.OnePercent == stats.LowFps(0.01) && lows.TenthPercent == stats.LowFps(0.001),
    "Combined low FPS calculations must match the individual calculations.");
stats.Add(20, 100);
Check(stats.Count == 1001 && stats.RecentCount == 1000, "Recent samples must be bounded.");
stats.Reset();
Check(stats.Count == 0 && stats.RecentCount == 0 && stats.LowFps(0.01) == null, "Reset failed.");
for (int i = 0; i < 99; i++)
    stats.Add(10, 100);
Check(stats.LowFps(0.01) == null && stats.LowFps(0.001) == null, "Insufficient samples must not produce a low FPS.");
stats.Add(20, 100);
Check(stats.LowFps(0.01) == 50 && stats.LowFps(0.001) == null, "Minimum sample requirements failed.");
Check(stats.LowFpsSummary() == (50d, null), "Combined low FPS sample thresholds failed.");
Console.WriteLine("Frame statistics checks passed.");

int targetFrameRate = 60;
var cap = new FrameRateCapController(() => targetFrameRate, value => targetFrameRate = value);
cap.Update(true, 120);
Check(targetFrameRate == 120, "Enabling the cap must set the requested target.");
targetFrameRate = 90;
cap.Update(true, 120);
Check(targetFrameRate == 120, "The cap must reassert its target after an external change.");
cap.Update(true, 144);
Check(targetFrameRate == 144, "Changing the cap target must apply the new value.");
cap.Update(false, 144);
Check(targetFrameRate == 60, "Disabling the cap must restore the value captured before enabling.");
cap.Update(true, 120);
targetFrameRate = 90;
cap.Update(false, 120);
Check(targetFrameRate == 90, "Disabling the cap must not overwrite an external value.");
Console.WriteLine("FPS cap checks passed.");

string patchDescription = PatchSnapshotFormatting.Format("transpiler", "mod.id", typeof(string).GetMethod(nameof(string.ToString), Type.EmptyTypes), 400, 2, new[] { "other.mod" }, Array.Empty<string>());
Check(patchDescription.Contains("transpiler | owner: mod.id"), "Patch category and owner must be reported.");
Check(patchDescription.Contains("System.String") && patchDescription.Contains("priority: 400 | index: 2"), "Patch identity and ordering metadata must be reported.");
Check(patchDescription.Contains("before: other.mod | after: -"), "Patch ordering constraints must be reported.");
string unknownPatch = PatchSnapshotFormatting.Format("prefix", null, null, 0, 0, null, null);
Check(unknownPatch.Contains("owner: (unknown) | patch: (unknown)") && unknownPatch.Contains("before: - | after: -"), "Missing patch metadata must be handled.");
Console.WriteLine("Patch snapshot formatting checks passed.");

bool optionalFeatureRan = false;
Check(OptionalFeature.TryRun(() => optionalFeatureRan = true, _ => throw new InvalidOperationException()),
    "Available optional features must run successfully.");
Check(optionalFeatureRan, "The optional feature action did not run.");

bool failureReported = false;
bool optionalFeatureAvailable = OptionalFeature.TryRun(
    () => throw new FileNotFoundException("Optional dependency missing."),
    ex => failureReported = ex is FileNotFoundException);
Check(!optionalFeatureAvailable && failureReported,
    "Unavailable optional features must report the failure without propagating it.");
Console.WriteLine("Optional feature isolation checks passed.");

Check(PreferenceMigration.GetInitialValue<bool>(true, false),
    "Existing preference values must be retained during category migration.");
Check(!PreferenceMigration.GetInitialValue<bool>(false, true),
    "Explicitly disabled legacy preferences must remain disabled during migration.");
Check(PreferenceMigration.GetInitialValue<int>(null, 60) == 60,
    "New preferences must use their configured defaults.");
Console.WriteLine("Preference migration checks passed.");

bool? chassisPreference = true;
bool chassisPreferenceChanged = false;
int preferenceReadCount = 0;
var firstPersonBridge = new OptionalPreferenceBridge(
    () =>
    {
        preferenceReadCount++;
        return chassisPreference;
    },
    value =>
    {
        chassisPreference = value;
        chassisPreferenceChanged = true;
    },
    preferenceAlreadyConfigured: false,
    initialRequestedValue: false);
Check(firstPersonBridge.Synchronize(false) == true && !chassisPreferenceChanged,
    "A new integration setting must inherit an existing Chassis preference.");
firstPersonBridge.Synchronize(true);
firstPersonBridge.Synchronize(true);
Check(preferenceReadCount == 2,
    "An unchanged setting must not repeatedly poll the optional mod preference.");
var configuredFirstPersonBridge = new OptionalPreferenceBridge(
    () => chassisPreference,
    value =>
    {
        chassisPreference = value;
        chassisPreferenceChanged = true;
    },
    preferenceAlreadyConfigured: true,
    initialRequestedValue: false);
configuredFirstPersonBridge.Synchronize(false);
Check(chassisPreference == false && chassisPreferenceChanged,
    "An explicitly configured S1CORE setting must update the Chassis preference.");
chassisPreference = true;
chassisPreferenceChanged = false;
configuredFirstPersonBridge.Synchronize(false);
Check(chassisPreference == true && !chassisPreferenceChanged,
    "The bridge must not repeatedly override Chassis changes when S1CORE's toggle is unchanged.");
chassisPreference = false;
chassisPreferenceChanged = false;
configuredFirstPersonBridge.Synchronize(true);
Check(chassisPreference == true && chassisPreferenceChanged,
    "Changing the S1CORE toggle must update Chassis's preference.");
bool? delayedChassisPreference = null;
var delayedFirstPersonBridge = new OptionalPreferenceBridge(
    () => delayedChassisPreference,
    value => delayedChassisPreference = value,
    preferenceAlreadyConfigured: false,
    initialRequestedValue: false);
Check(delayedFirstPersonBridge.Synchronize(false) == null,
    "A missing optional preference must be ignored until its mod is loaded.");
delayedChassisPreference = true;
Check(delayedFirstPersonBridge.Synchronize(false) == true,
    "A late-loaded optional mod preference must initialize the integration setting.");
Console.WriteLine("Optional preference bridge checks passed.");

var pressedAction = new FakeControllerAction(true, "A");
var actionReference = new FakeControllerActionReference(pressedAction);
Check(ControllerCompatibility.WasActionPressedThisFrame(actionReference),
    "Controller action references must report a pressed action.");
Check(!ControllerCompatibility.WasActionPressedThisFrame(new FakeControllerAction(false, "B")),
    "Unpressed actions must remain false.");
Check(ControllerCompatibility.GetBindingDisplayString(actionReference) == "Gamepad:A",
    "Controller action references must expose a binding label for the selected control scheme.");
Check(!ControllerCompatibility.WasActionPressedThisFrame(null)
    && ControllerCompatibility.GetBindingDisplayString(null) == null,
    "Missing action references must be handled without throwing.");
Check(ControllerCompatibility.GetBindingDisplayString(new UnityEngine.InputSystem.InputAction(), "Gamepad")
    == "binding:Gamepad",
    "Unity Input System binding display must be requested for the chosen control scheme.");
Check(!ControllerCompatibility.IsControllerConnected,
    "Controller detection must handle no connected gamepad.");
UnityEngine.InputSystem.Gamepad.current = new UnityEngine.InputSystem.Gamepad();
Check(ControllerCompatibility.IsControllerConnected,
    "Controller detection must recognize the current gamepad.");
var gamepadAction = new FakeControllerAction(true, "A", UnityEngine.InputSystem.Gamepad.current);
Check(ControllerCompatibility.WasGamepadActionPressedThisFrame(gamepadAction),
    "Controller-specific action checks must accept a pressed action driven by a gamepad.");
Check(ControllerCompatibility.GetBindingDisplayStringForCurrentInput(gamepadAction) == "Gamepad:A",
    "Prompt text must use the gamepad binding while a controller is connected.");
var keyboardAction = new FakeControllerAction(true, "E", new object());
Check(!ControllerCompatibility.WasGamepadActionPressedThisFrame(keyboardAction),
    "Controller-specific action checks must reject actions driven by a non-gamepad.");
UnityEngine.InputSystem.Gamepad.current = null;
Check(ControllerCompatibility.GetBindingDisplayStringForCurrentInput(keyboardAction) == "Keyboard&Mouse:E",
    "Prompt text must use the keyboard binding when no controller is connected.");
Console.WriteLine("Controller action adapter checks passed.");

Check(Math.Abs(ControllerScrollMath.Advance(0.5f, 0, true, false, 1f) - 0.62f) < 0.0001f,
    "D-pad up must advance phone scroll by one step.");
Check(Math.Abs(ControllerScrollMath.Advance(0.5f, 0, false, true, 1f) - 0.38f) < 0.0001f,
    "D-pad down must move phone scroll by one step.");
Check(Math.Abs(ControllerScrollMath.Advance(0.5f, 0.5f, false, false, 0.1f) - 0.575f) < 0.0001f,
    "Left-stick scrolling must be proportional to the frame interval.");
Check(ControllerScrollMath.Advance(0.5f, 0.1f, false, false, 0.1f) == 0.5f,
    "Small stick input inside the dead zone must not scroll.");
Check(ControllerScrollMath.Advance(0.98f, 0, true, false, 1f) == 1f
    && ControllerScrollMath.Advance(0.02f, 0, false, true, 1f) == 0f,
    "Phone scrolling must remain within the normalized bounds.");
Check(ControllerScrollMath.Advance(0.5f, 1, false, false, float.NaN) == 0.5f,
    "Invalid frame intervals must not cause phone scrolling.");
Console.WriteLine("Controller phone scroll checks passed.");

var scrollingPad = new UnityEngine.InputSystem.Gamepad();
UnityEngine.InputSystem.Gamepad.current = scrollingPad;
var scrollRect = new UnityEngine.UI.ScrollRect();
scrollRect.gameObject.transform.Component = scrollRect;
UnityEngine.Object.Objects = new object[] { scrollRect };
UnityEngine.Object.SearchCount = 0;
UnityEngine.EventSystems.EventSystem.current = new UnityEngine.EventSystems.EventSystem
{
    currentSelectedGameObject = scrollRect.gameObject
};
var scroller = new ControllerPhoneScroller(message => throw new InvalidOperationException(message));
scrollingPad.leftStick.value = new UnityEngine.InputSystem.FakeVector { x = 1 };
scrollingPad.dpad.left.wasPressedThisFrame = true;
scroller.Tick(true, 0.016f);
Check(scrollRect.Writes == 0 && UnityEngine.Object.SearchCount == 0,
    "Horizontal-only controller input must not search for or scroll phone lists.");
scrollingPad.dpad.left.wasPressedThisFrame = false;
scrollingPad.leftStick.value = new UnityEngine.InputSystem.FakeVector { y = 1 };
scroller.Tick(true, 0.016f);
Check(scrollRect.Writes == 1 && UnityEngine.Object.SearchCount == 0,
    "A selected phone list must scroll without a global search.");
UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject = null;
scroller.Tick(true, 0.016f);
Check(scrollRect.Writes == 2 && UnityEngine.Object.SearchCount == 1,
    "An unselected phone list must use a fallback search.");
scroller.Tick(true, 0.016f);
Check(scrollRect.Writes == 3 && UnityEngine.Object.SearchCount == 1,
    "The fallback search must be cached while scrolling.");
scroller.Tick(false, 0.016f);
scroller.Tick(true, 0.016f);
Check(UnityEngine.Object.SearchCount == 2, "Re-enabling phone scrolling must refresh the fallback list.");
UnityEngine.InputSystem.Gamepad.current = null;
UnityEngine.EventSystems.EventSystem.current = null;
Console.WriteLine("Controller phone scroller checks passed.");

SettingsMenuIntegration.Invoke(typeof(FakeSettingsApi), "slider", "S1CORE", "FPS cap", new object(), 30, 240);
Check(FakeSettingsApi.LastCall == "slider:S1CORE:FPS cap:30:240:False",
    "Optional UI integration must bind methods with optional trailing parameters.");
bool missingOptionalMethodReported = false;
try
{
    SettingsMenuIntegration.Invoke(typeof(FakeSettingsApi), "missing", "S1CORE");
}
catch (MissingMethodException)
{
    missingOptionalMethodReported = true;
}
Check(missingOptionalMethodReported, "Unavailable settings integration methods must be explicit.");
Console.WriteLine("Optional settings UI binding checks passed.");

Check(VehicleAwakeDiagnosticFormatting.Describe(null) == "(unknown instance)",
    "Missing vehicle instances must produce a safe diagnostic label.");
Check(VehicleAwakeDiagnosticFormatting.Describe(new FakeVehicleComponent())
    == "FakeVehicleComponent ('RainVehicle(Clone)'); attached components: FakeVehicleComponentMarker, FakeVehicleCollider",
    "Vehicle diagnostics must capture the game-object name and attached component types.");
Console.WriteLine("Vehicle Awake diagnostic formatting checks passed.");

sealed class FakeControllerActionReference(FakeControllerAction action)
{
    public FakeControllerAction action { get; } = action;
}

sealed class FakeControllerAction(bool pressed, string binding, object? device = null)
{
    public bool WasPressedThisFrame() => pressed;
    public string GetBindingDisplayString(string controlScheme) => $"{controlScheme}:{binding}";
    public FakeControl? activeControl => device == null ? null : new FakeControl(device);
}

sealed class FakeControl(object device)
{
    public object device { get; } = device;
}

static class FakeSettingsApi
{
    public static string? LastCall { get; private set; }

    public static void slider(string mod, string label, object preference, int minimum, int maximum, bool wholeNumbers = false)
        => LastCall = $"slider:{mod}:{label}:{minimum}:{maximum}:{wholeNumbers}";
}

sealed class FakeVehicleComponent
{
    public FakeVehicleGameObject gameObject { get; } = new();
}

sealed class FakeVehicleGameObject
{
    public string name => "RainVehicle(Clone)";
    public object[] GetComponents(Type type) => new object[] { new FakeVehicleComponentMarker(), new FakeVehicleCollider() };
}

sealed class FakeVehicleComponentMarker
{
}

sealed class FakeVehicleCollider
{
}
