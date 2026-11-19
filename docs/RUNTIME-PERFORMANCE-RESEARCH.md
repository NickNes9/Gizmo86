# Camera-dependent gameplay FPS investigation

Updated 2026-10-23. The user reopened this investigation after previously parking it. The FPS overlay itself was accepted; its presence does not establish the performance cause.

## Finding

The reported drop is reproducible by camera angle in one game session: 15 FPS on the lagging view, 54 FPS when turned away, then 15 FPS again. That establishes a view-dependent slowdown. It does not identify whether the cost is game CPU work, driver/render submission, a particular helper hook, or another GPU/driver wait.

Session B recorded GPU 3D at 24.7% on the slow view and 34.4% on the smooth view. Gizmo used 0.2 CPU-seconds over 10.1 seconds. Pitfall thread 48896 was the busiest thread in both views, but the capture did not record its CPU time. An earlier, separate sample recorded one Pitfall thread at 5.0 CPU-seconds over 5.0 seconds; do not merge that older sample with the Session B numbers. The latest 15/54/15 evidence alone does not prove a saturated game core or exclude driver waits.

Machine reported for Session B: Core i7-14700HX, 28 logical processors, 32 GB RAM.

## In-app process resource cards — source review (2026-11-07)

Game → Overview already exposes three read-only values for the matching Pitfall process. GameSettingsViewModel samples once per second: CPU is the process TotalProcessorTime delta normalized by elapsed time and Environment.ProcessorCount (clamped to 0–100%); RAM is Process.WorkingSet64; GPU is the maximum utilization among that process's active GPU Engine instances whose engine type is 3D. The GPU counter list is refreshed every ten seconds. If Windows PDH does not provide a usable counter, the card reports Unavailable/Sampling rather than interpreting missing data as zero.

These are Pitfall-process metrics, not whole-system usage. On a 28-logical-processor machine, one fully saturated logical processor is about 3.6% on this normalized total-CPU scale. Therefore, a low total CPU percentage cannot rule out one saturated game thread. The earlier user-reported 3–4% measurement did not record its sampling method, so it cannot be reinterpreted as this exact metric. The next run can record the Overview values alongside the existing FPS/camera comparison; per-thread stacks and waits are still needed to diagnose the camera-dependent slowdown.
## Source review

The helper remains a plausible contributor, but this is a source-level lead only:

- native/d3d9proxy/ui_hud_position.h checks renderer and command ranges for each cached display-list replay. BridgeRange uses VirtualQuery in native/d3d9proxy/engine_bridge.h.
- Root lookup has a one-entry last-stream cache. Other streams scan the cached-root table under a spin lock. Repeated world-list replays could amplify the work in complex scenes; no timing data currently proves that cost is significant.
- The cached-matrix handler already forwards immediately when there is no active tracked HUD replay. Preserve this accepted fast path; it fixed a different severe slowdown.
- The FPS overlay hooks Present and EndScene; it updates the frame sample at Present and draws a small overlay at EndScene. Measure its overhead separately if the helper comparison points toward the proxy.

No hook is identified as the cause. Do not remove pointer checks or locking without a measured attribution and lifetime analysis.

## Next controlled comparison

Use the same disposable install, save, level, camera views, resolution, game settings, and overlay position. Alternate normal helper and a diagnostic pass-through mode that preserves the display mode while bypassing optional hooks. Capture repeated lagging / turned-away / lagging intervals with:

1. Frame-time distribution and FPS, not only a single displayed value.
2. Per-thread running and waiting time, plus sampled stacks for the busy game thread.
3. GPU utilization by engine, Present wait time, and draw/command submission counts where available.
4. Aggregate helper call counts and time for display-list replay, root lookup, FPS overlay, and other active hooks.

If bypassing the helper improves the same view, restore normal mode and bisect the optional hooks one at a time. If the slowdown remains, investigate the game scene and driver path using the captured stacks and waits. Keep the installed game untouched.

The earlier 5.0/5.0-second thread sample and the later 15/54/15 sample must remain distinct in any comparison.

## Provenance

- Session B measurements: SESSION-B-ONE-LAUNCH.md, checks 1 and 1a.
- Runtime test plan: TEST-SESSION-PLAN.md, section C7.
- HUD trace: RUNTIME-HUD-TRACE.md, including the accepted cached-transform fast path.
- native/d3d9proxy/ui_hud_position.h and native/d3d9proxy/engine_bridge.h: source-level helper candidates.
- Microsoft CPU analysis guidance: https://learn.microsoft.com/en-us/windows-hardware/test/wpt/cpu-analysis
- No game launch or code change was made for this investigation.

## Prepared matched-profile capture (2026-10-24)

The opt-in `performance_baseline=1` mode was added to the D3D9 proxy source. It uses the existing exact-build fingerprint and guarded pointers to synchronize the game display descriptor, renderer dimensions, and requested backbuffer size, then skips the optional focus/input, camera, screen-space UI, HUD, and video hooks. The normal configuration path is unchanged when the key is omitted or set to `0`. The FPS overlay remains independently selectable so it can be compared without changing the scene.

A 32-bit candidate helper built at `artifacts/performance-ab-20261024/bin/d3d9.dll` (SHA-256 `A77E3253B8BC5D41477C5FC96B57EBAE22C3B2E90A8197A2E4CC506D2894CCB7`). The build reports i386 and both undecorated Direct3D exports. Three 1280x720 profiles and an explicit-apply switcher are in `artifacts/performance-ab-20261024/`. The switcher validates the disposable executable and original helper/config hashes, refuses while that Pitfall copy is running, and stores a rollback snapshot before the first change. Preparation did not copy files into the game folder or launch it.

The kit includes a delayed PowerShell collector for per-thread CPU deltas and wait-state snapshots. WPR is present with `GeneralProfile` and `GPU` profiles, so the run sheet uses those for ETW stacks, scheduling/waits, and GPU/Present activity. WPR was not started, and WPA/PresentMon were not found on PATH; detailed ETL/frame-time analysis remains for the actual capture session. The kit run sheet is `artifacts/performance-ab-20261024/README.md`.

This is instrumentation preparation, not evidence of a performance fix. Do not claim a hook is responsible until the same scene and view are captured under Normal, OverlayOff, RuntimeHooksOff, and a final Normal repeat.
## Live normal-profile capture (2026-10-24)

Three 25-second samples were collected from disposable-game PID 64812 at the same scene and resolution using the Normal helper profile:

| View | User-observed FPS | Main thread 42020 CPU time | Process CPU average (one-core scale) | Capture files |
|---|---:|---:|---:|---|
| Lagging | 15-16 | 24.547 s | 121.08% | `captures/20261024-094146-normal-lag-view-*` |
| Smooth | 58-63 | 23.390 s | 130.57% | `captures/20261024-094331-normal-smooth-view-*` |
| Lagging repeat | not recorded | 25.172 s | 127.47% | `captures/20261024-094457-normal-lag-view-repeat-*` |

The same game thread consumed nearly the full wall interval in all three samples, with the lagging angle showing roughly one quarter the FPS of the smooth angle. That is consistent with substantially more game-thread work per displayed frame in the bad view, but these CPU counters do not identify the function or distinguish CPU work from a driver/GPU wait. The next useful attribution is a stack trace.

WPR reported `0xc5585011` while starting `GeneralProfile` + `GPU`: “Failed to enable the policy to profile system performance.” No ETL was created. The short per-thread CSV captures remain valid. OverlayOff, RuntimeHooksOff, and a final Normal repeat have since been captured; results and the next isolation step are documented below.
### FPS overlay isolation (2026-10-24)

The disposable game was relaunched with `fps_counter=0` while all other Normal-profile helper settings stayed enabled. The user reported that the lagging view looked the same. The 25-second `overlay-off` sample recorded 24.906 CPU seconds on its busiest game thread and 124.29% process CPU on a one-core scale, compared with 24.547 seconds and 121.08% in the initial Normal lagging sample. These are close and within the uncertainty of separate captures; this is evidence against the FPS overlay being the main cause, not a precise frame-rate comparison because the counter was intentionally off. The next discriminator is the synchronized `RuntimeHooksOff` profile.
### RuntimeHooksOff comparison (2026-10-24)

With the same disposable install, 1280x720 presentation, synchronized game dimensions, and FPS overlay still enabled, the `performance_baseline=1` profile bypassed the optional runtime hooks. On the same formerly lagging view, the user observed 56-61 FPS. Its 25-second capture recorded 8.860 CPU seconds on the busiest thread (thread 15548), 6.453 seconds on the next thread, and 86.99% process CPU on the one-core scale. This contrasts with 24.547-25.172 seconds on the busiest thread and 121.08-127.47% process CPU in Normal lag-view captures. The helper hooks as a group are now the leading cause; the exact hook is not yet identified. Next: repeat Normal on the same view to confirm the regression returns, then bisect optional hooks one setting at a time.
### Final Normal repeat confirms the regression (2026-10-24)

After RuntimeHooksOff produced 56-61 FPS on the formerly slow angle, Normal was restored and the same camera view was repeated. The user observed 16 FPS. The 25-second sample recorded 25.297 CPU seconds on its busiest thread (thread 55072) and 124.74 percent process CPU on the one-core scale. This matches the earlier Normal lag-view captures and confirms the large change is reproducible. OverlayOff remained close to Normal (user said the lag looked unchanged; 24.906 CPU seconds on its busiest thread and 124.29 percent process CPU). The synchronized RuntimeHooksOff profile, with the FPS counter still enabled, used 8.860 CPU seconds on its busiest thread and 86.99 percent process CPU while the user observed 56-61 FPS.

The evidence points to optional runtime hooks as a group, rather than the FPS counter. These counters are CPU and wait-state snapshots, not sampled call stacks or frame-time distributions, so the exact hook is still unknown. WPR could not start because Windows returned 0xc5585011 (“Failed to enable the policy to profile system performance”); there is no ETL trace.

Next isolation uses the existing hud_position=original option with all other Normal settings held constant. If that does not restore performance, test the camera-aspect and UI scaling switches individually. Keep using the disposable copy and the same save, scene, camera position, and 25-second capture window.

### HUD-position-only isolation (2026-10-24)

With every Normal setting held constant except hud_position=original, the user reported a solid 60 FPS on the formerly lagging camera view. The profile kept the FPS overlay on, camera aspect and UI scaling on, and performance_baseline=0. The 25-second capture recorded 12.281 CPU seconds on its busiest thread (thread 89036) and 117.56 percent process CPU on the one-core scale. Normal immediately before it was 16 FPS, 25.297 CPU seconds on its busiest thread, and 124.74 percent process CPU. This narrows the performance regression to the modern HUD-positioning path, but this diagnostic setting uses the original HUD layout and is not yet a suitable permanent fix.

A targeted thread-local cache for repeated non-HUD root lookup misses was tested with modern HUD positioning enabled. The user again observed 15-16 FPS; its busiest thread used 24.891 CPU seconds and process CPU averaged 123.62 percent. The optimization did not improve the measured result and was reverted.

The next isolation profile leaves modern HUD placement and cached replay transforms enabled while skipping only the generic matrix enqueue callback. Its same-view FPS/CPU result will distinguish that callback from the cached HUD replay path.

### Generic HUD matrix enqueue isolation (2026-10-24)

A diagnostic build kept hud_position=modern and the cached replay transform hooks enabled, but skipped only the generic HUD matrix enqueue callback. The 25-second capture recorded 25.328 CPU seconds on the busiest thread (thread 87284) and 125.05 percent process CPU on the one-core scale, essentially matching Normal. The user reported 15-16 FPS and confirmed the HUD stayed in the widescreen corners. This callback alone does not explain the slowdown. The HudCachedReplayOff diagnostic bypassed the cached HUD list/replay transform hooks while retaining hud_position=modern and hud_matrix_enqueue=0. The user reports stable 60 FPS at the formerly lagging location. A 25-second capture recorded 12.78 CPU seconds on the busiest thread (thread 82232), versus 25.328 seconds with cached replay hooks on; process CPU averaged 130.87% of one core. The user reports stable 60 FPS at the formerly lagging location and confirms the HUD moved toward its old 4:3 position. The 25-second sample recorded 12.78 CPU seconds on the busiest thread (thread 82232), compared with 25.328 seconds in the previous matrix-enqueue-off profile; process CPU averaged 130.87% of one core, so total process CPU did not fall. This implicates the cached replay hook group but does not identify which hook. With HudCachedMatrixOff, the cached opcode 0x0C hook was bypassed while root-list enqueue and replay-list hooks remained active. The user reported that the same view still lagged and the HUD remained near its old 4:3 position. The 25-second sample recorded 25.05 CPU seconds on the busiest thread (thread 91488) and 127.25% average process CPU on a one-core scale, close to the slow baseline. The cached matrix transform hook alone is not the cause. With HudCachedReplayListOff, root-list enqueue remained on, but the opcode 0x06 replay-list wrapper and cached 0x0C transform were off. The user reports 60 FPS at the same view with the HUD in its old 4:3 position. The 25-second sample recorded 13.12 CPU seconds on the busiest thread (thread 88724), versus 25.05 with opcode 0x06 active; process CPU averaged 134.59% of one core. This confirms opcode 0x06 replay interception is the performance-sensitive path in these A/B runs. HudScopedMatrixOnly bypassed the cached replay hooks and applied translation only inside HUD owner scopes. The user reports 60 FPS, but the HUD briefly appeared in widescreen position and then snapped back toward 4:3. A 25-second sample recorded 13.78 CPU seconds on the busiest thread (thread 52788) and 145.37% average process CPU on a one-core scale. The trace logged LifeMeter matrix candidates and adjustments only; it did not show HudInventory or HudMain candidates during this run. The scoped path therefore keeps performance but does not persist the complete HUD placement. The HudReplayFast candidate is now built. It retains all cached transforms but skips repeated VirtualQuery checks inside opcode 0x06 after the exact function-table signatures are validated at install time; the disposable run will determine whether that recovers 60 FPS while keeping the widescreen HUD persistent.
### HUD replay wrapper and refresh behavior (2026-10-24)

The cached-list replay wrapper intercepts renderer opcode `0x06`. The enqueue hook has associated a cached stream with a recognized HUD owner; the wrapper tracks renderer replay-stack depth around the original list replay, then records the stream, owner, and HUD group for the corresponding cached-matrix opcode `0x0C`. That matrix hook applies an aspect-derived horizontal offset to LifeMeter and inventory HUD roots while preserving their scale. It does not alter game logic, character rendering, or the HUD artwork. See `native/d3d9proxy/ui_hud_position.h`, especially `BridgeHudPositionReplayList` and `BridgeHudPositionConsumeCachedMatrix`.

`hud_replay_fast=1` skips repeated `BridgeRange`/`VirtualQuery` checks for the replay command and renderer depth field on each opcode `0x06` call. It relies on exact-build function-signature validation at hook installation and retains null checks and expected HUD-owner vtable checks. This is a per-frame overhead optimization; it is not the widescreen positioning algorithm itself.

The user reports that the current candidate shows the HUD in modern widescreen after settling, but any HUD update briefly returns it to the original 4:3 position before it snaps back to widescreen. The position appears to be reapplied after refresh, but the intermediate jump remains visible. The user previously reported a solid 60 FPS on the lagging camera view with the fast candidate. Keep this candidate unaccepted until item-grant and health-update refreshes are checked in one gameplay session and both the transition and FPS are observed.

Quick next confirmation: in initialized gameplay, run Gizmo CLI `control inventory add canteen`, watch whether the inventory HUD briefly shifts to 4:3 and returns to widescreen, and confirm FPS stays near 60. Then change health once and check whether its meter has the same transient. No game process was running at the last check; this requires the next live session.

### Refresh-position candidate: restore the missing direct path (2026-10-24)

Source/config comparison found that `profiles/hud-replay-fast.ini` still has `hud_matrix_enqueue=0`, inherited from the generic-matrix isolation run. That disables `BridgeHudPositionEnqueueMatrix`, including its owner-scoped handling of direct LifeMeter, HudInventory, and recognized HudMain child matrices. Cached opcode `0x0C` positioning remains enabled. This is a concrete missing path that fits the observed 4:3 refresh draw followed by corrected widescreen cached playback; live proof of causality is still pending.

The new `HudRefreshStable` profile sets `hud_matrix_enqueue=1` and `hud_matrix_scoped_only=1`, retains `hud_replay_fast=1`, and keeps all three cached HUD hooks enabled. The scoped-only gate forwards ordinary world matrices before counters, pointer-region checks, or classification. Both direct and cached paths use the existing aspect-derived offsets; no new positioning constants or game assets are introduced. The original `HudReplayFast` profile remains available for comparison.

The existing guarded switcher staged `HudRefreshStable` successfully in `D:\Games\Pitfall - TLE - disposable\Game` at 1280x720. It checked the executable and candidate-helper hashes, refused a running-game replacement, and retained the existing rollback snapshot. The helper binary is unchanged (`986ACFF49E01BED179C48D157FABF6D5E425E0FECF338DF5397C81F9DB30AE62`), so no rebuild or automated test was required for this configuration adjustment. The game was not launched. The installed original game and the published app payload were not changed.

Acceptance next run: hold the formerly slow camera angle, grant/remove an item, and change current health while preserving maximum health. Confirm approximately 60 FPS and no visible 4:3 frame during either refresh. Maximum-health redraw/centered new bars and the 1-HP limit remain separate unresolved issues; this candidate does not claim to fix those.
### User acceptance: no 4:3 jump on HUD refresh (2026-10-24)

After the `HudRefreshStable` profile was staged in the disposable copy, the user reports that HUD updates no longer jump to the 4:3 position. Mark the refresh-position behavior accepted for this profile. FPS at the formerly slow camera angle was not included in this report, so the broader performance investigation remains open until that reading is confirmed.
### User follow-up: stable FPS with no 4:3 jump (2026-10-24)

The user reports that FPS was stable as well as the HUD remaining widescreen through refreshes with `HudRefreshStable`. Mark the candidate's visual placement and steady-performance check accepted by user report. No exact FPS number or exact triggering action was included, so the next consolidated run should still check one Canteen update and one current-health update explicitly. This confirms the tested disposable profile only; the published app payload has not been changed.

### Gizmo settings ownership recovery (2026-10-24)

The Apply Settings blocker was caused by Gizmo's ownership record describing the original helper while the disposable game held the user-accepted `HudRefreshStable` helper and INI. The published app now recognizes this one migration only when the Pitfall executable SHA-256, exact profile INI SHA-256, previous ownership hashes, and normalized helper code fingerprint all match. A later Apply transaction adopts the files and refreshes the ownership record; unrelated external changes remain rejected. Gizmo-generated helper settings now retain the accepted `HudRefreshStable` flags. Native helper and desktop release builds completed; the game was not launched. Reopen the published app and confirm the helper-preparation warning is gone, then apply settings once to finalize ownership.

### High refresh rates, FPS cap, and VSync (2026-10-24)

Gizmo's Video settings now offer an optional frame limit from 1 to 240 FPS, plus a separate VSync switch. The limit is off by default; 165 FPS is the staged value when the user enables it. Settings are written into the owned D3D9 helper configuration and take effect on the next Pitfall launch.

The helper queries the D3D9 adapter's supported presentation intervals. With VSync on it requests interval ONE when available; with VSync off it requests IMMEDIATE when available. Unsupported requests fall back to DEFAULT and are logged. A Present hook applies a QPC-based frame deadline with a waitable timer, independently of whether the FPS counter is drawn. No system-wide timer-resolution changes are made. The native helper can retain only one measured game device for this hook.

A launch test exposed a critical pacing defect: the QPC interval was multiplied by 1000 before it was added to a QPC-tick deadline, making the wait about 1000 times too long. This explains the black/stalled launch when the limiter was enabled. The implementation now uses `QPC frequency / FPS`, logs its target and interval once, and the next isolated candidate contains this correction. The user's last game log also recorded `fps_limit=0 vsync=0`; that was immediate, uncapped rendering, not a 165 FPS cap. The next logged run recorded `fps_limit=165 vsync=1 presentationInterval=1`, but the user still saw 60 FPS. This is consistent with VSync limiting to the active presentation mode; the new helper logs the adapter desktop refresh rate so the next run can confirm whether D3D sees 60 Hz or 165 Hz. The Video page now warns that VSync OFF plus the cap disabled is uncapped. Do not repeat that combination during acceptance.

This is implementation evidence, not proof that the game runs correctly at high refresh. Pitfall may tie movement or animation to rendered frames, so the 165 FPS test must watch game timing as well as the counter. With VSync on, display refresh and adapter scheduling can constrain the visible rate. With VSync off and a positive cap, the cap should pace independently if IMMEDIATE is supported. The corrected capped VSync-on run was performed; the user reports it stayed at 60 FPS. The capped VSync-off run remains untested.

### D3D9 windowed refresh-rate normalization (2026-11-13)

Gizmo forces the game into windowed D3D9 presentation for desktop safety. Source review found that both the configured and safe-default paths set `Windowed = TRUE` but retained the game's incoming `FullScreen_RefreshRateInHz`. Microsoft documents that this field must be zero in windowed mode. The helper now clears it in both paths and includes the resulting value in the CreateDevice log. This corrects the presentation parameters, but it does not set the monitor refresh rate, change the frame limiter or VSync interval, or establish the cause of the prior stalls. The source change has not been built or runtime-checked. See [Microsoft's D3DPRESENT_PARAMETERS documentation](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dpresent-parameters) and [source attribution](SOURCE-ATTRIBUTION.md#2026-11-13--windowed-d3d9-refresh-rate-requirement).



### Capped VSync-off launch response (2026-10-24)

The user reports that 165 FPS with VSync off launches but appears to freeze and briefly resume, estimating about one visible frame per minute; they closed it after one or two minutes. The latest log confirms `fps_limit=165`, `vsync=0`, `presentationInterval=IMMEDIATE`, an adapter mode of 3200x2000 at 165 Hz, and a 60606-QPC-tick pacing target. The title video started, then the helper logged keyboard input blocked because Pitfall had lost foreground and its background focus requests were refused. No crash entry was recorded, and no game process remained at the follow-up check. These facts leave two possible contributors: a missed pacing-timer signal and loss of foreground; the log does not establish which caused the perceived stalls.

The limiter now bounds each waitable-timer wait and logs a timeout/failure once, so a missed timer signal cannot sleep the render thread indefinitely. A later 60 FPS/VSync-off run still stalled with Pitfall in the foreground; the result is recorded below. The 165 FPS/VSync-off mode remains unsafe, and higher caps should stay disabled until the 60 FPS comparison is stable.

### Foreground stall at 60 FPS cap (2026-10-24)

The user tested the bounded-wait candidate at a 60 FPS cap with VSync off and confirmed the severe stall still happens while Pitfall is in the foreground. The top-left FPS counter froze during the stall. The captured INI/log show `fps_limit=60`, `vsync=0`, `presentationInterval=IMMEDIATE`, a 3200x2000 desktop mode at 165 Hz, the waitable timer active, and the 60 FPS target of 166667 QPC ticks per frame. The log contains no waitable-timer timeout/failure message. It briefly records foreground input enabled, then later background focus refusals; those messages do not explain the user's focused stall.

This rules out focus loss as the sole cause and provides no evidence that the bounded timer timed out. A frozen overlay means the render loop stopped advancing, but this log does not distinguish a stall in the original D3D `Present` call from a stall elsewhere in game/render work. Do not raise the cap yet. The next controlled comparison keeps the cap at 60 and changes only VSync from OFF to ON, on the same save and scene. If it remains responsive with VSync ON, investigate the IMMEDIATE-present path; if it still freezes, capture actual process/thread activity and add Present-duration diagnostics before changing the pacing algorithm again.

The helper candidate records three throttled diagnostics without changing frame pacing: gaps over two seconds between entries to the D3D `Present` hook, frame-limiter waits that take over 250 ms, and original `Present` calls that take over 250 ms. Each signal has its own five-second throttle. A long limiter wait points to the pacing path; a long `Present` duration points at presentation; a long entry gap with short waits and calls places the stall earlier in the game/render loop. These in-hook messages are written only after the game thread resumes, so they cannot explain a sustained freeze while it is still happening.

The user reports that the FPS overlay itself stopped updating during the focused 60 FPS/VSync-off stall. Because the overlay advances from the hooked frame path, this means no completed frame was reaching it; the number alone cannot tell whether the render thread was waiting in the limiter, inside the original D3D `Present`, or before `Present`. The diagnostic candidate now starts a low-frequency observer thread only when logging and an FPS cap are enabled. It samples progress every 250 ms, logs a limiter/`Present` phase that remains active for at least one second, or reports no completed `Present` for three seconds while outside those phases. Messages are throttled to once per five seconds. It changes no pacing, device state, or game memory. This is still a diagnostic candidate: build success will not prove the reported stall is fixed.

Next live check: use the new candidate at a safe 60 FPS cap with VSync ON and the same save/view. If a freeze recurs, preserve the game-folder `gizmo86-d3d9.log`; the observer should identify whether the hook is stalled in the limiter, in original `Present`, or outside both. Do not repeat high-cap or VSync-off runs while the process remains unstable.

### Candidate loading audit (2026-10-24)

The latest disposable runtime log records fps_limit=60, vsync=0, and a 60 FPS pacing interval. The helper currently installed at D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll is 435,712 bytes with SHA-256 5A3E161B5B2057F99D71888DDC705E6DB07C655C725C86D7C799D056FF716D9C. The consolidated candidate helper at D:\AI\Projects\Gizmo86\artifacts\candidate-builds\fps-watchdog-credits-20261024\Data\gizmo86-d3d9-shim.dll is 434,688 bytes with SHA-256 06AEE029522D2A0FDE0631C81B9902460063176558A50AAD10EB420ADC9E6FF1 and contains the watchdog observer. The installed disposable helper therefore did not match the candidate, and the captured config was VSync OFF.

This user-reported stall remains real, but the latest recorded run did not test the watchdog candidate or the planned safe 60 FPS/VSync-ON comparison. On the next run, open the linked candidate app, apply settings while Pitfall is closed, and verify the new log reports fps_limit=60, vsync=1, and frame watchdog: observing limiter and D3D Present progress. If the counter then freezes, preserve gizmo86-d3d9.log; only that run can tell whether the observer itself narrows down the stall.

### Per-process resource display (2026-10-24)

Game → Overview now samples the exact Pitfall process once per second. CPU use is computed from the change in `Process.TotalProcessorTime` divided by elapsed wall time and logical processor count, so 100% represents the whole machine rather than one fully occupied core. RAM reports `Process.WorkingSet64` in MiB; this includes resident shared pages as well as private pages and is not the same as private/committed memory. GPU now reads the highest utilization value among that process's active `GPU Engine` 3D counters through Windows PDH; it does not sum engines or claim total GPU utilization. The GPU reading clears when Pitfall closes and is shown as unavailable if Windows does not expose matching counters.

**Sources:** Microsoft Learn, [`Process.TotalProcessorTime`](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.process.totalprocessortime?view=net-10.0), [`Process.WorkingSet64`](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.process.workingset64?view=net-10.0), [`PdhEnumObjectItemsW`](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhenumobjectitemsw), [`PdhGetFormattedCounterValue`](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhgetformattedcountervalue), and [`PDH_FMT_COUNTERVALUE`](https://learn.microsoft.com/en-us/windows/win32/api/pdh/ns-pdh-pdh_fmt_countervalue).

**Limits:** this app-side implementation has not yet been accepted against Task Manager. The GPU value is only the highest 3D engine instance, not a sum across engines or an adapter-wide utilization measure. CPU/RAM values are per-process, not system totals.


### Render-thread CPU sampling candidate (2026-10-25)

Extended the opt-in frame watchdog with a read-only sample of CPU time consumed by the thread that calls the hooked D3D9 Present. It samples at the existing 250 ms observer interval and reports accumulated thread CPU milliseconds alongside the elapsed no-progress time. A low CPU-to-wall-time ratio is evidence that this thread is mostly waiting; a high ratio is evidence that it is doing CPU work. The diagnostic does not change frame pacing, VSync, game memory, or graphics state. If the game simulation runs on another thread, this does not measure that thread; a low sample also does not distinguish driver wait from other blocking waits.

The focused user report remains a frozen overlay and severe stalls at 60 FPS with VSync OFF. Earlier helper comparisons showed the broad optional-hook profile changes performance, but the current stall is not yet localized. Use the separate candidate linked from the Kanban card at a safe 60 FPS/VSync-ON setting. Preserve the log if it stalls; do not infer a fix from build success or resume high-cap/VSync-OFF runs before stability is established.

The isolated candidate was built to `artifacts/candidate-builds/fps-thread-cpu-20261025/gizmo86-d3d9-shim.dll` as a 32-bit i386 helper (435,712 bytes, SHA-256 `5BBABC98CF31EF8F68CF691B18361304E469EB6EB97F5DA85507CB4B11BF766F`). It has not been installed or run. Its capture instructions and interpretation limits are in the candidate README. The isolated Gizmo package now includes the matching helper and a Game → Overview field that reads only the latest watchdog line after verifying the log PID against the active Pitfall process; it refreshes with the existing one-second process monitor and reads at most the last 64 KiB of the log.
### Combined safe-run candidate packaging (2026-10-25)

The current source now has a single isolated candidate combining the process-scoped selector override and Stink Bomb ownership correction, the read-only 100 ms health watch, and the frame watchdog's Present-thread CPU sample. The watchdog does not change FPS pacing or graphics behavior. For a safe check, keep the cap at 60 FPS and VSync ON; if the counter freezes, retain the game log and report the displayed FPS. Do not infer a pacing fix from this candidate's build.

### Low-throughput watchdog capture (2026-10-25)

Added a five-second frame-throughput sample to the read-only D3D9 watchdog. When the helper completes fewer than 45 successful Present calls per second on average, it records the successful-frame count, window duration, Present-thread CPU time, most recent Present HRESULT, configured cap, and VSync state. The observer starts whenever helper logging is enabled and the FPS overlay, speedrun frame counter, or limiter installs the Present hook; it no longer requires a cap to be active. The Overview log reader now surfaces these low-throughput reports alongside the existing long-stall reports.

This change does not adjust pacing, call D3D from the observer thread, or write game memory. It should make the next safe 60 FPS/VSync-ON run informative even if the scene merely drops to 15–16 FPS instead of freezing. A successful build is only source/package evidence; no game was launched and runtime behavior remains unverified.
The consolidated low-throughput diagnostic candidate was built on 2026-10-25 to artifacts/candidate-builds/fps-low-throughput-20261025. Its D3D9 helper is i386, 438,272 bytes, SHA-256 6CD9466CB3EA431BBBB2FE6506DE64B8EB11A0D57CCAEB76E110F2A9B97527D1. The candidate includes the Overview reader that displays the new low-throughput lines. It has not been launched, installed, or checked in-game.
## One-run report follow-up — 2026-10-25

The uploaded report describes poor FPS throughout and 4:3 UI, with reported process CPU around 3–4%, RAM around 325 MB, and GPU around 5%. CurrentLevel and XYZ worked. The captured helper log had the bounded cached-HUD replay trace enabled; it recorded repeated replay messages and, during the low-FPS interval, roughly five successful Presents in five seconds while the render thread accumulated about 4.5 seconds of CPU time. The same log recorded 60 FPS/VSync ON and the configured widescreen HUD transform. These records do not prove the trace caused the slowdown or that the live HUD stayed widescreen.

A separate candidate now uses the shipping helper build with no diagnostic trace switches, preserving the regular widescreen HUD path. Use the same save/view at 60 FPS with VSync ON to compare. Treat it as an isolation candidate until the user observes it in gameplay; no game was launched in preparing it.
## FPS report root cause and corrected candidate — 2026-10-25

The poor-FPS report came from a helper compiled with the HUD-cache diagnostic trace. Source inspection shows that defining GIZMO_HUD_CACHE_TRACE excludes the production cached-list positioning handlers, including the optimized opcode 0x06 replay path, and installs separate forwarding trace handlers instead. The diagnostic build therefore did not exercise the production path used by the accepted HudRefreshStable profile. The previous 5-FPS readings are valid for that diagnostic build but do not establish that the production helper is slow.

The report-fix candidate was rebuilt with traces disabled (the build reports “traces: none”), restoring the normal cached-list handler. Its copied game configuration retains HudRefreshStable settings, including modern HUD placement, scoped direct positioning, and hud_replay_fast=1. This is the concrete FPS correction. The same-scene gameplay result still needs confirmation; a compile alone cannot establish the achieved frame rate. On the next run, keep 60 FPS and VSync ON, use the same save and camera view, and note whether FPS stays near 60 and HUD placement stays widescreen. If it does not, preserve the new game log for another source-level comparison.

## Current accepted baseline and remaining ceiling — 2026-11-14

The earlier 15–16 FPS camera-angle regression was traced by same-scene A/B captures to the cached HUD opcode 0x06 replay interception, not to a proven game-engine bottleneck. hud_replay_fast=1 skips repeated region checks on the fingerprint-validated replay path. With the corrected, trace-free production profile, the user later reported stable 60 FPS and confirmed the HUD stayed in widescreen after updates. Preserve that accepted path; diagnostic builds that define GIZMO_HUD_CACHE_TRACE replace it and are not valid performance-release builds.

The remaining high-refresh question is separate. The frame limiter paces Present; it cannot show that the game's simulation itself advances above its own update cap. The user reported 165 Hz with VSync on staying at 60 and VSync off causing severe stalls. The safe comparison remains a known-good, trace-free build at 60 FPS with VSync on. Do not recommend the VSync-off/high-cap combination as a stability fix.

A future capture should report both update and presentation cadence, frame-time percentiles, per-thread CPU/wait states, GPU activity, and any long Present spans. If only Present rate changes while game updates stay at 60, lifting the display cap would not produce faster game simulation and may destabilize timing. If the same view again drops below the accepted baseline, compare the exact helper build hash and config before changing game settings.

## VSync pacing and high-refresh candidate r2 — 2026-11-14

Microsoft documents that synchronized D3D9 presentation with `D3DPRESENT_INTERVAL_ONE` completes no more than one Present per adapter refresh period. The helper's QPC limiter was also waiting before Present even when the requested cap was equal to or above that synchronized refresh. That can add a second pacing wait without lowering the maximum presented rate.

The r2 proxy records the adapter refresh and whether the successfully created device is using a synchronized presentation interval. When both are known and the configured cap is at or above refresh, the limiter clears its deadline and lets VSync pace Presents. Lower caps continue to use the QPC limiter; VSync-off remains on the existing limiter path. The native path with frame limiting off is unchanged.

This targets the reported 165-cap/VSync-on case, where the user saw 60 FPS. It may remove redundant waiting, but it cannot remove a game-side 60 Hz simulation/update cap. The code compiled as an x86 D3D9 proxy and was packaged separately from the baseline; the package hash is recorded in the candidate manifest. No Pitfall launch, automated tests, or measured FPS result was obtained. The acceptance sheet asks for a same-scene 60-cap VSync-on baseline followed by 165-cap VSync-on, with optional D3D9On12 comparison only if stable. Do not use VSync-off in this run because earlier captures showed severe stalls.

This is also the current multithreading conclusion: Pitfall already requests D3D9 API thread safety through behavior flags `0x44`. Microsoft's documentation says `D3DCREATE_MULTITHREADED` adds synchronization overhead; the flag does not parallelize simulation. A real game-process threading change needs per-thread CPU and wait-state traces plus engine-specific work boundaries. The next useful evidence is a WPR/WPA trace of the accepted stable scene, rather than a new worker thread or a second multithread flag.

## Runtime capture fallback for WPR permissions — 2026-11-14

The previous WPR attempt returned `0xc5585011` before producing an ETL. Microsoft's Windows performance guidance says this error can occur when WPR is not run as administrator. Missing elevation is a plausible explanation for that attempt, but the specific old launch context was not recorded.

The capture helper now checks elevation before ETW mode and offers `-CpuOnly`, which skips WPR while retaining the 75-second per-thread CPU-delta and wait-state CSV. That mode can show whether CPU time is concentrated on one thread without changing Windows policy or installing tools. It cannot provide sampled stacks, ready-time attribution, or a GPU timeline. Full ETW remains available from an elevated shell and must produce a non-empty ETL containing Pitfall to count as a valid trace.

**Source:** Microsoft Learn, [Disk use, memory improvements and Windows Application Performance](https://learn.microsoft.com/en-us/windows/apps/performance/disk-memory), which documents the elevation requirement and `0xc5585011`. No WPR capture or Pitfall run was made while adding this fallback.

## Late-frame limiter recovery - 2026-11-16

Source inspection of BridgeFrameLimitWait found that a frame more than one target period behind its deadline reset the deadline to now+period, then immediately waited that whole period. Thus a workload already slower than the selected cap paid an additional pacing penalty. This can occur when engine work, presentation, focus transitions or a delayed timer exceeds the intended budget. At 165 FPS a period is about 6.06ms; a 60 FPS workload can hit this lateness path.

The recovery deadline is now the current QPC timestamp, so the late frame proceeds immediately and the existing final assignment schedules the next deadline one period later. Normal on-time waiting, low caps, VSync bypass and timer timeout handling are preserved. This prevents adding another complete wait to a late frame; it does not uncap game simulation, prove 165 FPS, or explain/fix the reported minute-long VSync-off stall. No game was running when the source was inspected; no FPS measurement or gameplay acceptance obtained. Candidate remains source-only until the next combined build.
### Current host display and selected-adapter logging - 2026-11-16

Read-only Win32_VideoController query returned Intel UHD Graphics driving a 3200x2000 desktop at 165 Hz (driver 32.0.101.6790), plus an NVIDIA GeForce RTX 4070 Laptop GPU (driver 32.0.16.2114) with no current display timing in that record. This establishes the current reported desktop timing and hybrid-adapter presence. It does not identify which GPU Pitfall uses, measure rendering performance, or explain the old 60 FPS observation.

Added bounded selected-adapter identity logging to the existing D3D9 CreateDevice path using GetAdapterIdentifier for the adapter the game requested: description, display name, vendor/device and driver version. No adapter is selected or changed by this code. The existing adapter display-mode log remains authoritative for that created device's timing. On the next run compare selected-adapter identity, reported refresh, presentation interval and frame watchdog phase before considering a GPU preference or scheduling change. New identity logging and the late-frame limiter adjustment await the next combined native build; no game process was running in this pass.