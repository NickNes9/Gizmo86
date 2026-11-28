# Runtime speedrun timers

Updated 2026-10-23 after reviewing same-level split closure. Live level-transition timing still needs acceptance in Pitfall.

## Behavior

- **Global timer:** An optional cumulative run clock. When enabled it accrues only while Gizmo has a fresh, validated `CurrentLevel` sample for the matching Pitfall process. A failed telemetry read pauses it immediately after accruing up to that detection point; it resumes when a loaded level is detected. It persists independently of the game save until the user clears it.
- **Per-level visits:** An optional append-only split list. A new entry starts at zero each time Gizmo observes entry into a loaded level. Leaving freezes that row; returning to the same level creates a new row and never resumes or overwrites an earlier visit. Clearing the visit history is a separate action.
- **Independent controls:** Either timer can be enabled or disabled without clearing its saved time. Disabling splits during a level freezes the current row; turning splits on again during that visit starts a new row from zero. Turning the global timer on resumes its saved total.
- **Clear behavior:** Clearing the global timer resets only its cumulative elapsed time and keeps its enabled state. Clearing split history removes prior visits; if split recording is enabled in a loaded level, a new zeroed visit starts immediately.
- **Persistence:** Gizmo writes the enabled states, global elapsed ticks, level CRC/name, and each visit duration to `Settings/speedrun-timers.json` beside its other saved controls. If Gizmo restarts while the same Pitfall process remains in the same level, its active split resumes from the last saved checkpoint. If the process ID or the resumed level differs, the next observed loaded level starts a fresh visit. Transitions that occur while Gizmo is closed cannot be recorded.
- **Level names:** Retail CRC/name pairs come from the preserved `level_info.cpp` table. Unknown CRCs remain visible as `Unknown level (0x........)` so the raw identity is not lost.

## Current implementation

`GameSettingsViewModel` reads runtime telemetry on its existing 100 ms position poll. Successful samples update the Speedrun timers and detect level transitions; the clock itself accumulates elapsed time with `Stopwatch`. The one-second process monitor remains responsible for process discovery and regular persistence checkpoints. The Speedrun timers tab displays the cumulative clock, independent enable switches, clear actions, current level, and ordered visits. The same settings are exposed through the CLI and `control status`.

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

Personal-best/latest summaries and CSV export are implemented below. Comparing runs, import, uploads, downloads, and community leaderboards remain later speedrunning tools.

## 2026-10-21 personal best and current/latest

The Speedrun timers page now has one summary row per level with Personal best and Current/latest columns. An active visit updates the current value; after leaving it becomes the latest. A best is established when a positive visit is closed in the same game process and is not resumed. If the same suspended visit resumes after a short telemetry gap, it remains current and is not finalized. If the three-second grace expires, Gizmo starts a fresh visit and records the previous duration as a best candidate, even when both visits use the same level CRC. That fallback cannot distinguish a long load from an abandoned same-level run, so check it during runtime acceptance. Process changes do not finalize an interrupted visit. Existing old visits lack completion evidence and are not silently converted into bests.

Personal-best and latest records persist alongside visits in speedrun-timers.json and survive Clear visit history. Existing ordered visit history remains visible, and control timer status includes levelSummaries.

## 2026-10-22 CSV export

The Speedrun timers tab now offers an Export CSV save picker. It exports the cumulative global time, every visit in visit-number order, and a per-level row with readable level name, CRC, personal-best duration, latest duration, and current/latest state. Durations have both `HH:MM:SS:MMM` text and integer millisecond columns. The file uses UTF-8 with a BOM for spreadsheet compatibility, quotes CSV fields when names contain commas, quotes, or line breaks, and writes CRLF rows. Pure exporter tests cover ordering, escaped names, empty bests, and millisecond values. Save-picker behavior and spreadsheet import still need user acceptance.

No route/entry/exit normalization or competitive speedrun validation is claimed.

## 2026-11-20 PC autosplitter comparison

Avasam's PC LiveSplit script reads preferred VA `0x00523735` as a loading boolean and uses it for load removal and load-edge splits. Gizmo now reads the corresponding RVA `0x00123735` only for the confirmed executable fingerprints at preferred image base `0x00400000`, exposes canonical boolean values as optional runtime telemetry, and pauses the active timer visit while the flag is true. Its existing 15 ms timer pulse then stops accumulation; the current 100 ms telemetry read means flag detection can still lag a load edge by up to one poll interval. The feature is source-implemented; `Gizmo86.Next` and Core compiled from an isolated temporary source copy with zero warnings and errors. Runtime compatibility on the European PC copy and paired timing against LiveSplit are not yet confirmed. The detailed comparison is in [PC-AUTOSPLITTER-COMPARISON-2026-11-20.md](PC-AUTOSPLITTER-COMPARISON-2026-11-20.md).

Source: user request 2026-10-21 and the existing level/timer lifecycle in GameSettingsViewModel. The desktop build passes; transition/persistence behavior needs runtime acceptance in the updated app.

## 2026-10-22 millisecond display precision and level polling

Global and per-visit durations remain accumulated from `Stopwatch` elapsed ticks and display as `HH:MM:SS:MMM` (three millisecond digits, colon-separated as requested). The UI is refreshed from successful telemetry samples rather than formatting hundredths. Level identity is still sampled through the existing 100 ms telemetry poll; no one-millisecond memory-read loop was added. A transition is therefore recorded on the first successful poll that observes the new CRC, with polling/read latency still part of the split-boundary uncertainty. Ordinary timer updates are not persisted per sample: state keeps the existing one-second checkpoint cadence, while a level boundary saves immediately.

Source: user requirement 2026-10-22; implemented in `SpeedrunLevelSplit.Format` and `GameSettingsViewModel.RefreshSpeedrunTimers`. Millisecond formatting and telemetry-driven timer advancement have focused tests/build coverage; exact in-game split boundary accuracy still needs runtime acceptance.

## 2026-10-23 same-level visit finalization

Static review found that the three-second telemetry-gap grace could start a new visit for the same level without closing the previous visit's personal-best record: finalization used to require a different level CRC. The transition now finalizes a positive prior visit whenever it is not resumed, even if the newly observed visit has the same CRC. A short same-process telemetry gap that resumes the same split still does not finalize it. Process changes still do not turn an interrupted visit into a personal best.

The three-second grace remains a heuristic. A same-level load that exceeds it starts a new visit; the previous visit is now retained in personal-best/latest summaries. The game exposes no verified loading flag in the current telemetry reader, so loading-time inclusion and split-boundary accuracy still need live acceptance. This code review did not launch Pitfall or change its files.

## 2026-10-23 prompt pause on failed telemetry

A failed runtime telemetry sample now immediately pauses both timers instead of waiting for the one-second process-monitor tick. The last interval is accrued through failure detection when a recent successful sample exists, then the active visit is suspended so a brief read gap can resume it within the existing three-second grace. Loading pause/resume timing still needs live acceptance; a process that stops producing any callback can only be detected by the monitor/freshness path.

Source: `GameSettingsViewModel.ReadRuntimeTelemetryForMonitorAsync` now refreshes timer state on a failed read; `RefreshSpeedrunTimers` accounts for the final interval before suspending. No game process was launched or modified.

## 2026-10-24 opt-in pause on focus loss

The Speedrun timers page now has **Pause timers when Pitfall loses focus**. The choice is saved in `speedrun-timers.json` and is off by default, preserving existing timing behavior until the user opts in. When active, the global timer and current level visit accrue through the first focus-loss observation, then pause; focus return resumes the same visit without applying the telemetry-gap grace or opening a new visit. The existing 100 ms runtime telemetry cadence detects foreground ownership by comparing the foreground window PID with the selected Pitfall PID. Timer status and the read-only CLI timer status expose the option and current pause state.

This is implemented but not accepted in a live gameplay transition. The pause boundary can lag focus change by up to one telemetry polling interval, just as level identity observation does. Acceptance should toggle the setting, alt-tab away and back during a visit, and confirm elapsed time stops and that the same visit continues.


## 2026-10-24 per-second frame display and PB comparison

Global time, every level visit, and the per-level personal-best/latest summary display as `HH:MM:SS:MMM (N frames)`. Milliseconds remain sourced from Gizmo's high-resolution `Stopwatch` ticks. The parent D3D9 helper counts successful `Present` calls in a process-specific shared mapping; while a timer is enabled and Pitfall is running, Gizmo samples that counter on a 4 ms UI-dispatch interval so the visible frame count can follow gameplay instead of waiting for the 100 ms telemetry poll. The displayed frame value resets at each timer-second boundary. If the helper is not installed or the mapping cannot be read, the UI explicitly reports that the frame count is unavailable rather than estimating it from the timer refresh rate. CSV rows now include the frame count for the run and each visit, plus per-level best/latest frame fields.

The current/latest per-level duration is green when it is below the saved personal best and red when it is above it; equal values and levels without a completed best stay neutral. A live current visit is a provisional comparison and may change until the visit closes. The 100 ms level-identity polling interval is unchanged; the timer clock itself retains millisecond display precision.

If the D3D9 frame-count mapping becomes unavailable while Gizmo is open, the global and active/suspended visit frame fields now clear to “frame count unavailable” instead of showing the last count as current. When readings return, counts restart from the next observed frame sample; elapsed time and level-visit timing continue unchanged. This fallback behavior builds but still needs a run with the helper absent or temporarily unavailable to confirm the UI state.

**Runtime acceptance status (2026-11-07):** the user confirms the timers pause on focus loss and previously reported the timers and CSV export working. Current source emits (N frames) and samples the shared successful-Present counter every 4 ms while timing is active. The latest report did not separately describe live frame-count movement/reset or PB color comparison, so keep only those visible details open. Focus-loss pause itself is accepted; the next run should not repeat it unless behavior changes.

**Next runtime acceptance:** open the Speedrun timers page in the published app and confirm the format for the global timer, a live level visit, and the PB/latest summary. Observe the frame count changing during gameplay and resetting at each displayed second. Complete one level visit faster than its PB and one slower (or use existing records) to confirm green/red/neutral. Export CSV and confirm `frames`, `personal_best_frames`, and `latest_frames` are populated when the helper is available.

**Combined candidate note (2026-11-06):** `SpeedrunLevelSplit.FormatFrames` already emits `(N frames)` and `GameSettingsViewModel` samples the shared Present counter on a 4 ms UI-dispatch interval while timing is active. The candidate packages the latest published desktop/CLI output at [one-run-combined-20261106](../artifacts/candidate-builds/one-run-combined-20261106/README.md). This narrows the remaining check to visible app behavior: label text, per-frame counter movement, second-boundary reset, and CSV output. Source inspection and packaging do not confirm what the user sees at runtime.
