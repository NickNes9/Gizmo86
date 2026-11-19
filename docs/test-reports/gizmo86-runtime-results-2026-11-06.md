# Runtime results — 2026-11-06

| Check | Result | State |
|---|---|---|
| Focus-loss timer pause | User confirmed timers pause. | 🟢 Accepted |
| CurrentLevel and player-position telemetry | User confirmed telemetry works. | 🟢 Accepted |
| Custom message delivery | Message appears; visual style still differs from the in-game message box/font/position. | 🔴 Needs work |
| Keyboard controls | User confirmed controls work. | 🟢 Accepted |
| Gamepad controls | No gamepad result was supplied for this run. | ⚪ Not tested |
| Remove final inventory item | Item wheel remains visible after removing the last item. | 🔴 Reproduced |

## Source follow-up

The inventory HUD guard validated that all nine ownership rows were empty, then kept rendering if any of six hotbar slots still held an object pointer. The guard now uses the validated ownership rows as the visibility authority, so a stale pointer cannot keep the empty inventory HUD visible. The native helper's Stink Bomb lookup override now starts disabled; Gizmo's explicit Add enables it, and Remove disables it.

The source change is built in the isolated [follow-up candidate](../../artifacts/candidate-builds/one-run-item-wheel-empty-fix-20261106/README.md); live acceptance is still pending. The source path does not establish whether a separately open item-selection menu also closes; the follow-up run should observe the HUD wheel and selector separately. Gamepad remains untested in this run. No save or game installation was modified.