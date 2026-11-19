# User acceptance and live tracking — 2026-10-21

## Accepted by user observation

The user explicitly approved the FPS overlay and confirmed model viewport camera controls; textured, shaded and wireframe preview modes; PCM playback controls and usable WAV export; skeleton overlay, names and parent list; intro skip/startup/menu sequence; CurrentLevel and Harry XYZ telemetry; readable level names and current level-aware connections; and static model-preview lighting. These are user acceptance reports, not new automated measurements. Face transfer was separately accepted with expected deformation.

## Requested adjustments implemented

- XYZ/level telemetry runs on a separate 100 ms dispatcher timer, using cached process discovery from the existing one-second monitor. The existing pending-read gate prevents overlapping reads. Executable verification remains cached by file length and modification time.
- The same read-only gameplay snapshot reads the existing PC idol pointer chain. It resolves the address before and after reading the byte, skips invalid pointers, and adds no blocking stability sleep. Existing actor/world/lifecycle guards still surround the snapshot.
- Gizmo Overview shows the observed game idol count. The count editor follows game changes until the user types a draft; polling preserves that draft until Set count or an explicit successful Read. Writes continue through the existing guarded writer.
- The skeleton list traverses parents before children, indents children, preserves original indices and parent names, and retains malformed/cyclic components without infinite recursion.

The faster cadence, automatic idol display refresh, and hierarchy adjustment require use in the updated app; prior acceptance is not proof of these new adjustments. No game was launched for this pass.

## Later: gameplay statistics

Requested counters: TNT thrown, sling shots fired, enemies killed, punches, jumps, total deaths, crocodile deaths, pitfalls fallen into, and extensible additional events. Before implementing, inspect readable scripts and native event sources. Count actual actions/outcomes rather than key presses, distinguish death causes, prevent duplicate samples, and define persistence/reset behavior. This is planned work, not implemented counters.

## Sources

User reports in this conversation, 2026-10-21. Existing PC telemetry implementation: `src/Gizmo86.Desktop/PcLaunchCheatService.cs`; existing verified idol pointer chain: `src/Gizmo86.Desktop/PcLiveResourceAmountService.cs`; UI polling and editor state: `src/Gizmo86.Desktop/ViewModels/GameSettingsViewModel.cs`; skeleton labels: `src/Gizmo86.Desktop/ViewModels/PreviewPane.cs`. Existing research: [CurrentLevel and position](RUNTIME-CURRENTLEVEL-AND-POSITION.md) and [idol HUD research](RUNTIME-IDOL-HUD-REFRESH.md). Native game HUD refresh and view-dependent low FPS remain separate open work.

## Build/package result

Desktop build succeeded with zero warnings and errors. The usual self-contained Windows x64 package was rebuilt at artifacts/publish/Gizmo86/win-x64/Gizmo86.exe. No runtime game test was performed for the new polling and hierarchy adjustments.

## Session C — user-reported acceptance, 2026-10-23

The user reports that startup/FPS, keyboard menu behavior, level/position telemetry, timers, Gizmo idol-counter refresh, HUD refresh, custom-message visibility, and timer CSV all pass. Inventory Add/Remove is accepted except for one visible defect: after removing the final item, the item HUD remains on screen as an empty panel. Treat that as a separate open UI visibility fix; do not mark inventory grant/removal itself broken. The user's report is live acceptance evidence, not a substitute for automated or source-level verification. The game remained user-controlled and was not relaunched during the font work.
