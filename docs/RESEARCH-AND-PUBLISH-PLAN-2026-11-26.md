# Gizmo86 research findings and next release plan

**Date:** 2026-11-26  
**Purpose:** Assess the supplied Pitfall sources, identify safe work that improves Gizmo, and scope a credible public Windows release for next week.  
**Evidence boundary:** Source/data research only in this pass. No game launch, gameplay acceptance, test run, release build, or publication was performed.

## Executive decision

The strongest near-term direction is a **spot randomizer with progression protection**, but its route and objective data are not ready to enforce yet. Gizmo already has the parts to start this carefully: a deterministic seed engine, an eight-item live identity shuffle, a PC level/route evidence model, static level-placement records, map requirement badges, and a session-only level-entry assistance service. These are distinct capabilities; they do not yet form a playable, solvability-checked spot randomizer.

The user-provided `RandomizerMod/Resources/Logic` link is for Hollow Knight's Randomizer 4, not Pitfall. Its progression-system design can be a general reference, but its rules, names, assets, and code must not be imported into PTLE. The PC-specific candidate sources are Avasam's world/transition files, the Manual Archipelago data, the Pitfall Tracker pack, the supplied spreadsheet, the attached C logic sketch, and Gizmo's own extracted PC data.

For a next-week release, close the already reported live-feature failures first. Keep progression-safe randomization as an opt-in prototype until route transitions and mandatory level completion rules are PC-verified. A shuffled list based on unverified candidates must not be labelled solvable.

## What the supplied references establish

| Reference | Useful for Gizmo | What it does not establish |
| --- | --- | --- |
| `THE_PIDALL_KNOWLEDGE.c` | A first-pass state model for owned items, skills, idols, temple completion, directed exits, and potential pickups. It gives concrete examples of gates involving Pickaxes, TNT, Raft, Roll, Rising Strike, Smash Strike, Dash, and temple completion. | It is a partial logic sketch, not a complete PC route table or a ready-to-compile component. It has a small number of transitions/checks and does not define all starts, exits, mandatory completion conditions, rewards, or confidence. It must be reconciled with the installed PC data before use. |
| [PTLE Manual Archipelago locations](https://github.com/blupeecounter/PTLE-Manual-Archipelago/blob/main/data/locations.json) | Candidate pickup names, regions, and readable AND/OR requirement expressions. The Manual project also demonstrates validating a structured data pack. | It is a player-followed manual, not a game patch or PC runtime randomizer. Its location names and requirements do not prove a particular PC entity, position, or route. |
| [Pitfall Tracker location data](https://github.com/blupeecounter/pitfall-tracker/blob/main/Pitfall%20Tracker%201.0/locations/locations.jsonc) | Candidate location labels and visual assets for a map/tracker. The local audit found a curated subset of 37 named game areas. | It is a tracker pack, not the complete PC level inventory or a PC runtime transition definition. Keep Gizmo's installed PC CRC/name table as the name authority. |
| [Avasam PTLE tools: world data](https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/world_infos.json) and [transition data](https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/transition_infos.json) | Good CRC/name crosswalk and candidate directed-exit graph, including default entrances and OR-of-AND requirement forms. All 90 world asset names match the local PC archive inventory case-insensitively; the 62 current PC CRC/name entries are represented. | The graph is community research. It does not verify the actual PC trigger coordinate, accepted entrance ID, traversal direction, requirement truth, or whether the level can be completed from that entrance. The sheet describes its logic as still under validation. |
| [Supplied logic spreadsheet](https://docs.google.com/spreadsheets/d/1NKVnWaJ3GNRyg4xnFV_zQFu2xYZjqSfS3P9DpTJUlq4/edit?gid=0#gid=0) | Human-maintained rule and validation source. The retrieved pickaxe rows expose useful alternatives, such as pickaxe, speedrun, and glitch branches. | The audited validation columns still have many unchecked entries (8/41 and 3/78 checked in the two reviewed columns), and area logic is explicitly unfinished. These rows cannot be treated as authoritative vanilla completion logic. |
| [homothetyhk RandomizerMod logic folder](https://github.com/homothetyhk/RandomizerMod/tree/master/RandomizerMod/Resources/Logic) | General design examples for a seeded item/transition randomizer and progression logic. | Its repository README identifies it as the Hollow Knight Randomizer 4. No Pitfall game data, requirements, or code should be copied from it. |
| [AutoSplitters PR #9](https://github.com/Avasam/Avasam.AutoSplitters/pull/9) | A PC-specific reference for distinguishing Pitfall state changes, health/idol reads, death/load edge cases, and finding Pusca through the level entity map. Useful for comparing Gizmo's statistics evidence. | The PR is open and its own checklist says the implementation is not yet tested in game. Its addresses and assumptions are not a substitute for validation against Gizmo's supported executable. Do not paste its offsets into Gizmo without independent checks. |

### Current Gizmo randomizer evidence

- `RandomizerPreviewBuilder` deterministically shuffles all **62 named** level candidates; it does not filter by inventory, route reachability, or completion conditions. Its manifest explicitly says `GameplayRulesApplied: false` and `preview-only-no-game-mutation`.
- The current item draft permutes the eight core inventory-table rewards. It is not location/spot shuffling: pickup objects remain where they are, and Gizmo has no complete stable ID/reward map for every item, ability, idol, explorer, and shaman spot.
- Live item shuffle changes which supported core item a collected supported item grants. It does not move the pickup to a new spot.
- `PcLevelRequirementGrantService` grants selected missing requirements on observed level entry. The current live **Grant Items** choice opts into this assist alongside the seeded core-item shuffle, as requested; it is source-implemented but PC gameplay and community requirement logic remain unverified. This assist is distinct from randomized spot rewards. Before adding a **Progression-safe** mode, separate the assist from the reward policy, because auto-granting a requirement would bypass an “earn the required item first” rule.
- The PC world model contains 90 archive entries, 62 named entries, and 205 source-separated route assertions (55 installed map pairs, 19 user-reported assertions, 131 archived community transitions). **Zero routes are runtime-eligible.** All 90 level loadability states are still `unverified`.
- The objective catalog has community objectives for 62 areas; 28 levels have no community objective record. It contains 58 exact idol-ID joins, 15 singleton explorer joins, 18 singleton shaman joins, and 45 PC placements whose requirements are unknown. Static coordinates/IDs help map research but do not validate the community requirement attached to a spot.

## Spot randomizer and “can finish before entering” mode

### Separate the controls

The current live Randomizer page couples the level-entry requirement assist to **Grant Items**. Keep these choices independent before expanding the page with progression-safe behavior:

1. **Randomization target:** off / item identity shuffle / spot shuffle / later, route shuffle.
2. **Reward policy:** grant randomized rewards / no inventory rewards.
3. **Progression policy:** open chaos / progression-safe. A future assistance option can grant missing requirements, but it must remain separate from progression-safe.
4. **Logic preset:** conservative vanilla / modded skips, once those rule sets are reviewed and represented as distinct data.

That separation prevents “Grant Items” from silently meaning both “randomize item rewards” and “give me a required tool when I arrive.”

### What progression-safe must mean

For each generated seed, start with an explicit starting inventory/ability/quest state. Use verified entrance edges and candidate pickup spots to compute reachability. A requirement expression is an OR of AND-sets, matching the community files, but every token must first be classified as an item, ability, story flag, allowed movement technique, or excluded glitch.

Then repeatedly:

1. Find levels reachable through currently satisfied entrance requirements.
2. In each reachable level, find only the spots whose requirements are satisfied.
3. Apply the seed's assigned rewards and story/temple events to the simulated state.
4. Recompute reachable entrances and spots until the state stops changing.
5. Reject the seed if any required finish condition becomes unreachable, if an entrance strands the player, or if a mandatory level cannot be completed with the state available when entering it.

The user-facing **Progression-safe** preview should show why a level is locked (for example, “Pickaxes missing”) and only put it in the suggested route after the required state is available. Optional idols/explorers/shaman purchases must not be treated as mandatory level completion unless the chosen preset explicitly says so.

### Data needed before this can guarantee solvability

- Stable spot identity: at minimum PC `CurrentLevel` CRC + validated entity/placement identity + object kind. Reject duplicates and ambiguous joins instead of silently merging them.
- A route record for each entrance, not just an area pair: source CRC/entrance, destination CRC/entrance, direction, requirement expression, provenance, confidence, and PC runtime verification.
- Per-level mandatory completion requirements and possible completion exits, separated from optional collectible requirements.
- Each randomized spot's original reward type and the reward/state transition it produces. Story rewards, idols, abilities, shop rewards, and custom inventory items need separate handling.
- A reviewed starting state and rule preset. “Vanilla” and “Modded” cannot share an unlabeled bag of speedrun/glitch alternatives.

### Runtime enforcement is a separate gate

The preview can refuse to recommend an unsolvable order without touching Pitfall. Actually refusing a door/level transition requires a verified PC game-thread load hook that can safely cancel or redirect the transition before level teardown. The archived PTLE mod documents a transition-hook design, but Gizmo's current route model still marks every route ineligible. Do not block transitions with a guessed address or use the Dolphin/GameCube memory watches for PC.

The first implementation milestone should therefore be an **offline seed validator and explanatory route preview** backed only by reviewed PC logic. Live transition blocking/redirect belongs after the exact PC hook and per-entrance behavior are verified. If the user wants the live gate earlier, it must fail closed on unknown logic and allow an explicit emergency return to the previous level/menu.

## ERScript and Pogo findings

The PC script reader already decoded all 3,584 installed `scripts.arc` entries in a read-only pass: 122,616 logical instruction rows, resolved known function-table calls, and static branch-aware stack-input annotations where all paths agree. It retains unknown opcodes and original bytes. It is a disassembler/static analyzer, **not** original-source reconstruction, an emulator, or proof that a particular branch executes.

The exact `m05_getpogo` entry provides a useful Pogo finding: its call sequence checks marker positions, prints the Leech reward text, runs a cinematic, then calls `HarryAddInventoryItem(0x6F197892)`. This supports the claim that a story script tries to grant the PogoStilt. It does not make the missing retail inventory descriptor or mount/equip class reappear by itself. Keep the two CRC roles distinct: `0x6F197892` is the `POGOSTILT` inventory key; `icon_inv_pogostilt` artwork is `0x6F844D20` in the PC asset research.

Useful next ERScript work is a **searchable semantic index**, not a claim that all scripts are fully understood: group scripts by function calls and resource references; then prioritize level loads/transitions, pickups and item add/remove, Shaman purchases, movement/abilities, Pogo events, dialogue/cinematics, camera, and save operations. For each entry store a short evidence-based behavior note, unresolved arguments/branches, archive key matches, and confidence. Keep these labels explicit: “disassembly fact,” “source-name inference,” “cross-reference candidate,” and “runtime-verified.”

## Mod/API feature assessment

| Requested capability | Existing evidence | Recommendation |
| --- | --- | --- |
| `ExecuteScriptEvent(script, context, cancellable)` | Gizmo can inspect compiled ERScript and has a host-owned gameplay event ledger; it does not execute arbitrary game bytecode. | Build a typed, host-owned event bus first. A listener may observe or veto an allowlisted Gizmo action; it must not receive an arbitrary VM context or cause an arbitrary resource to execute. |
| `TreeMap<EInstance*, EScriptContext*>` / per-owner script contexts | Game entities, entity snapshots, and script resources are inspectable, but raw pointer lifetime and reuse across level changes are unsafe as public identity. | Key host registrations by a validated entity identity plus level/process generation, and clear them on entity destruction, level exit, mod disable, or process restart. A raw `EInstance*` is an implementation detail, not a durable mod key. |
| Security restrictions around `injector::MakeX` | Current `.TNT` packages are declarative asset/config packages; no general code loader exists. Existing research recommends host-owned allowlists and guarded helper calls. | Preserve data-only packages. Do not claim arbitrary native plugins can be sandboxed after loading inside the game process. Add narrowly typed, fingerprinted host capabilities instead. |
| `onDisable()` and live enable/disable menu | There is no general third-party mod loader or lifecycle callback today. Built-in session policies can already be turned on/off through host services. | A no-restart menu is feasible for built-in Gizmo capabilities. Add explicit enable/disable cleanup and observer unsubscription to each built-in service. Defer arbitrary package `onDisable()` until executable extensions are intentionally designed. |
| `PlaySfx` anywhere | The PC script function table contains several `PlaySfx` signatures and `PlaySfxFromEventPos`. | This is evidence of script VM capabilities, not a validated public native API. Research the underlying typed call and lifetime, then expose one fixed safe sound action through the game thread. |
| Spawn entities anywhere | The function table includes `SpawnEmitter`; that is a particle emitter, not proof of a general actor/item constructor. Existing level placement data can identify static entities. | First finish one known pickup/NPC constructor with initialization, registration, collision, collection, and teardown. Do not expose arbitrary actor spawning as a generic API until those lifecycle steps are known. |
| Weather manager / snow | No validated PC weather-manager API was identified in the reviewed material. | Search PC scripts, function tables, shaders, and level resources for weather controllers; classify effects vs true level weather. Treat as a post-release visual experiment until a safe control path is shown. |

## Publish-next-week sequence

### Release blockers to close first

The most recent candidate report still has open user-reported failures: player kill credit and Kill All; Magic Crystal model/size/impact teleport and icon behavior; Stink Bomb ownership/removal; and Pogo selector presentation. Reconcile these against current source before carrying forward old candidate notes. Do not reopen previously accepted checks unless a change can affect them.

### Work order

1. **Current-source audit:** map each open report to its current code path and latest log; keep accepted behavior closed.
2. **Finish the already exposed features:** close Kill All/statistics and custom-item behavior where source evidence supports a fix; keep unsafe or unverified commands disabled rather than shipping a misleading control.
3. **Release hygiene:** select one canonical Windows package, record its executable/archive hashes and settings defaults, and prepare one acceptance checklist containing only unresolved release checks.
4. **Randomizer data gate:** normalize the community rules into a provenance-rich PC schema; resolve exact spot IDs and mandatory completion conditions; mark unknown requirements as unknown, never as free.
5. **Offline solvability prototype:** add deterministic spot assignment and seed validation; emit a clear explanation for rejected seeds and locked levels. This is a preview feature until the PC transition hook is verified.
6. **Native/API work after the release gate:** typed event bus and built-in capability lifecycle first; then one carefully validated SFX or spawn capability. General executable plugins, arbitrary ERScript execution, weather, and universal entity spawning are not next-week release commitments.
7. **Candidate and publication:** only after the user authorizes a candidate, package and check the remaining release list. No candidate was built or published in this research pass.

## Source and provenance notes

- User attachment: `<local-path>`; read as a partial progression sketch.
- Local decoder evidence: [`docs/formats/scripts.md`](formats/scripts.md), [`docs/PC-POGOSTILT-RESEARCH.md`](PC-POGOSTILT-RESEARCH.md), and `artifacts/research/decoded-text-export-script-resource-keys-20261025/pc-scripts-and-shaders.txt`.
- Local randomizer evidence: [`docs/RANDOMIZER-LEVEL-SELECT-RESEARCH.md`](RANDOMIZER-LEVEL-SELECT-RESEARCH.md), [`docs/RANDOMIZER-PICKUP-PLACEMENT.md`](RANDOMIZER-PICKUP-PLACEMENT.md), [`docs/RANDOMIZER-SEEDS.md`](RANDOMIZER-SEEDS.md), [`docs/data/pc-randomizer-world-model.json`](data/pc-randomizer-world-model.json), and [`docs/data/pc-level-requirements-research.json`](data/pc-level-requirements-research.json).
- Local extension boundary: [`docs/GIZMO-EXTENSION-BOUNDARY-RESEARCH-2026-11-24.md`](GIZMO-EXTENSION-BOUNDARY-RESEARCH-2026-11-24.md).
- The external logic folder was checked against its own upstream README, which describes a Hollow Knight randomizer; it is architecture reference only.
