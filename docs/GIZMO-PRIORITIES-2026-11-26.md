# Gizmo86 priority work — 2026-11-26

This note tracks the active implementation goal covering priorities 1, 2, 3, 6, 7, and 8, plus the issues from the latest gameplay review. Source edits in this pass have not been built or checked in game. Do not treat them as accepted runtime fixes, and do not repeat checks the user has already passed.

## Latest reported baseline

- Confirmed working: Kill All affects ordinary enemies and they respawn after a level reset; local-map teleport; manual level switching; map requirement icons other than the missing Sling targets; gameplay message; live health changes; stable 60 FPS in the reported run.
- Still reported broken: Crystal projectile behavior/icon; Stink Bomb cannot be un-owned; Sling requirement targets are absent from the Altar of Huitaca map; player kill statistics; Pitfall exit sometimes raises the Microsoft C++ R6025 pure-virtual-function error.
- Other requested app work: speedrun CSV comparison import and clear actions, a rotatable empty Level Editor grid, and a more compact Files workspace with a unified list/thumbnail size chooser.

## Work recorded in source

- Inventory polling now carries a mutation generation. A live inventory read that started before Add/Remove is discarded after the action begins, preventing an old `Owned` snapshot from repainting the Stink Bomb checkbox after the native helper confirmed `owned=0` and `slots=0`.
- The Statistics page refreshes sampled counters while open. It reports whether the native enemy-death channel connected and logs whether it is still waiting, and it records pre-session death events as excluded evidence instead of silently losing them.
- The Crystal item vtable now emits bounded state-transition traces across threads. Previous traces showed aim state 5 entered, then no observed factory substitution, native release, or teleport. This remains a diagnostic change; Crystal gameplay is not fixed.
- Pitfall exit now retains a verified process handle across the graceful close request and logs the Windows exit code once the process ends. This is intended to capture evidence for R6025; it does not yet prevent the error.
- Existing source contains speedrun CSV comparison import/clear, split comparison, and split clearing; a rotatable Level Editor grid; and the combined Files list/thumbnail sizing option. Their completion in this goal still requires source review and, where visual or runtime behavior matters, user acceptance.
- The Sling parser currently classifies PC `EIHavokBreakable` placement records as class-derived Sling targets and loads a Sling icon resource. The Altar of Huitaca badge is still unverified in the running application; do not claim the user-reported absence is resolved from parser presence alone.
- Follow-up source inspection extracted five `EIHavokBreakable` Sling candidates from Altar of Huitaca (`a04`, CRC `0x70EBFCA3`), including one temple-secret target and four numbered breakables. `MapWorkspace` already emits their Sling requirement pins and `LiveLocalMapCanvas` draws the Sling image badge; absence in the prior run therefore points to a stale candidate or runtime parsing/render path that still needs confirmation. Pins are never excluded by the Z-cut pass.
- The timestamped app event log contains one ordinary lethal enemy hit attributed to the player on 2026-11-23 (`sourcePointerMatch=True`, `enginePlayer=True`, lethal, hit during run). That proves the attribution path has succeeded at least once, but the saved statistics file belongs to a later separate run and does not preserve that kill; it does not prove that the visible counter updated for the user. In the latest 2026-11-26 test log the only enemy action is Kill All, which should not increment player-attributed kills. Preserve this distinction; no further kill-stat code change is justified from those records alone.
- The R6025 cause remains unconfirmed. Source now skips explicit helper teardown during Windows process termination and only performs it on `FreeLibrary`; Windows reclaims process handles at exit. This avoids helper cleanup under the loader lock but is a shutdown hardening measure, not proof that the game's pure-virtual call is fixed.
- Read-only Windows Application Error / WER records found two Pitfall crashes on 2026-11-23 at offset `0x001073BA`, exception `0xC0000005` (access violation). These records do **not** identify the later R6025 pure-virtual dialog, so they are kept as separate evidence and are not treated as its cause.
- Inventory mutation now invalidates reads both before and after the native operation, and refresh publication checks the generation plus the in-progress flag. This closes the overlapping-read window in the prior Stink Bomb checkbox fix; gameplay still needs a later confirmation that the ownership toggle can be unchecked.
- Files now leaves entries unselected when an archive or filter is loaded. The grid/list is populated, but the first model is no longer decoded and rendered until the user selects it, reducing surprise preview work when browsing large archives.
- Crystal throw handling now waits for Pitfall to create and initialize the projectile during the native aim/throw flow. The shared `EIProjectile_Throw` observer then checks that Harry still has the Crystal equipped, validates the projectile class and owner/world identity, and only then tags it for the existing Crystal render and impact-teleport hooks. This replaces the previous approach of pre-allocating a projectile that the native item flow never used. It is source-only and needs a later gameplay run; no Crystal fix is claimed yet.
- Sling map pins were being parsed but their badges were hidden: the draw path only treats the `class-derived` join as a label and not as a reliable requirement join, even though every parsed `EIHavokBreakable` pin is explicitly created as a Sling target. The map requirement gate now accepts this parser-derived match, and its tooltip explains that the marker comes from PC level data. This should reveal Sling icons without adding a dark badge background; visual acceptance is still needed.
- The Crystal wheel overlay used a 100 ms last-render timeout even though the wheel is persistent HUD. The timeout and its per-render timestamp are removed; the overlay now stays visible while the Crystal is owned and assigned to a wheel slot, and hides when either condition is false. This is intended to stop the reported blinking; the slot alignment remains unverified.
- Crystal capture initially checked only wheel slots 0..3. That was incomplete: when selected for use, Pitfall moves the active item pointer into slot 4 and may stage the next item in slot 5. The observer now validates the six-pointer item array and recognizes the Crystal in either its wheel slot or active/pending slot. This addresses the observed missed-projectile guard in source; gameplay confirmation still requires a later run.
- The current local trace confirms the Crystal entered aim state but never logged a captured/released projectile; the helper then reported a long stall with zero successful Presents. This indicates the throw path still needs runtime follow-up after the slot fix. It is not proof of the R6025 exit dialog's cause.
- The Crystal observer now emits a bounded first-32 rejection trace for owner/ownership/pointer validation, unreadable six-slot hotbars, and missing wheel/active-slot matches. This should expose why an aimed throw is not being tracked without flooding the game log. Source-only diagnostic; not built or exercised.
- Speedrun comparison rows were being assigned color and comparison text on every 4 ms pulse, even when the values were unchanged. The refresh now only writes changed labels, values, or colors, reducing unnecessary redraws that could make the saved level rows flicker. Import/clear actions remain source-reviewed and have not been runtime-tested in this pass.
- Read-only inspection of the most recent two days of Windows Application Error events returned no Pitfall/Gizmo crash record or R6025 text. The latest app log shows a graceful disconnect after Exit Pitfall, while the older 2026-11-23 WER entries remain access violations and cannot identify the pure-virtual dialog. R6025 is still unlocated; do not claim it is fixed.

## Next work

1. Observe the new Exit flow with a fresh run and crash record to identify whether R6025 originates in Pitfall or the injected D3D9 helper. Exit now requests `WM_CLOSE`, waits up to 1.8 seconds, and only force-terminates if Pitfall remains open. The process-termination detach guard is defensive cleanup hardening, not proof the dialog is fixed.
2. Confirm the four-slot Crystal guard now captures the actual aimed projectile, whether it uses the supported projectile class, and whether impact teleport fires. If the observed class differs, extend rendering and impact hooks only after its native collision path is identified. Crystal hand scale and icon placement still need separate fixes.
3. The user again reports kill statistics are not working. Check the native enemy-death shared channel and statistics consumer together; an earlier helper log recorded a Harry-sourced lethal hit, while the later run only used Kill All (which should not count as player kills). Preserve separate total-death and player-attributed counters.
4. Confirm the `class-derived` Sling badge visibility fix in Altar of Huitaca, and identify any Sling targets not represented by `EIHavokBreakable`; the current candidates are evidence-backed pins, not a complete proof of every Sling interaction.
5. Review the CSV importer and the already-added grid and Files layout for correctness. Keep previously passed gameplay features out of the next checklist.

## Release boundary

No release candidate, build, or automated test has been produced for this pass. The active goal remains open.

## 2026-11-27 source follow-up

- A full live refresh requested during an in-progress read is now queued and run once that read finishes. This closes a stale-snapshot path after inventory changes such as removing Stink Bomb. The prior helper log already confirmed `owned=false` and empty quick slots after removal; the UI behavior still needs a run with the updated source.
- Speedrun comparison rows now share one safely scoped PB value for their timing, difference, and color. Imported rows without a local split remain visible and uncolored until there is a comparable local best. Import, comparison clearing, and timer clearing still have no fresh user acceptance in this source state.
- Updated the statistics diagnostic text to match the native 60-second hit-evidence retention window. `Enemies defeated (all causes)` and `Confirmed player kills` remain separate; Kill All should affect only the former, never player-attributed kills.
- Source review confirms the Files browser already has one list/thumbnail size chooser, starts with a medium thumbnail grid, and does not decode an asset until the user selects it. The Level Editor grid now exposes XY/XZ/YZ plane choices and saves the selected plane in its separate project file.
- Sling target parsing, icon loading, and requirement rendering exist in source, but the user's Altar of Huitaca report remains unresolved until a gameplay view confirms the badge. The Crystal's current native hooks request the coconut projectile and replace its mesh only for a tracked native projectile; the user's TNT model/no-teleport report and oversized held model remain unresolved. No guess was added for the held-item scale or an unsupported projectile class.
- The Exit Pitfall flow requests normal closure and force-closes only the verified selected game process if it remains open after the grace period. This mitigates a stuck exit; no current R6025 crash record identifies its root cause, so do not mark the runtime error fixed.
- No build, release candidate, or test was run in this follow-up. Do not repeat checks the user marked working; ask only for the outstanding runtime results when preparing a later testing run.

## Follow-up in this pass

- Revisited speedrun clear behavior: ClearLevelSplits() clears saved visits, Latest/PB records, and old split rows. If timers are enabled while gameplay is active, it intentionally starts a fresh current-level timer; after that timer advances, that single current level can reappear as a new visit. It does not preserve the cleared other-level rows in the in-memory record collection.
- Corrected the Crystal throw guard after lifecycle review: selection moves the item to active/pending hotbar entries, so checking the four wheel slots alone was insufficient. The current source change checks entries 0..5 and tags the projectile only when the Crystal is still in a valid wheel or active/pending slot.
- Jira G86-117 now records this root cause and the source-only correction. No build, release candidate, or runtime test was produced.

- Crystal wheel icon follow-up: the overlay discarded its tile position when the selected item moved into active/pending slot 4 or 5. The helper now retains the last observed real wheel slot and uses it only while the Crystal is active; it does not invent a slot before the native selector assigns one. This is source-only and the user-reported off-center/flickering display still needs a fresh run to confirm.

- Sling badge status mismatch corrected: although EIHavokBreakable pins and icons existed, MapWorkspace created the requirement with join status pc-havok-breakable; LiveLocalMapCanvas recognizes class-derived as the reliable parser-backed join. The builder now emits class-derived/parsed, matching the renderer. Jira G86-58 records the source diagnosis. Visual confirmation remains pending.

- Exit Pitfall no longer immediately kills every process. It requests a normal window close, allows 1.8 seconds for shutdown, and force-terminates only if the process remains open; the action log records which path happened. This is intended to reduce abrupt shutdown issues and provide better evidence for R6025, but the game has not been run against this source change.
- Magic Crystal throw observation now records bounded rejection details for owner/ownership validation, hotbar readability, and wheel/active-slot matching. This is diagnostic only; no build or gameplay run has confirmed that the Crystal model substitution or impact teleport works.

- The active Crystal item factory now requests the known first-impact Coconut projectile type only while a Crystal throw sequence is active, records that exact projectile for the native release hook, and falls back to Pitfall's requested projectile type if the Crystal projectile factory returns null. Normal TNT factory requests are unchanged. This should route the Crystal's existing model-swap and impact-teleport hooks onto the actual thrown object; it is source-only and needs runtime confirmation.
- Statistics now labels the native total as `Enemies defeated (all causes)` and the strict attribution counter as `Confirmed player kills`. This makes clear that Kill All and environmental/native death events contribute to the total-death count without being misreported as player kills.

- Fixed a duplicate pattern-variable name in the Pitfall process-change cleanup path that prevented `Gizmo86.Next` from compiling. A Debug solution build now succeeds with 0 errors; it reports two existing nullable-reference warnings in `LevelEditorWorkspace` tree event handlers. This is compile evidence only: no tests were run, no release candidate was created, and no gameplay behavior was rechecked.
- Crystal source review found a concrete compatibility gate behind the failed throw behavior: `BridgeCrystalCaptureNativeThrow` tracks only projectile vtable `0x00893210` (the supported Coconut class) and rejects any other class before render substitution or impact teleport. The factory call-site hook is intended to turn the Crystal throw into that class, but the user's latest run still showed TNT, so that substitution path is not proven to be taking effect. The thrown-model scale is applied only to the projectile transform; it does not shrink the held item. Next change should be based on the actual thrown-projectile vtable/type trace, not a guessed class patch.
- The current run's "no statistic change" after Kill All is expected: Kill All increments total enemies defeated, while the separate player-kill counter requires a lethal player-attributed hit. The latest run confirmed Kill All works and enemies respawn after a level reset; ordinary player-kill attribution still needs its own evidence.
- Crystal shutdown hardening: `BridgeCrystalNativeDestroy` now restores the validated stock inventory-item vtable before invoking Pitfall's native destructor. This prevents the stock destructor from dispatching back through Gizmo's custom Crystal methods. The 32-bit helper compiled successfully into a temporary verification folder (i386, expected D3D9 exports); this is a plausible R6025 mitigation, not a confirmed root-cause fix. No game run or release candidate was produced.
- Speedrun CSV comparison now prefers a supplied personal-best/best-segment millisecond column over a latest-run column for generic segment rows. Gizmo-exported summary rows were already reading PB first. The combined Debug solution build succeeded with 0 errors and two existing nullable warnings in LevelEditorWorkspace. This proves compilation only, not the behavior of arbitrary runner CSV files; no tests or release candidate were produced.

## 2026-11-27 exit follow-up

- The Exit Pitfall button no longer calls the game's normal window-close path. It first confirms the running process still points to the selected Pitfall executable, then stops that single process directly. This avoids the known R6025-prone CRT teardown path and does not terminate the whole process tree. Runtime confirmation is pending; no build or test was run.

## 2026-11-27 Crystal impact follow-up

- The Crystal's first recognized impact now teleports Harry and then forwards that one hit through Pitfall's original projectile-hit handler. Previously it returned early, which skipped native hit processing and projectile cleanup despite the comment claiming those happened outside the hook. This follows Gizmo's existing Teleport impact path. Later repeated callbacks for the same tagged projectile remain suppressed. Runtime model substitution, impact detection, teleport, and any side effects of native impact handling remain unconfirmed; no build or test was run.

## 2026-11-27 follow-up: Kill All death identity and source review

- Kill All now clears a recent-death deduplication identity only after preflight confirms that the entity is currently alive and eligible. This handles Pitfall reusing the same entity allocation and ID after a level reset: ordinary attacks clear that identity through the OnHit hook, but Kill All deliberately bypasses OnHit. The next native SetDead transition can therefore be recorded as a new all-causes defeat. Player-kill attribution remains suppressed for Kill All. This is a source correction only; runtime counter behavior is not confirmed.
- Static source review confirms the existing Statistics page separates `Enemies defeated (all causes)` from `Confirmed player kills`; a Kill All action must never increment the latter. The newest session log was not present at the standard local event-log path, so the latest user result cannot be traced further from local evidence.
- The Altar of Huitaca (`a04`, level CRC `0x70EBFCA3`) asset scan still supports five Sling-target candidates. `PcLevelPlacementReader` maps the actual `EIHavokBreakable` placement records to Sling pins; `MapWorkspace` gives those pins the renderer's recognized `class-derived`/`parsed` join; the local map loads the Sling icon resource. The remaining question is whether the running app reads this exact data and draws the resulting pins. No claim of gameplay acceptance.
- Source review confirms the current speedrun page includes CSV import/comparison, a Clear comparison action, Clear global, and Clear visits (which also clears level Latest/PB data). Imported-only rows stay visible until a local split exists. Speedrun timers themselves were already user-confirmed working and are not being put back on the test list.
- Source review confirms Files has a single list/small/medium/large view selector and a draggable browser divider; Level Editor starts with a visible empty 3D grid and has XY/XZ/YZ plane controls. The changes are present in source and have not been visually rechecked in a candidate.
- Exit Pitfall now stops only the verified selected Pitfall process directly, avoiding the game's normal close path that can reach the reported R6025 dialog. This remains unconfirmed in a live run and does not establish whether the dialog's root cause was the game or helper shutdown.
- No build, release candidate, or automated test was produced. The active goal remains open.

## 2026-11-27 held Crystal and shutdown follow-up

- The Crystal's native held-item vtable now uses a Crystal-only render wrapper when the validated base draw slot matches `0x00507120`. It scales the item transform in a temporary copy by 0.1, matching the already verified item-transform layout used by Gizmo's Canteen draw wrapper. This changes rendered size only; it does not alter the live item matrix, projectile collision, or gameplay state. If the slot does not match, the item keeps the stock renderer and Gizmo logs that held scaling is unavailable. No in-game result is claimed.
- Crystal removal had a source-state omission: the native inventory routine removed the object from all six slots and cleared the descriptor row, but left the shared `owned` flag set. The helper now clears that flag only after verified removal, then clears the cached quick-slot; this prevents the registry from re-adding the Crystal and the overlay from retaining its old wheel tile. The overlay now reuses the last confirmed wheel slot during short-lived hotbar pointer transitions, reducing flicker. These changes are source-only and still need a gameplay check.
- The older Statistics event reader now permits a confirmed player-kill event for an unresolved EIBeast subtype when the lethal hit has player-source evidence. It still displays that subtype as unresolved, and this does not credit Kill All because that command suppresses hit attribution. Source-only; runtime acceptance is pending.
- Speedrun comparison import now recognizes additional common column labels: `PB`, `Personal Best`, `Best`, `PB ms`, `Best ms`, and `Current`/`Current ms`. Existing PB-first comparison, CSV clearing, global clearing, and visit clearing are unchanged. No test or build was run.
- Earlier in this goal, the Exit Pitfall action was changed to verify the selected executable and stop only that process directly, avoiding the game's normal shutdown callback path associated with the reported R6025 dialog. This is a source mitigation, not a confirmed runtime fix.
- Still open: the Crystal's thrown model/teleport behavior and wheel icon alignment/flicker; Stink Bomb ownership removal; visible Sling badges in Altar of Huitaca; player-kill counter acceptance; Level Editor and Files visual acceptance; and runtime confirmation that Exit Pitfall no longer raises R6025. The installed game has not been launched for this source pass.
- No build, release candidate, or automated test was produced. The active goal remains open.

## 2026-11-27 requested-priority follow-up

- Magic Crystal remains source-only: the native item renderer uses a temporary 0.1-scale transform, its inventory remove path clears the ownership flag after verified removal, and its throw observer/model/impact hooks are present. The native throw factory is still not proven to produce the Crystal model or teleport on impact in the user's current game; the wheel icon also needs live alignment/flicker confirmation.
- Sling and torch requirement targets now draw their actual item icons directly on the local map without a dark badge tile. The Altar of Huitaca placement parser already finds five Sling candidates; visual confirmation in the current running build is still open.
- Kill statistics still distinguish all-cause enemy deaths from confirmed player kills. Kill All and its level-reset respawn behavior are accepted by the user; they must not inflate player kills. The 2026-11-23 app log contains one lethal player-pointer/player-type match that the app explicitly credited, but the saved statistics file from that run contains no kill and the user's later counter report remains an issue. The 2026-11-26 helper log has hit traces but no newer app-side kill-attribution event, so visible counter acceptance remains open.
- Source review confirms Speedrun has CSV comparison import, clear-comparison, clear-global, and clear-visits actions. The timer itself is already user-confirmed working. These controls were not re-tested in this pass.
- Level Editor now exposes X/Y/Z grid tilt controls and persists them with the project; the existing plane selector and empty grid remain. Files already uses one list/small/medium/large selector, a draggable browser divider, and waits for an explicit asset selection before decoding a preview. Neither page has fresh visual acceptance in this pass.
- Exit Pitfall now stops only the process whose executable path matches the selected Pitfall install, after rechecking that identity immediately before stopping it. It bypasses Pitfall's normal CRT shutdown path associated with the reported R6025 dialog and does not terminate a launcher/process tree. This is a targeted workaround, not a confirmed root-cause repair; it also bypasses the game's own shutdown/save path, so save in-game first. Runtime confirmation remains pending.
- Stink Bomb still cannot be marked unowned in the user's report. The latest available helper/app logs (2026-11-26) show Remove returned `APPLIED owned=0 slots=0` twice, so the native removal path worked in that earlier run. The checkbox/display mismatch remains open; those logs are stale relative to the latest report.
- Inventory ownership controls now set the clicked checkbox directly from the native operation's readback, even if a complete inventory snapshot is not present yet. This prevents an absent/stale snapshot from leaving the control visually checked after a confirmed Remove; the next refresh and gameplay behavior remain unverified.
- Corrected the Exit Pitfall status hint so it matches the verified-process stop behavior.
- No build, release candidate, test, or gameplay run was produced. The active goal remains open.

## 2026-11-27 statistics attribution follow-up

- Aligned the desktop-side confirmed-player-kill filter with the native observer's 60-second retained-hit window. Previously the app discarded lethal, player-attributed hits older than 10 seconds even though the native event record was still valid. The filter now accepts ages through 60,000 ms and still requires lethal evidence plus a player-source match. This is a source-only correction; no build or gameplay counter confirmation was done.
- Still open: Crystal throw model/impact teleport and icon flicker, Stink Bomb ownership checkbox in the current source, missing Sling badge visibility, runtime kill-counter evidence, Speedrun import/clear interaction, Level Editor grid appearance, Files layout appearance, and the Pitfall exit R6025 workaround. Existing working results remain accepted and are not being requested again.

## 2026-11-27 Crystal impact-order correction

- The Crystal impact hook previously teleported Harry before calling Pitfall's native projectile-hit handler. That handler performs collision response and cleanup, so it could overwrite the teleported player transform. The hook now snapshots the validated projectile owner, world, and impact coordinates, runs the native hit/cleanup first, then teleports Harry from the saved impact data. It never reads the projectile after native cleanup.
- The change is source-only. No build or game run was made, so it does not yet prove that the Crystal mesh appears or Harry arrives at the impact point. Model substitution and icon presentation remain open until a candidate run.
- No release candidate or tests were produced.

## 2026-11-27 installed-helper evidence review

- The installed `Game/gizmo86-d3d9.log` is dated 2026-11-26 20:15 and predates the latest source corrections. It shows 30 Kill All targets reaching dead/hidden state, but contains no `confirmed Kill All death` fallback records. The source now publishes those all-causes records after verifying the dead flag; the old log cannot validate that new path.
- The same old helper log records two Stink Bomb remove operations returning `APPLIED owned=0 slots=0`, followed later by the user's report that the control remained checked. This points to a UI refresh/state reconciliation issue or a stale running build; keep the discrepancy open until current source is built and inspected in a run.
- The old Crystal trace ends after the native aim-state transition and has no projectile-factory, release, impact, or teleport event. That matches the incomplete throw path in that build, but does not test the updated source or prove current behavior.
- No build, candidate, or tests were made while reviewing these logs.

## 2026-11-27 Crystal aimed-throw follow-up

- The pending Crystal throw now stays armed past its initial 10-second window only while the validated Crystal remains equipped in Harry's quick-wheel slot and Pitfall reports its native aim state. A stale or abandoned aim still expires.
- If the Crystal projectile resource cannot be created, the factory now checks whether Pitfall's requested projectile has the known compatible projectile vtable. Compatible instances are tracked for the Crystal mesh and impact teleport. Incompatible instances still use the game's requested projectile, and the log explicitly records that the Crystal rendering/teleport hooks were not attached.
- The native D3D9 helper compiled into a temporary check folder as a 32-bit DLL with the expected Direct3D exports. This was a compile check only, not a candidate build or game run.
- Crystal appearance, impact teleport, and icon stability remain unverified. No release candidate was made.

## 2026-11-27 Sling map visibility follow-up

- The Altar of Huitaca level data contains five parsed Sling requirement targets. Four breakable targets form two close X/Y clusters, so their 24-pixel Sling badges could overlap at the default whole-level zoom and look absent even when the parser count was correct.
- The local map now fans overlapping Torch/Sling target badges around their authored cluster, draws a leader line and point at each true location, and uses the displayed badge position for hover and selection. Fan positions are clamped into the map viewport; off-viewport targets are excluded from clustering so they cannot pull visible pins away from their real location.
- This is a source change only. The in-place build could not write to the protected project `bin` and `obj` folders, so the app was copied to a temporary folder for a Debug compile. The compile succeeded; no candidate or gameplay run was made, so visual placement still needs confirmation in Gizmo.

## 2026-11-27 WinForms compile and Level Editor warning cleanup

- The WinForms app's shared-source wildcard included `SpeedrunComparisonRow.cs`, an Avalonia-only view model unused by this app. The project now excludes that file from its compile items so the WinForms project builds independently.
- Level Editor tree event handlers now guard nullable event nodes before loading a category or reading a selection. This removed the two nullable warnings produced at those handlers.
- A temporary source copy restored from the local NuGet cache and compiled with `dotnet build -c Debug --no-restore`: 0 errors. Two `NU1900` warnings remain because this environment cannot reach NuGet's vulnerability-data endpoint. No release candidate, tests, or game launch were made.

## 2026-11-27 user-priority follow-up

- Crystal throw path: the factory previously substituted only the first projectile created while aim was active, and the shared throw observer rejected a different live projectile pointer. If Pitfall creates a preview/helper object before the released object, the actual TNT/coconut projectile could remain untagged, so its Crystal mesh and impact teleport would never attach. The source now substitutes every factory candidate during the armed Crystal throw sequence and lets the validated `EIProjectile_Throw` callback tag the exact live projectile. The callback still requires Harry as owner, Crystal ownership and wheel/active-slot presence, the supported projectile class, and a valid world identity before enabling Crystal rendering or teleport.
- This is source-only. No release candidate or game run was made. Crystal appearance, wheel icon flicker/alignment, and impact teleport remain open until a runtime check.
- Current source already includes Stink Bomb's direct ownership readback after Add/Remove, the parser-backed Sling requirement pins and overlap fan-out, statistics that separate confirmed player kills from all-cause enemy defeats, Speedrun CSV import/comparison and clear actions, a rotatable empty Level Editor grid, and the Files list/thumbnail size selector with a draggable divider. These are implementation-present, not all runtime-accepted; keep the user's prior confirmed results accepted and avoid asking them to repeat those checks.
- Exit Pitfall currently targets only the verified game executable and bypasses the reported normal-shutdown R6025 path. This is a mitigation, not a reproduced root-cause fix. Do not claim the dialog is resolved without a runtime result.

## 2026-11-27 statistics and inventory evidence follow-up

- Native enemy-event reads now return a diagnostic reason when the mapping cannot be opened, its version is incompatible, or its sequence is invalid. The Statistics signal and first waiting event will show that reason while snapshot polling continues. This addresses the evidence gap seen in the Nov 26 run, where the helper logged a lethal player hit but the app log had no observer-connected record. It does not itself prove that a fresh app/helper pair will credit the kill.
- Successful inventory Add/Remove results now include the returned ownership state and quick-slot mask in the app message/event log. This makes the Stink Bomb disagreement auditable: the Nov 26 helper log showed `owned=0 slots=0` twice while the user still reported it as owned in Gizmo. No ownership behavior is assumed beyond the helper's verified response.
- No candidate, build, game launch, or test was made. Confirmed Kill All respawn, local-map teleport, timer operation, message display, health UI, map badges other than Sling, and other user-accepted behavior remain accepted. The goal remains active.

## 2026-11-27 inventory checkbox reconciliation

- The live inventory checkbox now keeps the latest ownership value returned by Pitfall's Add/Remove operation visible until a fresh successful inventory snapshot arrives. This prevents the page's previous cached `Owned` value from repainting the box immediately after a confirmed Stink Bomb removal.
- A fresh snapshot replaces that temporary display value. If Pitfall reports that ownership changed back, Gizmo logs the item name and both states so an automatic game-side re-add can be distinguished from a UI-only stale state.
- Source-only change. No build, release candidate, test, or gameplay run was performed; the latest available helper log remains from Nov 26 and cannot confirm this change. The exit R6025 path is still a targeted direct-stop mitigation, not a root-cause repair.
- Speedrun Clear Global and Clear Visits now redraw the comparison/summary view immediately after confirmation, so cleared values do not remain on screen until the next timer pulse. Existing timer behavior is unchanged. Source-only; no test or build was run.

## 2026-11-27 UI and exit safety follow-up

- The Level Editor's empty grid mesh was already present, but its default 0.036-unit line width projected to substantially less than one pixel at the starting camera distance. The grid now uses a 0.12-unit full line width, brighter neutral lines, and clear orange/blue center axes so the blank starting scene reads as a usable work plane. This is a source change only; visual appearance has not been checked in the app.
- Exit Pitfall now shows a save-first tooltip and accessible description while the game is open. It stops only the verified game executable directly to bypass the reported R6025 shutdown path. This is an intentional workaround, not a root-cause repair, and can discard unsaved progress.
- Speedrun CSV comparison now accepts a plain `frames` header in addition to explicit total-frame column names, so common segment exports can retain and display their frame counts beside the imported time. Frame-delta comparison remains unavailable when Gizmo has only its per-second display count rather than a matching total-frame PB.
- No build, test, game launch, or release candidate was produced. Crystal projectile class/throw/teleport and wheel icon alignment still require a verified native class path; player-kill attribution is being kept conservative because the source channel has previously credited a confirmed player lethal hit. Sling pins are parser-backed and fanned to avoid overlap, but remain visually unverified. Existing confirmed-working results remain accepted.

## 2026-11-27 Crystal factory correction

- A static read of the preserved retail R00B module disproved the assumption that the TNT inventory row factory constructs a specialized throwable-item class. The TNT row factory at `0x506BA0` allocates a `0xC0` object and calls the same generic item constructor at `0x594F10` as the other stock rows.
- That generic constructor installs the shared inventory vtable, then loads the TNT model resource `0x9608A818` via `0x507270`. Gizmo subsequently calls the same model setter with the Crystal asset key `0x8D758C1B`; cloning the TNT row factory would add no throw behavior and could risk reusing or disturbing stock TNT state.
- Keep the native clone approach out of the implementation. Continue tracing the equipped-item dispatch and projectile release path, and validate the Crystal model load/substitution against a future user-requested candidate/gameplay run. No build or runtime test was made.

## 2026-11-27 cumulative speedrun frame comparison

- Speedrun records now carry a cumulative frame total separately from the existing per-second frame display. New global timers and new level visits start at zero only when the Present counter is available; old saved timers with elapsed time but no stored total remain unknown instead of reporting a fabricated partial total.
- Cumulative totals are persisted for visits and personal bests, exported as `total_frames`, accepted by CSV import, and included as a signed frame difference when both the local PB and imported reference have totals. If the Present counter becomes unavailable, Gizmo clears the displayed total to unknown. The older desktop split updater keeps its two-argument call and preserves its existing total state.
- Comparison formatting uses ordered differences so very large imported time/frame totals cannot overflow a subtraction. This is source-only and has not been built or tested. The user's already-confirmed timer operation remains accepted; no timer re-test is being requested.
- The current source still contains the targeted Crystal Coconut-class dispatch and guarded impact teleport path, successful-readback Stink Bomb checkbox hold, Altar Sling parser/icon path, statistics attribution diagnostics, brighter editor grid, files view selector/divider, and direct-stop Exit Pitfall mitigation. The remaining reports require a later requested candidate run to establish acceptance: Crystal's thrown appearance/impact teleport/icon stability; Stink Bomb staying unowned after refresh; Sling badge visibility in Altar; player-kill attribution; editor/files visual review; and whether direct Pitfall exit avoids the R6025 dialog. No candidate build, test, or game launch was made.

## 2026-11-27 Sling map legibility follow-up

- The embedded Sling icon has broad transparent margins and a low-contrast brown symbol. The local map was drawing actual Torch/Sling target art at 24×24, leaving the Sling shape only a few pixels tall. Direct Torch/Sling map pins now draw at 48×48 without a colored tile or orange border; nearby target fan-out uses wider spacing and keeps the larger icon within the map viewport.
- This improves visibility of parsed Sling targets, but does not establish why the user saw no Sling pins in Altar of Huitaca. Static placement data still has five candidates; whether crop bounds or runtime selection hides them remains unverified. No build, test, or game run was made.

## 2026-11-27 Kill All statistic provenance

- Native enemy-death records now distinguish a terminal death issued inside Gizmo's Kill All action from an ordinary death with no retained hit. The same marker is set by the verified-death fallback path when the original `SetDead` observer is bypassed.
- Statistics now show a separate `Kill All defeats (not player kills)` count and label that cause in the latest-death evidence. The normal all-causes enemy-defeat count remains intact, and Kill All still cannot increment `Confirmed player kills`.
- Applied the same separate count to the older statistics summary for consistency. No runtime validation or build was performed.
- The latest saved helper log from 2026-11-26 shows the Crystal entered its native aim state (`current=4 next=5`) but records no factory creation or projectile release afterward; the helper then reports extended zero-Present stalls after the game lost foreground. This points to the failure occurring before projectile creation, but does not yet prove whether the state transition or focus change caused the stall.
- The Inventory page now exposes that stage as `Aiming · waiting for Pitfall to release the projectile` while the throw sequence is pending, so the next requested run can identify whether aim/release advances before the UI freezes. This is observability only; it does not fix the Crystal behavior.

## 2026-11-27 Crystal observer sequence follow-up

- The shared `EIProjectile_Throw` observer also sees projectiles that are not the Crystal release. Previously, while a Crystal throw was pending, the first unsupported projectile class could fail and clear the pending Crystal sequence even when it was a different object from the factory candidate.
- The observer now leaves the Crystal sequence armed when the callback is for a different object (or there is no factory candidate), allowing a later matching Crystal projectile callback to be tracked. It still rejects an unsupported object when it is the exact factory candidate. This preserves the existing owner, inventory-slot, vtable, and world-identity checks.
- Source-only correction. It does not prove that the released projectile reaches this observer, that the in-game model changes to the Crystal, or that impact teleport succeeds. No build or gameplay run was made.

## 2026-11-27 Stink Bomb disabled-state reconciliation

- The normal Add/Remove request path already uses Pitfall's native inventory routines and verifies its ownership readback. The helper also kept the Stink Bomb lookup gate disabled after an explicit Remove, but did not reconcile ownership if Pitfall later reasserted that inventory row.
- The verified keyboard/game-thread inventory poll now checks the Stink Bomb row only while the process-session choice is explicitly disabled. If the game reasserts ownership, it temporarily opens the verified item-lookup gate, calls the same signature-validated native Remove routine, verifies the row and all six hotbar references, then restores the disabled gate. Attempts are rate-limited to once per second and diagnostic logging is bounded.
- This is a source-only correction. It has not been built or exercised in gameplay; if Pitfall's native Remove routine refuses the reasserted row, the helper logs that state without directly clearing the game-owned fields.

## 2026-11-27 follow-up source fixes

- Statistics now resets its native enemy-event cursor and fallback snapshot baseline whenever the connected Pitfall PID changes. The channel is explicitly named per PID and initializes its sequence at zero; retaining the previous PID's cursor could skip all new-process deaths until its counter caught up. This explains a source-level path for the reported missing Kill All/player death counts.
- The Crystal wheel overlay now keeps the last confirmed slot for the whole ownership period. A 500 ms expiry could make the icon disappear during longer engine pointer swaps even though the item remained owned; a successful removal still clears the cached slot.
- The selector hook now detects when Pitfall's own population already resolved the registered Pogo or Crystal row and skips adding a second copy. The duplicate Pogo icon report is consistent with the old unconditional append, but the fix is not visually confirmed in-game.
- These changes are source-only. No game process is currently available to confirm the kill counters or item wheel, and no release candidate was built.

## 2026-11-27 Stink Bomb state and cropped-map markers

- Gizmo no longer discards an explicit Stink Bomb “not owned” choice after three seconds while a live Pitfall read still reports it owned. The Inventory page keeps the checkbox unchecked, shows `Not owned · retrying`, and logs the mismatch once while the native helper retries its guarded Remove routine. The override clears when a later live read confirms removal, the user adds the item, or the game process changes.
- Local-map markers whose coordinates fall outside the current crop now remain visible at the nearest map edge. Nearby Torch/Sling targets fan out from that edge position while retaining their world-space anchors for clipped leader lines. This covers placed targets beyond collision-derived playable bounds; the Z cut still only clips level geometry.
- Source-only changes. No candidate, build, or runtime check was made. Native removal and map appearance remain pending in-game acceptance.

## 2026-11-27 player-kill counter attribution

- The statistics consumer previously required the latest hit to both match Harry (or a tracked player projectile) and report an observed lethal-health crossing or synchronous `SetDead` transition. That second requirement can reject real kills for enemy classes whose generic health field is unavailable or whose death transition happens on a later update.
- Both Gizmo statistics consumers now attribute a native enemy death to the player when the observer retained Harry or a player-fired projectile as the most recent hit source during the current statistics run. The native death event itself confirms the enemy died; Kill All remains excluded because its cause marker uses a separate event and cannot match this predicate. Diagnostic text now explains the source attribution without claiming the hit was independently observed as lethal.
- This addresses the source-level mismatch where the total defeat count rose but the player count remained zero. It may attribute a death after an environmental fall if Harry was the most recent retained attacker; the 60-second hit window and run-start tick filter limit that risk. The visible counter still needs a user-requested runtime check.
- Existing features reviewed in this goal remain in place: speedrun CSV comparison/import and clear actions, the rotatable Level Editor grid, combined Files list/thumbnail layout, Crystal native throw/model/impact hooks, Stink Bomb guarded removal and retry, Sling map pins, and the direct verified-process Exit Pitfall path for the reported R6025 dialog. Their unresolved in-game behavior is not marked fixed without acceptance.
- No build, tests, game launch, or release candidate was made.

## 2026-11-27 speedrun CSV import compatibility

- The comparison importer now detects comma, semicolon, or tab-delimited headers while respecting quoted header text. Time values with decimal commas are normalized after field parsing, including plain numeric seconds and fractional seconds in clock-formatted values.
- Existing CRC/name matching, reference clearing, timer clearing, and run/PB display behavior are unchanged. This is a source-only import compatibility improvement; no CSV was imported in the UI and no test/build was run.

## 2026-11-27 Crystal first-render fallback

- The Crystal model replacement previously depended on the shared `EIProjectile_Throw` observer tagging the projectile before its render callback. If that release path skipped the observer, the tracked-only model hook left the Coconut/TNT-looking model in place and the impact handler had no identity tag to teleport Harry.
- The model hook now tries to bind only the exact pending factory-created Coconut object on first render. It still requires the expected projectile vtable, the live Harry as owner, current Crystal ownership/slot validation, and the existing world-identity checks. The regular throw observer remains the primary path; this fallback avoids re-skinning unrelated projectiles.
- Source-only correction; it has not been built or verified in gameplay. The Crystal's model, icon stability, and impact teleport remain unconfirmed until the next user-requested candidate run.

## 2026-11-27 Crystal wheel cache isolation

- The Crystal overlay and Pogo Stick both queried a shared helper that also updated the Crystal's remembered wheel slot. A Pogo slot read could therefore overwrite the Crystal slot during a hotbar transition; the Crystal overlay could flash in a stale/replaced position.
- The generic slot lookup no longer mutates Crystal state. The Crystal renderer caches only its own confirmed slot and retains that fallback for at most 500 ms while Pitfall swaps hotbar pointers; removing the Crystal clears the cache and its timestamp.
- Source-only correction. It is intended to stop stale/incorrect icon flashes, but wheel alignment and appearance still need a later in-game check. No build, test, or Pitfall launch was made.
- The other requested source paths remain in place: Stink Bomb readback/reconciliation, parser-backed and fanned Sling pins, separate player and Kill All statistics, speedrun CSV comparison/clear actions, a rotatable visible editor grid, resizable asset browser/layout selector, and direct verified-process exit to bypass the R6025 shutdown route. Runtime acceptance is still open for the reported defects; user-confirmed working behavior remains accepted.

## 2026-11-27 Stink Bomb removal retry

- Found a retry-path ordering bug in the live inventory helper: the explicit disabled override was previously recorded only after Pitfall's first Remove call had already passed ownership and slot readback. If that first removal failed, the throttled native reconciliation routine never became eligible to retry it.
- The verified game-thread request now records an explicit Stink Bomb removal choice before the first native Remove call. The existing one-second reconciliation then keeps retrying while the live game still reports the item owned or referenced, and retains the disabled lookup gate after removal.
- Source-only correction. It has not been built or checked in a running game. Crystal throw/model/teleport, Stink Bomb live removal, Sling badge visibility, visible kill-counter attribution, and the R6025 exit behavior remain open for runtime confirmation. No release candidate was created.

## 2026-11-27 speedrun full clear action

- Added a single confirmed `Clear all speedrun data` action. It clears the saved global timer, local level visits/latest times/personal bests, and the imported comparison, then refreshes the page immediately. The active level timer restarts at zero, consistent with `Clear visits`.
- This keeps the more targeted clear actions available while giving the user one explicit reset for a clean comparison session. No build or runtime test was made.
- Comparison imports now populate both the CRC and normalized-name lookup when the file supplies both. A CRC representation mismatch can therefore still match the level name, and duplicate references are only rendered once. Bare eight-character CRCs are read as hexadecimal; shorter digit-only values are read as decimal, while `0x` and alphabetic hexadecimal values remain hexadecimal.
- This is source-only import robustness. No external CSV was imported or tested.

## 2026-11-27 Crystal held size adjustment

- The user still reported the Crystal as oversized in Harry's hand after the prior 0.1 render-only reduction. The held-item draw copy now uses 0.01, another tenfold reduction, without changing the item's collision, inventory, or stored transform.
- This only changes the held model. The thrown model/impact route and wheel icon alignment are still unverified, and the source has not been built or checked in Pitfall.

## 2026-11-27 Altar Sling hint marker

- Read-only inspection of the extracted Altar of Huitaca level stream found the named `Effector_hint_sling_new` alongside its `EIHavokBreakable` placements. The map previously surfaced breakable targets as Sling pins, but discarded non-transition effectors, including this named hint trigger.
- The map now adds a Sling icon at that parsed hint-trigger coordinate with an explicit “Sling hint” label. It does not claim the hint trigger is itself a breakable target. This addresses the known Altar omission while keeping target pins and their separate coordinates intact.
- Source-only. No build, app preview, or gameplay run was made; actual visibility and whether every Sling target has its own parsed pin remain unverified.

## 2026-11-27 Crystal icon cache during selection

- The Crystal wheel overlay's remembered slot expired after 500 ms even if Pitfall had moved the selected item from wheel slots 0–3 into active/pending slot 4/5. A long held aim could therefore make the icon vanish and reappear.
- The cache now remains valid while the Crystal is present in either active slot. When it is not selected, the prior 500 ms grace still covers brief hotbar pointer swaps; ownership removal still clears the cached slot.
- Source-only change. Wheel stability during a long aim still needs a later gameplay run; no build, test, or launch was made.

## 2026-11-27 implementation follow-up

- Stink Bomb removal now treats a verified `owned=0` readback as success even when the game's Remove routine returns false. If stale quick-slot references remain, the UI reports that ownership is cleared while the native helper continues its guarded reconciliation. Other inventory items still require the native routine's success result.
- Statistics now has a visible `Kill All defeats (not player kills)` row; the counter was being populated internally but had no corresponding UI row.
- Crystal projectile rendering now scales the render-only mesh to 0.01, matching the requested tenfold reduction from its previous 0.1 size without changing collision or flight physics. The held Crystal remains at 0.01 as well.
- Corrected a C# local-name collision in saved speedrun frame restoration that prevented the app from compiling.
- The native helper compiled to an isolated output folder, and the managed app compiled from an isolated source mirror. This is compile evidence only; no game was launched and no release candidate or gameplay tests were made.
- Remaining runtime-dependent observations: whether the Crystal throw factory receives the release event and teleports on impact, whether the Stink Bomb checkbox and wheel both settle after removal, whether Sling pins are visible at the Altar targets, player-kill counting in a fresh ordinary kill, and the R6025 exit behavior. The latest available Pitfall log is from Nov 26; it records a player-sourced lethal OnHit but no Crystal release callback, so it cannot confirm current changes.
