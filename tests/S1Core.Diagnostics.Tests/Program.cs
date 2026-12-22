using CompatibilityHelper;

RecoveryModeTests.Run();
ExpansionLandmarkMarkerTests.Run();
ControllerInputPatternScannerTests.Run();
PhoneHomeNavigationTests.Run();
PhoneUiOpenStateTests.Run();
ControllerUiFocusManagerTests.Run();
ControllerInputContextRouterTests.Run();
ControllerVirtualCursorTests.Run();
BackpackControllerTests.Run();
NestedScrollToSelectionTests.Run();
Check(InkubatorRotationMath.DeltaDegrees(true, false, 0.1f) == -9f,
    "Inkubator's left shoulder must rotate the preview left at 90 degrees per second.");
Check(InkubatorRotationMath.DeltaDegrees(false, true, 0.1f) == 9f,
    "Inkubator's right shoulder must rotate the preview right at 90 degrees per second.");
Check(InkubatorRotationMath.DeltaDegrees(true, true, 0.1f) == 0
    && InkubatorRotationMath.DeltaDegrees(true, false, float.NaN) == 0,
    "Conflicting shoulder input and invalid frame intervals must not rotate the preview.");
var heldItemRendererVisibility = new ConditionalRendererVisibility();
object heldItemOwner = new();
bool heldItemRendererEnabled = true;
heldItemRendererVisibility.Apply(heldItemOwner, new[]
{
    ((Func<bool>)(() => heldItemRendererEnabled),
        (Action<bool>)(value => heldItemRendererEnabled = value))
});
Check(!heldItemRendererEnabled, "An owned local held-item renderer must be hidden in body view.");
heldItemRendererEnabled = true;
heldItemRendererVisibility.Restore();
Check(heldItemRendererEnabled, "Renderer restoration must preserve a change made by another mod.");
heldItemRendererVisibility.Apply(heldItemOwner, new[]
{
    ((Func<bool>)(() => heldItemRendererEnabled),
        (Action<bool>)(value => heldItemRendererEnabled = value))
});
heldItemRendererVisibility.Restore();
Check(heldItemRendererEnabled, "An unchanged locally hidden renderer must be restored.");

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
FrameStatisticsScratchTests.Run();
FrameStatisticsStallTests.Run();
ManagedMemoryDiagnosticsTests.Run();
CooperativeHarmonyTests.Run();
MainThreadWorkSchedulerTests.Run();

int targetFrameRate = 60;
int capWrites = 0;
var cap = new FrameRateCapController(() => targetFrameRate, value => { targetFrameRate = value; capWrites++; });
cap.Update(true, 120);
Check(targetFrameRate == 120, "Enabling the cap must set the requested target.");
cap.Update(false, 120);
Check(targetFrameRate == 60, "Disabling an uncontested cap must restore the prior value.");
cap.Update(true, 120);
capWrites = 0;
targetFrameRate = 90;
cap.Update(true, 120);
cap.Update(true, 120);
Check(targetFrameRate == 90 && capWrites == 0 && cap.YieldedToExternalChange && !cap.IsApplied,
    "The cap must yield without repeated writes after an external change.");
cap.Update(true, 144);
Check(targetFrameRate == 144 && cap.IsApplied && !cap.YieldedToExternalChange,
    "Changing the cap target must explicitly reacquire control.");
cap.Update(false, 144);
Check(targetFrameRate == 90, "Disabling the cap must restore the value captured before reacquiring control.");
cap.Update(true, 120);
targetFrameRate = 90;
cap.Update(false, 120);
Check(targetFrameRate == 90, "Disabling the cap must not overwrite an external value.");
cap.Update(true, 120);
Check(targetFrameRate == 120, "Disabling and re-enabling the cap must allow it to acquire control.");
cap.Update(false, 120);
Check(targetFrameRate == 90, "Restoring the reacquired cap must preserve the prior external value.");

int readOnlyFrameRate = 60;
int frameRateReads = 0;
var readOnlyCap = new FrameRateCapController(() =>
{
    frameRateReads++;
    return readOnlyFrameRate;
}, value => { readOnlyFrameRate = value; });
readOnlyCap.Update(true, 120);
Check(frameRateReads == 1,
    "First acquisition must reuse its external-value read and need not reread after a successful write.");
frameRateReads = 0;
readOnlyCap.Update(true, 120);
Check(frameRateReads == 1,
    "Applied frame-rate updates must perform one external-value read per frame.");
readOnlyCap.Update(false, 120);

int failureFrameRate = 60;
bool failCapWrite = true;
var failingCap = new FrameRateCapController(() => failureFrameRate, value =>
{
    failureFrameRate = value;
    if (failCapWrite)
    {
        failCapWrite = false;
        throw new InvalidOperationException("simulated failure after write");
    }
});
try
{
    failingCap.Update(true, 120);
    throw new InvalidOperationException("Expected a failed frame-rate write.");
}
catch (InvalidOperationException ex) when (ex.Message == "simulated failure after write") { }
Check(failureFrameRate == 120 && failingCap.IsApplied,
    "A failed write may have changed the setting and must retain restoration state.");
failingCap.Restore();
Check(failureFrameRate == 60 && !failingCap.IsApplied,
    "A frame-rate write that throws after applying must remain restorable.");

failCapWrite = true;
try { failingCap.Update(true, 120); }
catch (InvalidOperationException ex) when (ex.Message == "simulated failure after write") { }
failureFrameRate = 90;
failingCap.Restore();
Check(failureFrameRate == 90, "Rollback after a failed write must preserve a subsequent external change.");
Console.WriteLine("FPS cap checks passed.");

int vSyncCount = 2;
int vSyncWrites = 0;
var vSync = new VSyncOverride(() => vSyncCount, value => { vSyncCount = value; vSyncWrites++; });
vSync.Update(false);
Check(vSyncCount == 2 && vSyncWrites == 0, "A disabled VSync override must not change VSync.");
vSync.Update(true);
Check(vSyncCount == 0, "The enabled VSync override must disable VSync.");
vSync.Update(true);
Check(vSyncWrites == 1, "An unchanged VSync setting must not be written repeatedly.");
vSyncCount = 1;
vSync.Update(true);
vSync.Update(true);
Check(vSyncCount == 1 && vSyncWrites == 1 && vSync.YieldedToExternalChange,
    "The VSync override must yield without repeated writes after an external change.");
vSync.Update(false);
Check(vSyncCount == 1, "Disabling a yielded override must preserve the external VSync count.");
vSync.Update(true);
Check(vSyncCount == 0, "Toggling the override must explicitly reacquire VSync control.");
vSyncCount = 1;
vSync.Restore();
Check(vSyncCount == 1, "Restoring VSync must not overwrite an external setting.");
vSync.Update(true);
vSync.Restore();
Check(vSyncCount == 1, "Shutting down while overriding VSync must restore the previous count.");

int failedVSyncCount = 2;
bool failVSyncWrite = true;
var failingVSync = new VSyncOverride(() => failedVSyncCount, value =>
{
    failedVSyncCount = value;
    if (failVSyncWrite)
    {
        failVSyncWrite = false;
        throw new InvalidOperationException("simulated VSync failure after write");
    }
});
try
{
    failingVSync.Update(true);
    throw new InvalidOperationException("Expected a failed VSync write.");
}
catch (InvalidOperationException ex) when (ex.Message == "simulated VSync failure after write") { }
failingVSync.Restore();
Check(failedVSyncCount == 2, "A VSync write that throws after applying must remain restorable.");
Console.WriteLine("VSync override checks passed.");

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
Check(Math.Abs(ControllerScrollMath.AdvanceHorizontal(0.5f, 1, 0.1f) - 0.65f) < 0.0001f,
    "Right-stick horizontal scrolling must advance by the bounded frame interval.");
Check(ControllerScrollMath.AdvanceHorizontal(0.5f, 0.1f, 0.1f) == 0.5f
    && ControllerScrollMath.AdvanceHorizontal(0.5f, 1, float.NaN) == 0.5f,
    "Horizontal deadzones and invalid elapsed time must prevent scrolling.");
Check(ControllerScrollMath.AdvanceHorizontal(0.98f, 1, 0.1f) == 1
    && ControllerScrollMath.AdvanceHorizontal(0.02f, -1, 0.1f) == 0,
    "Horizontal normalized positions must remain clamped.");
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
Check(scrollRect.Writes == 2 && UnityEngine.Object.SearchCount == 1
    && UnityEngine.Object.IncludeInactive == false,
    "An unselected phone list must use an active-only fallback search.");
scroller.Tick(true, 0.016f);
Check(scrollRect.Writes == 3 && UnityEngine.Object.SearchCount == 1,
    "The fallback search must be cached while scrolling.");
var replacementScrollRect = new UnityEngine.UI.ScrollRect();
scrollRect.gameObject.activeInHierarchy = false;
UnityEngine.Object.Objects = new object[] { replacementScrollRect };
scrollingPad.leftStick.value = new UnityEngine.InputSystem.FakeVector();
for (int i = 0; i < 6; i++)
    scroller.Tick(true, 0.1f);
Check(UnityEngine.Object.SearchCount == 1, "Idle frames must not search for phone lists.");
scrollingPad.leftStick.value = new UnityEngine.InputSystem.FakeVector { y = 1 };
scroller.Tick(true, 0.016f);
Check(UnityEngine.Object.SearchCount == 2 && replacementScrollRect.Writes == 1,
    "Scrolling after an idle UI change must refresh the expired fallback list immediately.");
scroller.Tick(false, 0.016f);
scroller.Tick(true, 0.016f);
Check(UnityEngine.Object.SearchCount == 3, "Re-enabling phone scrolling must refresh the fallback list.");

int scrollerWarnings = 0;
var retryScroller = new ControllerPhoneScroller(_ => scrollerWarnings++);
UnityEngine.Object.SearchCount = 0;
UnityEngine.Object.ThrowOnSearch = true;
retryScroller.Tick(true, 0.1f);
for (int i = 0; i < 4; i++)
    retryScroller.Tick(true, 0.1f);
Check(UnityEngine.Object.SearchCount == 1 && scrollerWarnings == 1,
    "A failed search must not retry on every held-input frame.");
for (int i = 0; i < 200; i++)
    retryScroller.Tick(true, 0.1f);
Check(UnityEngine.Object.SearchCount is >= 6 and <= 9 && scrollerWarnings == 1,
    "Persistent failures must retry with a bounded backoff and only one warning.");
UnityEngine.Object.ThrowOnSearch = false;
int writesBeforeRecovery = replacementScrollRect.Writes;
for (int i = 0; i < 41; i++)
    retryScroller.Tick(true, 0.1f);
Check(replacementScrollRect.Writes > writesBeforeRecovery,
    "Scrolling must recover after the failure clears without toggling the setting.");

UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject = replacementScrollRect.gameObject;
replacementScrollRect.gameObject.transform.Component = replacementScrollRect;
replacementScrollRect.verticalNormalizedPosition = 0.5f;
replacementScrollRect.ThrowOnWrite = true;
retryScroller.Tick(true, 0.1f);
replacementScrollRect.ThrowOnWrite = false;
writesBeforeRecovery = replacementScrollRect.Writes;
retryScroller.Tick(true, 0.1f);
Check(replacementScrollRect.Writes == writesBeforeRecovery,
    "Exceptions from selected lists must also pause retries.");
for (int i = 0; i < 5; i++)
    retryScroller.Tick(true, 0.1f);
Check(replacementScrollRect.Writes > writesBeforeRecovery,
    "Successful recovery must reset the backoff for a subsequent failure.");

replacementScrollRect.ThrowOnWrite = true;
retryScroller.Tick(true, 0.1f);
replacementScrollRect.ThrowOnWrite = false;
writesBeforeRecovery = replacementScrollRect.Writes;
retryScroller.Tick(false, 0.016f);
retryScroller.Tick(true, 0.016f);
Check(replacementScrollRect.Writes == writesBeforeRecovery + 1 && scrollerWarnings == 1,
    "Toggling the setting must immediately retry without repeating the warning.");

UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject = null;
var il2CppScrollRect = new UnityEngine.UI.ScrollRect();
FakeIl2CppOnlySearch.Objects = new object[] { il2CppScrollRect };
FakeIl2CppOnlySearch.SearchCount = 0;
var il2CppWarnings = new List<string>();
var il2CppScroller = new ControllerPhoneScroller(il2CppWarnings.Add, typeof(FakeIl2CppOnlySearch));
Il2CppInterop.Runtime.Il2CppType.ReturnNull = true;
il2CppScroller.Tick(true, 0.1f);
Check(FakeIl2CppOnlySearch.SearchCount == 0 && il2CppWarnings.Count == 1,
    "An unsuccessful IL2CPP type conversion must warn without invoking the search.");
Il2CppInterop.Runtime.Il2CppType.ReturnNull = false;
for (int i = 0; i < 6; i++)
    il2CppScroller.Tick(true, 0.1f);
Check(FakeIl2CppOnlySearch.SearchCount == 1 && il2CppScrollRect.Writes > 0
    && FakeIl2CppOnlySearch.ReceivedType == typeof(UnityEngine.UI.ScrollRect)
    && !FakeIl2CppOnlySearch.IncludeInactive && il2CppWarnings.Count == 1,
    "IL2CPP-only fallback searches must convert the scroll rect type and recover after conversion fails.");
Check(ControllerPhoneScroller.FindObjectSearchMethod(typeof(FakeBothSearchOverloads))!
        .GetParameters()[0].ParameterType == typeof(Type),
    "Managed type overloads must take precedence over IL2CPP overloads.");
var singleArgumentScroller = new ControllerPhoneScroller(
    message => throw new InvalidOperationException(message), typeof(FakeIl2CppSingleArgumentSearch));
singleArgumentScroller.Tick(true, 0.1f);
Check(FakeIl2CppSingleArgumentSearch.ReceivedType == typeof(UnityEngine.UI.ScrollRect),
    "IL2CPP searches without an include-inactive parameter must be supported.");

var dynamicRect = new UnityEngine.UI.ScrollRect();
dynamicRect.gameObject.transform.Component = dynamicRect;
UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject = null;
UnityEngine.Object.Objects = new object[] { dynamicRect };
var inputWarnings = new List<string>();
var inputScroller = new ControllerPhoneScroller(inputWarnings.Add);
UnityEngine.InputSystem.Gamepad.current = null;
inputScroller.Tick(true, 0.1f);
Check(dynamicRect.Writes == 0, "A missing controller must not scroll.");

var firstPad = new UnityEngine.InputSystem.Gamepad();
UnityEngine.InputSystem.Gamepad.current = firstPad;
firstPad.leftStick.value = new UnityEngine.InputSystem.FakeVector { y = 0.5f };
inputScroller.Tick(true, 0.1f);
firstPad.leftStick.value = new UnityEngine.InputSystem.FakeVector { y = -0.5f };
inputScroller.Tick(true, 0.1f);
Check(Math.Abs(dynamicRect.verticalNormalizedPosition - 0.5f) < 0.0001f,
    "Repeated reads must observe changing stick values.");

var secondPad = new UnityEngine.InputSystem.Gamepad();
secondPad.dpad.up.wasPressedThisFrame = true;
UnityEngine.InputSystem.Gamepad.current = secondPad;
inputScroller.Tick(true, 0.1f);
Check(Math.Abs(dynamicRect.verticalNormalizedPosition - 0.62f) < 0.0001f,
    "Replacing a controller with another of the same type must read its current controls.");
secondPad.dpad.up.wasPressedThisFrame = false;
secondPad.dpad.down.wasPressedThisFrame = true;
inputScroller.Tick(true, 0.1f);
Check(Math.Abs(dynamicRect.verticalNormalizedPosition - 0.5f) < 0.0001f,
    "Repeated reads must observe changing button state.");

var alternateButton = new UnityEngine.InputSystem.AlternateButton { Pressed = true };
var alternateDpad = new UnityEngine.InputSystem.AlternateDpad { up = alternateButton };
var alternateStick = new UnityEngine.InputSystem.AlternateStick
{
    DynamicValue = new UnityEngine.InputSystem.PropertyVector { y = 0.5f }
};
var alternatePad = new UnityEngine.InputSystem.AlternateGamepad
{
    dpad = alternateDpad,
    leftStick = alternateStick
};
UnityEngine.InputSystem.Gamepad.current = alternatePad;
inputScroller.Tick(true, 0.1f);
Check(Math.Abs(dynamicRect.verticalNormalizedPosition - 0.62f) < 0.0001f,
    "Different controller, control and property-vector types must be read correctly.");
alternateButton.Pressed = false;
alternateStick.DynamicValue = new UnityEngine.InputSystem.FakeVector { y = -0.5f };
inputScroller.Tick(true, 0.1f);
Check(Math.Abs(dynamicRect.verticalNormalizedPosition - 0.545f) < 0.0001f,
    "Vector type and button state changes must be observed without replacing the controls.");
alternateDpad.up = new UnityEngine.InputSystem.FakeButton { wasPressedThisFrame = true };
alternatePad.leftStick = new UnityEngine.InputSystem.FakeStick();
inputScroller.Tick(true, 0.1f);
Check(Math.Abs(dynamicRect.verticalNormalizedPosition - 0.665f) < 0.0001f,
    "Changing control types on an existing controller must use their own metadata.");
alternatePad.dpad = null!;
alternateStick.DynamicValue = new object();
alternatePad.leftStick = alternateStick;
int writesWithoutControls = dynamicRect.Writes;
inputScroller.Tick(true, 0.1f);
Check(dynamicRect.Writes == writesWithoutControls && inputWarnings.Count == 0,
    "Missing optional input members must be ignored.");

alternatePad.dpad = alternateDpad;
alternateDpad.up = alternateButton;
alternateButton.Pressed = true;
alternateButton.ThrowOnRead = true;
inputScroller.Tick(true, 0.1f);
alternateButton.ThrowOnRead = false;
inputScroller.Tick(true, 0.1f);
Check(dynamicRect.Writes == writesWithoutControls && inputWarnings.Count == 1,
    "Input getter failures must warn and delay retries.");
for (int i = 0; i < 6; i++)
    inputScroller.Tick(true, 0.1f);
Check(dynamicRect.Writes > writesWithoutControls && inputWarnings.Count == 1,
    "Input reads must recover after a transient getter failure.");
UnityEngine.InputSystem.Gamepad.current = firstPad;
int writesBeforeReturn = dynamicRect.Writes;
inputScroller.Tick(true, 0.1f);
Check(dynamicRect.Writes > writesBeforeReturn,
    "Returning to a previously seen controller type must read the live device.");

UnityEngine.Object.ThrowOnSearch = false;
UnityEngine.InputSystem.Gamepad.current = null;
UnityEngine.EventSystems.EventSystem.current = null;
Console.WriteLine("Controller phone scroller checks passed.");
ControllerPhoneScrollerMetadataTests.Run();
ControllerPhoneScrollerAssemblyTests.Run();
FirstPersonCameraOffsetTests.Run();
ControllerCompatibilityTests.Run();
ControllerActionRegistryTests.Run();
ControllerActionRuntimeTests.Run();
FirstPersonSelfImpactGuardTests.Run();
FirstPersonRendererDiagnosticTests.Run();
ChassisControllerHornTests.Run();
ChassisControllerHazardTests.Run();
GamepadControlNamePolicyTests.Run();
ControllerInputConflictPolicyTests.Run();
SimpleCallControllerTests.Run();
CompatibilityFrameworkInventoryTests.Run();
HarmonyPatchOwnerAttributionTests.Run();
ProfilerScopeMatcherTests.Run();
OnUpdateProfilerTests.Run();
MainThreadStallWatchdogTests.Run();
OnFootBodyViewChecks.Run();
OnFootBodyViewRuntimeTests.Run();
FirstPersonFacialRendererPolicyTests.Run();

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
const string noSelectedReferences = "; selected references: Seats=unavailable, boundingBox=unavailable, driveWheels=unavailable, steerWheels=unavailable";
Check(VehicleAwakeDiagnosticFormatting.Describe(new FakeVehicleComponent())
    == "FakeVehicleComponent ('RainVehicle(Clone)'); attached components: FakeVehicleComponentMarker, FakeVehicleCollider" + noSelectedReferences,
    "Vehicle diagnostics must capture the game-object name and attached component types.");
Check(VehicleAwakeDiagnosticFormatting.Describe(new FakeGenericVehicle())
    == "FakeGenericVehicle; attached components: FakeVehicleComponentMarker" + noSelectedReferences,
    "Generic component enumeration must use UnityEngine.Component.");
var il2CppVehicle = new FakeIl2CppVehicle();
Check(VehicleAwakeDiagnosticFormatting.Describe(il2CppVehicle)
    == "FakeIl2CppVehicle; attached components: FakeVehicleCollider" + noSelectedReferences
    && il2CppVehicle.gameObject.ReceivedType == typeof(UnityEngine.Component),
    "IL2CPP enumeration must convert and pass the Unity component type.");
Il2CppInterop.Runtime.Il2CppType.ReturnNull = true;
Check(VehicleAwakeDiagnosticFormatting.Describe(il2CppVehicle)
    == "FakeIl2CppVehicle; attached components: (unavailable: Unity component type conversion failed)" + noSelectedReferences,
    "An unavailable IL2CPP conversion must be reported.");
Il2CppInterop.Runtime.Il2CppType.ReturnNull = false;
Il2CppInterop.Runtime.Il2CppType.ThrowOnConvert = true;
Check(VehicleAwakeDiagnosticFormatting.Describe(il2CppVehicle)
    == "FakeIl2CppVehicle; attached components: (unavailable: InvalidOperationException)" + noSelectedReferences,
    "A failing IL2CPP conversion must be reported without propagating.");
Il2CppInterop.Runtime.Il2CppType.ThrowOnConvert = false;
Check(VehicleAwakeDiagnosticFormatting.Describe(new FakeMissingApiVehicle())
    == "FakeMissingApiVehicle; attached components: (unavailable: component enumeration API not found)" + noSelectedReferences,
    "Missing component enumeration methods must be reported.");
Check(VehicleAwakeDiagnosticFormatting.Describe(new FakeNativeTypeVehicle())
    == "FakeNativeTypeVehicle; attached components: Game.NativeVehicle, FakeBrokenNativeTypeComponent" + noSelectedReferences,
    "Diagnostics must prefer native component type names and fall back when native lookup fails.");
Check(VehicleAwakeDiagnosticFormatting.Describe(new FakeVehicleReferences())
    == "FakeVehicleReferences; attached components: (unavailable: no game object); selected references: Seats=null, boundingBox=present, driveWheels=present(length 2), steerWheels=unavailable",
    "Vehicle references must distinguish null, present, array length, and throwing members.");
Console.WriteLine("Vehicle Awake diagnostic formatting checks passed.");

static class FakeIl2CppOnlySearch
{
    public static object[] Objects { get; set; } = Array.Empty<object>();
    public static int SearchCount { get; set; }
    public static Type? ReceivedType { get; private set; }
    public static bool IncludeInactive { get; private set; }
    public static object[] FindObjectsOfType(Il2CppSystem.Type type, bool includeInactive)
    {
        SearchCount++;
        ReceivedType = type.ManagedType;
        IncludeInactive = includeInactive;
        return Objects;
    }
}

static class FakeIl2CppSingleArgumentSearch
{
    public static Type? ReceivedType { get; private set; }
    public static object[] FindObjectsOfType(Il2CppSystem.Type type)
    {
        ReceivedType = type.ManagedType;
        return Array.Empty<object>();
    }
}

static class FakeBothSearchOverloads
{
    public static object[] FindObjectsOfType(Il2CppSystem.Type type) => Array.Empty<object>();
    public static object[] FindObjectsOfType(Type type) => Array.Empty<object>();
}

sealed class FakeVehicleReferences
{
    public object? Seats => null;
    public object boundingBox = new();
    public object[] driveWheels = new object[2];
    public object steerWheels => throw new InvalidOperationException();
}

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
    public object[] GetComponents(Type type) => type == typeof(UnityEngine.Component)
        ? new object[] { new FakeVehicleComponentMarker(), new FakeVehicleCollider() }
        : throw new InvalidOperationException("Unexpected component type.");
}

sealed class FakeVehicleComponentMarker : UnityEngine.Component
{
}

sealed class FakeVehicleCollider : UnityEngine.Component
{
}

sealed class FakeGenericVehicle
{
    public FakeGenericVehicleGameObject gameObject { get; } = new();
}

sealed class FakeGenericVehicleGameObject
{
    public T[] GetComponents<T>() where T : UnityEngine.Component
        => typeof(T) == typeof(UnityEngine.Component)
            ? new T[] { (T)(UnityEngine.Component)new FakeVehicleComponentMarker() }
            : throw new InvalidOperationException("Unexpected component type.");
}

sealed class FakeIl2CppVehicle
{
    public FakeIl2CppVehicleGameObject gameObject { get; } = new();
}

sealed class FakeIl2CppVehicleGameObject
{
    public Type? ReceivedType { get; private set; }
    public UnityEngine.Component[] GetComponents(Il2CppSystem.Type type)
    {
        ReceivedType = type.ManagedType;
        return new UnityEngine.Component[] { new FakeVehicleCollider() };
    }
}

sealed class FakeMissingApiVehicle
{
    public object gameObject { get; } = new();
}

sealed class FakeNativeTypeVehicle
{
    public FakeNativeTypeVehicleGameObject gameObject { get; } = new();
}

sealed class FakeNativeTypeVehicleGameObject
{
    public UnityEngine.Component[] GetComponents(Type type) => new UnityEngine.Component[]
    {
        new FakeNativeTypeComponent(), new FakeBrokenNativeTypeComponent()
    };
}

sealed class FakeNativeTypeComponent : UnityEngine.Component
{
    public object GetIl2CppType() => new FakeNativeType();
}

sealed class FakeNativeType
{
    public string FullName => "Game.NativeVehicle";
}

sealed class FakeBrokenNativeTypeComponent : UnityEngine.Component
{
    public object GetIl2CppType() => throw new InvalidOperationException();
}
