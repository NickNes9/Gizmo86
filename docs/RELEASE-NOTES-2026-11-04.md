# Gizmo 86 Windows x64 release — 2026-11-04

## Published files

- Canonical Desktop: `artifacts/publish/Gizmo86/win-x64/Gizmo86.exe`
- Canonical CLI: `artifacts/publish/Cli/win-x64/Gizmo86.Cli.exe`
- Clean share folder: `artifacts/share/Gizmo86-Windows-x64-20261104/`
- Share archive: `artifacts/share/Gizmo86-Windows-x64-20261104.zip` (88.05 MiB)
- The share package is self-contained and includes both Desktop and CLI. It contains no game data, personal Settings, or local logs.

## Build and review

- Rebuilt Desktop and CLI together with `scripts/publish.ps1 -Target All -RuntimeIdentifier win-x64 -Clean`.
- Build completed successfully: Desktop published 229 files (106.88 MiB including launcher); CLI published 194 files (89.52 MiB).
- Focused source review covered settings/control validation, D3D9 frame pacing and HUD/inventory hooks, asset detection, model preview, and export.
- Desktop and CLI were built from the same local `main` working tree. Base commit: `31e8f62d9ce4c2d0e062cdeb9ff3c11b9f75b9a0`. The worktree remains dirty; no Git commit or push was made.
- The published ZIP, launcher, desktop Core, and CLI executable hashes are listed below for identification.

## SHA-256

- ZIP: `8B109D686E15D77B00FFD6C376DF2AEC7BB15F07C94A9BF9D2105C985C78C52D`
- Desktop launcher: `816270230ED47D157875050CE8AC90A3A37C202D3636FBDF953CCDC14115CBF0`
- Desktop Core: `DBA1B49F6E0DA3214018347F2D83328E2836CA88844B0B87C654E2D7E6732AD5`
- CLI executable: `9C4F2590CF132955EC9B3D3997B4CBADEFCBDDE7809321D74AF2CDFB5D08D626`

## Included work

Current Gizmo asset browsing and PS2 ARC preview/export changes, model and animation preview/FBX export, live runtime tools and telemetry, speedrun timers with CSV export, keyboard/control editing, and the current widescreen/HUD work are included.

## Known limits and acceptance

- The 1–240 FPS limiter is experimental and disabled by default. VSync defaults on. High-refresh operation has not been accepted; prior 165 FPS/VSync tests had stalls or remained capped at 60.
- Gamepad movement/action mapping remains unaccepted in the game.
- Maximum-health HUD redraw and StClair cutscene visibility still need follow-up.
- PS2 ARC support does not mean every console asset is decoded; some book/icon surfaces remain incomplete.
- This pass did not run the game or automated tests. The successful build proves compilation and packaging only; visual and gameplay acceptance remain open.