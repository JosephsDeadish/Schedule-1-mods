# Schedule-1-mods

## Compatibility Helper

A MelonLoader mod for the **IL2CPP** version of Schedule I. It provides:

- A manual scan for methods patched by multiple Harmony owners. Results are
  written to `MelonLoader/Latest.log`; a shared target is a clue, not proof of
  a conflict. Run the scan again after loading a save to include later patches.
- An optional FPS cap, off by default, to help with frame pacing. It sets
  Unity's `Application.targetFrameRate` only when enabled or changed; it does
  not change VSync, which may take precedence. Disabling the cap restores the
  previous value unless another mod has changed it.
- Settings in the game's Mods settings tab via ModSettings, also saved in
  `UserData/MelonPreferences.cfg` under `[CompatibilityHelper]`.

This is a diagnostic aid, not an automatic conflict resolver. It cannot repair
outdated mods, detect every incompatibility (including non-Harmony patches), or
guarantee improved performance or stable FPS. Harmony owner IDs may not match
mod names. Use the log alongside mod documentation, update mods, and isolate
suspected conflicts one at a time.

### Install and use

Install MelonLoader 0.7.3 and
[ModSettings](https://thunderstore.io/c/schedule-i/p/holyfurries/ModSettings/)
0.3.1 or later for IL2CPP. Install the built `CompatibilityHelper.dll` into
the game's `Mods` folder alongside `ModSettings.dll`, then restart the game.
Open Settings > Mods in the main menu or pause menu and find Compatibility
Helper. Select **Scan** to log shared Harmony targets; optionally enable and set
the FPS cap. If the Mods tab cannot be built, consult the log and edit the
preferences file directly.

### Download a test build

Each push, pull request update, or manual run builds a test DLL. Open this
repository's **Actions** tab, choose **Test build**, and select the successful
run for the commit you want to test. Download the
**CompatibilityHelper-test-build** artifact at the bottom of the run page.
Extract it and copy `Mods/CompatibilityHelper.dll` to the game's `Mods` folder.
Install MelonLoader and ModSettings separately as described above; they are not
included in the artifact. GitHub artifacts expire after 30 days; rerun the
workflow to create a fresh one. Test builds are not automatically approved
releases, and GitHub Actions must be enabled for the repository.

### Build

Requires a .NET SDK that can target .NET 6, the `net6` directory from
[MelonLoader 0.7.3](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3),
and [ModSettings 0.3.1](https://github.com/holyfurries/mod-settings/releases/tag/v0.3.1).
Game assemblies are not needed to compile. With both dependencies extracted,
run:

```sh
dotnet build CompatibilityHelper/CompatibilityHelper.csproj -c Release \
  -p:MelonLoaderDir="/path/to/MelonLoader" \
  -p:ModSettingsPath="/path/to/ModSettings.dll"
```

The output is `CompatibilityHelper/bin/Release/net6.0/CompatibilityHelper.dll`.
For Windows PowerShell, use the same command on one line with Windows paths.
At runtime the FPS cap resolves Unity's generated `Application` API from the
game installation. If that API cannot be found, the cap is unavailable and a
warning is written to the log; the patch scan remains available.
