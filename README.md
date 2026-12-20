# Schedule-1-mods

## S1CORE

A MelonLoader mod for the **IL2CPP** version of Schedule I. It provides:

- A manual scan for methods patched by multiple Harmony owners. Results are
  written to `MelonLoader/Latest.log`; a shared target is a clue, not proof of
  a conflict. Run the scan again after loading a save to include later patches.
- An optional FPS cap, off by default, to help with frame pacing. It sets
  Unity's `Application.targetFrameRate` only when enabled or changed; it does
  not change VSync, which may take precedence. Disabling the cap restores the
  previous value unless another mod has changed it.
- Optional frame-spike monitoring, off by default. It counts Unity frame
  intervals that meet the configured threshold and records average and longest
  frame times. Use **Report** in Settings > Mods to write a summary to the
  MelonLoader log; reporting resets the counters. The report also includes 1%
  and 0.1% low FPS based on the average of the slowest 1% and 0.1% of the
  latest 6,000 valid frames, requiring at least 100 and 1,000 samples
  respectively. It reports process-wide managed GC collection counts and an
  approximate managed heap size, not per-mod costs or GC pause times. Samples
  reset when monitoring stops or the spike threshold changes.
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
loader-created Harmony instance, the scan includes the associated mod name and
version. Other Harmony IDs may not map to a registered mod. Use the log
alongside mod documentation, update mods, and isolate suspected conflicts one
at a time.

### Install and use

Install MelonLoader 0.7.3 for IL2CPP. Install the built `S1CORE.dll` into
the game's `Mods` folder, then restart the game. Install
[ModSettings](https://thunderstore.io/c/schedule-i/p/holyfurries/ModSettings/)
0.3.1 or later alongside it to enable the ModSettings controls. Mod Manager &
Phone App is also supported as an optional settings interface; its Config and
Phone Settings screens discover S1CORE's MelonPreferences category
automatically. Preference changes are read by S1CORE during updates, so the
FPS cap and monitoring options do not require a separate manager API reference.
Without either settings UI, S1CORE diagnostics still run and preferences can be
edited in `UserData/MelonPreferences.cfg`.
When upgrading from Compatibility Helper, remove the old
`CompatibilityHelper.dll` first; do not install both. Existing values in the
`[CompatibilityHelper]` preference category are migrated to `[S1CORE]`.
Open Settings > Mods in the main menu or pause menu and find Compatibility
Helper under its new name, **S1CORE**. Select **Scan** to log shared Harmony
targets or duplicate registrations, **Snapshot** to log Harmony targets,
or **Report** beside **Log loaded mods and plugins** to list
loaded mods. Mods that failed to load are not included; check the loader log
for them.
To collect frame
interval statistics, enable **Monitor frame spikes**, choose a threshold, play
for a while, then select **Report**. Optionally enable **Log scene init
intervals** to log callback timings when scenes load. Optionally enable and set
the FPS cap. If the Mods tab cannot be built, consult the log and edit the
preferences file directly.

### Download a test build

Each push, pull request update, or manual run builds a test DLL. Open this
repository's **Actions** tab, choose **Test build**, and select the successful
run for the commit you want to test. Download the
**S1CORE-test-build** artifact at the bottom of the run page.
Extract it and copy `Mods/S1CORE.dll` to the game's `Mods` folder.
Install MelonLoader separately. ModSettings is optional at runtime and is not
included in the artifact. Mod Manager & Phone App is optional and is not
included either. GitHub artifacts expire after 30 days; rerun the workflow to
create a fresh one. Test builds are not automatically approved releases, and
GitHub Actions must be enabled for the repository.

### Build

Requires a .NET SDK that can target .NET 6, the `net6` directory from
[MelonLoader 0.7.3](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3),
and [ModSettings 0.3.1](https://github.com/holyfurries/mod-settings/releases/tag/v0.3.1)
as a compile-time reference. Mod Manager & Phone App is discovered through
MelonPreferences and is not a build dependency. Game assemblies are not needed
to compile. With the build references extracted, run:

```sh
dotnet build CompatibilityHelper/CompatibilityHelper.csproj -c Release \
  -p:MelonLoaderDir="/path/to/MelonLoader" \
  -p:ModSettingsPath="/path/to/ModSettings.dll"
```

The output is `CompatibilityHelper/bin/Release/net6.0/S1CORE.dll`.
For Windows PowerShell, use the same command on one line with Windows paths.
Run the dependency-free diagnostic regression checks with
`dotnet run --project tests/S1Core.Diagnostics.Tests/S1Core.Diagnostics.Tests.csproj -c Release`
using .NET 8. The build workflow runs these checks before packaging.
At runtime the helper resolves Unity's generated `Application` and `Time` APIs
from the game installation. If they cannot be found, FPS control or frame
monitoring is unavailable and a warning is written to the log; the patch scan
remains available.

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
`LandVehicle.Awake` null reference during a period when Rain's Car Mod was
re-registering assets. Timing alone does not prove which mod caused that
exception. Polyfill already reports and attempts compatibility repairs in that
session; S1CORE does not replace them. Investigate these independently with
specific versions and minimal reproductions before applying any fix.

A later issue #2 log reaches the `Menu` scene but reports that S1CORE cannot
load ModSettings 0.3.1, followed by 7,049 repeated S1CORE
`NullReferenceException` entries in `OnUpdate`. This is a startup dependency
failure in S1CORE, not evidence that the game entered gameplay or froze. The
settings menu is now isolated as optional: without ModSettings, S1CORE keeps
its diagnostics initialized, logs one warning, and stops updates if core
initialization itself fails. The optional Mod Manager & Phone App UI reads the
same MelonPreferences settings; the category is named `[S1CORE]` so it matches
the manager's documented mod-name discovery rule. Old values are migrated from
`[CompatibilityHelper]`.

## Work still needed

This is an early diagnostic helper, not an all-in-one repair tool. There is no
safe generic method to rewrite arbitrary mods: their behavior, game versions,
and Harmony assumptions differ. Automatic patching without a reproduced,
mod-specific failure can create crashes, corrupt saves, or new conflicts.

To move toward broader, safe compatibility, the next work should be:

1. **Validate in Schedule I:** Check startup, both Mods menus, preference
   persistence, Harmony scans, scene timing, frame reports, and enabling,
   changing, and disabling the FPS cap on the supported IL2CPP build.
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
9. **Coordinate with other frameworks:** Identify Polyfill, S1API, S1MAPI,
   Personnel, SideHustle and MeshVault through verified version-aware adapters;
   do not replace or duplicate their functionality.
10. **Develop targeted modules:** Investigate Chassis and other vehicle mods,
    Based properties, Fortify systems, MapExpansions, NPC navigation and
    rendering with reproducible cases and game-side profiling. Preserve
    networking, essential simulation, NavMeshes, colliders and save data.

Until those steps are completed, diagnostics and the optional FPS cap can help
investigate problems but cannot promise faster startup, fix arbitrary broken
mods, prevent frame spikes, or guarantee stability.
