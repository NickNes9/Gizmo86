# RC85 fixes and evidence

Scope: resolve RC84 report items only; do not retest behaviors marked pass in that report.

## Implemented

- Files thumbnail pane starts at one medium-thumbnail column and recalculates its width when thumbnail size changes, while retaining whole-column divider resizing.
- Stink Bomb's disabled default is now represented as the active per-session ownership choice in Gizmo. The helper's safe native reconciliation cadence is 250 ms so a game-side re-add is cleared sooner.
- Crystal projectile ownership and world identity now come from the validated `EIProjectile_Throw` player source and that player's world. RC84 helper log showed the previous offsets failed validation. The projectile renderer can therefore tag and render the existing Crystal mesh instead of the Coconut mesh; the Coconut class still supplies its native flight/collision behavior.
- Crystal held-item scaling now wraps the actual draw method from the validated live inventory vtable rather than requiring one hard-coded address. Its HUD icon offset was moved left by 8 logical pixels based on the reported right shift.
- Local-map Sling pins no longer infer a requirement from every `EIHavokBreakable` prop. The explicit `hint_sling` placement remains the signal used for those pins.
- Death-event polling continues while Gizmo applies a cheat, so Kill All events are drained during the action rather than skipped by the `changingCheats` guard.
- Speedrun comparisons now leave Difference blank when displayed milliseconds match and omit a zero-frame equality label.

## Provenance and remaining verification

- RC84 user report exported 2026-11-27: thumbnail pane too wide; Stink Bomb state mismatch; Crystal icon/model/teleport issues; false Sling badges; kill counters unchanged; equal times labeled slower; Exit Pitfall unmarked.
- `D:\Games\Pitfall - TLE\Game\gizmo86-d3d9.log`: Crystal throw used requested type `984B0C66`, identified as the Coconut proxy class; the renderer reported `Magic Crystal held render scale unavailable: stock draw slot does not match 0x00507120`; the throw observer reported failed owner/world validation. This establishes why neither the hand scale nor projectile mesh/teleport path could activate.
- The app session log recorded Kill All marking 29 enemies dead; the game helper log confirmed the native terminal-dead flags. The app log had no enemy-death observer attach or consumed event records in that session. RC85 now keeps the ring reader active during cheat application; verify the counters in the included checklist.
- `PcLevelPlacementReader` had classified all generic Havok breakable records as Sling targets. RC85 now requires an explicit Sling hint placement; verify hint coverage and absence of prop false positives in game.
- Build compilation is not live gameplay acceptance. Crystal use, Stink Bomb stability, kill counters, map pins, speedrun comparison, and clean exit still need the RC85 checklist run.
