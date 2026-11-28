# PC enemy-kill counter follow-up — 2026-11-19

## What the last report tells us

The Nov. 18 run reported one enemy killed, but its saved observations contained no `EnemyDefeated` event. The current detector is a read-only entity snapshot every 500 ms. It only records an alive-to-dead flag change for a recognized enemy type when the same entity is present in two successful snapshots. The run result confirms a miss; it does not establish which failure mode caused it.

Possible causes already present in the implementation are: the enemy had already died before the first baseline sample, the entity disappeared between samples, a transient snapshot validation failure reset the baseline, or the enemy was outside the combat-vtable allowlist. The previous report does not let us choose among these causes.

## Stronger native event candidate

DaveUltra's Ghidra database labels `EIBeast_SetDead(EIBeast *this)` at `0x00418820`. Its 31-byte body sets the beast's dead byte at `this + 0x610` to 1 and clears `this + 0x3A4`. The exact 31 bytes were compared with both preserved PC module images:

- `artifacts/research/runtime-r00b-20261005/module.bin`
- `artifacts/workspace-archive/PersonalProjects-20261016/gizmo-camera-r02a/engine-display-capture-01/module.bin`

Both match the Ghidra instruction sequence byte-for-byte at the same address. The second image is tied by its manifest to the supported disposable PC executable. The user's retail and disposable game copies are documented as differing only in the PE large-address-aware flag, not game code. This is a narrowly cross-checked candidate, unlike unverified names from the rest of the Ghidra project.

`SetBeastDead()` in the PC script table is a separate VM-facing function and has decoded callers `set_iam_dead` and `puscaminion_dead`. The native `EIBeast_SetDead` is a promising lower-level event boundary because it runs at the terminal dead-state write, while the current sampler can miss brief transitions. It still does **not** prove that Harry caused the death: scripted cleanup can also mark beasts dead.

## Implemented observer path — source builds; game acceptance pending

The source now contains a passive native observer at the exact-byte-checked `EIBeast_SetDead` entry. It forwards to the preserved original method, records only an alive-to-dead transition for the 22 classified combat `EIBeast` types, and publishes entity ID, type RVA, level CRC, and a tick timestamp through a per-game shared event ring. It refuses to patch unless the image base and complete 31-byte method body match. Gizmo reads that ring and stores observations in the current run ledger. The existing 500 ms snapshot sampler also runs when the native channel is active, so it can recover deaths the hook missed; both sources share one run/level/visit/entity-lifetime ledger identity.

The native D3D9 proxy compiled successfully to a temporary diagnostic directory on 2026-11-20, exporting its normal D3D9 entry points. The `Gizmo86.Next` and Core C# projects also compiled successfully from an isolated temporary source copy with zero warnings and errors. These are source-build checks only: they do **not** prove the helper installs in the game or that the count increments correctly in gameplay. No release candidate was produced. The UI remains **Enemy defeats observed** because the hook can include environmental/scripted deaths and does not prove Harry caused them.

## Next actions

1. On the disposable game install, verify the helper log reports the exact signature match, then defeat one ordinary enemy and confirm exactly one event. Separately observe an environmental/scripted death and disappearance without death if available.
2. Keep player-caused kills distinct from all observed beast deaths unless an attacker/source field can be verified.
3. **Source implementation now exists; gameplay acceptance is still required.** A guarded native hook intercepts `EIBeast_Tick`, which gives the command a game-thread service point. It checks the exact `SetDying` bytes before installing, validates the current level and the linked entity-index snapshot, and invokes the game's `EIBeast_SetDying` on the 22 recognized combat classes only. Harry, friendly/ambient actors, shamans, explorers, script props, and enemies already dead/dying are excluded. The command aborts before any calls if the entity list is malformed or exceeds 512 live targets, and it expires after a three-second service window. Its confirmation warns that boss/progression scripts may be affected. The event counter still records only later terminal `SetDead` transitions, not the button press.

The event sampler remains at its existing cadence when falling back, so the new observer does not increase whole-world process reads. The updated native D3D9 helper compiled into a temporary output and reported the expected i386 exports; `Gizmo86.Next` and Core compiled from an isolated temporary copy with zero errors. NuGet emitted vulnerability-data warnings because its online service was unreachable. No game was launched and no live kill-counter or Kill All behavior is claimed as verified.

## Independent Kill All installation — source-only, 2026-11-20

Static review found that Kill All was installed only at the end of the enemy-death observer installer. A mismatch in the `SetDead` signature or failure to create the event channel therefore returned early before attempting the independent, separately guarded `EIBeast_Tick` / `SetDying` command hook. The proxy now requests both installers independently after the supported executable fingerprint check. Each feature keeps its own signature and shared-channel validation. This removes the accidental dependency; neither hook's live installation or behavior has been verified in game.

The Statistics row is now labelled **Combat-enemy deaths observed**. Until an attacker/source field is verified, this is intentionally a death counter rather than a player-kill claim: scripted/environment deaths may also reach `SetDead`.

## First-poll event-loss correction — source-only, 2026-11-20

Review of the failed one-kill report found a deterministic race in the reader: its first successful connection to the shared event ring set the cursor to the current event total and returned. Any kills buffered between the helper's installation and Gizmo's first poll were therefore discarded. The exact cause of the earlier missed kill cannot be proven from that report, but this path could lose it.

The reader now retains each native `GetTickCount()` value and consumes buffered ring records on first attachment, while filtering out events older than the current Gizmo run's monotonic start time. Tick comparison uses 32-bit modular subtraction. If a channel sequence restarts under the same PID, the reader resets its cursor and re-reads from the ring on the next pulse. This handles the attach race without counting earlier session kills. The bounded ring can still overwrite more than 128 events between reads, and the native observer still depends on its exact-build signature matching and being installed successfully.

This correction has not been compiled or verified in gameplay. The one-kill report remains an open acceptance issue; no claim is made that this was the only cause.

## Kill All response-channel hardening — source-only, 2026-11-20

Static review found two command-reporting hazards. The native helper wrote the completed sequence before the final status, allowing Gizmo to observe a completion marker with the previous `applying` status. It now publishes the result fields and status first, then writes the completion sequence last. Also, if a validated target became invalid after earlier enemies had already begun dying, the helper previously reported a generic refusal with zero affected. It now returns a distinct partial-result status and the count already accepted by Pitfall, with a message telling the user to inspect the scene before retrying. This is source-only; no build or gameplay check was run. The command still needs disposable-save acceptance.

The UI response now also distinguishes a successful command with zero accepted targets from one that started death sequences. This can occur when the read-only preflight sees recognized enemies but they are already dead or have begun dying before the game-thread command runs. A partial-result response with zero affected likewise reports that nothing was changed instead of claiming a zero-count sequence started. At that stage, no new `IsDying` memory offset had been added to the managed snapshot.

## Dying-state preflight — source-only, 2026-11-20

Static review found that the native Kill All guard already reads the entity's dying flag at `+0x6A4`, while Gizmo's read-only preflight snapshot only read the dead flag at `+0x610`. The snapshot now reads and validates both boolean bytes, and Kill All refuses the command when every recognized target is dead or already dying. If a target starts dying between preflight and the game-thread command, the native zero-affected response remains as a race-safe fallback. This reuses the offset already present in the independently guarded native command path; it is still source-only and needs gameplay acceptance.

## Snapshot fallback event identity — source-only, 2026-11-20

The lower-confidence snapshot fallback detected each observed alive-to-dead transition, but its original ledger ID was based only on level visit and entity ID. If Pitfall reuses an entity ID after a respawn or a second lifetime in the same visit, the later transition could be discarded as a duplicate. The initial fix added a per-run event sequence, but that could not deduplicate the fallback against a native event for the same death. The later hybrid implementation supersedes it: both paths now use a per-entity lifetime generation in the shared ledger ID, while the fallback sequence is retained only as diagnostic detail. The snapshot also treats the first observed `IsDying` or `IsDead` state as the transition, instead of waiting for the final dead flag; this is intended to reduce misses when the enemy leaves the entity list during its death sequence. These changes do not establish kill credit. Source-only; no build or gameplay check was run.

## Attacker-source follow-up — static lead, 2026-11-20

The preserved R00B PC module and DaveUltra's function/vtable exports reveal a better attribution candidate than polling the terminal death alone. `EIBeast_OnHit` at `0x00417F10` has an `EStorable *` source argument at stack offset `+0x0C`, followed by flags at `+0x10` and a direction pointer at `+0x14`. The base method does not read the source pointer; it records the flags and only the first two direction components in the beast. Thus the source reaches the hit boundary but is not retained for later death attribution.

The combat list's vtable slot 50 is the `OnHit` dispatch slot in the preserved module. Static inspection shows 7 of the 22 tracked classes point directly to the base method, 11 class-specific handlers call the base method, and 4 use an override that does not call the base in its examined entry body:

- Direct base handler: Crocodile, Electric Eel, Mega Monkey Child, Mega Monkey, Ninja Bush, Pit Monster, Pusca Minion.
- Override calls base: Bush Ninja, Evil Harry (Snow), Henchman, Howler Monkey, Penguin, Piranha, Porcupine, Pusca, Scorpion, Snow Scarab, Spinjas.
- Override without a direct base call: Evil Harry (Mega Monkey), Evil Harry, Plant Nox, Supai.

This is a static coverage lead, not proof that `source == Harry` for melee, projectiles, explosions, or scripted damage. The exported base signature is incomplete relative to the six stack words forwarded by a derived handler, so any interception must first preserve the full calling convention. Next, crosswalk each caller's source object and the four exceptional handlers, then correlate a verified Harry-originated hit with the same entity's later `SetDead` event. Until that is measured, retain **Combat-enemy deaths observed** and do not label the total as player kills. This pass made no runtime changes and ran no game/build checks.

## Supported-build hit-source evidence — source-only, 2026-11-20

The slot-50 crosswalk was compared directly against the supported disposable-build memory capture. All 22 combat vtables contain the expected slot-50 function pointer, and each of the 16 distinct handler bodies begins with bytes matching the preserved analysis image. All 22 handlers use the x86 callee-cleanup size `ret 0x18`, so the observer forwards six raw stack words unchanged. The source pointer is the second explicit stack word (the first is an additional unknown argument); the following word is the damage flags. The four special handlers stay covered through their own vtable entries rather than relying on the base `OnHit` method.

The native source now has a guarded vtable observer for those 22 exact slots. It first verifies every expected slot before changing any, patches the slots as a group with rollback on a protection failure, and forwards each call to that class's exact original handler. A bounded 512-entry in-process hit ring retains the enemy pointer, entity ID, level CRC, source-object vtable RVA, flags, whether the source pointer exactly matched the current player pointer at hit time, the engine's `EIPlayer` type-check result when safely available, and the hit tick. When the existing terminal `SetDead` hook records an enemy death, it attaches the newest matching hit from the same enemy lifetime within ten seconds. At this stage the shared channel was v3; the subsequent v4 revision documented below adds projectile-hit attribution details. The run ledger/CSV carries the diagnostic `details` value in both revisions.

The type check reuses the supported-build `IsInstanceOfType` helper at `0x006F38A0` with `g_typeInfo_EIPlayer` at `0x00910D30`. The helper's exact entry bytes and the type-info range are checked before enabling the diagnostic; the source object's vtable and `GetTypeInfo` entry are also range-checked before the call. This follows the type-check pattern used by the Evil Harry (Mega Monkey) handler. A reported `EIPlayer` source is stronger than raw pointer equality, but it still is not accepted as kill credit until the player attacks and unrelated/environmental deaths are compared in gameplay.

At that stage this intentionally did **not** award a player kill. A direct pointer match was evidence about the source object, not proof that all Harry-owned attacks use Harry as the `EStorable` source; an unrelated hit in the ten-second window may also precede an environmental or scripted death. Later review added the guarded engine `EIPlayer` and player-owned-projectile signals described below. The public count remains **Combat-enemy deaths observed** unless a retained lethal hit passes the required source and run-time gates. No build or gameplay check was run for that earlier change.

The exception handlers also show that source-aware logic exists in some classes: Evil Harry (Mega Monkey)'s handler (`0x00478DD0`) passes the source pointer to `FUN_0041CD20`, which reads a virtual value from that object and compares it with a constant at `0x00910D30`; Plant Nox (`0x005464D0`) reads the source argument in a state-specific path and forwards it to another helper. These checks appear class-specific and do not establish that either value identifies Harry. They do confirm that blanket reliance on the base method would miss behavior in those classes.

### Melee-hit source lead — static only, 2026-11-20

The preserved PC disassembly for `EIHarry_HandsCollideWith` (`0x004B9220`) performs the player's hand-to-instance collision test and then calls the target's vtable slot `+0xC8` (`OnHit`, slot 50) at `0x004B9534`. The second explicit `OnHit` argument is the saved `EIHarry *this` pointer. This establishes that the normal hand-collision path passes Harry as the enemy hit source in this analysis image. The source observer already records exact current-player pointer equality and, when its guarded type helper is available, whether the engine recognizes the source as `EIPlayer`.

This is stronger evidence for melee attribution than a generic nearby hit, but it does not prove every strike state uses this routine or that the hit caused a later death. The preserved module is not a fresh capture of the installed European build. Keep the count labeled as observed enemy deaths until the supported build confirms the source match and correlates one lethal melee hit with one terminal death.
### Projectile-owner attribution lead — static only, 2026-11-20

The Ghidra function index identifies PC `EIProjectile_Throw` at `0x00559640` with an `EICharacter *source` argument. Its disassembly copies the source argument at `[EBP+0x10]` into the projectile field at `+0x250`; this is the owner field used for sling/TNT attribution.

The R00B analysis-image disassembly also resolves the `EIProjectile_HitInstance` (`0x00559200`) call setup. It calls a helper that ends in plain `ret`, so the helper's two stack words remain in place. The subsequent virtual call is to target slot `+0xC8` (slot 50). Its second explicit stack word is the projectile `this` pointer, matching the tracked `OnHit` source argument identified from the handler ABI. This establishes that this projectile-hit path passes the projectile itself to `OnHit` as its source.

**Source-only diagnostic added, not yet built or accepted in game:** a guarded hook at `EIProjectile_Throw` checks the exact 12-byte prologue from the PC analysis image. After the original function returns, it records a projectile only when the source argument matches the active player and the projectile's `+0x250` owner field. At a later combat `OnHit`, Gizmo matches the source pointer and vtable to that bounded 128-entry throw ring, limited to ten seconds. The v4 event preserves the newest general hit details while separately flagging whether any verified player-fired projectile hit the same enemy within that ten-second evidence window; it does not assume the newest hit was the cause of death. The shared event channel was advanced from v3 to v4 to carry this diagnostic to the Statistics event details. A signature mismatch skips the hook; it does not change the game call.

This remains evidence, not kill credit. The installed hook and `+0x250` behavior still need confirmation in the supported retail executable, and the report currently matches a recent projectile hit to a terminal death of the same enemy lifetime without proving that the hit caused the death. Keep **Combat-enemy deaths observed** as the public statistic. The next accepted runtime trace should fire a sling/TNT projectile at a combat enemy, verify the source owner match, and compare the resulting enemy death; separately trace melee and environmental deaths.

## Hybrid death capture — source-only, 2026-11-20

Static review found that `RunWorkspace.StartEnemyDeathSample` returned immediately after reading the native event channel. That disabled the already-existing alive-to-dying snapshot fallback whenever the native hook had connected, even if a particular death never reached the observed `SetDead` entry. The two signals now run together: Gizmo continues the native ring read and starts a bounded snapshot scan at the existing 500 ms cadence.

Both sources now submit a shared ledger ID built from the run, level visit, enemy type/entity ID, and observed lifetime generation. A native death warms the snapshot baseline so the same event is not counted a second time. When the snapshot sees a death first, Gizmo keeps its generation and monotonic observation time in a short-lived pending list. A later native record is matched to the nearest same-level/type/entity fallback observation using the event's `GetTickCount()` timestamp, so it can still deduplicate even if the snapshot has already observed an intervening revival. Pending matches expire after ten seconds; records arriving later can still be ambiguous. Returning to an alive state advances the generation, and a repeated native `SetDead` transition for the same entity ID advances it when no fallback observation matches. Transient snapshot-read failures retain the last good baseline, while a working native channel keeps the statistic marked available.

This is source-only. No build, tests, or gameplay check were run. The change is intended to close the disabled-backup gap; verify one enemy death through both paths and a repeated entity lifetime in a requested run before claiming acceptance. The statistic remains **Combat-enemy deaths observed**, not player kills.

## Delayed native-event reconciliation — source-only, 2026-11-20

Static review found one remaining duplicate-count route: the snapshot could record `IsDying`, then observe an entity return to life (advancing its generation), before Gizmo consumed the matching buffered native `SetDead` event. The native event would then use the newer generation and appear to be a second death.

The snapshot path now retains a bounded-time correlation candidate containing the level/type/entity key, level visit, generation, and monotonic observation time. When a native event arrives, Gizmo converts the hook's `GetTickCount()` timestamp to the same monotonic timeline and pairs it with the nearest matching fallback candidate inside ten seconds. The native event then reuses the fallback's visit/generation, allowing the ledger to deduplicate that death even if the snapshot observed a revival in between. Candidates expire after ten seconds, with cleanup limited to once per second to keep the regular event pulse light. The first native-channel connection preserves any fallback candidates already collected in that run.

This narrows the race but does not resolve events delayed more than ten seconds, or prove Harry caused the death. Source-only; no build, tests, or gameplay check was run.

## Player-attributed kill counter — source-only, 2026-11-20

The Statistics page now has a separate **Player-attributed enemy kills** count alongside the broader combat-enemy-deaths count. It credits only native terminal-death events whose latest retained `OnHit` source, no more than ten seconds earlier, exactly matched the current player pointer or matched a tracked player-fired projectile. The engine's broader `EIPlayer` type check remains diagnostic only; a type classification alone is not enough to award a kill. Snapshot-only fallback events remain deaths observed and are never upgraded to player kills without exact source evidence. The new event has a stable run/level-visit/type/entity/lifetime identity and is included in the existing run ledger and CSV export.

The native observer previously OR-ed the projectile-owner marker across every hit in the ten-second window. That could let an older player projectile mark a later hit from another source as player-fired. It now records projectile ownership from the newest matching hit only, aligning the diagnostic with the source used for credit. Melee pointer/type checks are also derived from that newest hit. The visible label deliberately says **Player-attributed** because exact pointer/projectile ownership is stronger than mere death observation but still needs gameplay confirmation against melee, sling, TNT, environmental deaths, and delayed death animations. The source rule excludes the generic `EIPlayer` type result: that proves an engine class, not which actor supplied the attack.

A second static review found that recording only player-fired throws could leave stale ownership if the game reused a projectile object for an enemy throw. The bounded ring now records each valid throw and its ownership result. A newer non-player or unverified throw at the same address and vtable replaces the old player-owned record, preventing that stale match. Missing owner data is treated as non-player. This is a source-only safeguard; the projectile hook and ownership field still need a supported-build runtime trace.

Source-only; no build, tests, or game session were run, and no existing confirmed feature was re-tested. Next runtime evidence should compare the new count against one player melee kill, one sling/TNT kill, and one environmental/scripted death; confirm CSV contains exactly one credited event where expected and zero for the control case.

## Lethal-hit correlation — source-only, 2026-11-20

Static disassembly of the preserved R00B PC image shows `EIBeast_OnHit` (`0x00417F10`) subtracting its damage argument from the common combat-health float at `EIBeast + 0x490`. The observer now samples that field immediately before and after each guarded slot-50 `OnHit` call. It marks the corresponding hit lethal only when the value moves from above zero to zero or below. At `EIBeast_SetDead`, the event reader prefers the newest retained lethal hit over later hits during the death animation. The player-kill count requires that lethal marker in addition to an exact current-player pointer match or a tracked player-owned projectile; the generic `EIPlayer` type check remains diagnostic only.

The native/managed event channel advanced from v4 through v5 to v7. Version 7 appends the exact 32-bit hit tick and a separate flag indicating that the exact `OnHit` call synchronously entered the enemy's terminal `SetDead` transition; records are now 56 bytes. A thread-local linked context preserves nested and reentrant hits and only marks a matching entity. This closes the known event-ordering gap without inferring causation from a recent hit: the terminal `SetDead` hook can identify the in-flight hit even when its `OnHit` override has not returned yet. It keeps that fact distinct from a measured `+0x490` health crossing. The player-attributed counter accepts either terminal evidence only when the source pointer matches the live player or the projectile is tied to a tracked player-owned throw, and it still requires the hit tick to fall within the current observation run. Special enemies without a retained hit, script-driven deaths, non-health paths, hits older than the ten-second evidence window, and source patterns not tied to the current player can still remain uncredited. Keep **Combat-enemy deaths observed** as the broad counter and treat **Player-attributed enemy kills** as experimental until supported-build gameplay confirms melee, projectile, and control cases.

This changes only source. No compilation, tests, build, or gameplay run was requested or performed. The next diagnostic report should distinguish (1) ordinary melee lethal hit, (2) lethal sling/TNT hit, (3) non-player/environmental death, and (4) death without a retained hit. A zero player-kill count in the latter two cases is expected; ordinary kills must still be checked for supported-type coverage.

## Synchronous death from inside OnHit — source-only, 2026-11-20

The preceding v6 path could miss a lethal subclass whose `OnHit` handler calls `SetDead` before returning: the `SetDead` observer published its record before the wrapper sampled post-hit health and marked the hit as lethal. The native observer now stores the active hit as a thread-local stack frame (entity plus hit sequence) while forwarding each guarded `OnHit` call. If `SetDead` runs on that same thread for that exact entity, it marks a distinct `causedDeath` signal before assembling the death record. Nested hits restore their parent context, and unrelated entities cannot inherit the marker. The v7 shared record carries this signal separately from `crossedHealthZero`; managed kill attribution accepts either signal only with the existing live-player or tracked-player-projectile proof and run-boundary check.

This remains a source-level causal correlation, not gameplay acceptance. It assumes the terminal `SetDead` transition is the correct engine death event and the per-thread context is installed on the actual `OnHit` thread; the hook fails closed if it cannot allocate TLS. It does not credit deaths occurring later from an unrelated script merely because a player hit happened recently. No build or test was run.

## Run-boundary guard — source-only, 2026-11-20

The terminal `SetDead` event can be reported after a new Gizmo observation run begins even if the lethal hit happened just before that run. The native event now preserves the exact tick of the retained hit, and player-kill credit applies the same signed 32-bit modular comparison directly to that tick. This prevents an old hit followed by a delayed death callback from leaking into the new run's kill total and avoids reconstructing the hit time from a separately sampled age. Sessions are limited to the normal GetTickCount modular-comparison window; restored sessions begin native-event attribution at reattachment because a monotonic tick origin cannot be restored. Source-only; no build, tests, or gameplay check was run.

## Delayed death ledger fix

The reconciliation code selected the generation from the matching snapshot, but the broad death counter looked up the entity's current generation again when writing the ledger entry. If the enemy had already revived, that could count the same death twice under different IDs. Both ledger paths now use the selected generation. A delayed record updates the live snapshot baseline only when its level, visit, and generation match the current observation. This source change still needs gameplay verification.

## Sources

- User-provided DaveUltra PC Ghidra database, staged at `artifacts/research/ghidra/daveultra-ptle-pc/PTLE Ghidra PC.gzf`; bounded function and instruction exports under `artifacts/research/ghidra/daveultra-ptle-pc/analysis/`.
- `docs/RUNTIME-GAMEPLAY-STATISTICS.md` — script-caller evidence, current enemy sampler and event semantics.
- `src/Gizmo86.Desktop/PcLaunchCheatService.EnemyStats.cs` — supported combat-type list and validated entity snapshot.
- `src/Gizmo86.Next/RunWorkspace.cs` — current 500 ms false-to-true sampler and event deduplication.

Source credit: DaveUltra for the supplied Ghidra database and function labels.

## RC47 gameplay report and follow-up — 2026-11-20

The RC47 report recorded one Native death in **EIBeast deaths observed**, while **Player-attributed enemy kills** stayed at zero. It did not include the event's `Recent OnHit observed ...` evidence line, so the report alone cannot say whether attribution failed because the Native's override was not observed, the lethal hit had no exact player-source evidence, or the kill used another damage path.

The supported PC module dumps confirm `EINative` uses its own slot-50 handler at `0x00525D90` (`EINative_OnHit`). The 210-byte body was byte-identical in the two preserved module captures (SHA-256 `7a223a86f2fd25ee4dad12b0019e7666a7f2920232a7261dc38792713ebb1190`); its disassembly forwards all six stack arguments to `EIBeast_OnHit` (`0x00417F10`) and returns with `ret 0x18`. The guarded source observer now includes that exact vtable slot/target pair at vtable `0x0088AFE8`. Player credit still requires a measured lethal hit and either an exact current-player pointer match or a tracked player-owned projectile. The broader `EIPlayer` class check remains diagnostic only, because it does not by itself establish that Harry caused the attack.

The RC47 Kill All log showed eight eligible live enemies with `dying=1` but unchanged `health=1.000`; enemies stayed alive in the scene. That report proves the older `EIBeast_SetDying`-only command was ineffective. A health-zero proposal was recorded at the time, but it was later replaced by the November 23 implementation that follows Gizmod's PC command: call the byte-verified `EIBeast_SetDead`, confirm the dead flag, then clear the visibility flag. The current implementation does not write combat health. A one-use live check is still required to confirm visible defeat and respawn after revisiting.

The graphics page now renders each option name as a separate normal-color label beside its checkbox, avoiding Windows' dark disabled-checkbox text. The option still follows the checkbox's enabled/disabled state and click behavior.

The Windows RC48 package was published at `artifacts/releases/Gizmo86-v1.0.2-rc.48-win-x64/Desktop/Gizmo86.exe`. The focused follow-up checklist is `docs/ui/release-candidate-1.0.2-rc.48-checklist.html`. RC47's release folder was removed after RC48 was confirmed present, following the user's earlier request to delete superseded candidates. Build/package creation succeeded; no gameplay run has validated the player-kill or revised Kill All behavior yet.

## Current attribution review — 2026-11-23

The managed counter now accepts one of three source signals for the exact retained lethal hit: (1) the source pointer matches the current player pointer, (2) the archived PC engine's verified type checker classifies the source as `EIPlayer`, or (3) the source matches a projectile recorded as thrown by the current player. All three still require either the hit itself to cross combat health through zero or that exact `OnHit` call to synchronously enter the enemy's terminal `SetDead` transition. The hit timestamp must also fall within the active observation run. The event log records each signal and gate for every observed enemy death. The recognized combat set contains 23 guarded vtables, including `EINative` added on 2026-11-24; that class identification alone does not prove player attribution.

The local session event log records one Native kill at 2026-11-23 16:04 +01:00 with a recent lethal hit, exact current-player pointer match, a positive engine `EIPlayer` classification, and a hit timestamp inside the run. This supports one live Native attribution case; it does not establish all enemy classes or damage routes.

The `EIPlayer` signal is broader than exact actor identity: by itself it does not prove the source is the currently controlled Harry rather than another `EIPlayer` instance. The event log now contains one Native kill with a retained lethal hit, exact current-player pointer match, positive engine `EIPlayer` classification, and an in-run hit timestamp. That is one useful live case, not broad acceptance across melee, projectile, other enemy classes, or other `EIPlayer` instances. The zero-count RC47 report did not include the needed evidence line, so it cannot validate or reject the updated rule. The broad `EIBeast deaths observed` counter remains available independently.

On 2026-11-23 the combined desktop source compiled with zero warnings/errors, and the 32-bit native helper compiled with its expected i386 architecture and Direct3D exports. This is compile evidence only; no gameplay run or candidate package is claimed here. The next relevant run should capture one ordinary melee kill and one environmental/scripted enemy death, checking the event gates and ensuring only Harry's kill is credited. Player-projectile coverage can be recorded separately when convenient.

## Native mapping and Kill All follow-up — source-only, 2026-11-24

The verified `EINative` vtable and slot-50 handler were already present in the guarded hit-observer table, but its vtable was missing from the combat snapshot name map and Kill All's eligible-class predicate. The map now labels RVA `0x0048AFE8` as `Native`, and Kill All recognizes the class. Its desktop result text now matches the actual SetDead and visibility writes, and partial-result accounting includes any target whose terminal dead flag was confirmed. These 2026-11-24 changes have not been built or tested in game. Whether every Native instance is hostile, and whether Kill All targets respawn normally, remain unverified.
