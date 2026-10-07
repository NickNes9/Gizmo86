# Revert to Defaults probe — original defaults evidence

2026-10-07. Method: captured `HKCU\Software\Aspyr Media\PITFALL The Lost Expedition\Settings`
(t le-branch.reg / aspyr-branch.reg under `artifacts/verification/registry-baseline-20261007-124723/`),
launched the real `Start.exe` (`D:\Games\Pitfall - TLE\Start.exe`), clicked the dialog's
`Revert to Defaults` and `Save Settings and Quit` buttons via BM_CLICK, read the resulting
registry, and restored the snapshot with `reg import` (verified: resolution=4, options=318,
distance=100, k0_0=200, k0_17=4294967295 — matching the pre-probe baseline).

Tool: `scripts/research/probe-revert-defaults.ps1` (EnumChildWindows + BM_CLICK; the dialog's
checkboxes report as Pane/no toggle pattern, so state comes from the registry diff, not UIA).

## What Revert + Save actually writes

| Field | Before | After Revert+Save | Proven default? |
| --- | --- | --- | --- |
| `resolution` | 4 | 0 (`Low (640 x 480)`) | yes — this probe |
| `distance` | 100 | 50 | yes — this probe |
| `options` | 318 | **318 (unchanged)** | **no** |
| keyboard/gamepad bindings | current | reset (e.g. `k0_0` 200 → 17, `k0_17` … → 57, `gp0_0` stayed 2) | yes — launcher default bindings |
| `version`, `pad0` | 1, "" | unchanged | — |

Full after-state: `artifacts/verification/registry-baseline-20261007-124723/revert-result-full.txt`.

## Correction to GAME-RUNTIME §18

GAME-RUNTIME.md §18 records “`Revert to Defaults` returns `options = 50`.” This probe does not
reproduce that: with the current checkbox state saved as 318 (all graphics bits except Enable
fog), Revert + Save preserved 318. The safest reading is that the launcher's Revert does not
rewrite the graphics checkbox state; the earlier “options = 50” note should be treated as
unproven. `options` therefore has **no proven original default** and is excluded from Gizmo's
Restore defaults scope (see `GameSettingsDefaults.GraphicsBoundaryText`).

A follow-up probe with modified checkbox state hung before reaching Save (registry writes were
never observed), so the options/Revert question is left at "not reset in the observed run"
rather than asserted both ways. `Game` rollback note: the original installed game was never
touched; only the shared HKCU Settings tree was modified and restored.

## Proven defaults used by U02

- Resolution: registry index 0 (`Low (640 x 480)`) — launcher Revert.
- Distance: 50 — launcher Revert.
- Video scaling Fit — Gizmo-owned default (accepted whole-frame policy), labeled as such, not
  a game original.
- Graphics options/distance-clipping checkbox: unchanged by Restore defaults; scope reported to
  the user.
