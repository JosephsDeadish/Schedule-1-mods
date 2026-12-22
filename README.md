# Schedule-1-mods

## Static game and mod API metadata export

The `S1CORE-api-metadata-exporter-win-x64` artifact from the GitHub Actions
**Test build** workflow is a standalone .NET 8 Windows x64 console utility.
Download and extract that artifact, then run
`S1CORE.ApiMetadataExporter.exe --interactive` in PowerShell. Install the
.NET 8 runtime if Windows does not already have it. The tool searches the
current directory, `SCHEDULE1_GAME_DIR`, and the default Steam library for a
Schedule I installation; pass `--game-dir` to select another install.
Interactive prompts let you confirm or select the `MelonLoader/Il2CppAssemblies`,
`MelonLoader/net6`, `Mods`, `Plugins`, and `UserLibs` directories. All paths can
also be supplied directly:

```powershell
.\S1CORE.ApiMetadataExporter.exe `
  --game-dir "C:\Program Files (x86)\Steam\steamapps\common\Schedule I" `
  --assemblies "C:\...\Schedule I\MelonLoader\Il2CppAssemblies" `
  --net6 "C:\...\Schedule I\MelonLoader\net6" `
  --mods "C:\...\Schedule I\Mods" `
  --plugins "C:\...\Schedule I\Plugins" `
  --userlibs "C:\...\Schedule I\UserLibs" `
  --output ".\ApiMetadataExport"
```

The output directory contains `api-metadata.json`, compact topic reports, and
`ApiMetadataExport.zip`. The archive can be supplied to a cloud coding agent;
it contains assembly names, versions, SHA-256 hashes, dependency identities,
type/member signatures and relevant UI, input, and Harmony metadata. Topic
reports separate game/dependencies, phone/UI, controller input, player/camera,
combat, avatar/equipment, vehicles, NPC/navigation, scene lifecycle, installed
mods, mod input handlers, and Harmony patch declarations. Harmony patch target
arguments are included where they are encoded in attribute constructor
metadata. Validate an archive or JSON file before sharing:

```powershell
.\S1CORE.ApiMetadataExporter.exe --validate ".\ApiMetadataExport\ApiMetadataExport.zip"
.\S1CORE.ApiMetadataExporter.exe --validate-targets ".\ApiMetadataExport\ApiMetadataExport.zip"
```

The second command checks the known S1CORE reflection/Harmony targets against
the inspected type, method, return, and parameter signatures. The expected
targets are also included as `reflection-targets.json` in the archive. A match
validates static metadata only; it does not prove that a Harmony hook installs
or runs successfully.

The exporter uses `PEReader`/`System.Reflection.Metadata`; it does not load or
execute inspected assemblies. It never copies DLLs, method bodies, assets,
saves, absolute input paths, or credentials into the output. It does export
installed assembly/mod names, file hashes, and API names/signatures; review the
generated archive before sharing it. An observed executable product version
can be missing or differ from the installed game build, so confirm that the
export describes Schedule I **0.4.7f12** and MelonLoader **0.7.3**. Metadata
signatures and Harmony declarations are not proof that a hook executes or that
a mod behaves as expected; validate runtime behavior in game.

## Stability recovery build — read first

The recovery build defaults to safe mode. Its gameplay compatibility is **not
yet verified in game**. The older feature descriptions below describe the
pre-recovery implementation; this section supersedes them.

With the game closed, edit `MelonLoader/UserData/MelonPreferences.cfg` in a text
editor. In its `[S1CORE]` section, `EmergencySafeMode = true` (the default)
prevents optional S1CORE updates and Harmony patch installation. Set it to
`false` and restart only if you explicitly want to test the limited options
below. Changing it back to `true` during a session stops optional updates and
attempts to restore owned state; restart before turning it off again. If the
file or entry is absent, launch the game once with the mod installed and exit.
This file is the fallback when the optional ModSettings menu cannot load; it
does not depend on working in-game controls.

All recovery boolean options below default to `false` and use **new names**:
old boolean settings do not turn them on. Numeric defaults apply to new
configurations; existing numeric values may be retained.

Experimental integrations are independent. Emergency safe mode overrides all
four toggles. Test only one at a time:

1. Close the game and set `EmergencySafeMode = true`.
2. Start the game once, exit, then set `EmergencySafeMode = false`.
3. Set exactly one recovery feature toggle to `true` (input, phone, rendering,
   or one controller adapter).
4. Restart the game and verify only that feature's behavior.
5. Exit, set that feature back to `false`, and return `EmergencySafeMode = true`
   before testing another feature.

The legacy `StabilitySafeMode` key and legacy feature names are intentionally
ignored. All recovery-prefixed feature toggles are the only opt-in keys for
repaired experimental behavior.

The shared controller action registry can be enabled by
`RecoveryControllerActionRegistry`; it is polled by S1CORE's main-thread update
only while phone/UI context tracking is available. Actions run only in their
registered active context. Opt-in executable
adapters currently provided are `RecoveryChassisHornController`,
`RecoveryChassisHazardLightsController`, and `RecoverySimpleCallController`.
These adapters also require phone/UI context tracking; they fail closed if the
lifecycle hooks cannot be installed.
The existing radial menu also exposes a `RecoveryBackpackController` action
for Backpack 1.10.2.0 only, after validating its public API. It invokes the
mod's `Open()`/`Close()` methods and leaves Backpack's configured keyboard
toggle unchanged. It is independently opt-in and does not provide a direct
gameplay binding.
Their default Gamepad controls are respectively `buttonNorth`, `buttonWest`,
and `buttonSouth`, configurable with `RecoveryChassisHornButton`,
`RecoveryChassisHazardLightsButton`, and `RecoverySimpleCallButton`. The
Chassis adapters validate the public API at runtime and target the exported
Chassis 1.15.2 API; other versions remain unverified. SimpleCall is signature-
validated when present, but its version is not established by the bundled API
export. These additions never synthesize keyboard input or suppress the game's
native controls. These three adapter toggles are also forced off when emergency
safe mode is entered.

| `[S1CORE]` key | Default | Effect when safe mode is off |
|---|---:|---|
| `EmergencySafeMode` | `true` | Master recovery gate; restarting is required to exit safe mode. Existing `StabilitySafeMode` values are ignored. |
| `RecoveryNativeGameInput` | `false` | Positive-evidence native GameInput ownership repair. Unknown contexts pass through. |
| `RecoveryNativeUiInput` | `false` | Native UIScreen/UI focus ownership repair with teardown cleanup. |
| `RecoveryPhoneNavigation` | `false` | Native UIPanel-based phone navigation and dynamic app selection repair. |
| `RecoveryFirstPersonRendering` | `false` | Owned held-item/body-view renderer visibility repair. |
| `RecoveryChassisHornController` | `false` | Chassis horn action, gated to gameplay and valid local-driver state. |
| `RecoveryChassisHazardLightsController` | `false` | Chassis hazard indicator action, gated to gameplay and valid local-driver state. |
| `RecoverySimpleCallController` | `false` | SimpleCall dealer-call action when its public API is present and validated. |
| `RecoveryBackpackController` | `false` | Radial-menu Backpack toggle for the verified 1.10.2.0 API. |
| `RecoveryControllerRadialMenu` | `false` | Opens the shared controller action radial menu; requires native input/context tracking. |
| `ControllerRadialMenuButton` | `buttonNorth` | Gamepad control property name that opens the radial menu; F4 also opens it. |
| `RecoveryControllerVirtualCursor` | `false` | Enables the software virtual mouse in supported non-gameplay UI contexts. |
| `RecoveryInkubatorControllerRotation` | `false` | Adds Inkubator preview rotation actions to the shared radial menu. |
| `RecoveryControllerActionRegistry` | `false` | Polls callbacks registered with the shared controller action registry. |
| `RecoveryEnableFrameRateCap` | `false` | Requests `FrameRateCap`. |
| `FrameRateCap` | `60` | FPS cap target, clamped to 30–240. |
| `RecoveryDisableVSyncForFrameRateCap` | `false` | Temporarily disables VSync only while the cap is applied. |
| `RecoveryMonitorFrameSpikes` | `false` | Collects frame-interval statistics. |
| `FrameSpikeThresholdMs` | `100` | Frame-spike threshold in milliseconds, clamped to 16–1,000. |
| `RecoveryProfileOnUpdate` | `false` | Measures S1CORE's own update time and thread allocations. |
| `RecoveryMonitorManagedMemory` | `false` | Samples managed GC and process memory at reports. |
| `RecoveryMonitorSceneInitialization` | `false` | Reports scene-loaded to scene-initialized intervals. |
| `RecoveryControllerPhoneScrolling` | `false` | Experimental controller scrolling; may conflict with phone mods. |
| `RecoveryControllerPhoneLeftStickScrolling` | `false` | Also permits left-stick scrolling. |
| `ControllerPhoneDpadRepeatDelayMs` | `400` | Initial D-pad repeat delay. |
| `ControllerPhoneDpadRepeatIntervalMs` | `150` | D-pad repeat interval. |
| `RecoveryDetectMainThreadStalls` | `false` | Enables the managed heartbeat watchdog. |
| `MainThreadStallThresholdMs` | `500` | Stall logging threshold, clamped to 250–5,000 ms. |

Native GameInput suppression/axis clearing, native UIScreen focus, phone
lifecycle/`UISelectable.OnSelect` and home navigation hooks, first-person
body/held-item/camera changes, self-impact filtering, vehicle hooks, controller
action adapters, MapExpansions markers, and third-party callback profiling are
**unavailable in this recovery build**, even with safe mode off. Their previous
preferences are ignored, not migrated. This deliberately sacrifices those
features rather than activating unverified hooks. Existing code remains for
future investigation; no runtime fixes or performance gains are claimed.

The installed Mod Manager & Phone App exports preference-reading APIs, but its
metadata does not establish a `ModSettings.Settings` assembly. The missing
optional ModSettings API does not prevent editing MelonPreferences.cfg.

## S1CORE (pre-recovery feature descriptions)

A MelonLoader mod for the **IL2CPP** version of Schedule I. It provides:

- A manual scan for methods patched by multiple Harmony owners. Results are
  written to `MelonLoader/Latest.log`; a shared target is a clue, not proof of
  a conflict. Run the scan again after loading a save to include later patches.
- An optional FPS cap, off by default, to help with frame pacing. While
  enabled it yields if another component changes Unity's
  `Application.targetFrameRate`; VSync may take precedence. A separate,
  off-by-default setting temporarily disables Unity VSync while the cap is
  controlled by S1CORE and also yields to external changes. Disabling either
  override restores its previous value only if S1CORE still controls it.
- Optional frame-spike monitoring, off by default. It counts Unity frame
  intervals that meet the configured threshold and records average and longest
  frame times. Use **Report** in Settings > Mods to write a summary to the
  MelonLoader log; reporting resets the counters. The report also includes 1%
  and 0.1% low FPS based on the average of the slowest 1% and 0.1% of the
  latest 6,000 valid frames, requiring at least 100 and 1,000 samples
  respectively. It reports process-wide .NET GC collection counts and an
  approximate .NET heap size, not Unity IL2CPP GC, per-mod costs or GC pause times. Samples
  reset when monitoring stops or the spike threshold changes.
- Optional **Monitor managed .NET memory**, off by default, captures a baseline
  when enabled and reports .NET GC collection-count and approximate allocated-byte deltas,
  estimated .NET heap size, and process working set and private memory in the
  performance report. Memory changes are relative to that baseline or the
  previous report; disabling clears it. Unavailable readings are labeled.
  The .NET GC metrics do not measure Unity's IL2CPP heap or collector. Process
  memory includes native and managed memory without a breakdown. These
  observations do not identify causes, per-mod costs, or GC pause duration.
  Sampling does not force a collection.
- Optional **Detect main-thread stalls**, off by default, uses a managed
  background watchdog to monitor the Unity `Update` heartbeat. It records
  completed intervals from 50 ms onward with monotonic start/recovery ticks,
  duration, reached 50/100/250/500/1,000/3,000 ms thresholds and the last
  S1CORE subsystem label in a preallocated 16-record ring. The alert threshold
  controls which records are logged. The worker does not access Unity/game
  APIs; it queues records for logging on the main thread after it resumes.
  While enabled, the main thread reads .NET GC generation 0/1/2 collection
  counts at each heartbeat; a recovered stall reports the before/after counts
  and their changes. These process-wide counts are sampled sequentially near
  the interval boundaries, not atomically, and are correlation, not evidence
  that GC caused the stall or a measure of pause duration. The worker takes no
  GC snapshots and can itself be paused by a managed stop-the-world GC; it is
  not an independent native observer during such pauses. The recovery heartbeat
  can still record the elapsed interval. These metrics do not
  measure Unity's IL2CPP collector. No collection is forced or heap size
  sampled per frame. Disabling or changing the threshold discards the old
  watchdog and its baseline.
  A debugger pause, startup/load work, frame limiting, GPU stalls or other
  intentional blocking can resemble a main-thread stall. The signal cannot
  distinguish these causes, sample third-party stacks or prove root cause.
  S1CORE labels its own known update sections and, when a mod uses
  `ControllerActionRegistry`, the last registered action's owner, context and
  action ID while polling input or invoking its callback. This is only the last
  known activity, not a sampled stack or proof of root cause.
- The same report classifies the most recent 6,000 observed frame intervals
  into minor (16.67–<50 ms), major (50–<100 ms), severe (100–<500 ms), freeze
  (500–<1,000 ms), and critical freeze (1,000 ms or more), and reports P95,
  P99, and P99.9 frame times when at least 20, 100, and 1,000 samples exist.
  It also reports recent frame-time population standard deviation, or
  unavailable with fewer than two samples.
  These are frame intervals seen by Unity `Update`; a freeze is visible only
  after the main thread resumes. They cannot identify its cause or serve as a
  live watchdog.
- Optional **Profile S1CORE OnUpdate**, off by default, reports invocation
  count and total, average, and maximum elapsed wall-clock time and managed
  bytes allocated on the current thread within S1CORE's own update callback.
  The performance report resets its samples; disabling profiling clears them
  on the next update, independently of frame monitoring. Elapsed time may
  include scheduling or GC pauses and is not CPU time. Allocations do not
  include native or GPU memory. Neither measurement identifies the cost of
  other mods or attributes frame spikes to a cause.
- Optional **Profile mod callbacks (experimental)**, off by default, profiles
  direct MelonLoader `OnUpdate`, `OnLateUpdate`, and `OnFixedUpdate` overrides
  and registered third-party Harmony prefixes, postfixes, and finalizers.
  Callback reports include invocation frequency, inclusive/exclusive total,
  average and longest elapsed time, managed allocations on the callback thread,
  and Harmony owner evidence matched by loader Harmony ID or assembly. The
  comma-separated `[S1CORE] ProfileModCallbackScope` preference accepts exact
  Melon names, Harmony IDs, or assembly simple names; `*` selects all and an
  empty value selects none. Instrumentation is capped at 256 callback methods
  and scans at most 4,096 patched targets / 8,192 callback registrations per
  inventory refresh. Hooks are removed when profiling is disabled. A callback
  label can overlap a missed heartbeat but is not sampled stack evidence or
  proof of causation. Profiling arbitrary Harmony callbacks can add overhead
  and has not been runtime-validated; start with one mod in the scope.
  Transpilers, IL manipulators, Unity/IL2CPP GC pause timing, asset loads,
  save/disk calls, NPC request duration, scene enumeration, and camera/reflection
  workload timings are not instrumented.
- The performance report also measures the count, failures, cumulative
  duration, and maximum duration of S1CORE's fallback search for active phone
  `ScrollRect`s. This isolates only that occasional discovery call; it does not
  measure phone UI rendering, regular scroll updates, or other mods.
- A manual scan for repeated Harmony registrations of the same patch method,
  owner, patch category, and target. Repetitions may be intentional; S1CORE
  reports them without removing patches.
- A manual Harmony patch snapshot. It logs registered prefixes, postfixes,
  transpilers, finalizers, and IL manipulators with owner IDs, assemblies,
  priority, registration index, and declared before/after constraints. This
  is diagnostic information, not a diagnosis or the final execution order.
- Optional scene-initialization timing, off by default. It records the elapsed
  time between MelonLoader's scene-loaded and scene-initialized callbacks.
  This is not a measurement of process startup, asset loading, or total scene
  load time.
- A manual report of registered MelonLoader mods and plugins, their versions,
  authors, and loader-created Harmony IDs. The report can help identify
  installed frameworks, but does not check whether they are compatible.
- A manual inventory of loaded Polyfill, S1API, S1MAPI, Personnel, SideHustle,
  MeshVault, Based, Fortify Your Base, House Builder, and Chassis components.
  It prefers registered Melon mod versions and labels assembly fallback
  versions explicitly; assembly and mod versions are distinct metadata and
  may not match the release version. Absence means only "not detected", not a
  missing dependency. It neither replaces these frameworks nor validates
  compatibility or applies fixes.
- Controller-driven vertical scrolling for the selected phone UI panel when a
  gamepad is connected. Disabled scroll components are excluded, including
  when choosing among nested or fallback panels. When no phone control is selected, D-pad presses step
  the phone list; when a phone control is selected, D-pad input is left to the
  game's UI navigation instead of also shifting the list, including while a
  stick is scrolling. The right stick scrolls continuously by default; the
  separate **Allow left stick phone scrolling** setting restores the previous
  either-stick behavior and selects the stronger vertical deflection. It is off
  by default to avoid interfering with native left-stick navigation. Phone
  scrolling itself is on by default and can be disabled. Fallback D-pad list
  scrolling steps immediately, then repeats after the configurable
  **Phone D-pad repeat delay (ms)** and at **Phone D-pad repeat interval (ms)**
  while held. Opposite held D-pad directions cancel, and holding a direction
  without an eligible list retains the fallback search backoff. These settings
  affect only S1CORE's fallback list scrolling;
  selected-control navigation remains owned by the game. Other mod authors can
  also use the dependency-free controller interop API to detect a connected
  gamepad, poll existing Unity Input System actions, and retrieve binding
  display text for a control scheme.
- An opt-in **Phone home navigation repair (experimental)** can replace
  directional navigation only for the phone's native home `UIContentPanel`.
  It discovers active, selectable app icons from their live layout, skips
  hidden/disabled icons, uses native panel selection and scroll-to-selection,
  and falls back through sibling order where a directional neighbor is absent.
  The navigation graph is cached until the icon order, position or eligibility
  changes. It does not manage focus inside app pages, modal dialogs or dropdowns;
  those remain with the game and app integrations. Reopen the phone after
  enabling it. This hook has not been validated in a live game session.
- Phone open-state hooks also pause S1CORE's Chassis horn and hazard hotkeys
  while the native home screen or app canvas is open, then allow them again
  after both canvases close. This is limited to S1CORE's vehicle adapters; it
  does not suppress base-game controls or third-party mod hotkeys.
- Settings are stored through MelonPreferences in
  `UserData/MelonPreferences.cfg` under `[S1CORE]`. The same preferences can
  appear in ModSettings and Mod Manager & Phone App.

The Harmony scan lists patch owners and their prefix, postfix, transpiler, and
finalizer methods for shared targets. This makes overlaps easier to investigate,
but a shared method is not necessarily a conflict. Frame monitoring measures
frame intervals, not their cause; it does not profile mods or prevent spikes.
This is a diagnostic aid, not an automatic conflict resolver. It cannot repair
outdated mods, detect every incompatibility (including non-Harmony patches), or
guarantee improved performance or stable FPS. Where a Harmony ID matches a
loader-created Harmony instance, the scan labels the associated mod name and
version as a **loader Harmony ID** match. It also labels an exact patch-method
assembly match against registered MelonLoader mod/plugin assemblies separately;
one assembly may contain multiple registered mods or plugins, so all matches
are listed. Either kind of attribution can be unavailable, in which case the
Harmony owner ID remains visible without an inferred owner. These associations
are evidence for investigation, not proof of responsibility or a conflict, and
the scan does not change or suppress patches. Use the log alongside mod
documentation, update mods, and isolate suspected conflicts one at a time.

### Controller integration API

Mods that choose to integrate can call
`ControllerCompatibility.IsControllerConnected`,
`ControllerCompatibility.WasActionPressedThisFrame(actionReference)`, and
`ControllerCompatibility.GetBindingDisplayString(actionReference, "Gamepad")`.
The API also exposes `WasGamepadActionPressedThisFrame(actionReference)` to
reject presses whose active control is not on a gamepad, and
`GetBindingDisplayStringForCurrentInput(actionReference)` to choose the
`Gamepad` or `Keyboard&Mouse` binding based on device detection. These helpers
accept a Unity Input System action or action reference; binding display
respects the action's current binding overrides. A reference with no action
returns false or null, and Input System discovery retries after assemblies load.
Integrating mods must still connect the action to their own behavior and
refresh displayed prompts when
their UI or bindings change. This API cannot rewrite unrelated mods'
keyboard-only input handling. S1CORE's built-in phone scroller operates only
on an active phone
`ScrollRect` and prefers the ScrollRect containing the currently selected UI
element; it will not guess if multiple phone lists are active and none is
selected.
Horizontal-only controller input scrolls the selected phone `ScrollRect` when
that panel has horizontal scrolling enabled. If nothing is selected, horizontal
input does not trigger a scene-wide fallback search; only vertical fallback
scrolling is supported. For a selected panel with both axes enabled, the
stronger right-stick axis controls scrolling. D-pad directions remain available
to the phone's normal selection/navigation system. For a selected item inside
nested phone `ScrollRect`s, scrolling uses the innermost panel that can move in
the requested direction, then bubbles to an ancestor when that panel reaches
its boundary. When a phone item is selected outside any scroll panel, vertical
stick scrolling can still use the existing unique-list fallback; horizontal
scrolling never guesses a fallback target. Fallback searches request active
objects only and remain limited to vertical phone lists. Cached fallback lists
expire while idle and are refreshed on the next scroll input.
While vertical input remains held and no eligible list is found, fallback
searches back off from 0.5 to 1 to 2 seconds of accumulated frame time,
clamped to at most 0.1 seconds per frame. Thus a newly opened, unselected phone
may wait up to two accumulated seconds for discovery, or longer in wall-clock
time below 10 FPS. Releasing input or disconnecting resets the backoff, so fresh
input after an empty fallback searches immediately; finding a target or
selecting one also resets it.
If phone scrolling encounters an exception, retries are delayed with a bounded
backoff; disabling and re-enabling the setting retries immediately.

Cooperating mods can use `ControllerActionRegistry.Shared` to register a
gamepad-action predicate and callback under an owner, action ID, and context,
then select the current context with `SetActiveContext`. S1CORE dispatches only
the selected context during `OnUpdate`; registrations are disposable, duplicate
owner/context/action IDs are ignored, and a throwing registration is disabled
without stopping other actions. A context switch invalidates any pending input
samples even if the original context is immediately restored. Actions can be configured for press, held,
release, or double-tap triggers; double-tap timing uses elapsed wall-clock time.
The registry does not create bindings, discover contexts, or adapt keyboard-only
mods; integrations remain responsible for providing gamepad-aware predicates
and selecting contexts when game state changes. Its active-action snapshot is
rebuilt only when registrations or context change, avoiding per-frame LINQ
allocation; registered owner/context/action IDs are also reported as the
watchdog's last known activity during their input poll and callback.

When requested with **Log controller input patterns**, S1CORE performs a
cooperative, cached scan of methods and
metadata in registered MelonLoader mod/plugin assemblies for common legacy
Unity keyboard/mouse calls, Input System devices/actions, `KeyCode` bindings,
and selected uGUI button, event-trigger, selectable, pointer/drag/drop/scroll,
focus-navigation, submit, and cancel handler patterns. Use **Log controller input patterns** to report findings
with their owning registered mod, declaring type, member, and detected pattern.
The inventory is no longer scanned automatically on every launch; the first
button press starts the scan and subsequent presses report its cached findings.
This is a heuristic inventory, not proof that an action is unsupported: it
doesn't infer runtime context, discover arbitrary unregistered assemblies,
resolve every dynamically constructed action, or automatically patch input.
Reflection metadata loading and an individual method inspection are indivisible
steps, so the cooperative scan's 2 ms time target is not a hard frame-time cap.
No automatic rebinding, glyph switching, action registry, conflict resolution,
virtual cursor, or generic UI navigation is performed.

### NPC interactions and map markers

S1CORE does not discover arbitrary NPCs or shops or attach interaction prompts
to third-party objects. Those features need the owning mod to provide the
interaction callback; blindly attaching a prompt could duplicate an existing
interaction or reveal content the mod intends to keep hidden.

For mods using S1API 3.2.x, `InteractionPromptBuilder` can bind a prompt to a
mod-owned object and its callback, using the game's `Interact` input so the
configured gamepad binding can be honored. This is not a retrofit for an
existing keyboard-only interaction, and an object with a native
`InteractableObject` should not receive a second prompt. S1API's
`MapPOIBuilder` can register a phone-map point of interest with a unique ID,
label, and world position or transform. Recreate scene-owned markers after
world reloads and use namespaced IDs to avoid collisions. These APIs are
version-dependent: the interaction builder is available from S1API 3.2.0,
while the map POI builder is present in 3.1.0-beta.4 and 3.1.0 and later,
but not 3.0.6. See the [S1API interaction builder](https://github.com/ifBars/S1API/blob/v3.2.5/S1API/Interaction/InteractionPromptBuilder.cs),
the [S1API map POI builder](https://github.com/ifBars/S1API/blob/v3.2.5/S1API/Map/MapPOIBuilder.cs),
and [map POI lifecycle](https://github.com/ifBars/S1API/blob/v3.2.5/S1API/Map/MapPOIManager.cs).

MapExpansions exposes expansion readiness and local-to-world coordinate
conversion, but that does not automatically register an expansion's shops or
NPCs as map markers. S1CORE now provides an opt-in `ExpansionMapMarkers` API
for a cooperating mod to register the landmark data it owns. On the Unity main
thread, call:

```csharp
ExpansionMapMarkers.RegisterLandmark(
    ownerId, landmarkId, label, expansionId, localX, localY, localZ);
```

For a named location explicitly documented by an expansion owner, callers can
instead use `ExpansionMapMarkers.RegisterKnownLocation(ownerId, landmarkId,
label, expansionId, locationName)`. S1CORE resolves that reference through
MapExpansions' public `TryResolve(LocationRef, ...)` API and publishes the
resulting world position as an S1API phone-map POI. The reference is opt-in and
must be supplied by a cooperating mod; S1CORE does not guess names or enumerate
private shop/NPC definitions. This named-location adapter requires a
MapExpansions version exposing `TryResolve` (verified in v1.8.8); older versions
can continue using the explicit local-coordinate registration above.

S1CORE waits for the
expansion to be ready, converts the local position with `TryToWorld`, and
creates a phone-map POI through S1API. The owner and landmark IDs must be
non-empty identifiers of at most 64 letters, digits, dots, underscores or
hyphens. Marker IDs are namespaced as `s1core.<ownerId>.<landmarkId>`. Call
`UnregisterLandmark` or `UnregisterOwner` when the registering mod is disabled.
S1CORE checks registered markers every two seconds and recreates its own marker
after a world reload. This bridge registers only positions explicitly supplied
by a mod; it does not enumerate MapExpansions' private shop/location
definitions, add map artwork, or automatically discover all expansion NPCs.
Both compatible MapExpansions and S1API assemblies must be loaded. Phone-map
POIs also do not guarantee visibility on a separate minimap: minimap mods use
different marker sources and filters, so each needs a targeted adapter or an
agreed marker-registration API. See the
[MapExpansions API](https://github.com/DooDesch-Mods/ScheduleOne-MapExpansions/blob/v1.8.8/Api/MapExpansionsApi.cs)
and [map definitions](https://github.com/DooDesch-Mods/ScheduleOne-MapExpansions/blob/v1.8.8/Api/MapDefinitions.cs).

### Install and use

MelonLoader 0.7.3 is the only required mod loader/runtime dependency for the
IL2CPP build. Install the built `S1CORE.dll` into the game's `Mods` folder,
then restart the game. ModSettings and Mod Manager & Phone App are optional
settings interfaces, not required dependencies. S1CORE discovers ModSettings
at runtime and does not compile against its DLL; the manager's Config and Phone
Settings screens discover S1CORE's MelonPreferences category automatically.
Without either UI, S1CORE diagnostics still run and preferences can be edited
in `UserData/MelonPreferences.cfg`.
When upgrading from Compatibility Helper, remove the old
`CompatibilityHelper.dll` first; do not install both. Existing values in the
`[CompatibilityHelper]` preference category are migrated to `[S1CORE]`.
Open Settings > Mods in the main menu or pause menu and find Compatibility
Helper under its new name, **S1CORE**. Select **Scan** to log shared Harmony
targets or duplicate registrations, **Snapshot** to log Harmony targets,
or **Report** beside **Log loaded mods and plugins** to list loaded mods.
Select **Report** beside **Log controller input patterns** to review the
one-time startup inventory of recognized input and UI patterns.
Harmony scans run cooperatively on the main thread over successive updates,
including individual registrations and output lines on heavily patched targets.
Only one scan can run at a time; pressing any scan button while one is running
does not queue or restart it. Shutdown cancels the active scan. Start, completion,
and failures are reported in the log. The output is non-atomic: registrations
can change during a scan, and an enumeration failure can leave a partial report.
Each update attempts at most 32 work steps and checks a 2 ms time target between
steps; this is **not a hard time limit**. Harmony's initial
`GetAllPatchedMethods().ToArray()` target snapshot, the registered-Melon
snapshot, and Harmony's own per-target inspection or
sorting/grouping, as well as an individual iterator `MoveNext`, formatting, or
log call, are indivisible and may exceed the target. Native work is not split.
Select **Report** beside **Log compatibility frameworks** to inventory the
recognized frameworks. These reports do not detect failed loads or verify
compatibility; check the loader log for load failures.
To collect frame
interval statistics, enable **Monitor frame spikes**, choose a threshold, play
for a while, then select **Report** beside **Log performance summary**. To
measure only S1CORE's own updates, enable **Profile S1CORE OnUpdate** (or set
`ProfileOnUpdate = true` under `[S1CORE]`), play, and select the same report.
The profile includes managed allocations measured on the update thread; use it
to check whether S1CORE's own callback is allocating, not to infer total game
allocations or which mod caused a spike.
The same report includes S1CORE phone fallback-search timings; those count only
active `ScrollRect` discovery and are not a measure of game or third-party UI
cost.
To include .NET GC and process-memory snapshots independently of frame
monitoring, enable **Monitor managed .NET memory** (or set
`MonitorManagedMemory = true` under `[S1CORE]`), play, and select the same
performance report. The first baseline is captured on the next update.
Optionally enable **Log scene init
intervals** to log callback timings when scenes load. Optionally enable and set
the FPS cap. If another component changes Unity's `Application.targetFrameRate`
while the cap is enabled, S1CORE warns and stops writing the target. Change the
configured target or toggle the cap off and on to take control again.
The cap requests a target and does not guarantee that VSync or other
runtime limits will permit it. To let the cap work when Unity VSync is active,
optionally enable **Disable VSync while FPS cap is enabled** (or set
`DisableVSyncForFrameRateCap = true` under `[S1CORE]`). This may cause screen
tearing. If another component changes VSync, S1CORE warns and stops writing
it; toggle the VSync override to take control again. When the cap is no longer
controlled by S1CORE, it restores the prior VSync count if still in control.
Disabling an override similarly restores its previous value only if still
controlled by S1CORE. It cannot override driver-level synchronization or guarantee
an exact FPS. The cap does not reduce the work causing
performance spikes or improve load times. **Controller phone scrolling** is enabled by default; disable it
if it conflicts with another phone scrolling mod. If the Mods tab cannot be
built, consult the log and edit the preferences file directly. For the reported
Rain vehicle error, enable **Diagnose LandVehicle.Awake errors** before
restarting. This opt-in Harmony finalizer logs the first failing vehicle's
instance name and attached component types if Harmony observes the exception,
and preserves it unchanged; it does not repair or suppress the failure. If the
game method cannot be patched, S1CORE logs that the diagnostic was unavailable.
The diagnostic also reports whether selected vehicle references are null or
present (and array lengths where available). A missing or null reference is
only a clue: availability and initialization vary by game version, and a
present Unity wrapper may still refer to a destroyed object.
S1CORE has an experimental, opt-in **On-foot first-person body view** setting,
off by default. Two camera offset settings are available with it:
**First-person camera height offset (cm)** and
**First-person camera forward offset (cm)**, each clamped to -25 through 25 cm
and defaulting to zero. Offsets are applied relative to the rendered camera's
current up/forward directions after `PlayerCamera.LateUpdate`, only while
S1CORE owns the eligible on-foot body view in the loaded `Main` gameplay
scene. Enabling the preference in the menu does not acquire or alter the
player/camera until gameplay loads. This follows the game's per-frame
camera update rather than accumulating position changes. A camera postfix may
conflict with other camera mods or affect collision and aiming; these controls
have not been validated in-game.

While body view is enabled, it only
shows the local avatar and hides its head when the local player has no vehicle
or vehicle seat, is not skating or ragdolled, and the game camera is in its
default mode with avatar viewing, free camera, and the camera's transform
override inactive. It also restores the normal body/head state while the
dialogue canvas reports an open NPC conversation (`IsOpen`, with an `isActive`
fallback for older builds), then can reacquire the body view after the
conversation closes. If the dialogue canvas or its open state cannot be found,
the feature stays inactive rather than guessing. This is a conservative
camera/body workaround, not a fix for dialogue or NPC interaction logic. While
the body view is active, S1CORE suppresses an impact only when both its target
and source are the local player, regardless of impact type; impacts from other
attackers and all impacts while body view is inactive are left unchanged. The
guard rechecks live body-view eligibility (including NPC dialogue) when the
impact arrives. If the
exact local impact-send hook or runtime state cannot be verified, impacts are
allowed. This guard does not change hit detection or prevent the swing from
connecting with the player's collider. The body view checks state during normal mod updates and
restores its changes when non-vehicle eligibility closes, the local
avatar/camera changes, the setting is disabled, a scene loads, or S1CORE shuts
down. While enabled, it also installs a high-priority Harmony prefix on the
verified `Player.EnterVehicle(LandVehicle, VehicleSeat)` method to restore
before vehicle code takes ownership. If that exact hook cannot be installed, the
setting is turned off. If a vehicle state is observed without that pre-entry
handoff, S1CORE yields the body/head state rather than trying to override
vehicle code, and disables the setting. S1CORE never writes camera state or
changes another mod's preferences.

Facial renderers are filtered only for the local avatar: enabled renderers
whose bounds are within 0.25 m of the avatar IK head and whose bounds extents
are no larger than 0.35 m are switched to `ShadowsOnly`, following Chassis'
first-person approach. Their original shadow modes are cached and restored
only if the renderer still has the mode S1CORE set. This preserves their
shadow-casting contribution and does not change remote avatars, but it is a
renderer-level setting and may also hide the face in reflection or preview
cameras while the feature is active. That camera-specific behavior remains
unverified in-game.

The independent **On-foot first-person body view (experimental)** setting
controls this visibility feature; it is off by default and is separate from the
camera-offset preferences. The feature starts only if the body and head are not already visible/hidden;
those states may belong to another mod. It tracks the avatar's hierarchy
layers and leaves them alone during restoration if their membership or layer
values changed while the feature was active. Other changes are restored only
while the affected value still matches the value S1CORE set. If an API or
runtime operation fails, the setting is turned off and S1CORE attempts a
conditional rollback. This is best-effort isolation, not a guarantee of
compatibility with third-party camera/body mods or a substitute for in-game
testing. The reflection adapter fails closed if expected game members are
missing. API names were checked against public Schedule I mod source:
[0.4.7 local body visibility handling](https://github.com/DooDesch-Mods/ScheduleOne-PropHunt/blob/bf4624e71a109ec1fd6daf5dce7d0c5f1e7cc7c9/Compat/BodyVisibility.cs)
and [Chassis' local head visibility handling](https://github.com/DooDesch-Mods/ScheduleOne-Chassis/blob/ee90e5f032a49965445d7d6627bd538dd81bf117/Seating/FirstPersonView.cs).
The game-state gates use public game API names, but this feature has not been
validated in-game. While the body view is active, S1CORE now also hides only
enabled renderers beneath the local avatar's current `CurrentEquippable`;
colliders, the separate first-person viewmodel, and networking state are left
untouched. Renderer states are restored conditionally on equipment changes,
disable, scene load, or shutdown. Held-item renderer changes enter only after
the on-foot body view has acquired ownership; third-person and other/unsafe
camera states do not enter this held-item path. This may remove a duplicate held-item model,
but has not been validated with all equipment or clothing. It does not hide
duplicate avatar arms, filter attacks against the local avatar, or repair
game/mod interaction raycasts; those still require game-specific runtime
validation. Use **Log first-person renderers** in S1CORE's settings and share
the resulting log when diagnosing duplicate arms, facial geometry, equipment,
or camera handoff issues. The on-demand report lists active cameras and their
culling masks, then the transform hierarchy and renderers under the first-person
viewmodel, its avatar and hand container, the local avatar, and held item.
Renderer output includes visibility, layer, mesh, bones, and bounds. Repeated
mesh/bone signatures across viewmodel and local-avatar roots are reported only
as possible duplicates; this is heuristic and does not delete or hide objects.
The inventory is read-only and caps renderer and hierarchy output at 256
entries; it does not guess which renderer is safe to hide. The
previous `StartVehiclesInFirstPerson` Chassis
integration has been removed; adjust `[Chassis] StartInFirstPerson` separately
if it changed that setting.

When **Detect main-thread stalls** is enabled, the watchdog's last-known
activity now distinguishes body/camera capture, avatar-layer snapshot,
visibility apply/restore, facial filtering, held-item adjustment, and Harmony
hook installation. This narrows down which S1CORE operation overlapped a
missed heartbeat; it is still correlated activity, not call-stack attribution
or proof of the root cause.

### Chassis controller and performance settings

The optional **Chassis controller horn** setting maps Xbox `X` /
PlayStation `Square` (Unity Input System `buttonWest` by default) to Chassis' public
`ChassisApi.Honk` action. It is off by default, fires once per press, and only
acts while the local player is the driver's seat occupant, vehicle input is
accepted, and the game is not in text-entry mode. This intentionally uses
Chassis' public one-shot horn API rather than emulating its private held-horn
state; holding the button does not produce a continuous horn. The adapter only
supports Chassis versions exposing the verified `Chassis.Api.ChassisApi.Honk`
signature. Change `[S1CORE] ControllerChassisHornButton` in
`UserData/MelonPreferences.cfg` to another public Unity `Gamepad` control
property such as `buttonNorth`, `start`, or `rightShoulder` if the default
conflicts with a game binding.

The optional **Chassis controller hazard lights** setting maps Xbox `LB` /
PlayStation `L1` (`leftShoulder` by default) to Chassis' public `ChassisApi.Indicator` and
`ChassisApi.SetIndicator` APIs. It toggles hazard lights on a press and is off
by default. It acts only for the local driver's vehicle when that vehicle
accepts input and the game is not in text-entry mode. Choose a free button;
this may conflict with a separately configured Chassis controller binding.
Change `[S1CORE] ControllerChassisHazardButton` to a public Unity `Gamepad`
control property to choose a different button. These are control property
names, not Input System paths. Both adapters cache reflection accessors per
gamepad type/control and retain their prior defaults.
This adapter was checked against
[Chassis commit `ee90e5f`](https://github.com/DooDesch-Mods/ScheduleOne-Chassis/tree/ee90e5f032a49965445d7d6627bd538dd81bf117);
other versions and in-game/multiplayer behavior have not been tested.

The published Chassis 1.15.2 source has its own controller bindings for
first-person view, left and right indicators, and ignition. Under `[Chassis]`
in `UserData/MelonPreferences.cfg`, the respective entries are
`FirstPersonButton`, `IndicatorLeftButton`, `IndicatorRightButton`, and
`IgnitionButton`. Each accepts a Unity Input System control path, such as
`<Gamepad>/buttonWest` for Xbox X; an empty value disables that button binding.
These are separate from the keyboard keys. Pick a button that does not
conflict with game or other mod controls. This does not remap E or add
controller support to other Chassis controls or other mods. Available options
can differ in older versions; see
[Chassis bindings source](https://github.com/DooDesch-Mods/ScheduleOne-Chassis/blob/ee90e5f032a49965445d7d6627bd538dd81bf117/Vehicles/Bindings.cs)
and the [Chassis controls](https://github.com/DooDesch-Mods/ScheduleOne-Chassis/blob/ee90e5f032a49965445d7d6627bd538dd81bf117/README.md#controls).

Chassis also documents a graphics **Mirrors** setting and `[Chassis] Mirrors`
preference; `0` turns its mirrors off. For a reversible performance comparison,
note the current setting, compare the same save and location with mirrors off
and on, then restore it. This is a test of one rendering feature, not proof
that Chassis caused a hitch or a guarantee of higher frame rate. S1CORE does
not change Chassis preferences.

### Inkubator controller integration

The optional **Inkubator controller rotation** setting adds Xbox LB/RB
rotation to Inkubator's preview character while its editor is open. It is
disabled by default and uses Inkubator's public `EditorUI.IsOpen`,
`EditorUI.Tick()`, and `Preview.RotateAvatar(float)` APIs; each shoulder rotates
at 90 degrees per second, matching its existing A/D preview rotation rate.
The adapter resolves these methods reflectively and fails closed if they are
unavailable. The implementation was checked against
[Inkubator source commit `f56733f`](https://github.com/DooDesch-Mods/ScheduleOne-Inkubator/tree/f56733f689e409c0fb73b0abf79eaef4cd21fce8/Editor);
other versions have not been tested. This integration does not add controller
support to Inkubator's selection, painting, or other editor controls, nor does
it change any other linked mod's bindings.

### SimpleCall controller integration

The optional **SimpleCall controller action** setting maps Xbox X /
PlayStation Square to SimpleCall's public `DealerCallController.CallDealerToPlayer`
action. It is off by default and only invokes the action when SimpleCall's
`CallDealerButton` is active in the phone UI and the game is not in text-entry
mode. Change `[S1CORE] ControllerSimpleCallButton` in
`UserData/MelonPreferences.cfg` to a public Unity `Gamepad` control property
name to choose a different button. If SimpleCall and the Chassis horn are
assigned the same control and a dealer call succeeds on that press, S1CORE
consumes that press before polling the Chassis horn, preventing both actions
from firing together. It does not navigate the phone UI or alter the button's
own behavior.
This adapter was checked against
[SimpleCall commit `d1f5774`](https://github.com/tiagovitorino97/SimpleCall/tree/d1f57742119339cf1c317081b48259cdda27f50a);
other versions and in-game controller behavior have not been tested.

### Download a production DLL build

Each push, pull request update, or manual run executes regression tests and
builds the production DLL. Open this repository's **Actions** tab, choose
**Test build**, and select the successful run for the commit you want. Download
the **S1CORE-production-dll** artifact at the bottom of the run page.
Extract it and copy `Mods/S1CORE.dll` to the game's `Mods` folder.
Install MelonLoader separately. No other mod is required; ModSettings and
Mod Manager & Phone App are optional and are not included in the artifact.
GitHub artifacts expire after 30 days; rerun the workflow to create a fresh
artifact. Test builds are not automatically approved releases, and GitHub
Actions must be enabled for the repository.

### Build

Requires a .NET SDK that can target .NET 6 and the `net6` directory from
[MelonLoader 0.7.3](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3).
Neither ModSettings nor Mod Manager & Phone App is a compile-time or runtime
requirement. Game assemblies are not needed to compile. With the MelonLoader
references extracted to `MelonLoader/net6`, run:

```sh
dotnet build CompatibilityHelper/CompatibilityHelper.csproj -c Release \
  -p:MelonLoaderDir="/path/to/MelonLoader"
```

For an installed game with MelonLoader already installed, pass the game
installation directory instead:

```sh
dotnet build CompatibilityHelper/CompatibilityHelper.csproj -c Release \
  -p:GameDir="/path/to/Schedule I"
```

`GameDir` resolves references from `GameDir/MelonLoader/net6`; use
`MelonLoaderDir` when MelonLoader is stored separately or in a nonstandard
location. Obtain MelonLoader 0.7.3 from its official release page above and
install/extract it according to its instructions. Do not copy game-generated
assemblies into this repository: they are proprietary and are not needed by
this project's reflection-based game API adapter. The CI build downloads the
public MelonLoader 0.7.3 release archive, verifies its pinned SHA-256, and
uses only `MelonLoader/net6` reference assemblies; it does not fetch or package
game assemblies.

The cloud build and GitHub Actions share the pinned dependency setup.
`./eng/build-s1core.sh` downloads the official MelonLoader 0.7.3 archive,
verifies its SHA-256, extracts only `MelonLoader/net6`, and passes the result
as `MelonLoaderDir`. Run the script from a cloud development shell to
reproduce the production build without installing the game or committing
loader binaries. A direct `dotnet build` without `MelonLoaderDir` (or
`GameDir`) fails because these references are intentionally not vendored.

The output is `CompatibilityHelper/bin/Release/net6.0/S1CORE.dll`.
For Windows PowerShell, use the same command on one line with Windows paths.
Run the dependency-free diagnostic regression checks with
`dotnet run --project tests/S1Core.Diagnostics.Tests/S1Core.Diagnostics.Tests.csproj -c Release`
using .NET 8. The build workflow runs these checks before packaging.
At runtime the helper resolves Unity's generated `Application` and `Time` APIs
from the game installation. If they cannot be found, FPS control or frame
monitoring is unavailable and a warning is written to the log; the patch scan
remains available.
The framework inventory prefers registered Melon mod versions and labels
assembly-derived version metadata separately. Assembly versions are not
assumed to equal release versions, and the inventory does not declare missing
dependencies or known-compatible game versions.

### Investigating shutdown patch errors

The reported `HarmonyException: IL Compile Error` with
`InvalidProgramException` occurred while MelonLoader was unregistering and
unpatching during shutdown. The excerpt does not identify the original target,
patch, or responsible mod. Messages from Polyfill immediately before the error
do not establish that Polyfill caused it.

To gather evidence, reproduce the session, open Settings > Mods > S1CORE, and
run **Log loaded mods and plugins**, **Log overlapping Harmony patches**,
**Log duplicate Harmony patches**, and **Log all Harmony patches**
before quitting. Then quit normally and save the complete
`MelonLoader/Latest.log` before starting the game again. The snapshot can be
large and reflects a non-atomic snapshot of current registrations: it does not
capture later changes or non-Harmony detours, and it does not identify the
patch that failed. Remove personal information from the log before sharing it.

The supplied excerpt also reports a Side Hustle profile warning about an
unresolved `DooDesch-Personnel` dependency, even though Personify installation
was then reported as successful. Check the selected profile's dependencies and
the mods' instructions before restarting; this warning does not establish
whether Personnel is available in that specific profile. The full log lists
Personnel 2.9.8 in the running session, which does not establish that the new
profile contains it. The Sideload `languagechange` warnings say those page
event handlers will not run in that engine; they do not, by themselves,
establish the cause of the Harmony shutdown error.

The full log in issue #2 also records failed `Customer.ProcessHandover` patch
attempts for Custom Brands, Brand It, and Drug Pack, plus a
`LandVehicle.Awake` null reference during Rain's asset re-registration. In the
latest attached log, S1CORE was enabled before the exception and reports the
failing instance as `supercar(Clone)` at 07:30:26.763, immediately after Rain's
“Re-registering all assets” at 07:30:26.720. The stack is still the game's
`ScheduleOne.Vehicles.LandVehicle.Awake` user logic; it does not identify the
null member or prove Rain caused it. The diagnostic now also records component
types when available, or explains when enumeration is unavailable; this may
help investigate prefab prerequisites but does not identify the null member. Polyfill is
present and reports other repairs; S1CORE does not replace it or treat it as a
requirement. Investigate other patch failures independently with specific
versions and minimal reproductions before applying fixes.

The newer issue #2 log reports `supercar(Clone)` again during Rain asset
re-registration and includes its attached components. The same game
`Awake` stack still does not identify the null reference. It reports 50 FPS
requested by S1CORE, but does not establish the frame rate actually achieved.
Other mods report long frames and a 40 ms callback coinciding with garbage
collection; those observations do not prove the cause of the reported spikes.

An earlier issue #2 log reached the `Menu` scene but reported that S1CORE
could not load ModSettings 0.3.1, followed by 7,049 repeated S1CORE
`NullReferenceException` entries in `OnUpdate`. The follow-up build guarded
initialization, and the subsequent log records one ModSettings warning but no
S1CORE errors; this build reports the missing optional menu at info level,
accesses ModSettings by reflection, and does not need its DLL at build time.
The session proceeds beyond the menu into gameplay; a separate
`LandVehicle.Awake` null reference is logged during Rain's Car Mod asset
re-registration. The optional Mod Manager & Phone App reads the same
MelonPreferences settings; `[S1CORE]` follows its documented category
discovery rule, and old values are migrated from `[CompatibilityHelper]`.
PhoneScroll 1.4.1 is also present in the log, but the log does not establish
whether phone scrolling or controller navigation is working.

The controller API in this build is an integration surface for mods that
explicitly use Unity Input System actions. S1CORE now also scrolls the active
phone `ScrollRect` with the right stick (or either stick if compatibility
scrolling is enabled) and uses D-pad scrolling only when no phone control is
selected. D-pad navigation on a selected phone control is delegated to the
game's UI navigation even when that control is outside a ScrollRect subtree,
avoiding an extra fallback scroll moving items out from under focus. S1CORE
does not select or click phone icons, repair
missing UI navigation links, make arbitrary custom menus navigable, add
pet/interact actions to cat mods, or rewrite existing prompt labels; those
require UI-specific or mod-specific adapters and in-game validation.

The updated issue #2 log confirms that the opt-in `LandVehicle.Awake`
diagnostic captured `supercar(Clone)` and preserved its exception. It still
does not identify the null member, and the log continues into gameplay rather
than showing a fatal process crash. Compare the same vehicle load with Rain
disabled and inspect the new component list before considering a narrow fix.
Do not suppress the exception or skip vehicle initialization.

## Work still needed

This is an early diagnostic helper, not an all-in-one repair tool. There is no
safe generic method to rewrite arbitrary mods: their behavior, game versions,
and Harmony assumptions differ. Automatic patching without a reproduced,
mod-specific failure can create crashes, corrupt saves, or new conflicts.

To move toward broader, safe compatibility, the next work should be:

1. **Validate in Schedule I:** Check startup, both Mods menus, preference
   persistence, Harmony scans, scene timing, frame reports, and enabling,
   changing, and disabling the FPS cap on the supported IL2CPP build. Verify
   that no dependency other than MelonLoader is needed to start S1CORE.
2. **Collect reproducible compatibility cases:** Record the game build,
   MelonLoader version, involved mod versions, relevant log excerpts, and exact
   steps for each failure. Test suspected conflicts with mods isolated and
   together; a shared Harmony target alone does not establish a conflict.
3. **Improve diagnosis:** Extend the loader Harmony-ID mapping to other
   verifiable owner relationships, report patch ordering and metadata, and
   distinguish evidence from likely conflicts. Detect dependency/version
   mismatches without assuming that unregistered assemblies are missing.
   Add tests for report formatting and settings boundaries.
4. **Add targeted recovery only:** For each confirmed case, implement a small,
   opt-in, version-checked adapter with a disable/rollback path and regression
   test. Never apply broad patches to unknown mods or silently alter saves.
5. **Measure startup and loading accurately:** The current scene metric covers
   only the interval between two loader callbacks. Separately measure cold
   process startup, MelonLoader/mod initialization, save loading, and scene
   asset loading before attempting optimizations.
6. **Find actual performance costs:** Add low-overhead, opt-in profiling for
   main-thread CPU/GPU timings, GC allocations and pause times, memory, and
   expensive patch callbacks where supported. Compare before/after with the
   same game, save, hardware, and mod set; do not log every frame.
7. **Test stability and frame pacing:** Exercise long sessions and scene/save
   transitions with representative mod combinations. Verify the cap alongside
   VSync, display refresh rates, and other frame-rate mods; do not claim a
   universal FPS target or lag-free guarantee.
8. **Expand supported environments and releases:** Test the documented
   Mod Manager & Phone App integration in-game; decide whether Mono is in
   scope, test each backend and game/loader version independently, and add
   validated package metadata for in-game mod managers.
9. **Expand controller support:** Test phone scrolling in-game and against
    PhoneScroll and Mod Manager; built-in UGUI focus navigation is not
    overridden because Unity's input module may already handle it. Add
    focus-navigation adapters for phone UIs that need them, per-mod action
    adapters for mods that poll keyboard input (such as cat pet/interact
    actions), and rebinding-aware prompts through the game's prompt manager.
    Use the controller-specific action and current-input prompt helpers where
    the target mod exposes a Unity Input System action.
    Do not claim universal support without testing each target mod's input
    path, UI, and control scheme.
10. **Coordinate with other frameworks:** Identify Polyfill, S1API, S1MAPI,
   Personnel, SideHustle and MeshVault through verified version-aware adapters;
   do not replace or duplicate their functionality.
11. **Fix Rain's Dealership vehicle initialization:** Reproduce the reported
    failure, identify which Rain prefab and required reference is null, compare
    with Rain disabled, then implement and test a narrow version/prefab-specific
    compatibility adapter. Validate registration, purchase, save/reload, and
    multiplayer without swallowing `LandVehicle.Awake` exceptions.
12. **Develop targeted modules:** Investigate Chassis and other vehicle mods,
    Based properties, Fortify systems, MapExpansions, NPC navigation and
    rendering with reproducible cases and game-side profiling. Preserve
    networking, essential simulation, NavMeshes, colliders and save data.

Until those steps are completed, diagnostics and the optional FPS cap can help
investigate problems but cannot promise faster startup, fix arbitrary broken
mods, prevent frame spikes, or guarantee stability.
