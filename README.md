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
0.3.0 or later for IL2CPP. Install the built `CompatibilityHelper.dll` into
the game's `Mods` folder alongside `ModSettings.dll`, then restart the game.
Open Settings > Mods in the main menu or pause menu and find Compatibility
Helper. Select **Scan** to log shared Harmony targets; optionally enable and set
the FPS cap. If the Mods tab cannot be built, consult the log and edit the
preferences file directly.

### Build

Requires a .NET SDK that can target .NET 6, an initialized Schedule I IL2CPP
installation with MelonLoader, and `ModSettings.dll`. Launch the game once with
MelonLoader to generate its IL2CPP assemblies. Then run:

```sh
dotnet build CompatibilityHelper/CompatibilityHelper.csproj -c Release \
  -p:MelonLoaderDir="/path/to/Schedule I/MelonLoader" \
  -p:ModSettingsPath="/path/to/Schedule I/Mods/ModSettings.dll"
```

The output is `CompatibilityHelper/bin/Release/net6.0/CompatibilityHelper.dll`.
For Windows PowerShell, use the same command on one line with Windows paths.
