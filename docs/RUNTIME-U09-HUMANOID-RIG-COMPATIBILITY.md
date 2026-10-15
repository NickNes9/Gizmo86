# U09 humanoid rig compatibility and player-resource candidates

Recorded 2026-10-14. This is a read-only comparison of full-quality PC character assets and the current PC player-resource selection path. The installed and disposable game files were not modified, no runtime memory was written, and no game session was launched for this research.

## Findings

The user's shared-skeleton hypothesis is partly supported. Harry, the cheat-selected `nichole_as_harry`, the `NativePlayer` bundle's `nativeathletemodel`, and Harry's original/super/snow-gear variants have the same 40 named rig bones in the same order under a comparison that omits the common `Bip01` root and `Footsteps` helper. This is strong structural evidence that these assets can use the same named animation channels. It is not a complete skinning or runtime-compatibility proof: bone transforms, skin weights, material setup, attachment points, collision, and the game's second character-associated resource still need to be checked.

Most inspected humanoid NPC rigs share roughly 33–35 of those 40 Harry bone names, but their complete rigs are larger or smaller. They are related biped rigs, not identical skeletons. They may need retargeting or a compatible character bundle and cannot be treated as drop-in Harry models based on bone-name overlap alone.

The Native Athlete / `NativePlayer` pairing is confirmed for the existing Native Outfit cheat. CRC-32 of uppercase resource names and PC `index.ind` rows tie key `182A7689` to `nativeathletemodel`, and key `2BD64B1F` to the `NativePlayer` dataset bundle. The live refresh path does not explicitly refresh the second player-associated lookup, whose runtime role remains unknown; this does not generalize to arbitrary NPC resources.

Nicole has six apparent clothing-state model entries, separate from the cheat appearance `nichole_as_harry`. The installed `NicholePlayer` bundle explicitly maps the cheat appearance to `nichole_AS_HARRY`; it does not establish a complete model/texture/character mapping for all six clothing-state models.

## Method and evidence scope

Two independent research passes covered the asset inventory and the runtime resource-selection path. The comparison used the disposable Windows PC install at `D:\Games\Pitfall - TLE - disposable`, reading `Game\data\models.arc`, `characte.arc`, `datasets.arc`, `animatio.arc`, and `textures.arc`. Candidate model selection excluded entries identified as LOD variants and used the full model entries. Bundle text was inspected to compare model and character names. Ordered named-bone sequences were compared from character/skeleton entries; shared-bone counts below use Harry's 40-name sequence as the denominator and omit the common root/helper names noted above.

This method establishes archive presence, model-to-bundle names where explicit, and named-rig similarity. It does not compare every bind-pose matrix, prove every vertex-weight index resolves to the same named bone, establish animation retargeting, or prove a resource key can be selected by the PC player actor. The exact PC executable fingerprint used by the separate runtime investigation is SHA-256 `0cd03152b19d72a9d68430e7be40d501dc511a29b1423288a5c7729bcfa0eaf7`; the asset comparison did not change or launch that executable.

## Exact rig matches and Nicole variants

| Full-quality model / bundle | Model size or geometry note | Character entry | Rig comparison with Harry | Meaning |
|---|---:|---|---|---|
| `harrymodel` / `HarryPlayer` | 185,875 bytes | `Harry` | Baseline: 40 named bones | Default player resource. |
| `nichole_as_harry` / `NicholePlayer` | 185,996 bytes | `nichole_AS_HARRY` | Exact same 40 names and order | Matches the known Nicole cheat appearance and Harry animation channel names. |
| `nativeathletemodel` / `NativePlayer` | 120,678 bytes | `nativeathletemodel` | Exact same 40 names and order; keys `182A7689` / `2BD64B1F` map to model/bundle | Confirmed Native Outfit cheat appearance, shown in Gizmo as Native Athlete. |
| `harrymodel_original` | 21,194 bytes | `HARRYMODEL_ORIGINAL` | Exact Harry sequence | Harry appearance variant. |
| `harrymodel_super` | 54,460 bytes | `Harrysuper` | Exact Harry sequence | Harry appearance variant. |
| `harrymodel_snowgear` / `HarryPlayerSnow` | 188,198 bytes | `Harry` | Exact Harry sequence | Snow outfit is bundled with the Harry character entry. |

The six separate Nicole clothing-state model entries and their parsed geometry counts are:

| Model entry | Bytes | Chunks | Vertices | Character entry and rig evidence |
|---|---:|---:|---|
| `nichole` | 161,589 | 76 | 5,183 | `Nichole`; 49 named bones, 38 of Harry’s 40 names shared. |
| `nichole_stage2` | 159,329 | 77 | 5,109 | `nichole_stage2`; same larger Nicole rig pattern as `Nichole`. |
| `nichole_stage3` | 162,040 | 89 | 5,178 | No matching character entry by name; rig mapping unresolved. |
| `nicole_stage5` | 163,935 | 89 | 5,226 | No matching character entry by name; rig mapping unresolved. Model spelling is `nicole`. |
| `nichole_stage6` | 160,420 | 81 | 5,123 | No matching character entry by name; rig mapping unresolved. A stage-6 body texture exists. |
| `nichole_snowgear` | 162,361 | 79 | 5,190 | No matching character entry by name; rig mapping unresolved. Snow textures exist. |

`nichole_as_harry` is an additional cheat-selected model and is not one of those six clothing-state entries. `nicholewchutemodel` is parachute-specific and is not counted among them. Geometry counts come from the Gizmo model parser; they are not bone counts.

The `NicholePlayer` dataset references `nicholebody`, `harryface&pack`, `nichole_relaxed_head`, and `nicholebody_stage6`; its Models entry is `nichole_as_harry`, with character `nichole_AS_HARRY`. It does not map the six clothing-state meshes. The `Nichole` and `nichole_stage2` character entries use the larger 49-bone rig; the remaining four clothing models have no matching character entry by name.

## Other supplied humanoid candidates

The table describes the best full-quality PC archive evidence found. A model and character entry show that an asset exists; the animation names are supporting context, not proof that those animations bind to Harry's player actor.

| Candidate | Full model / skeleton evidence | Named-rig comparison | Current interpretation |
|---|---|---|---|
| Native Athlete / Native Outfit | Confirmed cheat resource key `182A7689`; `NativePlayer` key `2BD64B1F` maps to `nativeathletemodel` | Exact 40-bone name/order match | Existing selectable appearance; one Gizmo choice uses the Native Athlete label. |
| Mole | `themole` 135,418 bytes; `characte.arc` entry | 58 nodes; 33 of Harry's 40 names shared | NPC rig with a substantial shared biped core; not identical. |
| Pusca | `pusca` 118,759 bytes; character entry | 67 nodes; 33/40 shared | NPC/cutscene candidate; not identical. |
| RenegadeNative | `renegadenative` 82,825 bytes; character entry | 43 nodes; 34/40 shared | Related biped rig; not identical. |
| Shaman | `ShamanModel` 117,942 bytes; character entry | 52 nodes; 34/40 shared | NPC rig; not identical. |
| Spinja | `spinjamodel` 123,826 bytes; character entry | 43 nodes; 34/40 shared | NPC rig; not identical. |
| Henchman | `henchmanmodel` 109,629 bytes; character entry | 50 nodes; 33/40 shared | NPC rig; not identical. |
| Leech | `leechmodel` 186,153 bytes; character entry | 39 nodes; 35/40 shared | Closest measured NPC overlap, but still a different rig. |
| Explorers | `ExplorerModel` 116,726 bytes plus `explorer2` / `explorer3` character entries | Biped-style character entries exist; no complete equivalence measurement recorded | Archive has individual Explorer assets, not an `Explorers` player bundle. |
| NativeChief | `chief` character entry using `Bip02` naming; full matching player model not mapped | Naming family differs; exact match not demonstrated | Character skeleton evidence only. |
| McCallister | Body/head texture evidence; no matched full model and character pair | None established | No player candidate established. |
| Micah | No exact matching full PC model/character/bundle entry found | None | No PC asset evidence in this sweep. |
| SnowBowler | Challenge head, textures, book art, and sounds; no full model/rig pair found | None | No player candidate established. |
| StClaire | Scene/cutscene model, animation, and texture evidence; collection also has an external rig FBX | PC player rig not established | Scene evidence does not establish a playable resource. |
| Bittenbinder | Scene and animation entries; no full model/character mapping found | None | Scene evidence only. |
| BushNative | No matching full PC model/character/bundle entry found | None | No PC asset evidence in this sweep. |
| Graham | No exact matching full PC model/character/bundle entry found | None | No PC asset evidence in this sweep. |

The animation archive contains 301 `HarryAnim*` clips and 21 `Native_Gen*` clips. It also has NPC-specific animation-name groups for Pusca, Spinja, Mole, Leech, Shaman, and Henchman. Nicole has no Nicole-named gameplay animation group in this inventory; the known `nichole_as_harry` appearance uses the same named rig as Harry, consistent with reusing Harry's player animation set. Animation naming alone does not prove the runtime binding. The second player-side resource key remains unknown in meaning even though Harry and Nicole gameplay snapshots both resolved it to the same `HarryPlayer` key `52BD08B7`.

## What this says about model swapping

The game demonstrably selects the appearance resource by a 32-bit key and refreshes it on the existing player actor. The four currently confirmed selectable appearances remain Harry, Nicole, Native Athlete (the existing Native Outfit cheat), and Old School Harry. The exact-rig evidence and matching resource keys establish Native Athlete as that existing appearance. The companion lookup refresh behavior remains unknown, and a model entry is not necessarily the only resource the player needs.

For NPCs, the shared biped core suggests that animation retargeting may be possible. Bone-name overlap is insufficient to conclude that direct replacement will work: bone hierarchy, rest transforms, skin-weight mapping, extra face/prop bones, root motion, materials, collision, gameplay attachments, and the second resource lookup can all differ. The community-reported crashing NPC memory-swap experiment reinforces the need to identify the whole resource bundle before trying one.

## Recommended next research steps

1. Inspect the runtime type and refresh behavior of the second player-associated lookup at `2BD64B1F`; the model/bundle resource-key pairing is established.
2. Compare Harry and Native Athlete's actual skeleton hierarchy, bind transforms, skin-weight bone indices, and per-chunk palettes, not only bone names. Confirm the parser's local palette indices map to the same character bones.
3. Trace how the game consumes the `NativePlayer` bundle and its companion lookup during player creation and live refresh; keep the selector limited to the four supported appearances.
4. Map the six Nicole clothing-state models to their character entries and textures. Establish which are gameplay assets versus level/cutscene variants.
5. After static evidence identifies a complete candidate resource pair, test exactly one candidate in the disposable installation with a rollback point and verify appearance, animation, movement, collision, inventory, level transitions, and repeated loads. Do not write guessed keys into the live game.
6. If a candidate has a related but non-identical skeleton, treat it as a future retargeting task rather than a direct player-resource substitution.

## Provenance

- PC assets: disposable installation `D:\Games\Pitfall - TLE - disposable\Game\data\`, archives `models.arc`, `characte.arc`, `datasets.arc`, `animatio.arc`, and `textures.arc`; listings and payload comparisons were read-only.
- Runtime: [U08 cheat and resource trace](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md), including the exact PC build fingerprint, confirmed character keys, player actor/resource offsets, shared `HarryPlayer` secondary key, and the four supported live choices.
- Prior inventory: [U07 candidate character archive sweep](RUNTIME-U07-CHEATS-CHARACTER-SWAP.md) and the PC archive notes in [GAME-RUNTIME](GAME-RUNTIME.md).
- Collection-only rig references: [COLLECTION-RESEARCH.md](COLLECTION-RESEARCH.md) and `docs/COLLECTION-LAYOUT.md`; external FBX rigs are not treated as PC runtime proof.
- No game executable, archive, save, or process memory was modified during this research.

## Nicole rebinding test status (2026-10-14)

A read-only pass mapped the six full-quality clothing meshes against `characte.arc`, `datasets.arc`, and `textures.arc`. `nichole` and `nichole_stage2` have named character entries and share 38 of Harry's 40 names, but use a larger 49-bone Nicole rig. `nichole_stage3`, `nicole_stage5`, `nichole_stage6`, and `nichole_snowgear` have no matching character entry by name. The cheat model `nichole_as_harry` is a separate asset with the exact same 40 named bones/order as Harry and an explicit `NicholePlayer` bundle; it is the only confirmed Harry-compatible Nicole appearance.

Related textures in `textures.arc` include `nicholebody`, `nicholebody_stage3`, `nicholebody_stage5`, `nicholebody_stage6`, `nicholebody_snow`, `nicholehead`, `nicholehead_snow`, and `nichole_relaxed_head`. Stage textures co-occur with level bundles (`a63`, `b01a`, `a01`/`a100`, `a53`, `s01a`/`c53`), but no dataset proves exact material-to-texture assignment for each mesh. Gizmo's `ModelSurfaceReader` skips optional per-vertex blocks gated by flags `0x4`/`0x8` and a command-controlled `extra` block (each may add four bytes per vertex); their meaning is not proven. `ModelChunkReader` records only heuristic matrix-run counts and geometry, without a palette-to-global-bone map. The `characte.arc` character hierarchy reader is absent, and the documented `010` hierarchy layout remains a hypothesis. An older post-UV byte-pattern observation in `GAME-RUNTIME.md` §23 is not tied to these Nicole meshes. The Q Blender scripts do not provide a verified mapping either. Applying the cheat model's skeleton or textures across all six would guess at bone indices/material slots and could create plausible-looking but invalid previews. The next measurable step is a read-only decoder on the known `harrymodel` / `nichole_as_harry` pair: preserve optional streams as opaque, correlate them with matrix runs, decode the character hierarchy and material links, and validate bone names/order and all resolved indices before testing any Nicole clothing mesh in a disposable export.

Provenance: disposable PC archives under `D:\Games\Pitfall - TLE - disposable\Game\data\`; Q importer scripts under `C:\Users\Nick\Downloads\Sort\PITFALL\04-format-research\blender-importers\q`; Gizmo `ModelChunkReader`; no archive, model, or game memory was modified.
