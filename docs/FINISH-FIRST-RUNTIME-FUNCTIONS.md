# Finish-first runtime feature queue

Updated 2026-11-07. This index supports the active goal: finish source-complete and app-only work first, then ship useful visible features, while leaving live-game acceptance explicitly pending. The current task order and result state are in the [Jira G86 board](https://nicknes.atlassian.net/secure/RapidBoard.jspa?rapidView=34) and the [runtime test session plan](TEST-SESSION-PLAN.md).

## Current progress — 2026-11-07

- 🔵 The current candidate is [one-run-finish-priority-20261107](../artifacts/candidate-builds/one-run-finish-priority-20261107/README.md): fresh self-contained Desktop/CLI publishes, portable Settings, the bounded x86 empty-inventory render guard, and the PS2 book_book preview-camera hint. Manifest hashes are recorded. No automated tests or game launch were done for this package; its inventory guard, Stink Bomb startup, and PS2 angle remain unaccepted. Prior app-only Randomizer/Credits observations and latest user runtime observations remain tied to their earlier builds/sessions. See the [manifest](../artifacts/candidate-builds/one-run-finish-priority-20261107/build-manifest.json).
- 🔵 Game → Overview resource cards are implemented: Pitfall process CPU normalized across logical processors, process working-set RAM, and the highest active 3D GPU engine. The source refreshes them on the existing one-second process monitor; GPU counters may be unavailable. App-only display/readout acceptance remains pending in the current candidate.
- 🟢 Game → Randomizer app-only check: Randomize seed produced a replayable seed, repeated Generate Preview preserved the same 62-candidate ordering, and Modded + No Items was reflected in preview status. The preview reports 0 runtime-eligible routes; no gameplay randomization is applied.
- 🔵 Randomizer seed copy is implemented beside the seed field; clipboard copy/paste remains to be checked.
- 🔵 Randomizer manifests can now be loaded and regenerated; the importer checks format, algorithm version, profile fingerprint, preview-only state, and world-model fingerprint before restoring the seed/profile.
- 🟢 Files → Credits & Sources app-only check passed on the current candidate: attribution cards are readable and Open DaveUltra/ptle opened the GitHub repository.
- 🔵 Memory → Developer Tools is visible and explicitly read-only; app-only view correctly shows disconnected state and configured game build identity. Live telemetry remains to be accepted.
- 🔵 Statistics page is visible and describes only observed delta events; this disconnected review showed zero observations, so populated gameplay data and event-CSV output remain pending.
- 🟢 PS2 ARC model/texture preview generally works per user report. The exact BINARIES.ARC memory card icon_ps2.ICN is confirmed byte-identical to the earlier PC-derived ICN, with an existing decoded brown logo-bearing texture sidecar. 🔵 The open `book_book_model` now has a model-specific preview angle in source to make its pages/cover easier to inspect; app-only confirmation in a build containing that change remains pending. Keep it distinct from the closed, logo-bearing `.ICN` save icon; source and hashes: [PS2 save-icon notes](../artifacts/research/ps2-archive-book-confirmation-20261107/README.md) and [console icon preview notes](formats/console-save-icons.md).
- 🟢 Latest user-confirmed runtime results include keyboard gameplay controls, CurrentLevel/XYZ telemetry, focus-loss timer pause, and custom-message delivery. Native message styling remains wrong.
- 🔴 / ⚪ Remaining live acceptance includes final-item inventory HUD/selector behavior and Stink Bomb gating/removal, maximum-health HUD redraw/layout, gamepad gameplay (untested in latest run), and character-specific roster defects. The 15/54/15 view-dependent FPS investigation stays paused until resumed.
- 🟢 App-only acceptance: Randomizer seed/profile preview repeated deterministically; Credits & Sources rendered and one source link opened. Statistics and read-only Developer Tools pages also rendered while disconnected. 🔵 Pending app-only: Statistics event CSV with actual captured data, Randomizer manifest load/save, and the special ICN/book 3D appearance/export details. General PS2 ARC model/texture preview is user-confirmed; live-game acceptance remains separate.

The detailed closeout notes below retain technical history. Use Jira and the latest dated section of the runtime test plan for current priority and acceptance state.
## Preserve as working baselines

Status key: 🟢 accepted; 🔵 implemented, awaiting live acceptance; 🟡 partial or needs more testing; 🔴 currently failing; ⚪ untested or awaiting a result.

- 🟢 The widescreen HUD corner placement is accepted through HUD updates.
- 🟢 The scene-performance regression from the HUD hook was fixed; the user reported gameplay FPS returned to normal. Preserve the current fast path.
- 🟢 StClair's Harry-animation retarget uses the accepted same-frame pelvis-anchor rebase. The user accepted it as much better, with only a tiny residual jump and slight ground penetration. Keep this as the baseline and do not regress it.
- 🟢 Memory Watch remains read-only and opt-in.
- 🟢 The eleven built-in keyboard cheat codes were manually confirmed by the user. Keep the documented exact-build gates and read-only Memory Watch behavior.
- 🟢 The value editor has verified health/canteen fields; the intended test values were health 9/10 and canteen 4/10. The user marked the full Session A live-refresh check as passed; preserve this path.

## Historical closeout detail — 2026-10-24

### 🔴 1. Playable character roster and transitions

Complete the roster choices already exposed in Gizmo. The Session A reference roster passed, and the selected character persisted after returning to the menu and loading again. Remaining Session A failures: Leech/Mole hands and foot contact; Bittenbinder/Native Chief/Pusca/Explorers shoulder alignment; Graham's broken model; and the mesh/pose test group, with Shaman only improving (not passing) after a level change. Record exact Native variants on the next focused pass. Keep StClair's accepted retarget and contact behavior as the reference; its tiny remaining height error is known and should be fixed only with rig-derived math that preserves the current good run, roll, crouch, and ledge behavior.

**Acceptance:** each enabled choice passes idle, run, jump, crouch/roll, item-hold, and one area transition in the disposable game; unsupported models are marked unavailable instead of silently falling back to Harry. Record the user's visual acceptance per model.

Reference: [Playable character roster](RUNTIME-U10-PLAYABLE-CHARACTER-ROSTER.md) and [U17 player animation retargeting](RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md).

### 🟡 2. Health/canteen live display refresh

Keep the confirmed behavior separate from the unresolved maximum-health path. Current-health edits update immediately; the Canteen meter updates immediately after use; and the accepted HudRefreshStable profile keeps the HUD in widescreen without the earlier FPS regression. Maximum-health-only edits still do not update the bar: added pips can appear at screen center, and reducing the maximum does not contract the holder until an area change. The user also reports that 1/1 is unavailable in-game, although a helper sample once read 1/1. The guarded LifeMeter refresh still finds a null resource provider, so do not revive the equip/unequip workaround or call script VM entries externally without proving their ABI and game-thread dispatch.

**Accepted scope:** current-health edits, Canteen meter refresh, and widescreen HUD positioning/performance.

**Open acceptance:** verify the game-owned maximum-health redraw and layout, confirm whether 1 HP persists with a timed readback, and ensure reducing the maximum contracts the holder without an area transition.

Reference: [Cheat launch and live health/canteen](CHEAT-LAUNCH.md).

### 🔴 3. Other cheats and controls

Finish the remaining Gizmo cheat actions and control editing. Bottomless Canteen and Pitfall 1/2 work. Hyperpunch toggle works. The Stink Bomb cheat flag previously had no effect; the 2026-10-24 candidate now exposes it through the ninth game-owned inventory Add/Remove row and syncs its internal lookup gate to ownership; live usability remains pending. Slow, Super Slow and Fast work after a level reload. Values above 700% make Harry run inverted, so the UI and CLI are capped at 700%. The raw ownership flags remain diagnostic, while the eight ordinary items plus the ninth Stink Bomb candidate now have a source-mapped Add/Remove route through Pitfall's own game-thread routines, available in the Cheats page and the CLI. Gameplay use, wheel assignment, equipped removal, and persistence still need acceptance. Other exposed actions remain untested. The player-ability reader now reports immediately that it is waiting for a stable gameplay player, so a valid click is visibly acknowledged during initialization. Keyboard controls passed; keyboard and gamepad binding editors are implemented, with runtime acceptance pending.

The idol value editor reads back the stored count, but editing it does not refresh the visible counter immediately. Static functions `SetHarryIdolCount(int)` and `IncHarryIdolCount()` are VM entries with no verified native address or ABI; the existing LifeMeter refresh is health-only, and HudInventory slot 13 is a render entry. A second offline review found no safe substitute. Keep this failing until a game-thread trace identifies the actual counter update call. The six learned-move fields are source-mapped; only Rising Strike and Smash Strike have user-confirmed effects. The other learned moves and full-DWORD Power Gloves still need live checks. Ordinary Dash/Run, crouch/sneak, and the HarryBlockAction/UnBlockAction bit mapping are separate unresolved gates.

Next action: use the accepted Add/Remove route to verify assignment, gameplay use, equipped-item removal, and persistence. During that same runtime pass, capture the visible idol count before and after one natural pickup and one Shaman purchase; do not call a guessed refresh function. Treat items reported owned without a slot as a separate item-switch progression check, verify the ninth-row Stink Bomb candidate and immediate-removal behavior. The “receive stink stuff” script still does not establish a script item-add argument. Do not call an interior dispatcher case block or write guessed inventory fields. See [A4 results](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md#2026-10-20-session-a4-stink-bombs-and-hyperpunch-live-trace), [idol HUD research](RUNTIME-IDOL-HUD-REFRESH.md), and [inventory research](RUNTIME-U06-INVENTORY.md).
**Acceptance:** every exposed action has a repeatable in-game effect, survives the intended launch/area lifecycle, and reports failure clearly when the build or player state is unsupported.

References: [Cheat launch](CHEAT-LAUNCH.md), [U08 cheat memory analysis](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md), and the U04 controls notes in tasks/todo.md.

### 🟢 4. Optional FPS counter — accepted 2026-10-21

The user confirmed the top-left counter was visible and stable and approved it. Keep the checkbox optional and off by default. The separate view-dependent scene-FPS drop is paused at the user’s request and does not change this acceptance.

**Acceptance:** passed by the user on 2026-10-21. The overlay remains optional/off by default.

Reference: [FPS overlay status](ROADMAP.md#live-fps-overlay-accepted-by-user-2026-10-21-view-dependent-diagnosis-remains-paused).

## Gate for later work

Do not implement selected-character shadow replacement or resume the other deferred research tracks until the four closeout areas above are either accepted or have a clearly documented, user-approved limitation. The user separately authorized only a read-only shadow resource investigation and bounded identification trace; see [Player shadow resource and runtime trace](RUNTIME-SHADOW-TRACE.md).

- 🔵 Final-item inventory wheel follow-up: the latest report still says the wheel remains after removing the final item. The guarded mapping/menu render hooks suppress only a validated-empty inventory and fail open when the ownership table is unknown. The r2 helper package now includes the diagnostic that records ownership state, validation reason, and nine-item mask when that state changes, so its log can distinguish stale ownership from a failed guard. It does not change selector input/state. The DLL contains the diagnostic string; live result and helper log are still needed. Check this in the r2 acceptance run alongside the frame-pacing comparisons.
- 🔵 Speedrun frame display source pass: the live timer monitor polls successful Present totals on a 4 ms dispatcher cadence while timers are enabled; visible text is formatted as (N frames) and notifies the UI when the observed in-second frame count changes. Prior timer behavior was accepted, but this exact live update cadence still needs one runtime glance.
