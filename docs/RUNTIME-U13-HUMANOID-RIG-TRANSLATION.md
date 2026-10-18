# U13 Harry to humanoid rig matching and rest-pose offsets

Recorded 2026-10-15. This is a read-only structural and position comparison of Harry's player rig against full-quality humanoid candidate rigs from the disposable PC game data. It creates a candidate bone crosswalk and rest-pose offset data; it does not patch meshes, animations, archives, or live memory.

## Result

The exact player-compatible matches are `Harry`, `HARRYMODEL_ORIGINAL`, `Harrysuper`, `nichole_AS_HARRY`, and `nativeathletemodel`. Each matches all 76 Harry rig bones in name, order, parent links, and measured reference position. This includes the backpack chain (indices 16–18) and sling chain (indices 73–75). The 70 body and animation bones are scored separately when comparing NPC rigs that do not include player attachment bones; the six attachment bones remain part of the full player rig.

The other biped rigs share Harry's main bone naming, but most have fewer spine joints and different bind positions. A name-to-index rewrite alone cannot transfer Harry's animation while keeping each model's proportions. The best next approach is to keep each target rig's own rest pose and apply Harry's per-bone animation change relative to Harry's rest pose, with explicit handling for missing spine joints and different parent chains. The 144 bytes after each record's first three position floats remain undecoded, so the CSV offsets below are candidates for analysis, not ready-to-apply transform patches.

## Match and coverage rules

The comparison uses 24 named body bones: `Bip01`, pelvis, Spine through Spine3, neck, head, and the left/right clavicle, upper arm, forearm, hand, thigh, calf, foot, and toe. Names are normalized by removing the archive's leading `?` and treating `Bip02` as `Bip01`. Matching uses a unique name first, then a matching parent to disambiguate duplicates. A missing bone falls back to its nearest mapped parent, as the existing retargeter does.

`Body bones direct` counts exact name matches among 70 body and animation bones. The backpack chain (indices 16–18) and sling chain (indices 73–75) are accessory bones reported separately; they are not dropped from the full player rig. `Full rig` counts direct matches across all 76 Harry bones. `Core` counts the 24 body bones above. `Core links` counts matching parent links among the body bones. The median segment ratio is the median target-to-Harry length ratio across core child-parent pairs whose parent mapping is structurally compatible. Ratios near 1 mean similar segment lengths; they do not predict whether a model deforms correctly.

The bone map CSV has one row for every Harry bone per candidate model. `accessory_bone` marks the six backpack and sling bones, distinguishing player attachment slots from body and animation bones. `rest_delta_x/y/z` is the mapped target bone position relative to target `Bip01`, minus the Harry source bone position relative to Harry `Bip01`. If `match_kind` is a parent fallback, the target position belongs to that chosen ancestor, so it is not a like-for-like joint comparison. The segment CSV instead reports each compatible parent-to-child vector and `target_minus_harry` vector. These first-three-float positions are read from the 156-byte character records; coordinates have not been calibrated to physical units.

## Exact rig matches

| Model | Rig | Body bones | Backpack/sling bones | Full rig | Core | Core links | Median segment ratio |
|---|---|---:|---:|---:|---:|---:|---:|
| Harry | `Harry` | 70/70 | 6/6 | 76/76 | 24/24 | 22/22 | 1.000 |
| Harry Original | `HARRYMODEL_ORIGINAL` | 70/70 | 6/6 | 76/76 | 24/24 | 22/22 | 1.000 |
| Harry Super | `Harrysuper` | 70/70 | 6/6 | 76/76 | 24/24 | 22/22 | 1.000 |
| Harry Snow Gear | `Harry` | 70/70 | 6/6 | 76/76 | 24/24 | 22/22 | 1.000 |
| Nicole Player | `nichole_AS_HARRY` | 70/70 | 6/6 | 76/76 | 24/24 | 22/22 | 1.000 |
| Native Athlete | `nativeathletemodel` | 70/70 | 6/6 | 76/76 | 24/24 | 22/22 | 1.000 |

These are the reference group. Nicole Player and Native Athlete both include the same backpack and sling bone chains in their 76-bone rigs as Harry. A rig bone indicates a transform slot; it does not prove that a model has visible backpack geometry or uses an attachment in play. Nicole Player is known to use the backpack and sling. Native Athlete attachment usage still needs a model or in-game check. Nicole Player and Native Athlete can remain the known-good templates for the two alternate player appearances. An exact rig match does not solve separate resource problems, such as Harry Super being invisible.

## NPC candidate results

| Model | Rig | Body direct | Core | Core links | Median segment ratio |
|---|---|---:|---:|---:|---:|
| Nicole Stage 1 | `Nichole` | 40/70 | 23/24 | 21/22 | 1.066 |
| Nicole Stage 2 | `nichole_stage2` | 40/70 | 23/24 | 21/22 | 1.066 |
| Nicole Stage 3, 5, 6 and Snow Gear | inferred `Nichole` layout | 40/70* | 23/24* | 21/22* | 1.066* |
| Leech | `LeechModel` | 55/70 | 23/24 | 21/22 | 1.234 |
| Micah | `micay` | 35/70 | 22/24 | 20/22 | 1.081 |
| StClaire | `StClair` | 35/70 | 22/24 | 20/22 | 1.315 |
| Generic Native | `native_gen` | 36/70 | 22/24 | 20/22 | 0.983 |
| Renegade Native | `renegadenative` | 36/70 | 22/24 | 20/22 | 0.983 |
| Spinja | `SpinjaModel` | 36/70 | 22/24 | 20/22 | 0.983 |
| Bush Ninja | `bushninja` | 36/70 | 22/24 | 20/22 | 0.983 |
| Renegade Bush Ninja | `renegadebushninja` | 36/70 | 22/24 | 20/22 | 0.983 |
| Shaman | `Shaman` | 35/70 | 22/24 | 20/22 | 0.997 |
| Pusca | `Pusca` | 35/70 | 22/24 | 20/22 | 0.993 |
| Explorer 1 | `Explorer` | 35/70 | 22/24 | 20/22 | 1.185 |
| Explorer 2 | `explorer2` | 35/70 | 22/24 | 20/22 | 1.185 |
| Explorer 3 | `explorer3` | 35/70 | 22/24 | 20/22 | 1.185 |
| Henchman | `henchmanmodel` | 35/70 | 22/24 | 20/22 | 1.247 |
| Bittenbinder | `bernard` | 35/70 | 22/24 | 20/22 | 1.225 |
| Mole | `themole` | 35/70 | 22/24 | 20/22 | 1.314 |
| Native Chief | `chief` (`Bip02` names) | 35/70 | 22/24 | 20/22 | 1.393 |
| Graham / Pilot | `Pilot` | 35/70 | 22/24 | 18/22 | 1.026 |

`*` Nicole Stage 3, 5, 6, and Snow Gear have no matching named rig records. Their displayed figures reuse the closest 68-bone Nicole rig and are provisional, not direct measurements. Stage 4 has no model entry in the PC archive.

Most NPCs lack Harry's `Spine2` and `Spine3`; the current nearest-parent mapping collapses those Harry bones onto the closest available spine. Leech and the named Nicole rigs have `Spine2` but lack `Spine3`. Graham's thigh joints are children of `Pelvis` where Harry's are children of `Spine`, so the names match but 2 additional parent links do not. These differences need a hierarchy-aware pose transfer.

The `native_gen`, `renegadenative`, Spinja, Bush Ninja, and Renegade Bush Ninja rigs have identical core bone positions and parent links in this data, so they can share one core retarget profile. Spinja's seated leg appearance remains a separate animation-pose problem. Shaman's median ratio is close to 1, but its calf/foot/toe rest positions differ sharply from the other rigs in that group; a median alone hides that outlier.

## Offsets that match the reported deformation

These are local parent-to-child segment length ratios (target divided by Harry) from the first three joint-record floats. The `target_minus_harry` vector is also in the segment-offset CSV.

| Model | Upper arm | Forearm | Hand | Reading |
|---|---:|---:|---:|---|
| Leech | 0.81 | 1.29 | 1.11 | Lower arm and hand are longer, matching the long lower arms/hands seen in game. |
| Mole | 1.45 | 1.11 | 1.20 | Broad upper arms and longer forearm/hand. |
| Native Chief | 1.57 | 1.28 | 1.39 | Strongest widening/length increase in this set. |
| Bittenbinder | 1.69 | 0.99 | 1.23 | Very wide upper-arm segment; forearm near Harry length. |
| Pusca | 0.80 | 0.83 | 1.23 | Shorter upper/lower arm segments followed by a longer hand segment. |
| Graham / Pilot | 1.69 | 0.99 | 1.16 | Wide upper arm; also has the thigh-parent mismatch above. |
| Micah | 0.79 | 0.89 | 1.08 | User reported this one looked good, showing that these ratios alone do not predict acceptance. |
| StClaire | 1.48 | 1.02 | 1.31 | User reported this one looked good despite longer upper-arm and hand segments. |

Do not globally scale these meshes toward Harry. Preserve the target's own bone offsets and use Harry's animated rotation/pose changes relative to the Harry rest pose. Decode and verify the full bind transforms and skin influence/palette streams before generating replacement assets.

## Special cases and current-map correction

- Pusca's `HandCenterL/R` extra bones are mapped by the existing profile to Harry's matching left/right hand as nearest mapped parents (`B6973A6F.csv`). They do not fall back to the forearms. This corrects the earlier U11 note; the in-game arm issue remains unexplained by that mapping.
- `mcallister_dead` has no rigged skin references in the PC model archive, so there is no Harry-rig correspondence to calculate for that static mesh.
- The `Supai` rig uses a different `Point_*` naming system; no safe Harry match was inferred.
- `snbowler` has a rig record, but a matching full-quality PC model was not confirmed.
- Quickclaw's rig is quadruped and is excluded from this humanoid map.

## Recommended retarget order

1. Keep the exact-rig set as direct resource choices; it needs no skeleton translation.
2. Use Generic Native or Renegade Native as the first NPC pose-transfer target: their core rig data matches exactly across the pair and several related variants, which gives a clean, reusable baseline. Their median core segment ratio is 0.983. Pusca and Shaman have medians closer to 1, but Pusca has unresolved arm deformation and Shaman has large lower-leg position outliers.
3. Retain the already-good Micah and StClaire maps as visual controls; their successful result shows raw proportions should not be forced to Harry's.
4. Decode the remaining 144 bytes in each 156-byte joint record and the model's bind/influence/palette data. Validate the full matrix interpretation against Harry, Nicole Player, and Native Athlete before applying offsets to Leech, Mole, Native Chief, Bittenbinder, Pusca, Graham, or Spinja.
5. Handle missing spine bones by distributing or collapsing Harry's motion along the target's available spine chain. Handle Graham's thigh-parent difference explicitly. Test Spinja's animation pose separately from its skin bind.

## Data files

- [Harry-to-humanoid bone crosswalk](rig-research/harry-to-humanoid-bone-map.csv): per-Harry-bone destination, match method, accessory-bone flag, hierarchy compatibility, and root-relative rest position delta.
- [Parent-child translation candidates](rig-research/harry-to-humanoid-segment-offsets.csv): source/target segment vectors and their XYZ differences for compatible body links.
- [Per-model summary](rig-research/harry-to-humanoid-summary.csv): target rig size, body direct/fallback counts, accessory direct/fallback counts, full-rig direct count, core coverage, parent-chain match, and median segment ratio.

## Provenance

- Read source: `D:\Games\Pitfall - TLE - disposable\Game\data\characte.arc`; model names and existing mesh maps were cross-checked against `models.arc` and `D:\Games\Pitfall - TLE - disposable\Game\data\_Gizmo86-Humanoid-Retargeting\manifest.json` / `maps\B6973A6F.csv`.
- Rig records were read from a fresh extraction of the disposable archive. Parent/child lists and the first three floats of each 156-byte joint record were compared. No game archive, live process, or runtime memory was modified.
- The existing `CharacterRigReader` records the first three floats as candidate reference-pose positions and skips the remaining 144 bytes. Those remaining values, skin weights, and the model's palette semantics were not decoded in this research pass.
- Related findings: [U09 humanoid rig compatibility](RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md), [U11 humanoid mesh retargeting](RUNTIME-U11-HUMANOID-MESH-RETARGETING.md), and [U12 skeleton preview](RUNTIME-U12-SKELETON-PREVIEW.md).