# U01 — unified settings delivery

2026-10-06. User authorized implementation and a Windows EXE for manual testing.

## Before

- Display choices and graphics actions were split across multiple controls.
- Changing resolution/video selections could immediately rewrite the helper configuration.
- Graphics checkbox rows did not notify draft changes.
- Distance verification compared the distance write against the resolution index.
- Launch prepared settings implicitly, and was confined to the settings page.

## After

- Game Settings contains Display, Graphics, Video, Controls, Engine options and Memory categories.
- One resolution selector supports presets, current desktop size and custom dimensions.
- One graphics list and one distance-clipping checkbox/slider edit a pending draft.
- A shared Apply settings footer validates and commits supported settings. Editing/loading performs no writes.
- Apply captures registry values and owned display files for this attempt, verifies writes, and rolls back failed changes. Unknown graphics bits are preserved; foreign/externally changed helper files are refused. Recovery records are retained under the application's local backup directory.
- Distance readback uses the distance field.
- Launch Pitfall is at the global top right, uses applied settings, and is disabled while edits are pending. It performs no implicit application.
- Memory retains its explicit separate operation. Fullscreen and Restore defaults remain unavailable pending U03/U02; controls and engine names remain informational.

## Build and acceptance

The Windows x64 Desktop publish completed successfully: 228 files, approximately 104.68 MB, including the display helper and .NET runtime.

Executable: `artifacts/archive/legacy-publish-20261020/Desktop/win-x64/Gizmo86.Desktop.exe`. Keep the entire output folder together.

No unit suite, desktop interaction or game/registry mutation was performed for this delivery. User runtime acceptance is pending. This build does not change the previously accepted native world, book, HUD or video scaling fixes.

Suggested manual flow: close Pitfall, select a preset/custom resolution and video mode, adjust graphics/distance, Apply settings, then Launch Pitfall. Confirm pending edits disable Launch and that Apply reports any ownership or permission problem clearly.

Stop at U01. U02 defaults, U03 fullscreen, export-format chooser/JPEG/FBX, editable input, engine switches and starting equipment remain later stages. PNG/DDS toolbar options remain until the replacement export chooser works. Startup still-image stretching and menu underline alignment remain separate unresolved runtime work.
