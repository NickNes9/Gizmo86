# Runtime speedrun timers

Updated 2026-10-21 after implementing the timer UI and persistence. The source builds; live level-transition timing still needs acceptance in Pitfall.

## Behavior

- **Global timer:** An optional cumulative run clock. When enabled it accrues only while Gizmo has a fresh, validated `CurrentLevel` sample for the matching Pitfall process. It pauses during loading or when the level sample goes stale, resumes when a loaded level is detected, and persists independently of the game save until the user clears it.
- **Per-level visits:** An optional append-only split list. A new entry starts at zero each time Gizmo observes entry into a loaded level. Leaving freezes that row; returning to the same level creates a new row and never resumes or overwrites an earlier visit. Clearing the visit history is a separate action.
- **Independent controls:** Either timer can be enabled or disabled without clearing its saved time. Disabling splits during a level freezes the current row; turning splits on again during that visit starts a new row from zero. Turning the global timer on resumes its saved total.
- **Clear behavior:** Clearing the global timer resets only its cumulative elapsed time and keeps its enabled state. Clearing split history removes prior visits; if split recording is enabled in a loaded level, a new zeroed visit starts immediately.
- **Persistence:** Gizmo writes the enabled states, global elapsed ticks, level CRC/name, and each visit duration to `Settings/speedrun-timers.json` beside its other saved controls. If Gizmo restarts while the same Pitfall process remains in the same level, its active split resumes from the last saved checkpoint. If the process ID or the resumed level differs, the next observed loaded level starts a fresh visit. Transitions that occur while Gizmo is closed cannot be recorded.
- **Level names:** Retail CRC/name pairs come from the preserved `level_info.cpp` table. Unknown CRCs remain visible as `Unknown level (0x........)` so the raw identity is not lost.

## Current implementation

`GameSettingsViewModel` polls telemetry on the existing one-second monitor. The Speedrun timers tab displays the cumulative clock, independent enable switches, clear actions, current level, and ordered visits. The same settings are exposed through the CLI and `control status`.

```powershell
gizmo86 control timer status
gizmo86 control timer global enable
gizmo86 control timer global disable
gizmo86 control timer global clear
gizmo86 control timer splits enable
gizmo86 control timer splits disable
gizmo86 control timer splits clear
```

Commands can enable/disable or clear timers while Pitfall is closed; time accrues only when a matching game process has fresh level telemetry. The `all` target supports operations on both timers.

## Accuracy boundary and acceptance

The clock uses Gizmo's guarded actor-to-ERLevel CRC reader, not a call to the script VM. A failed telemetry read pauses the clocks; if reads stop returning entirely, the existing three-second freshness limit pauses them. A load that continues returning a valid old-level sample may be indistinguishable from active play until the CRC changes. A same-level reload after a brief read gap may resume the prior split; a longer gap starts a fresh visit. Test these transitions before treating splits as speedrun-accurate. Position telemetry is not required for timers.

In one gameplay run, enable both timers, wait a known interval, transition to another level, and return to the first level. Confirm the global time pauses during loading and resumes after gameplay appears; confirm the visit list contains distinct entries in order and earlier values stop changing. Disable each timer separately and confirm it stays frozen while the other runs. Restart Gizmo with Pitfall closed to confirm the cumulative total and visit history persist; then clear each separately and confirm only the selected data resets. Record any loading time included or missing, then adjust telemetry freshness handling if needed.

This implementation does not yet provide personal bests, comparison, run export/import, uploads, downloads, or community leaderboards; those are later speedrunning tools.
