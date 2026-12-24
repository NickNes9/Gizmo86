# Gameplay statistics feasibility
## Current implementation update — 2026-11-23

The older static audit below is historical. Gizmo now records sampled player-state entries for jumps, committed strike states, hit reactions, and transitions into the observed death-state family. These counters are estimates from polling, not verified totals. Current-health loss/restoration is also sampled and displayed as a delta. Enemy-kill credit remains gated on terminal/death evidence plus an exact player or tracked-projectile source; unrelated deaths do not increment player kills. Runtime/gameplay acceptance is still required for the new observations and kill path.

Research date: 2026-10-21. Requested counters are TNT thrown, sling shots
fired, enemies killed, punches, jumps, total deaths, crocodile deaths, and
falls into pitfalls. Future counters can use the same event model.

November 19 backlog note: defer **sling shots fired** and **TNT throws**.
Count them when Pitfall creates the player's projectile, with separate
events for sling ammo and TNT.

## Static script-index findings

The generated lookup covers the decoded script corpus and records script
function calls; it does not prove that a call is a unique gameplay event or
that the same script path runs for every outcome. Current candidate counts:

| Candidate | Decoded callers | What that supports |
| --- | ---: | --- |
| `LoadLevel` | 129 | Level transition observation; not a player statistic |
| `StartLevel` | 4 | Level start candidate |
| `GetCurLevel` | 13 | Script-level resource query; not a safe native callable |
| `SetBeastDead` overloads | 2 | Possible enemy death transition |
| `SetBeastDying` overloads | 2 | Possible pre-death transition; avoid counting both dying and dead |
| `BeastIsNotDeadOrDying` | 109 | State query, not an event |
| `HitHarry` overloads | 9 each | Damage/hit path candidate, not enough to classify death cause |
| `IsHarryJumping` | 1 | State query, not a completed-jump event |
| `KillHarry`, `CrocEatingHarry` | 0 | No decoded script callers found; absence does not exclude native callers |
| `IncHarryIdolCount` | 1 | Currency increment path; not a general statistics system |

These are lookup corpus caller counts, not runtime hit counts. In particular,
zero script callers for a function does not establish that the game never calls
it natively.

### Caller-name triage — 2026-10-22

The indexed callers narrow what these names mean, but still do not provide a counter hook:

- `HitHarry` appears in `c06_EF_WCrack` (`"Ptooie!"`), `s53-SupaiCapture`, four `b53-Fireground` scripts (`"Harry get out of here!"`), `a55_supaideath`, `m54-spike mines` (`"OW!"`), and `m05_GasDamage`. These are damage/hazard paths, so this function is unsuitable as a punch or kill counter and may count multiple hazard hits.
- `IsHarryJumping` appears only in `butterfly_chase_loop`, alongside a chase/dialogue check. It is a state query, not evidence of a completed-jump event.
- `SetBeastDead` is called by generic `set_iam_dead` and `puscaminion_dead`. The latter is creature-specific. `SetBeastDying` appears in `set_iam_dying` and `set_iam_dying_with_particles`; these are generic helper scripts. A global enemy counter would need an exactly-once terminal-state hook and a way to exclude Harry, scripted despawns, and duplicate death paths.
- No decoded script calls `KillHarry` or `CrocEatingHarry`; native call sites or alternate death handling remain possible.

The lookup confirms that the next reliable step is native/runtime event tracing, not wiring UI counters to similarly named script functions. This caller-name inspection used the generated 2026-10-20 lookup and was static only.

### Player-state and projectile query audit — 2026-10-22

The engine-function catalog exposes more state queries than the script-call
index uses. These names are useful candidates for a future read-only transition
observer, but they are VM functions, not established Gizmo memory addresses or
native calls. Their presence alone is not enough to wire a counter.

| Requested counter | Static candidate | What the source supports | Safe next step |
| --- | --- | --- | --- |
| Jumps | `IsHarryJumping()` | State predicate; its sole decoded caller is `butterfly_chase_loop`, where it gates chase behavior. | Find a stable PC state value and count only a false-to-true takeoff transition in a live trace. |
| Punches | `IsHarryStriking()`, `IsHarryRisingStrike()`, `IsHarryJumpStrike()`, `IsHarryCrouchStrike()`, `IsHarryHeroicStrike()` | Action/state predicates exist. Only `IsHarryStriking()` has a decoded caller (`butterfly_chase_loop`); none is a proven hit or committed punch event. | Trace action entry and completion; decide whether the statistic means attempts, completed strikes, or landed hits. |
| TNT thrown / sling shots | `IsHarrySlinging()`; `ProjGenGetLastShotPos/Dir()` | Slinging is a state predicate with no decoded script caller. The last-shot getters are only called from `c02-eye_shoot`, so that evidence is not player-specific. No generic player throw/fire event was found in this script index. | Identify player projectile creation in a runtime trace and distinguish TNT from sling by accepted inventory/action and spawned projectile. |
| Enemy kills | `SetBeastDead()` / `SetBeastDying()` | The former is called by `set_iam_dead` and `puscaminion_dead`; the latter by generic dying helpers. `DamageBeast()` callers are damage paths, not proof of a kill. | Trace a representative enemy through one terminal transition and verify exactly-once behavior, including scripted despawns. |
| Total deaths | `IsHarryDying()`, `KillHarry()` | `IsHarryDying()` has two decoded callers (`b04-harry caught`, `m05_GasDamage`); `KillHarry()` has none in the decoded corpus. Neither establishes a universal death event. | Observe a complete life transition and reset/respawn behavior in a disposable run. |
| Crocodile deaths | `CrocEatingHarry()` | Function exists in the catalog but has no decoded script caller. Its name suggests a cause-specific state query, not a generic event. | Compare state across a known croc death and an unrelated death; require a unique transition before classifying cause. |
| Pitfall falls | No pitfall-specific death function found in the searched catalog | General falling/death queries do not identify a pitfall cause. `IsHarryFalling()` is a state query with no decoded callers. | Trace a known pitfall death and compare it with croc and hazard deaths; do not infer cause from coordinates alone. |

This audit strengthens the static candidate list but does not establish a
counter implementation. It also confirms that script caller counts are a
poor proxy for runtime availability: several relevant functions exist in the
engine catalog while having zero script callers. Counter work remains blocked
on a bounded PC runtime trace that can distinguish state transitions from
completed events.

## Recommended event semantics

- Count completed actions, not pressed keys: a TNT throw after the game accepts
  the throw, a sling projectile after spawn, a punch after its action commits,
  and a jump after takeoff.
- Count enemy kills once at the terminal alive/dying/dead transition. Repeated
  polling of a dead flag must not create repeated kills.
- Count total death once per life transition, then classify croc/pitfall only
  when a reliable cause signal is found. Do not infer a cause from the last
  nearby actor or the player’s position alone.
- Keep a stable event identifier and level/resource context so duplicate hook
  observations can be removed and future per-level summaries can be built.
- Define new-game reset, save/load persistence, and whether each run or profile
  owns counters before presenting them as speedrun statistics.

## Next safe investigation

Trace the native/script transition for one event at a time in a disposable run.
Start with jumps and enemy death because the source index has plausible state
names; capture bounded before/after observations and confirm a single event
increment. Then investigate projectiles, punches, and death causes. Do not
install hooks based solely on names or script caller counts.

## Sources and limits

- `artifacts/research/game-asset-lookup-20261020/asset-function-lookup.json`
  — generated decoded-script and engine-function lookup.
- Archived [DaveUltra/ptle](https://github.com/DaveUltra/ptle) PC mod source
  was inspected for a load-event lifecycle pattern; it did not reveal a
  verified generic enemy/death statistics hook.
- `src/Gizmo86.Core/Scripts/ScriptTables.json` — function names/signatures;
  provenance is documented in [script format notes](formats/scripts.md).
- Generated lookup 2026-10-20 — decoded script callers for `IsHarry*`,
  `SetBeastDead`, `SetBeastDying`, `DamageBeast`, and `ProjGenGetLastShot*`;
  exact archive fingerprint is recorded in the lookup JSON.
- `docs/USER-ACCEPTANCE-2026-10-21.md` — requested counter list and semantic
  constraints.
- Runtime event sources remain unverified. The aggregation model below is implemented but is not connected to live gameplay and has not been runtime tested.



## Combat and survival call-site audit — 2026-10-25

**Source:** Current Release schema-19 PC lookup, fingerprinted at SHA-256 `15DB1339ABF67B226EE98B506C464AC1A1A614EC636CE57C6A494A18FCCD16A9`, plus the Helco-derived VM function table whose provenance is recorded in [script format notes](formats/scripts.md). These are decoded references, not runtime execution traces.

| Candidate | Static evidence | What it means for a counter |
| --- | --- | --- |
| Enemy defeat | `SetBeastDead()` has two script callers: `set_iam_dead` and `puscaminion_dead`. The first is a one-instruction generic helper; the second changes visibility/alpha before marking the Pusca minion dead. `SetBeastDying()` similarly appears in two generic helpers. | A dead transition is a better candidate than counting damage or the earlier dying state, but the helper may also run for scripted despawns. A runtime observer must identify the object, count once, and distinguish defeat from cleanup/despawn. |
| Enemy damage / player hits | `DamageBeast(resource, vector)` appears in only `a03b-kill_plane_monkeys` and `a14_monkeytoattack2`; `DamageInstance(...)` has one caller, `0-evanplatform`. `SetHitPoints` appears only in `megamonkeychild_setup` and `scorpion1_setup`, which are setup scripts. | This does not expose a general player-caused hit or global enemy-health event in decoded scripts. Do not use these call counts as punches or kills. Need a live hit/miss comparison and an attacker/target link. |
| Damage to Harry | `HitHarry` overloads occur in 9 scripts, including `c06_EF_WCrack` (“Ptooie!”), `s53-SupaiCapture`, Fireground scripts, `m54-spike mines`, and `m05_GasDamage`. `HarryDamage` occurs in 8 scripts, including `danger_zone_done`, `c07_stomper death`, `s58-smash column`, and underwater/level scripts. | These are strong hazard-path leads, not universal incoming-damage events. A health decrease is more general, but needs filtering for level initialization, healing, and Gizmo edits. |
| Harry death | `KillHarry()` and `CrocEatingHarry()` are present in the function table but have zero decoded script callers. `IsHarryDying()` appears in two scripts (`b04-harry caught`, `m05_GasDamage`) as a state query. | A central death handler may be native rather than script-called. Find the runtime alive→dying/dead→respawn transition before counting. The lack of decoded callers does not mean the native functions are unused. |
| Health writes | `SetHarryCurHealth(int)` appears in 14 scripts; examples include level scripts `m01` and `b70`, `heal_harry_temp`, and `underwater_breath_deplete` / `underwater_breath_replenish`. `GetHarryCurHealth()` and `GetHarryMaxHealth()` each appear in 8 scripts. | The setter is not a damage event: it covers initialization, healing, breath depletion/replenishment, and transitions. The existing 100 ms runtime telemetry poll does not currently include health; health read/write is handled by the separate guarded resource service. |
| Player attack states and projectiles | `IsHarryStriking()` is a state query used in one decoded script; other strike-state queries have no decoded callers. `KillHarry`/projectile APIs likewise lack generic decoded player-action callers; the existing sling position/dir calls belong to `c02-eye_shoot`. | Count a committed attack only after action entry; count a landed hit only when target health changes and Harry is identified as the source. TNT and sling counters still need a player-owned projectile spawn trace. |

### Practical feasibility and next captures

- **Health lost/restored:** feasible as a first survival signal by adding a guarded current-health sample alongside existing runtime telemetry. Record signed deltas only; suppress baselines across level/process changes, max-health changes, and Gizmo edits. A 100 ms sample may merge multiple changes and cannot identify their cause. This would be a new implementation step, not current behavior.
- **Total deaths:** not safe to infer from any one static name yet. Trace one full death/respawn and look for an authoritative transition or a health-zero interval before selecting a source; deduplicate to one event per life.
- **Death cause:** keep crocodile and pitfall labels unresolved until each is compared with a different death source. `CrocEatingHarry()` is only a function-table lead; no pitfall-specific API was found in this audit.
- **Enemies defeated:** trace one normal defeat and one scripted despawn, recording target identity and whether `SetBeastDead` fires. Only the first should count as an enemy kill.
- **Strikes and hits:** record an air punch, a deliberate miss, and a landed hit. Define separate counters for committed strikes and landed hits; correlate the latter with the target's health/state change.
- **Projectiles:** trace one sling shot and one TNT throw with no other projectile-producing actors active; link projectile ownership to Harry before counting.

The next runtime session should start with the low-risk health-loss/heal distinction and a punch miss/hit comparison. Death-cause and projectile traces can follow in the same disposable save if the player is already near suitable hazards/items. No live trace, counter emitter, or code change is claimed by this static audit.
## Wider statistic coverage: current capability and source leads — 2026-10-25

### What is measurable now

| Signal | Current status | What it can tell us |
| --- | --- | --- |
| Run and level-visit time | Existing speedrun timer feature; user has reported the timers working. | Elapsed run time and separate visits/splits. This is the strongest speedrun statistic already available. |
| Current level and Harry XYZ | Existing runtime telemetry. | Level transitions and sampled position; position samples can support derived movement distance after filtering teleports, level loads, and knockback. |
| FPS / rendered frames | Existing FPS overlay and frame pacing work. | Frame-rate and run-quality context; not an in-game achievement counter. |
| Health, idol balance, inventory | Existing memory/telemetry controls. | Current values and changes. `IdolBalanceChangeTracker` saves net balance deltas, but cannot distinguish a pickup from spending or a Gizmo edit. |
| Event history and CSV | Run-scoped ledger, JSON persistence, and `stats export-events` exist. | Stable event observations can be summarized by run, level visit, subject, quantity, and optional game frame. Only sampled idol-balance deltas currently feed this path. |

### Broader counters worth pursuing

| Category | Candidate statistics | Source lead and confidence |
| --- | --- | --- |
| Movement and traversal | Jump takeoffs, time/airtime, distance, run/sneak/crouch time, climbing/hanging, swimming, falls | `GetHarryPos` appears in 54 decoded scripts, `HarryGetState` in 11, `GetHarrySpeed` in 1, and `IsHarrySneaking` in 2. These are script-call counts, not runtime hits; state values and event boundaries remain unresolved. `HarryEnterWater`/`HarryExitWater` exist in the function table but have no decoded script callers. Distance from sampled XYZ is derived telemetry and must exclude teleports/transitions. |
| Combat | Punch/strike attempts and landed hits by move, sling shots, TNT throws, enemy damage and defeats by type | Existing event candidates include strikes, projectiles, and enemy defeats. `SetBeastDead`/`SetBeastDying` are static transition leads; they can also cover scripted deaths/despawns and require exactly-once and player-causality checks. |
| Survival | Total deaths, cause-specific deaths, health lost/restored, damage source | Existing candidates include death, crocodile/pitfall cause, and health changes. A sampled health delta does not identify damage versus healing, initialization, or a Gizmo edit. |
| Inventory and abilities | Item pickups, removals, uses, item selection, heroic move unlocks/relocks | `HarryAddInventoryItem` has 13 decoded callers and `HarryRemoveInventoryItem` 5. `HarryAddHeroic` has 9 and `HarryRemoveHeroic` 5. These counts make move unlocks a promising next lead, but callers include level scripts and bulk resets; confirm the committed state change and classify the ability before counting. |
| Exploration and puzzle progress | Map discoveries, secrets, explorer/Shaman milestones, mechanism or door changes, boss checkpoints | `SetMapIconState` appears in 136 decoded scripts, `TriggerMapEvent` in 15, and `UseableSetState` in 20 (`UseableCheckState` in 5). This suggests useful progress signals, but the counts do not reveal which icons mean secrets or whether a state change represents player completion. `SetMiniBossCheckpoint` has 3 callers and only supports boss-checkpoint leads. |
| Collectibles and economy | Regular/golden idols, idol gains/spends, treasure, Shaman purchases/upgrades | The balance tracker already records net changes. Split causes only after a known pickup and known purchase are distinguishable from memory/runtime evidence; map-icon state may help identify collectible classes after its arguments are understood. |
| Run context | Level visits, splits, per-level personal best/latest, frames, FPS | Timers and level visits are the practical foundation; attach event timestamps, visit ordinal, and game-frame when a reliable frame signal exists. |


Explorer progression note: Avasam's [open, untested PR #66](https://github.com/DaveUltra/ptle/pull/66/changes/64030a6dd778a091d310afaf0f3bc82ae6d711f8) describes a state-specific `EIExplorer_ShouldTick` wrapper for an explorer softlock during idol collection. This may help identify a rescue/reward state boundary, but it is not a combat/survival counter and has no verified runtime event signal. Details and address/build limits are in [developer/debug research](DEVELOPER-DEBUG-RESEARCH.md).
### Suggested investigation order

1. **Heroic move unlocks:** trace one known unlock and one removal. Static callers for `HarryAddHeroic`/`HarryRemoveHeroic` make this a promising progression statistic; record only a confirmed state transition, not a call that re-applies an existing move.
2. **Map progress:** trace one known map icon reveal and one secret/collectible discovery. Resolve the `SetMapIconState` arguments and compare the saved map state before wiring a count.
3. **Puzzle/interactable completions:** observe a single `UseableSetState` transition and identify the object and state change. Ignore repeated `UseableCheckState` polling.
4. **Player actions and combat:** capture one jump, one committed strike, one projectile per weapon, one ordinary enemy defeat, and one scripted despawn. Confirm event ownership and exactly-once counting.
5. **Death causes and damage:** compare one normal hazard death, crocodile death, pitfall death, and respawn; keep unknown causes under `other` rather than guessing.
6. **Derived movement metrics:** derive distance/airtime only after verifying coordinate axes, sample cadence, level-reset handling, and filters for teleports/knockback.

All function names and caller counts above come from the current Release schema-19 lookup and PC VM function table. The exact lookup SHA-256 is `15DB1339ABF67B226EE98B506C464AC1A1A614EC636CE57C6A494A18FCCD16A9`. Caller counts describe decoded script references only; they are not execution counts and do not prove event semantics. No new counter has been connected or runtime-verified by this catalog update.
## Aggregation foundation — 2026-10-25

`src/Gizmo86.Core/Gameplay/GameplayEventLedger.cs` defines the committed-event categories and an in-memory accumulator. It rejects repeated observation IDs, retains UTC timestamps and optional game-frame values, and produces totals split by archive level ID and visit ordinal. Callers must provide a verified event ID and outcome; the ledger intentionally does not turn polled flags or script-function names into events.

### Persistent run file — 2026-10-25

`src/Gizmo86.Core/Gameplay/GameplayEventRunStore.cs` defines a versioned JSON file format around that ledger. Each file has a GUID run ID, UTC start/save timestamps, and the event observations (stable observation ID, event kind, archive level ID, visit ordinal, UTC observation time, and optional game frame). Event kinds serialize by name. Per-level totals remain derived from observations, so the file does not persist a second counter value that could drift out of sync. Save writes a same-directory temporary file and replaces the destination; load validates the schema, timestamps, recognized event kinds, non-default observation times, required observation array, all event fields, and duplicate IDs before returning the restored run and ledger.

This is a reusable persistence/data-model layer only: no file path or run lifecycle is connected to Gizmo, and no live event signal is verified. The next gate remains finding one reliable PC runtime transition, starting with jump takeoff or enemy defeat, then wiring its committed event into a run-scoped ledger.
### Flat CSV export — 2026-10-25

`src/Gizmo86.Core/Gameplay/GameplayEventCsvExporter.cs` converts saved runs to a flat, spreadsheet-friendly CSV: one row per committed observation, with run ID/start/save timestamps, stable observation ID, event kind, observation timestamp, archive level ID, level visit, optional game frame, subject, and quantity. Rows are ordered by event time and stable ID; timestamps use invariant UTC round-trip formatting; CSV fields are escaped when needed. The desktop now exposes this as Game → Statistics → Export event history CSV and combines persisted run files with unsaved in-memory observations. The only connected desktop source remains sampled idol-balance deltas; no combat or survival event source is runtime-verified.
## Candidate map expansion and event payloads — 2026-10-25

The machine-readable companion map is docs/data/gameplay-event-candidates.json. It records the requested counters plus useful additions for idol gains/spends, item acquisition/removal/use, health loss/restoration, and boss checkpoints. Every candidate is marked runtime-unverified and includes its static script/function evidence, caller names where available, a proposed event boundary, and the next trace needed. The source snapshot and SHA-256 are embedded in the JSON so future updates can be compared to the exact corpus.

A fresh caller census adds detail to the earlier audit: IncHarryIdolCount has one decoded caller, s58-treasure grab, making it a pickup/reward lead but not yet proof that every gain uses that path. HarryAddInventoryItem has 13 callers, including a03b-get_canteen and scripted/cinematic grants; HarryRemoveInventoryItem has 5 callers, including a02-level_exit and harry_remove_all. SetMiniBossCheckpoint has 3 callers in boss/cinematic contexts. GetCurrentInventoryItemType is called by 33 scripts but is a selection query, not a use event. HarryDamage has 8 callers and SetHarryCurHealth has 14, so neither name alone distinguishes damage, healing, initialization, or a Gizmo edit.

The event model now supports SubjectId and optional Quantity. SubjectId can carry an item/enemy/idol class or death cause; Quantity can carry an amount when the signal provides one. Counter summaries distinguish event counts from quantity totals and aggregate quantities by level visit and subject. For example, multiple idol pickups remain separate events while the quantity total reports idols gained in each visit. The CSV now includes subject_id and quantity columns. Current schema 4 reads schema versions 1 through 4; absent fields in older runs load as null. No event emitter has been connected, and no runtime signal is verified unless a later source update below says otherwise.

## Kill All command-result statistics — source update 2026-11-29

The native Kill All request channel already returns an exact confirmed affected count, including partial counts when the command safely stops early. Gizmo now records that value as `KillAllCommandCompleted` with `Quantity`, saves it with the run, and presents a dedicated Statistics row. This command-result summary is intentionally separate from player-attributed kills and the per-enemy `KillAllEnemyDefeated` observer events; it avoids depending on the UI being open or on every entity event reaching the reader before the command finishes. The run-file schema is now version 4 to include the new event kind. This is a source change only; no build or gameplay check was run.

The current `Gizmo86.Next` Statistics page displays the command-confirmed quantity separately, and its event CSV carries the command observation and quantity. These must not be added to per-enemy native death observations: the former is the action's confirmed affected count, while the latter is the number of individual events the reader observed. Reopening Gizmo restores enemy-death availability when the saved run contains only the command-result event. The legacy Avalonia summary uses a separate ledger and is not updated by this `Gizmo86.Next` command path. Source-only; no build or runtime check was run.

The machine-readable candidate map has a matching JSON Schema at `docs/schemas/gameplay-event-candidates.schema.json`. It requires every event definition to retain its counting rule, runtime status, source artifacts, evidence limits, and next trace. The schema describes the research contract only; every current candidate remains runtime-unverified and the event ledger still accepts only caller-verified committed observations.


### Current Release schema-18 lookup cross-check — 2026-10-25

The candidate-map caller counts and named callers were cross-checked against the Release schema-18 lookup generated from the installed PC archives at
[`schema-18 Release lookup`](../artifacts/research/game-asset-lookup-20261025-branch-target-crossrefs/asset-function-lookup.json)
(SHA-256 `D03B0E8DB22BFE51DA7D4D2EFB45C57A2A8FCA930A0EFBEB334C12C6A00C56B9`). All recorded caller counts and named examples were checked against this snapshot after normalizing archive name quotation/case. The candidate map fingerprints this exact snapshot. This refresh does not change any runtime status: every event signal is still unverified until a PC gameplay trace establishes the transition and exactly-once behavior.

The current map check compared 19 exact script-caller sets and 8 caller-count/example records against the snapshot; all matched. The 33-row script-context CSV was regenerated from this fingerprint, with zero named callers missing from the lookup and zero named caller rows lacking a matching call-text row. These checks validate static references only, not whether those calls mark the desired gameplay event.

### Current schema-19 lookup refresh — 2026-10-25

The installed PC archives have the same nine SHA-256 fingerprints as the previous lookup. The candidate map now fingerprints the canonical schema-19 snapshot at [`game-asset-lookup-20261025-script-resource-keys`](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json) (SHA-256 `15DB1339ABF67B226EE98B506C464AC1A1A614EC636CE57C6A494A18FCCD16A9`), and the 33-row script-wide context CSV was regenerated from that snapshot. This refresh keeps the static event evidence aligned with the current asset index; it does not discover or verify a runtime counter signal.

### Script-wide literal context report — 2026-10-25

The schema-18 script index attaches initial-stack `ESDString` values to scripts named in the static event-candidate map. [`gameplay-event-script-context.csv`](data/gameplay-event-script-context.csv) contains 33 evidence rows and records whether the named script exists, matching call text where present, and its script-wide string literals. These values are contextual clues only; the current disassembler does not resolve which initial-stack string is passed to each call. The generator verifies that the event map fingerprints the exact lookup SHA-256 before it writes the report: [`Export-GameplayEventScriptContext.ps1`](../scripts/research/Export-GameplayEventScriptContext.ps1). Runtime status for every event remains unverified.

### TNT throw candidate follow-up — 2026-10-25

A search across the complete decoded PC script export for the current schema-19 lookup found TNT ownership checks in a100_hint_tnt, a17-hint_tnt_on, and b03-tnt_hint. TNT-named world scripts also cover breakable-pillar state and fuse/explosion effects. None of these establishes that Harry committed a TNT throw. The script corpus contains no calls to ProjGenGetAmmoType/ProjGenSetAmmoType or explicit projectile-spawn APIs, so there is no script-level throw signal to wire into the counter. The candidate map records the ownership hints with this limit. Next evidence is a bounded gameplay trace that distinguishes player TNT creation from world and enemy effects; until then the counter remains unverified.

Evidence source: [schema-19 lookup and decoded script export](../artifacts/research/decoded-text-export-script-resource-keys-20261025/pc-scripts-and-shaders.txt), lookup SHA-256 15DB1339ABF67B226EE98B506C464AC1A1A614EC636CE57C6A494A18FCCD16A9; structured candidate record: [gameplay-event-candidates.json](data/gameplay-event-candidates.json).

### Sampled idol-balance groundwork — 2026-10-25

`Gizmo86.Core.Gameplay.IdolBalanceChangeTracker` converts balance samples into a signed `IdolBalanceChanged` observation. The desktop runtime telemetry path now feeds it only after a successful, fresh level sample. The first sample for a process session/level visit establishes a baseline; changing either context establishes a new baseline; identical samples produce no event; a changed sample records `increase` or `decrease` plus the absolute net delta as `Quantity`. Gizmo's read/set commands and failed telemetry samples reset the baseline. Each event is written through the existing schema-2 run store to `Settings/GameplayEvents/run-{GUID}.json`; the generic CSV exporter can export those observations.

This remains a sampled balance signal, not a verified pickup or purchase counter. Polling can merge multiple changes between reads, miss a transition that begins and ends between samples, and cannot distinguish a pickup from a Shaman purchase or another game-side balance change. Keep it separate from `IdolGained` and `IdolSpent` until a live trace confirms those causes and exactly-once behavior. If saving fails, the active run remains marked dirty; each fresh telemetry sample retries both the current run and any retained prior run, including after Pitfall changes process. If disk access stays unavailable until Gizmo exits, the observations still cannot survive the app shutdown. Evidence is implementation-level only; no game was launched for this change. Sources: [`PcRuntimeTelemetrySnapshot`](../src/Gizmo86.Desktop/PcLaunchCheatService.cs), [`GameSettingsViewModel` telemetry integration](../src/Gizmo86.Desktop/ViewModels/GameSettingsViewModel.cs), [`IdolBalanceChangeTracker`](../src/Gizmo86.Core/Gameplay/IdolBalanceChangeTracker.cs), and [`GameplayEventLedger`](../src/Gizmo86.Core/Gameplay/GameplayEventLedger.cs).

### Export observations across runs

The CLI can combine saved run files into one CSV without changing the source JSON:

```text
gizmo86 stats export-events <Settings/GameplayEvents> --out <new-file.csv>
```

It validates every `run-*.json` file before writing, stops without output if any file is invalid, and refuses to overwrite an existing destination. Rows retain each run ID and start/save time. This is an observation export, not a cause-resolved pickup, purchase, or general gameplay-statistics report; current desktop runtime data only supplies sampled idol-balance deltas. The grouped Release solution build compiled the CLI and desktop app successfully; it did not launch the game or verify live counter behavior.

### Desktop event-history export — 2026-11-07

Game → Statistics shows the count and scope of the current gameplay session's captured observations, aggregate sampled health points lost/restored, and observed idol-balance increases/decreases. The idol summary is neutral: it does not establish pickups or purchases. The page offers a CSV save dialog for all saved gameplay-event run files; the exporter validates saved files through the existing run store and overlays current in-memory observations, so a failed write does not silently omit active data. Combat, movement, death, and item-use counters remain unconnected. The CSV export still needs app-only confirmation, and the new summaries still need live-game acceptance.

### Current-run level-visit summary — 2026-11-13

Game → Statistics now groups the current event run's existing observations by level archive and visit number, resolving known PC level CRCs to human-readable names. Each row can show sampled idol-balance increases/decreases, sampled health points lost/restored, and possible health-zero clues. Re-entering the same level in the same run is a separate visit, using the visit number already assigned by telemetry.

### Gizmo.Next live event integration — 2026-11-24

The active `Gizmo.Next` Statistics page now connects the existing `IdolBalanceChangeTracker` to
its session ledger. It records an `IdolBalanceChanged` event with `increase` or `decrease` and the
sampled absolute delta, then displays the two quantity totals and exports them through the same
session CSV. The event source is deliberately unknown: it is not labeled as an idol pickup or a
Shaman purchase. Captures occur only when the helper reports `IsLoading == false`; baselines reset
on process, level, load, and Gizmo-cheat boundaries. This is source-level integration only; it has
not been accepted in a new build or verified in gameplay. See [PC pickup and Shaman event research](PC-PICKUP-SHAMAN-EVENT-RESEARCH-2026-11-24.md) for the remaining attribution evidence.

When a saved session is restored, the health, idol-balance, and player-state trackers now resume after the greatest saved sequence number for their event-ID prefix, and the next observed level visit continues after the greatest saved visit. This avoids collisions where new sampled or entity-death observations after reopening Gizmo would reuse an old ID and be rejected by the ledger.

This is a presentation of existing samples; it adds no new memory reads or event inference. Idol changes remain balance deltas rather than confirmed pickups/spending, health deltas remain sampled point changes, and zero-health remains a possible clue rather than a confirmed death. Only the current run is shown in this breakdown; saved-run export remains available separately. The sequence-resume change is source-only and has not been built or visually accepted.

### Canonical death cause observations — 2026-10-25

The event ledger now treats one death as one HarryDeath observation. Its subjectId carries a verified cause such as crocodile or pitfall, so total deaths and cause-specific totals derive from the same observation. The old CrocodileDeath and PitfallDeath enum names remain readable for schema-2 saved runs and callers; GameplayEventLedger.TryRecord normalizes them into HarryDeath with the matching cause, and counter summaries omit those legacy aliases. This also means CSV export of a legacy run reports the canonical kind/cause after loading. It does not make either cause signal runtime-verified: the game trace must still prove that cause before emitting the observation.

The candidate map now declares the normalization for both cause aliases and has a JSON Schema at [gameplay-event-candidates.schema.json](schemas/gameplay-event-candidates.schema.json). Its script/function references retain the schema-19 lookup fingerprint. No runtime source or death transition was added by this change.

## G86-106 / G86-107 offline event-signal gate — 2026-11-06

This pass reviewed the existing event ledger, schema-2 run store, CSV exporter, schema-19 candidate map, and the static/runtime findings above. The ledger can retain caller-verified committed observations and deduplicate stable observation IDs; it does not discover events. The only current desktop emitter is sampled idol-balance deltas, which are intentionally not labeled as pickups or purchases. No requested movement, combat, death, or projectile counter is connected.

The existing static names narrow capture targets but do not establish executable event signals. Before wiring an emitter, a read-only PC trace must identify the live object and one transition boundary for each requested counter:

| Counter | Minimum discriminating live capture | False positive to rule out |
| --- | --- | --- |
| Jump | Same Harry object before, during, and after a deliberate ground jump; identify the accepted takeoff transition and whether a second/double jump creates another transition. | Repeated airborne-state samples, falling from a ledge, scripted movement, or jump animation without a committed takeoff. `IsHarryJumping` alone is only a predicate. |
| Punch / strike | Same Harry action across one deliberate strike that misses and one that lands; capture action entry once and correlate any target health/state change separately. | Held strike state, animation loops, blocked attacks, and counting both action entry and impact as two punches. Keep committed strikes and landed hits as separate meanings if both are later requested. |
| Enemy defeat | Target identity/class through one ordinary Harry-caused defeat and one scripted despawn; capture the terminal transition and its owning caller once. | `SetBeastDying` plus `SetBeastDead` double count, repeated dead-state polling, non-player deaths, and cinematic cleanup. Static `SetBeastDead` callers are not sufficient. |
| Death and cause | One complete Harry life transition through death and respawn for an ordinary hazard, crocodile, and pitfall; capture the common death boundary and any cause-specific state that differs only for the matching cause. | Health reaching zero without a death, duplicate dying/dead/respawn callbacks, or assigning cause from nearby entities/position. Unmatched causes remain `other`. |
| Sling / TNT | One accepted Harry sling shot and one accepted Harry TNT throw; correlate Harry ownership, spawned projectile identity/type, and action/ammo acceptance at creation. | Sling animation alone, ammo selection, scripted/enemy projectiles, world TNT/fuse effects, and unrelated projectile spawns. |

Use a bounded trace on the exact supported PC executable and preserve the run context (process, level visit, actor/projectile identity, timestamp, and game frame if a verified frame source exists). For each signal, record a neutral baseline, the single action, and its completion; repeat only the miss/despawn/control case needed to test the false-positive boundary. Do not call VM table entries from Gizmo or infer a native address from the saved module image. Static caller lists remain leads; runtime status stays `unverified` until the trace shows the same transition is observed once and only for the intended outcome.

**Exact live evidence still needed:** an actor-owned takeoff/action transition for jump and strike; an owner-linked projectile creation transition for sling/TNT; a target-owned terminal transition attributable to Harry for enemy defeats; and one deduplicated Harry death/respawn transition with cause-specific evidence for crocodile/pitfall. The trace must also show that repeated samples do not emit duplicates. No game was launched and no runtime event signal was newly established in this offline pass.

### Sampled health-point changes — 2026-11-07

The desktop runtime now adds a guarded read-only health snapshot to successful telemetry samples. `PcLiveResourceAmountService.ReadHealthSnapshot` verifies the known health-object pointer, expected vtable, current/max ranges, and that the global pointer stayed stable during the read. It reads only the already documented current/max fields and does not write to game memory.

`Gizmo86.Core.Gameplay.HealthChangeTracker` compares current health only within the same Gizmo run, level visit, and maximum-health value. The first sample is a baseline. A level/process transition, unreadable sample, changed maximum, or Gizmo live-resource edit resets that baseline. Later current-health changes create `HealthLost` or `HealthRestored` observations whose quantity is the absolute sampled point delta. The existing event-run JSON and CSV paths store these observations, and Game → Statistics shows aggregate sampled points lost/restored.

This signal does not establish why health changed. Damage, a canteen, scripted changes, and other game-side effects can produce indistinguishable sampled deltas; multiple changes between 100 ms samples may be merged or missed. It does not count deaths, identify causes, or fix the separate maximum-health HUD redraw/position issue. Runtime acceptance is still pending a controlled hit and recovery check in the next game run. No automated tests or live game were run for this source change.

### Sampled health-zero transitions — 2026-11-13

The desktop statistics page now records a separate `HealthReachedZero` observation when two valid telemetry samples in the same run, level visit, and maximum-health context show a transition from positive health to zero. The first sample is a baseline. Process or level changes, an unreadable sample, a max-health change, and Gizmo resource edits reset the baseline. Repeated zero-health samples do not create duplicate observations; a new observation requires health to become positive and later reach zero again.

Game → Statistics labels this as an **observed health-zero transition**, not a confirmed death count or cause. A direct health edit to zero can produce the same signal, and a zero interval shorter than the approximately 100 ms telemetry cadence can be missed. This is a low-confidence survival clue that can guide a later controlled runtime capture; it does not replace the unverified death/respawn event boundary. The existing run JSON and CSV serialize the new event kind through the ledger. No native game call, memory write, or new runtime hook was added.

### Archived player/actor header audit — 2026-11-13

I reviewed the preserved DaveUltra PC headers for `EIHarry`, `EIBeast`, `EIGameInstance`, and `EInstance`. `EIHarry` declares `m_idolsCollected`, six learned-move values, and `m_powerGloves`; these are current player state, not historical event totals. `EIBeast` declares current/next state indices and transition data, which may help a future target-state trace but do not say whether Harry caused a defeat. `EInstance` has an engine frame counter, but the header does not define it as a gameplay statistic. The inspected headers declare no kill, punch, jump, death, croc-death, pitfall-death, sling-shot, or TNT-throw totals.

This narrows the offline memory route: those requested totals still need event-transition observation or additional source discovery; the named state fields cannot be surfaced as totals. The audit is limited to these four archived headers and is not proof that no counters exist elsewhere in the executable or uninspected source. Source credit: DaveUltra and contributors to [DaveUltra/ptle](https://github.com/DaveUltra/ptle); local archived files are under `local research archive (not included)` (`EIHarry.h`, `EIBeast.h`, `EIGameInstance.h`, `EInstance.h`). No executable memory was read or changed, and no game runtime was used.

### Archived mod-loader event-hook audit — 2026-11-13

I also traced the archived PC mod-loader hook installation and payloads in DaveUltra/ptle (`Mods/PTLE_Mods/src/ModLoader/dllmain.cpp` and `shared/gizmod/event/`). This shows several concrete event points that a future Gizmo statistics bridge could investigate, while keeping the archived mod's executable addresses separate from Gizmo's supported build:

| Event point in archived mod | Evidence and likely use | Remaining limitation |
| --- | --- | --- |
| Idol pickup | The hook at `0x598004` reads the picked idol's amount and emits a `CollectIdolEvent`; this can distinguish a +1 pickup from a +5 explorer/golden idol. | The fixed address belongs to the archived mod's target executable and is not approved for direct use in Gizmo. |
| Item acquisition | Hooks at `0x4E9E51` and `0x598036` emit `CollectItemEvent` for script grants and idol pickup paths. | Acquisition is distinct from item use; duplicate-path behavior would need checking before aggregation. |
| Breakable object | A hook at `0x4EDD91` emits `BreakableBreakEvent` with the breakable instance. | Counts broken objects, not enemies defeated; classify only after deduplication and identity checks. |
| Projectile shot | Eleven call sites route through a hook that exposes projectile, source instance, position, and direction. | This is a candidate for sling/TNT counts only after classifying projectile type, proving Harry ownership, and confirming the call means a committed shot rather than an attempt. |
| Beast state change | A vtable hook emits the beast and target state index. | A transition alone is not a kill; state names, final-death transitions, duplicate transitions, scripted despawns, and player attribution need resolution. |
| Entity spawn | A hook wrapper exists, but its installation is commented out with `// Not working.` | Do not rely on it for spawn baselines. |

The same file defines a `DamageSource` enum with names for punch, spin kick, crouch kick, rising/smash strike, breakdance, sling, TNT, and other attacks. In the inspected file the helper that decodes this value has no call sites, so it is not evidence of a usable damage event or an attack counter. The source contains no corresponding confirmed jump or death-cause hook. This makes idol/item acquisition, breakable events, projectiles, and beast transitions concrete research leads, not ready-made Gizmo telemetry. All hard-coded addresses and hook ABIs require independent matching to the exact supported PC executable before any implementation.

Source credit: DaveUltra and contributors to [DaveUltra/ptle](https://github.com/DaveUltra/ptle); local archived source is under `local research archive (not included)`. This was a read-only source review; no hooks were installed and no game was run.


2026-11-16: [Native player-state telemetry and catalog](PLAYER-STATE-TELEMETRY-2026-11-16.md) identifies 146 historical states, script-corroborated jumping/dying checks and a guarded read-only state/name display. Optional native call-result trace adds precise action-boundary evidence. No kill/death/jump totals promoted or live acceptance. Saved KillHarry wrapper is a no-op.

### V1 WinForms observation counters — 2026-11-19

`Gizmo86.Next` now samples player-state telemetry at approximately 100 ms while Pitfall is connected and displays observed jump starts, punch/strike-state sequences, hit-reaction entries, and sampled health restoration. The read cadence remains independent from Ghost route capture; stopping a route no longer drops the state poll back to the slow idle interval. A sample transition can still be missed if it is shorter than the poll interval, and a strike-state sequence is not proof of a landed punch. Hit reactions are not an exact count of damage sources. Health restoration is only a sampled positive current-health delta.

The WinForms V1 app now samples enemy dead flags in the background every 500 ms. The observer validates the selected executable fingerprint, gameplay lifecycle, player/world identity, the level entity-index structure, and a stable before/after snapshot. It counts only a false-to-true transition for a recognized combat vtable, with entity ID and level visit used to deduplicate the event. Entities already dead at the first sample are baseline only.

The offset and class list have a targeted cross-check against the supported PC build. DaveUltra's Ghidra database has a different whole-file SHA-256 from the installed PC executable, so its absolute symbols were not accepted wholesale. For this observer only, these six `EIBeast` routines matched instruction-for-instruction against the exact disposable build (`0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7`, image base `0x00400000`): `EIBeast_Tick`, `EIBeast_StepStateMachine`, `EIBeast_ProcessStateTransitions`, `EIBeast_PerformStateSwitch`, `EIBeast_SetDead`, and `EIBeast_SetDying`. The `SetDead` routine writes the dead flag at instance offset `+0x610`. Ghidra's enemy vtable state-machine slots were also compared with the preserved read-only runtime snapshot of that same executable; the values matched. That snapshot's live type-info records identify the listed combat classes as `EIBeast` descendants. The existing Ghidra assessment still applies to every other address and function outside this narrow crosswalk.

Recognized combat types are Bush Ninja, Crocodile, Electric Eel, Evil Harry variants, Henchman, Howler Monkey, Mega Monkey and its child, Ninja Bush, Penguin, Piranha, Pit Monster, Plant Nox, Porcupine, Pusca, Pusca Minion, Scorpion, Snow Scarab, Spinjas, and Supai. Friendly, ambient, and player-beast types are excluded. DaveUltra and contributors to [DaveUltra/ptle](https://github.com/DaveUltra/ptle) are credited as the source of the class and function labels.

The broad counter is **Combat-enemy deaths observed** because the terminal flag cannot prove that Harry caused the death. Scripted or environmental deaths can be included, and a short-lived object can disappear between scans. A separate experimental **Player-attributed enemy kills** counter is source-wired, but it remains pending supported-build gameplay confirmation.

2026-11-20 source update: The separate **Player-attributed enemy kills** counter accepts either a retained hit crossing the common `EIBeast + 0x490` health value through zero or the exact same thread-local `OnHit` call synchronously entering terminal `SetDead`. The second signal covers subclasses that die before the post-hit health sample; it remains separate from health-crossing evidence. Both signals still require an exact current-player source pointer or a tracked player-fired projectile, and the retained hit tick must fall within the current observation run. The native death observer prefers terminal evidence over later hits in the death animation. The generic `EIPlayer` type check remains diagnostic only, snapshot-only deaths remain uncredited, and each valid throw (including non-player throws) replaces older ownership at a reused projectile address. The shared event channel is v7 with 56-byte records. This is source-only and experimental; special health paths without a retained hit and supported-build gameplay validation remain open. Keep the broader **Combat-enemy deaths observed** counter for all recognized terminal deaths.

2026-11-20 RC45 user result: killing a Native did not change the visible kill statistics. The supported build's terminal `EIBeast_SetDead` observer was publishing only the 22 vtables classified as combat enemies, so other `EIBeast` subclasses were silently excluded. RC46 now records every terminal transition through this verified base method; unlisted vtables are labeled `Unmapped EIBeast 0x...` and contribute to **EIBeast deaths observed**. This is a broad death-transition statistic, not proof that every counted actor is hostile or that Harry caused the death. Player-attributed kills still use only the 22 verified combat vtables and retained hit/projectile evidence. Native-class identity and live counter behavior remain unverified.

These counters are an instrumentation preview, not user-accepted final totals. The Windows package must still be built and checked by the user for enemy-count behavior and the GPU/model viewport on their hardware.

### Deferred projectile counters

Track **Sling shots fired** and **TNT thrown** separately. Count once when Pitfall accepts Harry's attack and creates a projectile tied to him. Keep enemy and scripted spawns out of both totals. Verify one ordinary shot and throw, an input with no ammo, and repeated polling of the same projectile before wiring up the counters.

