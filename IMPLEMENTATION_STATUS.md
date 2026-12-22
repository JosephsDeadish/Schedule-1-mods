# S1CORE implementation status

## Stability recovery — current build

This section supersedes historical implementation claims below. The recovery
build has **not** been tested in Schedule I; normal gameplay, phone navigation,
rendering and performance are not claimed fixed.

- **Default-on master safe mode:** `EmergencySafeMode` prevents optional update
  work and installs no S1CORE runtime Harmony hooks. New `Recovery`-prefixed
  booleans default off and do not inherit old settings. Entering safe mode
  while running stops further optional updates, removes S1CORE-owned Harmony
  hooks, and attempts conditional state restoration; leaving it requires a
  restart. Cleanup errors are logged and require a restart.
- **Unavailable even outside safe mode:** native GameInput and UIScreen
  integration, phone lifecycle/selection/home hooks, body/held-item/camera
  changes, impact guard, vehicle diagnostics, controller action adapters,
  expansion markers and third-party profiler are disconnected from runtime.
  Their historical preference values cannot reactivate them. The old code is
  retained for investigation; this is a disablement, not a functional repair.
- **Still opt-in outside safe mode:** FPS/VSync controls, S1CORE-only update
  profiling, frame/memory/scene/stall diagnostics, and experimental phone
  scrolling. README lists every current preference and its default. Explicit
  menu reports are on-demand only. MelonPreferences.cfg is the keyboard- and
  controller-independent configuration fallback.
- **Phone diagnosis:** exported `HomeScreen.uiPanel` is declared as `UIPanel`;
  `UIContentPanel` derives from `UIPanel`. The export and log do not prove the
  concrete native object type or whether a managed base wrapper needs an
  IL2CPP cast. The home interception is disconnected, not "fixed"; the game
  and Sideload/PhoneScroll/Reflash/Mod Manager retain their own hooks.
- **Exception handling:** the disabled held-item helper now attempts rollback
  on partial application and reports a reflection invocation's underlying
  exception. A same-value change by another owner cannot be distinguished,
  and camera offset/body visibility are not claimed safe.
- **Updated issue #2 log:** 5,936 lines; 31 reported recovered stalls total
  78,784 ms, longest 14,391 ms, including loading intervals. A 597 ms interval
  near the profiler's 256-callback limit is correlation only. Profiling cost
  has not been measured independently in-game; third-party instrumentation is
  disabled. S1CORE-only profiling measures just its `OnUpdate` region.
- **Other errors:** the log shows 14 `Inventory.GetCopy` /
  `NPCData.PopulateNPCData` / `NPCData.GetDeepCopy` / `NPC.Awake` exceptions
  amid Northtown resident cloning; it does not identify the null member.
  Rain's `supercar(Clone)` throws in `LandVehicle.Awake` while `Seats`,
  `boundingBox`, `driveWheels` and `steerWheels` are reported present; the
  missing dependency is not established. Neither error is suppressed or
  patched, and neither is claimed fixed.
- **Validation limits:** synthetic tests cover safe-mode latching, isolated
  recovery key names, renderer rollback, and existing focus/input/ownership
  policies; they do not prove IL2CPP/Harmony behavior, real input pass-through,
  phone integration, renderer ownership, multiplayer or gameplay stability.

This checklist is a handoff, not a completion claim. “Implemented” means code
exists; it does not mean the feature has been verified in Schedule I. Current
source baseline begins at `f393b68`; later scoped improvements are tracked
below.

## Repaired experimental integrations

- Native input routing now uses a positive-ownership policy. `phone`, `ui`,
  `modal`, `menu`, and `inventory` are recognized owned contexts; unknown,
  stale, vehicle and gameplay contexts pass through. Axis clearing occurs only
  on owned-context transitions, not every callback.
- Phone home navigation validates the exported `UIPanel` base type and patches
  the native `Navigate(Vector2)` API when available. Selection continues to use
  `SelectSelectable` and `ScrollToCurrentSelectedSelectable`; dynamic icon
  discovery remains scoped to the live home panel.
- Held-item visibility tracks each renderer's original enabled state and
  restores only S1CORE-owned values that have not changed externally.
- Four independent recovery toggles are default-off:
  `RecoveryNativeGameInput`, `RecoveryNativeUiInput`,
  `RecoveryPhoneNavigation`, and `RecoveryFirstPersonRendering`.
- `EmergencySafeMode` remains the master gate and disables every toggle.
  Legacy `StabilitySafeMode` and legacy feature names do not migrate.

These repairs still require in-game verification. Successful synthetic tests
and compilation do not prove IL2CPP object lifetimes, native input pass-through,
phone navigation, or camera/renderer behavior.

## Build and dependencies

- [x] **Implemented and compiled:** MelonLoader 0.7.3 `net6` and Harmony build
  references; `MelonLoaderDir` and `GameDir` are configurable.
- [x] **CI dependency path:** workflow downloads the official MelonLoader 0.7.3
  archive and verifies its pinned SHA-256 before building.
- [x] **Recurrence analysis:** MelonLoader assemblies are intentionally not
  committed, so a plain `dotnet build` without `MelonLoaderDir` or `GameDir`
  cannot resolve the required references. CI and cloud sessions now use the
  same pinned-download build script. The available shallow Git history starts
  at a grafted commit and does not include `f393b68`, so earlier recurrence
  events cannot be compared to identify any additional historical cause.
- [x] **No game binaries required or committed:** the mod resolves game,
  Unity, and IL2CPP APIs through runtime reflection; no proprietary
  `Assembly-CSharp.dll` or generated game assembly is in CI or source control.
- [ ] **Runtime-unverified:** loading the compiled DLL against the user's
  Schedule I installation and its generated Unity/Il2CppInterop/game APIs.
- [x] **Implemented:** standalone `tools/ApiMetadataExporter` statically
  inspects managed PE/CLI metadata through `PEReader`; target assemblies are
  neither loaded nor executed. It inventories names, versions, hashes, MVIDs,
  namespaces, types, visibility, bases/interfaces, methods, fields, properties,
  events, attributes, dependencies, relevant Unity/UI/Input/Harmony references,
  and Harmony patch attribute constructor arguments where available.
- [x] **Implemented:** the exporter writes a structured JSON inventory,
  compact topic reports, and `ApiMetadataExport.zip`; it omits source binaries,
  method bodies, assets and absolute input paths. `--validate` checks JSON or
  archive structure and assembly hashes. The output also includes a manifest
  for existing S1CORE reflection hooks, and `--validate-targets` checks each
  type alias and exact return/parameter signature (plus virtual status where
  required) against the exported metadata, including inherited methods.
- [x] **CI integrated:** the diagnostics workflow runs exporter fixture tests
  and a Windows x64 publish job uploads the framework-dependent .NET 8 utility.
- [ ] **User action/runtime inputs pending:** run the exporter against the
  installed Schedule I 0.4.7f12/MelonLoader 0.7.3 environment, verify observed
  versions, inspect the archive and provide it for version-specific integration
  work. The repository does not contain game or installed mod assemblies.
- [ ] **Metadata/runtime boundary:** the manifest validates static declarations
  only; it cannot establish that Harmony hooks install or execute in the game.
  The manifest also does not yet cover every reflection lookup in S1CORE or
  third-party mod adapter signature.
- [x] **Opt-in runtime diagnostic export implemented:** the settings action
  writes a bounded JSON file under `MelonLoader/UserData` with game product
  and Unity versions, installed mod/assembly versions, installed Harmony
  registrations, active phone/panel/input contexts, S1CORE controller action
  registrations, renderer/camera inventory, callback timing reports, recent
  bounded stall records, and managed GC/heap values. Renderer object names and
  hierarchy paths are redacted; no absolute paths or preference values are
  exported. Actual hit-candidate ownership and failed-reflection history are
  not centrally captured and remain explicit limitations.
- [ ] **Not implemented:** automatic version-gated validation of every
  production Harmony target against user-supplied metadata. The exporter
  provides metadata and structural validation for cloud review/tests; existing
  production hooks retain their individual reflection signature checks.

Exporter run and validation instructions are in `README.md` under
**Static game and mod API metadata export**.

Reproducible cloud/CI build command (downloads MelonLoader 0.7.3, verifies its
pinned SHA-256, and passes the correct `MelonLoaderDir`):

```sh
./eng/build-s1core.sh
```

Alternatively, build against an existing installation:

```sh
dotnet build CompatibilityHelper/CompatibilityHelper.csproj -c Release \
  -p:GameDir="/path/to/Schedule I"
```

The referenced directory must contain `net6/MelonLoader.dll` and
`net6/0Harmony.dll`. Obtain MelonLoader from its [official 0.7.3 release
page](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3). The
diagnostic test project uses Unity-shaped test stubs; those are not used by the
production project.

## Phone navigation and scrolling

- [x] **Implemented and regression-tested:** selected phone `ScrollRect`
  vertical scrolling, right-stick horizontal scrolling, nested-panel bubbling
  at scroll boundaries, unique-target vertical fallback, and D-pad repeat
  backoff/conflict handling.
- [x] **Source-verified integration:** Sideload's `HomeGamepadScroll` hooks
  `HomeScreen.SetCanvasActive`, assigns the home icon `ScrollRect` to the
  game's `UIPanel.scrollRect` when vacant, and makes Sideload icon outlines
  maskable. Its `HomeScreenPatch` supports late app registration/removal.
- [x] **Experimental, opt-in:** a home-screen `UIContentPanel.Navigate` hook
  uses current icon positions, registers eligible unowned `UISelectable`
  components, and requests native scroll-to-selection. It checks for newly
  added, removed, disabled, reordered, or moved icons on navigation and rebuilds
  a cached directional graph only when that snapshot changes. A deterministic
  sibling-order fallback avoids dead ends when no geometric neighbor exists.
  The hook validates `HomeScreen.SetCanvasActive(bool)` and the
  `UIContentPanel.Navigate(Vector2)` override before installation, and leaves
  other panels to the game. Enable **Phone home navigation repair
  (experimental)** and reopen the phone.
- [x] **Implemented, limited scope:** `PhoneHomeNavigation` remembers the
  selected home application and restores it when the home canvas reopens,
  selecting the nearest available replacement if the remembered icon vanished.
- [x] **Implemented API:** the shared `ControllerUiFocusManager` provides
  disposable nested scopes, selection restoration, default selection,
  scroll-state callbacks, and containment predicates. Its active scopes are
  reset at Melon deinitialization and scene changes to invalidate stale tokens.
- [x] **Runtime bridge implemented, not runtime-verified:** Harmony postfixes
  connect exported `UIScreen.SetCurrentSelectedPanel` overloads and
  `SetToPreviousSelectedPanel()` to the existing focus manager. The bridge
  captures/restores each `UIPanel` selection and active scroll position,
  selects `defaultSelectable` or the first currently valid selectable when
  needed, and calls native select/scroll APIs. Screen teardown abandons its
  scopes without restoring into a disabled/destroyed screen. It does not
  independently enforce modal confinement or hook every dropdown, inventory,
  computer, customization, construction, or mod-configuration lifecycle.
- [x] **Partial input routing:** Harmony postfixes track
  `HomeScreen.SetIsOpen(bool)` and `AppsCanvas.SetIsOpen(bool)`. While either
  canvas is open, S1CORE switches `ControllerActionRegistry` to the phone
  context and gates its SimpleCall and Chassis horn/hazard adapters; these
  adapters resume when both canvases close.
- [x] **Implemented, limited and runtime-unverified:** exact-signature
  `GameInput` hooks suppress native movement/camera/vehicle axis callbacks and
  selected jump, sprint, attack, interact, reload, crouch, vehicle, and
  skateboard handlers outside the `gameplay` input context. Motion, camera,
  and vehicle axes are cleared on phone/UI context transitions and whenever a
  suppressed axis callback arrives. Shared `GetButton*` queries and dedicated
  UI navigation, submit, scroll, and map handlers remain native. No global
  Unity input filtering or `PlayerInput` disable is used.
- [ ] **Not implemented:** construction, drone, arbitrary third-party mod
  input suppression, action-map-level reconciliation, or automatic restoration
  of prior nonzero axis values. The native integration is signature-checked
  against available runtime types but its actual runtime behavior has not been
  verified; controller disconnect/reconnect and exception recovery also need
  in-game testing.
- [ ] **Runtime-unverified:** graph reachability in the actual game UI, native
  Harmony patch compatibility, and whether vanilla focus restoration handles
  S1API/Sideload app close and nested modals.
- [ ] **Runtime-unverified:** reaching every vanilla/modded app, dynamically
  registered apps, irregular grids, offscreen selection, focus return, and
  absence of competing native input.

Regression command:

```sh
dotnet run --project tests/S1Core.Diagnostics.Tests/S1Core.Diagnostics.Tests.csproj -c Release
```

## Controller compatibility

- [x] **Implemented, limited scope:** shared `ControllerActionRegistry` with
  named contexts, press/hold/release/double-tap triggers, duplicate
  owner/context/action rejection, callback isolation, and disposable
  registrations.
- [x] **Implemented, opt-in and narrow:** Chassis horn/hazard, SimpleCall call,
  and Inkubator preview rotation adapters.
- [x] **Implemented:** Chassis horn and hazard button controls can be selected
  by public Unity `Gamepad` property name; current defaults remain `buttonWest`
  and `leftShoulder`. Accessors are cached for each gamepad type/control pair.
- [x] **Implemented:** SimpleCall's control is configurable by the same property
  name convention. When a dealer call succeeds on the same assigned button as
  the Chassis horn, S1CORE consumes that press before polling the horn.
- [ ] **Not implemented:** general automatic controller remapping, glyph
  switching, virtual cursor, arbitrary mod-action adapters, comprehensive
  gameplay/menu input suppression, and integrations for Based, Fortify Your
  Base, House Builder, Personnel, MapExpansions, Hoverboard, Mjolnir, More Guns,
  Quantum Storage, or other listed mods.
- [ ] **Runtime-unverified:** Xbox, PlayStation, generic pad and Steam Input
  behavior; no physical controller test was available.
- [ ] **Source inspection only:** public Chassis and SimpleCall action methods
  and existing Sideload phone integration were reviewed. Inspected VNitro,
  Rollin, and Thor's Hammer actions poll keyboard/game input inline; no safe
  public action handler was established for those source revisions. No adapter
  is claimed for any additional mod from source inspection alone.

## First-person rendering and self-hit

- [x] **Implemented, experimental:** opt-in local body visibility, local
  head-disable flag, bounded local facial-renderer `ShadowsOnly` filtering,
  conditional restoration, and hiding renderers under the current local
  equippable. A diagnostic inventories cameras, renderer roots, bounds, layers,
  and possible viewmodel/avatar mesh matches.
- [ ] **Not fixed:** duplicate world/viewmodel weapons, duplicate arms,
  camera-specific shadow/reflection behavior, and character preview or vehicle
  handoff compatibility. The renderer diagnostic is heuristic; it does not
  establish which duplicate is safe to hide.
- [ ] **Runtime-unverified:** eyes/face clipping, body clipping, held-item
  animation, clothing/equipment combinations, customization, reflections,
  multiplayer visibility, phone previews, and vehicle transitions.
- [ ] **Blocked pending source/runtime evidence:** weapon-specific self-hit
  query filtering. The current first-person impact guard suppresses a `SendImpact`
  only when its `ImpactSource` is the local player's `NetworkObject`; it does
  not identify melee query provenance or distinguish legitimate self-damage.
  Do not treat it as a complete self-hit fix.

## Stalls and performance

- [x] **Implemented diagnostic only:** independent managed-thread heartbeat
  watchdog, stall thresholds, last-known S1CORE activity labels, and process-wide
  .NET GC count correlation.
- [x] **Implemented, opt-in and runtime-unverified:** an OnUpdate-managed
  profiler discovers direct overrides of MelonLoader 0.7.3 `OnUpdate`,
  `OnLateUpdate`, and `OnFixedUpdate`, then instruments those callbacks with
  reversible Harmony prefix/finalizer hooks. It also inventories up to 4,096
  Harmony targets and 8,192 prefix/postfix/finalizer registrations per refresh,
  and instruments selected third-party patch methods with reversible hooks.
  Profiling can be scoped by comma-separated exact mod name, Harmony ID, or
  assembly simple name; the callback and patch-method caps remain 256 total.
  Reports identify mod name/version,
  assembly/type/method, calls per second, inclusive/exclusive total/average/max
  elapsed time, and inclusive/exclusive current-thread managed allocation
  totals/averages/maxima. The collector is bounded to 256 callback instances
  and 64 nested callback frames;
  hooks are removed when profiling is disabled. Harmony owners are attributed
  only by a matching loader Harmony ID or registered patch assembly. Active
  callback identity is reported to the independent stall watchdog for
  correlation on the thread that owns the Unity update heartbeat. Shared base
  overrides are attributed by the actual Melon instance.
- [ ] **Runtime-unverified:** Harmony callback hooks, their owner attribution,
  and per-mod scope behavior have not been tested in Schedule I. Validate hook
  installation, callback identity, frame-time overhead, and exception safety
  before using these timings as optimization evidence.
- [ ] **Not implemented:** Unity/IL2CPP GC pause timing, synchronous asset
  loads, disk/save operations, NPC request-level duration, scene enumeration,
  camera/reflection workloads, or a root cause for recurring 1–3 second stalls.
  No gameplay operation is throttled based on static signatures.
- [ ] **No verified optimization or measured improvement:** no benchmark
  comparison of frame-time percentiles, longest stall, allocations, or
  >100/500/1000 ms frame counts has been captured.
- [ ] **Runtime-unverified:** the user's 6.116-second “on-foot body view”
  interval and subsequent “outside S1CORE update” stalls remain correlations,
  not proven causes.

## Local in-game evidence needed

1. Install the newly built `S1CORE.dll` alongside the existing mods and enable
   **On-foot first-person body view (experimental)** only for the rendering
   reproduction.
2. With empty hands, a bat, each firearm/melee weapon, skateboard, phone, and
   custom equipment, run **Log first-person renderers** while duplicate arms,
   weapons, facial geometry, or clipping are visible. Share the complete
   inventory plus the relevant `Latest.log` section. Include camera changes,
   reflections, customization, and vehicle entry/exit in separate captures.
3. For self-hits, capture the complete log and exact reproduction details:
   weapon/mod and version, body-view state, attack animation, hit target,
   damage/impact outcome, multiplayer status, and whether the hit coincides
   with a projectile, explosion, or melee overlap.
4. For phone navigation, record the installed Sideload/S1API/PhoneScroll
   versions, open the home screen and each affected app, and capture the log
   line `home screen scrolls with the controller`. Test D-pad and left-stick
   selection separately from right-stick scrolling; include app grids with
   partial rows, dynamically added apps, and nested panels.
5. To investigate freezes, enable **Detect main-thread stalls** at a 500 ms
   threshold, reproduce a 1–3 second pause, and share `Latest.log` from the
   session start through recovery, together with the time and action that
   preceded the pause. A new activity label narrows correlation only; a root
   cause still requires profiler or operation-level evidence.
6. For controller integration requests, include mod names/versions and the
   control that should work. Existing adapters are optional and must be
   checked for conflicts with the user's active bindings.

## Verification snapshot

- [x] **Production build:** `./eng/build-s1core.sh` downloaded the official
  MelonLoader 0.7.3 archive, verified its SHA-256, and built
  `CompatibilityHelper/bin/Release/net6.0/S1CORE.dll` with 0 warnings and 0
  errors.
- [x] **GitHub artifact published:** Actions run [#228](https://github.com/JosephsDeadish/Schedule-1-mods/actions/runs/50978472342)
  succeeded for commit `4ffd393dfaab47e3ee39344af371cb8ecf4072e6` and uploaded
  the downloadable `S1CORE-production-dll` artifact.
- [x] Diagnostic and API metadata test projects completed successfully in
  this workspace.
- [x] Production `S1CORE.dll` compiled locally against checksum-verified
  MelonLoader 0.7.3 references (no game assemblies).
- [x] Diagnostic regression suite passed, including scroll boundary tests.
- [x] Secret scanning passed for modified source and documentation.
- [x] CodeQL found no C# alerts.
- [ ] Live Schedule I/controller test and performance benchmark are not
  available in this environment.
