# Finish-first runtime feature queue

Updated 2026-10-21. This is the active user-selected work queue for the current development stage. Finish and get gameplay acceptance for these started functions before beginning the deferred shadow or other asset tracks.

Batch the runtime acceptance work using the [runtime test session plan](TEST-SESSION-PLAN.md): one gameplay launch covers roster, vitals, cheats, controls, and transitions; the FPS overlay gets an isolated launch.

## Preserve as working baselines

Status key: 🟢 accepted; 🔵 implemented, awaiting live acceptance; 🟡 partial or needs more testing; 🔴 currently failing; ⚪ untested or awaiting a result.

- 🟢 The widescreen HUD corner placement is accepted through HUD updates.
- 🟢 The scene-performance regression from the HUD hook was fixed; the user reported gameplay FPS returned to normal. Preserve the current fast path.
- 🟢 StClair's Harry-animation retarget uses the accepted same-frame pelvis-anchor rebase. The user accepted it as much better, with only a tiny residual jump and slight ground penetration. Keep this as the baseline and do not regress it.
- 🟢 Memory Watch remains read-only and opt-in.
- 🟢 The eleven built-in keyboard cheat codes were manually confirmed by the user. Keep the documented exact-build gates and read-only Memory Watch behavior.
- 🟢 The value editor has verified health/canteen fields; the intended test values were health 9/10 and canteen 4/10. The user marked the full Session A live-refresh check as passed; preserve this path.

## Ordered closeout

### 🔴 1. Playable character roster and transitions

Complete the roster choices already exposed in Gizmo. The Session A reference roster passed, and the selected character persisted after returning to the menu and loading again. Remaining Session A failures: Leech/Mole hands and foot contact; Bittenbinder/Native Chief/Pusca/Explorers shoulder alignment; Graham's broken model; and the mesh/pose test group, with Shaman only improving (not passing) after a level change. Record exact Native variants on the next focused pass. Keep StClair's accepted retarget and contact behavior as the reference; its tiny remaining height error is known and should be fixed only with rig-derived math that preserves the current good run, roll, crouch, and ledge behavior.

**Acceptance:** each enabled choice passes idle, run, jump, crouch/roll, item-hold, and one area transition in the disposable game; unsupported models are marked unavailable instead of silently falling back to Harry. Record the user's visual acceptance per model.

Reference: [Playable character roster](RUNTIME-U10-PLAYABLE-CHARACTER-ROSTER.md) and [U17 player animation retargeting](RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md).

### 🟢 2. Health/canteen live display refresh

Preserve the direct refresh path: the user marked the complete Session A check as passed, including the 9/10 health and 4/10 canteen setup. Do not reintroduce the equip/unequip redraw workaround. Reopen this item only if a later roster or cheat change regresses the current/max bars or transition behavior.

**Acceptance:** with health 9/10 and canteen 4/10, current and max values are visibly correct immediately, remain correct after one canteen use, and follow the documented behavior after an area transition.

Reference: [Cheat launch and live health/canteen](CHEAT-LAUNCH.md).

### 🔴 3. Other cheats and controls

Finish the remaining Gizmo cheat actions and control editing. Bottomless Canteen and Pitfall 1/2 work. Hyperpunch toggle works. Stink Bombs still fails. Slow, Super Slow and Fast work after a level reload. Values above 700% make Harry run inverted, so the UI and CLI are capped at 700%. The raw ownership flags remain diagnostic, while the eight ordinary items now have a separate source-mapped Add/Remove route through Pitfall's own game-thread routines, available in the Cheats page and the CLI. Gameplay use, wheel assignment, equipped removal, and persistence still need acceptance. Other exposed actions remain untested. The player-ability reader now reports immediately that it is waiting for a stable gameplay player, so a valid click is visibly acknowledged during initialization. Keyboard controls passed; keyboard and gamepad binding editors are implemented, with runtime acceptance pending.

The idol value editor reads back the stored count, but editing it does not refresh the visible counter immediately. Static functions `SetHarryIdolCount(int)` and `IncHarryIdolCount()` are VM entries with no verified native address or ABI; the existing LifeMeter refresh is health-only, and HudInventory slot 13 is a render entry. A second offline review found no safe substitute. Keep this failing until a game-thread trace identifies the actual counter update call. The six learned-move fields are source-mapped; only Rising Strike and Smash Strike have user-confirmed effects. The other learned moves and full-DWORD Power Gloves still need live checks. Ordinary Dash/Run, crouch/sneak, and the HarryBlockAction/UnBlockAction bit mapping are separate unresolved gates.

Next action: use the accepted Add/Remove route to verify assignment, gameplay use, equipped-item removal, and persistence. During that same runtime pass, capture the visible idol count before and after one natural pickup and one Shaman purchase; do not call a guessed refresh function. Treat items reported owned without a slot as a separate item-switch progression check, then continue Stink Bomb research. The “receive stink stuff” script does not yet establish an item-add route. Do not call an interior dispatcher case block or write guessed inventory fields. See [A4 results](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md#2026-10-20-session-a4-stink-bombs-and-hyperpunch-live-trace), [idol HUD research](RUNTIME-IDOL-HUD-REFRESH.md), and [inventory research](RUNTIME-U06-INVENTORY.md).
**Acceptance:** every exposed action has a repeatable in-game effect, survives the intended launch/area lifecycle, and reports failure clearly when the build or player state is unsupported.

References: [Cheat launch](CHEAT-LAUNCH.md), [U08 cheat memory analysis](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md), and the U04 controls notes in tasks/todo.md.

### 🟡 4. Optional FPS counter

Keep the checkbox off by default pending full stability acceptance. The first runtime attempt crashed after hook installation; a later isolated candidate ran once without crashing and showed the top-left counter tracking 15 / 54 / 15 FPS across camera views. Verify it through pause and one area transition in the same enabled run. Do not conflate this overlay check with the separate view-dependent scene-FPS drop, which is paused at the user’s request.

**Acceptance:** enabling the counter does not crash or cause a noticeable performance drop, reports a plausible live rate, and remains optional/off by default.

Reference: [FPS overlay status](ROADMAP.md#live-fps-overlay-runtime-crash-disabled-by-default-2026-10-15).

## Gate for later work

Do not implement selected-character shadow replacement or resume the other deferred research tracks until the four closeout areas above are either accepted or have a clearly documented, user-approved limitation. The user separately authorized only a read-only shadow resource investigation and bounded identification trace; see [Player shadow resource and runtime trace](RUNTIME-SHADOW-TRACE.md).
