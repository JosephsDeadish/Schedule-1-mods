# S1CORE implementation status

## Recovery and functional implementation status

`EmergencySafeMode` defaults to `true`, prevents optional runtime work and
unpatches S1CORE Harmony hooks when activated. Repaired experimental features
are independently default-off. Legacy `StabilitySafeMode` and legacy feature
booleans are ignored. Successful builds and synthetic tests below do not
constitute in-game validation.

| Area | Status | Runtime entry point / configuration | Automated evidence / limits |
|---|---|---|---|
| Recovery gate | Implemented and runtime-connected | `CompatibilityHelperMod.OnUpdate` / `EmergencySafeMode` | Recovery mode tests; no game-session test |
| Shared controller actions | Implemented and runtime-connected, opt-in | `ControllerActionRuntime.Tick` from `UpdateCore`; `RecoveryControllerActionRegistry`; phone/UI tracking must initialize | Runtime-bridge tests exercise press dispatch/context changes and fail-closed routing; external mods must register callbacks |
| Chassis horn | Implemented, opt-in adapter | `ChassisControllerHorn.Tick`; `RecoveryChassisHornController`, configurable `RecoveryChassisHornButton` | Public API checked against bundled Chassis 1.15.2 metadata; other versions and in-game operation unverified |
| Chassis hazard indicators | Implemented, opt-in adapter | `ChassisControllerHazardLights.Tick`; `RecoveryChassisHazardLightsController`, configurable `RecoveryChassisHazardLightsButton` | Public API checked against bundled Chassis 1.15.2 metadata; other versions and in-game operation unverified |
| SimpleCall | Implemented, opt-in adapter | `SimpleCallController.Tick`; `RecoverySimpleCallController`, configurable `RecoverySimpleCallButton` | Public method signature is validated at runtime; compatible mod version not established |
| Backpack radial action | Implemented, opt-in adapter | `BackpackController.TryToggle`, exposed by the existing radial action registry; `RecoveryBackpackController` | Public `Backpack.PlayerBackpack` API checked against the public 1.10.2.0 source and bundled assembly metadata; other versions and in-game operation unverified |
| Native GameInput routing | Experimental, runtime-connected | `NativeGameInputIntegration.Update`; `RecoveryNativeGameInput` | Routing policy tests cover recognized/unknown contexts and transition clears; real input pass-through not validated in game |
| Native UI focus | Experimental, runtime-connected | `NativeUiFocusHooks.Update`; `RecoveryNativeUiInput` | Focus helper tests; real UIScreen lifecycle not validated |
| Phone home navigation | Experimental, runtime-connected | `PhoneHomeNavigationHooks.Update`; `RecoveryPhoneNavigation` | Synthetic UIPanel and dynamic icon tests; exact live IL2CPP type behavior not validated |
| First-person renderer/body view | Experimental, runtime-connected | `LocalHeldItemVisibility.Tick` and `OnFootBodyViewController.Tick`; `RecoveryFirstPersonRendering` | Ownership/rollback unit tests; camera-specific visibility, duplicate weapons and multiplayer not validated |
| Nested UI selection | Implemented, experimental hook | `NestedScrollToSelection.OnSelected`; installed with phone UI tracking | Tests include re-entry during scroll writes; runtime behavior unverified |
| Chassis 1.15.2 API | Automatically tested only by unit policy tests and metadata match | Horn and indicator adapters above | The API export identifies Chassis 1.15.2; other mods/versions are not claimed compatible |
| Gameplay hot-path optimization | Narrow, runtime-connected reduction | `ControllerVirtualCursor.Tick`; disabled cursor returns without reading the active input context or querying controller/UI reflection, and resets owned state only when needed | No in-game before/after measurement; other hot paths and third-party mod stalls remain unoptimized |
| NPC cloning, Based/Personnel, MapExpansions, Fortify/House Builder, vehicle initialization, combat self-hit | Not implemented | Required mod source/API evidence and confirmed root causes are not available in this repository | Existing log evidence does not establish a safe behavior-changing repair |
| Graphics profiles, radial menu, broad third-party adapters | Not implemented | No runtime implementation in this milestone | Not inferred from mod detection |

README documents a one-toggle-at-a-time testing sequence and exact
`MelonPreferences.cfg` settings. Keep `EmergencySafeMode = true` except during
an intentional test of one feature.

The detailed historical notes below may describe integrations that were
previously disabled or are only partially wired. The status matrix above is
the current implementation snapshot; all live behavior still requires
Schedule I 0.4.7f12 runtime verification.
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

### Source/API review for this milestone

- Backpack 1.10.2.0: public `Backpack.PlayerBackpack.Instance`,
  `IsUnlocked`, `IsOpen`, `Open()`, and `Close()` were checked against
  `D-Kay6/ScheduleOne-Backpack` at
  `e7bc65f326b96a46bd45c8afbba003ccdf0baafb` (`ScheduleOne-Backpack/PlayerBackpack.cs`)
  and the bundled metadata. The adapter only invokes these public handlers,
  keeps the mod's keyboard toggle intact, is off by default, and fails closed
  for unknown assembly versions or signatures.
- VNitro 0.4.2 source confirms `VNitroLiteMod.OnUpdate` polls Left Shift and
  `FixedUpdate_Postfix` applies the boost, but does not expose a safe public
  boost handler for S1CORE to invoke. No adapter was added.
- MoreGuns source confirms the patched ranged-weapon input path reads native
  primary/secondary input and fires or cocks via reflection. Replacing that
  behavior without a narrow verified input interception risks bypassing its
  wind-up/cooldown rules; no adapter was added.
- ThorHammer source confirms its stateful `HammerEquippable.Update` owns
  primary, secondary, jump, and configurable lightning-key handling. There is
  no verified public action API; no adapter was added.
- No gameplay maintenance consumer was added to the cooperative scheduler.
  The existing scheduler remains in use for bounded map-marker maintenance;
  broader mod performance changes require implementation-source evidence and
  reproducible runtime profiling.

This checklist is a handoff, not a completion claim. “Implemented” means code
exists; it does not mean the feature has been verified in Schedule I. Current
source baseline begins at `f393b68`; later scoped improvements are tracked
below.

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
- [x] **Experimental, opt-in:** a home-screen `UIPanel.Navigate(Vector2)` hook
  uses current icon positions, registers eligible unowned `UISelectable`
  components, and requests native scroll-to-selection. It checks for newly
  added, removed, disabled, reordered, or moved icons on navigation and rebuilds
  a cached directional graph only when that snapshot changes. A deterministic
  sibling-order fallback avoids dead ends when no geometric neighbor exists.
  The   hook validates `HomeScreen.SetCanvasActive(bool)` and the declared
  `UIPanel.Navigate(Vector2)` API before installation, and leaves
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
  context through `PhoneUiInputContext.UpdateContextTracking`; the shared
  `ControllerActionRuntime` dispatches registered context actions on the main
  thread. The three bundled opt-in adapters use `buttonNorth`/`buttonWest`/
  `buttonSouth` defaults and context/typing guards.
- [x] **Experimental, limited and runtime-unverified:** exact-signature
  `GameInput` hooks use an allowlist of positively owned interface contexts.
  Unknown, stale, vehicle, and gameplay contexts pass through. Axis callbacks
  do not repeatedly clear state; transition clears occur only when ownership
  changes. No global Unity input filtering or `PlayerInput` disable is used.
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
