# Gizmo86 goal progress report — 2026-11-20

## Scope and status

The active goal is to finish the PC game-control and research work in a safe order: establish useful controls and reliable kill tracking, complete the offline map data, compare timer accuracy with the PC autosplitter, then work through the remaining debug, cheat, randomizer, and product-readiness tasks. The goal is **still active**.

This report distinguishes source/research progress from a dependable release. Several items below are implemented in source but still need a future build or a gameplay session. No release candidate or gameplay run was produced for this progress-report task.

## Progress recorded so far

### Kill and combat statistics

- The broad **Combat-enemy deaths observed** statistic has two evidence paths: a guarded native terminal-death observation and a slower entity-state fallback. Shared lifetime/run identities and reconciliation prevent the same death from being counted twice in the ordinary observed cases.
- A separate **Player-attributed enemy kills** counter is source-implemented. It requires a lethal hit from the current player or a tracked player-fired projectile, and supports the exact `OnHit` call synchronously entering `SetDead`. The event channel is now version 7 and carries the hit tick and terminal-transition evidence.
- The latest requested refinement separates broad deaths from kills instead of treating every enemy disappearance as Harry's kill. Special/script deaths and unusual damage paths can still be missed or remain unattributed.
- **Kill All Enemies** is source-implemented as a separate guarded command. It targets a bounded set of recognized combat enemies through the game-thread service hook, excludes dead/dying and noncombat actors, and reports partial application distinctly. Its safety and behavior have not been verified in gameplay.
- The user's earlier run reported that one enemy kill did not increment the counter. The subsequent correlation and channel changes are intended to address gaps, but that result is not yet accepted.

Details: [PC kill-counter research](PC-KILL-COUNTER-RESEARCH-2026-11-19.md), [runtime statistics](RUNTIME-GAMEPLAY-STATISTICS.md).

### Local map and level data

- The Local map reads authored PC placement records and renders idol, explorer, shaman, and effector/exit-candidate markers with coordinates. Harry's live marker remains separate. Recorded world links, zoom/pan, and the height cut-off are also documented.
- The standard placement reader recognizes 81 of 90 level streams. Seventy have at least one supported pin type; eleven decode but contain no currently supported pin type. Nine `0-*` developer/test scenes use a different, still-undecoded layout. The corpus contains 195 start records, 90 treasure-class records, 21 explorer records, 44 shaman records, and 1,548 effectors; these are data-record totals, not unique collectible totals.
- Static route candidates and 133 `LoadLevel` call candidates have been indexed; 110 load arguments were resolved by the static stack walk. Destinations and entrance identity remain candidate evidence until naturally captured/verified. The nine alternate scene files are not being mislabeled as empty.
- Physical gold-idol pickup positions, complete destination/entrance identities, and the alternate scene transforms remain open. No markers are invented from model assets alone.

Details: [Local-map object locations](LOCAL-MAP-OBJECT-LOCATIONS.md), [PC entrance/exit atlas](PC-ENTRANCE-EXIT-ATLAS.md), [level switching research](PC-SWITCH-LEVEL.md).

### Developer and debug controls

- Static evidence identifies PC action descriptors `DEBUG_MENU` (`0x17`) and `DEBUG_PHYSICS` (`0x18`) in a preserved module capture. The descriptors are registered, but their physical binding, consumer, and visible retail-PC menu path are not established.
- DaveUltra's GZF is now openable with the bundled Ghidra/JDK in an isolated work area. A bounded export covers generic UI/input and animation-event candidates. Its executable differs from the supported European PC build, so its addresses are research leads rather than patch points.
- A read-only export of the installed PC `ui` QuickData found the text `INV DEBUG` adjacent to ordinary menu labels. No decoded menu definition or runtime handler connects it to `DEBUG_MENU`; it may be a leftover string. No guessed PC hotkey or toggle was added.
- PC infinite-jump, effector debug drawing, UFO/free camera, and depth-complexity work have different readiness. Infinite jump remains experimental; effector drawing already has a guarded Gizmo setting; a built-in UFO camera exists in preserved static evidence but has no confirmed selection path; depth complexity needs a genuine geometry replay/overdraw approach rather than an unsafe state-only toggle.

Details: [Developer/debug research](DEVELOPER-DEBUG-RESEARCH.md), [in-game debug rendering](IN-GAME-DEBUG-RENDERING.md), [free-camera research](SCRIPT-CONTROL-AND-FREE-CAMERA-RESEARCH.md).

### PogoStilt investigation

- PC assets include the item/model keys, Harry and stick rigs, low/high idle and forward animation pairs, Release/Falling candidates, phase scripts, and named sound resources. The `m05_getpogo` script demonstrates a grant path in data, but does not prove normal retail reachability; the native inventory descriptor is absent.
- The authored rider clips contain repeated `up → almost-down → down` event timing, with separate low/high cadence. The PC sound index identifies nine Pogo samples and five cue resources. Which phase plays which cue and how to dispatch the authored events through the game remain unresolved.
- A playable prototype has had prior in-game evidence for mount/dismount and timed bounce behavior. User feedback identified alignment, camera behavior, state cancellation, jump-height/timing, lava immunity, and inventory integration as issues/refinements. Matching animation pairs are documented, including the 19-channel PogoStick rig; 22-channel variants still lack a confirmed compatible rig.
- No current source or asset claim is treated as proof that every original Pogo state, sound, reward path, save behavior, or collision interaction is restored.

Details: [PogoStilt research](PC-POGOSTILT-RESEARCH.md).

### Speedrun timing and autosplitter comparison

- The PC LiveSplit script was reviewed for its loading flag, zone reads, start/split rules, load removal, and documented edge cases.
- Gizmo's timer uses a high-resolution `Stopwatch`; the separately displayed frame total counts successful rendered `Present` calls, not simulation frames. Source now includes a fingerprint-gated read-only loading/zone sampler and loading pause, plus boundary accounting intended to avoid dropping the last timer interval.
- The autosplitter-derived addresses are not yet live-verified on the user's European executable. The latest sampler/boundary changes are source-only, and no paired route or drift comparison against LiveSplit has been recorded. It is not yet established that Gizmo is more accurate.

Details: [PC autosplitter comparison](PC-AUTOSPLITTER-COMPARISON-2026-11-20.md), [timer feasibility](RUNTIME-TIMER-FEASIBILITY.md).

## Remaining work in the goal's order

1. Finish static and source review of the current debug-menu/UI candidates; only expose controls with a verified PC handler and safe activation path.
2. Continue the map-schema work on the nine alternate `0-*` levels, physical gold-idol placements, and entrance identity. Preserve explicit unknown states.
3. Review the current kill-observer and Kill All source together, then prepare one focused gameplay acceptance run when requested. Do not call the counters complete until one player melee kill, one player projectile kill, and one environmental/scripted control case behave distinctly.
4. Move to the autosplitter timing comparison: verify the guarded flag/zone reads on the supported executable and collect matched Gizmo/LiveSplit runs before changing timer rules.
5. Finish remaining Pogo animation-event and sound dispatch research, then resolve the requested gameplay refinements against authored states instead of inventing clip behavior.
6. Continue the other product features (UFO camera, depth-complexity view, cheats, randomizer/input integration, and release readiness) only after their evidence and safety gates are met.

## Verification boundary

Research and source changes do not equal user acceptance. The newest kill-attribution, Kill All, autosplitter sampler, and boundary-accounting changes have not received a complete release build and gameplay run. This task performed read-only data inspection and documentation updates; it did not launch Pitfall, modify game data, create a release candidate, or repeat features the user previously confirmed working.
