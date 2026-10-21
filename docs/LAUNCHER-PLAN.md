# Gizmo launcher — 2026-10-06

User request: launch Pitfall through Gizmo using the settings selected in the app. Windows PC first. The Windows implementation now has a Launch Pitfall action on Game Settings and persists the selected size and Fit/Crop/Stretch video policy through the existing shim config. See the current acceptance state below.

## User flow

1. Choose a game copy. Show the exact executable path and whether its build supports the runtime helper. For this development stage, use the existing disposable research copy; keep the installed game read-only.
2. Choose output size from presets or custom width/height. Select a monitor/current desktop size and window mode. Begin with verified windowed behavior; borderless and exclusive fullscreen need their own implementation and acceptance.
3. Enable correct world aspect and select optional FOV adjustment. Default follows the game's vertical FOV and camera zoom. Until a degree-based control is implemented, expose the verified view multiplier clearly: 1.0 = game default, larger = wider. Display effective degrees only with a known camera FOV; do not label a multiplier as degrees or assume every scene uses 50 degrees.
4. Select the verified UI fit and one video policy: Fit, Crop, or Stretch. Fit is the default; crop fills the window and trims edges; stretch fills it without preserving proportions.
5. Click **Launch game**. Validate and save the launch configuration, prepare the owned helper files, then start the exact executable with its containing folder as the working directory. Show running/closed/error state. A second click while the same target is running should show that game rather than start another instance.

Resolution and helper changes take effect on the next launch. Keep profiles in Gizmo's own application data so editing a choice does not immediately modify a game folder. Existing registry-backed graphics settings remain explicitly separate; the launch action must not silently change them or apply the 4-GB EXE patch.

## Existing implementation and gaps

Luna source inspection found no game-launch command. `GameSettingsViewModel` and `MainWindow.axaml` already contain registry graphics controls and a curated size selector. `DisplayShim.RenderConfig` emits only windowed, width, height and log; it does not enable the verified engine bridge or camera correction. The publish script stages a separately built x86 helper next to the x64 app.

`DisplayShim.Install` currently overwrites `d3d9.dll` and its INI; `Remove` deletes by name. Launcher integration must establish ownership before using those operations. Refuse an unknown existing proxy rather than overwriting it. Record helper/config identity and rollback state for files Gizmo creates, and never delete changed or foreign files on disable. A selected target must not resolve through a junction/symlink to the protected source installation.

Several existing display notes need correction: successful backbuffer creation does not verify UI/world proportions; “Native” currently means the adapter's current mode, not the panel's physical native resolution; the old centered-4:3/letterbox claim is not evidence of an implemented policy. Replace these claims when wiring the launcher.

## Ordered stages

| Stage | Concrete result | Acceptance |
| --- | --- | --- |
| L01 Profile and target | Persist selected executable and display/FOV choices in Gizmo app data; validate custom sizes and supported build; no game writes while editing. | Reopen retains profile; invalid/missing targets and partial sizes give actionable messages. |
| L02 Owned helper preparation | Versioned non-diagnostic x86 helper, complete INI renderer, foreign-file guard and recoverable preparation. | Exact intended keys; source/target validation; refuse foreign proxy; previous owned configuration recoverable after a failed preparation. |
| L03 Launch button and lifecycle | Save selected profile, prepare its target, start EXE directly, show running/errors, prevent duplicate launch. | Real research-copy launch uses chosen settings; working directory is correct; app remains usable; game closing updates state. |
| L04 Display and camera controls | Presets/custom size, current monitor size, windowed mode, correct aspect and optional FOV control. | Live readback agrees with chosen settings; visual world/UI acceptance; background input/focus behavior retains the accepted correction. |
| L05 UI/video integration | Verified uniform UI scaling and per-video crop framing. | HUD, menu, subtitles and representative videos preserve proportions at the selected sizes; effects/offscreens are unaffected. |
| L06 Additional modes | Borderless/fullscreen, supported options and profiles only after research. | Mode-specific launch, desktop return and input acceptance; no unsupported options presented as working. |

Keep each stage reviewable and stop after reporting its result, following the project's staged workflow. Mod packages, arbitrary cheats and post-processing remain later features.

## Current implementation state

The user visually accepted gameplay world proportions, the book, fonts, HUD fit and whole-frame video Fit at 1280x720. The released app config enables the matching proven camera/UI helpers. The launcher starts the exact registry-discovered executable with its game folder as working directory. It enables the helper when needed to apply the selected display and video settings. Crop and Stretch are exposed as alternatives; Fit is the only video mode visually accepted. Menu underline and startup-image handling are not included as solved features. See [RUNTIME-ASPECT-FOV.md](RUNTIME-ASPECT-FOV.md) and [RUNTIME-HUD-TRACE.md](RUNTIME-HUD-TRACE.md) for evidence. The package helper is built without diagnostic trace flags.

Source pointers: `src/Gizmo86.Core/GameSettings/{DisplayShim,DisplayModes,GameInstallLocation}.cs`, `src/Gizmo86.Desktop/ViewModels/GameSettingsViewModel.cs`, `src/Gizmo86.Desktop/MainWindow.axaml`, `scripts/publish.ps1`, `native/d3d9proxy/`.

## Build delivered 2026-10-06

The Windows Desktop publish now includes a Launch Pitfall action, selected window size, and persisted-in-shim Fit/Crop/Stretch choice. Launch resolves the installed executable from the existing game registration and starts it in its game folder; when modern graphics are off, launch enables the helper and writes the selected settings first. The helper config also enables the visually accepted HUD camera aspect correction, world aspect, and flat UI fit. Published output: artifacts/archive/legacy-publish-20261020/Desktop/win-x64/Gizmo86.Desktop.exe with its self-contained runtime folder and packaged x86 display helper. The user has not yet visually verified launching from the published EXE or Crop/Stretch modes. The underline and startup still image remain open issues; they are not reported as fixed.

