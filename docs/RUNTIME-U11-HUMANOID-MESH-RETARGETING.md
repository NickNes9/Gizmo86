# U11 humanoid mesh retargeting

Recorded 2026-10-15. This report follows the broken player-model swaps reported for Nicole clothing variants and humanoid NPC candidates. Static archive data was analyzed, a reversible fixed-size retarget profile was generated, and the profile was applied to the disposable PC copy only. The game was not launched for a visual acceptance test in this step.

## Finding

The broken meshes are consistent with a joint-index mismatch. The player refresh changes the model resource while its player-compatible rig remains Harry's 76-joint layout. The affected mesh streams contain 16-bit references into each model's original character rig. Replacing a model key alone leaves those references pointing at different joints in Harry's layout, producing stretched or misplaced body parts.

The repair maps each source joint to the Harry player rig by normalized bone name. When a character has an unmatched helper, face, clothing, or accessory joint, the retargeter assigns it to the nearest mapped ancestor. `Bip02` names are normalized to the `Bip01` family before matching. The tool rewrites only the two-byte joint index in model command-1 records. It preserves command tags, vertex data, weights, transforms, materials, chunk layout, and model byte length.

This method reproduces the already-staged Nicole Snow Gear to NicolePlayer mapping byte-for-byte (SHA-256 `A48BBF720C4FA2FC8558B27F0FCA557147D91F7A34772755F20AFD868626DA78`). That is a useful known-answer check for the decoder and mapping. It does not prove every new character's animation, attachments, or complete player-resource bundle works in game.

## Retargeted candidates

`Changed / refs` counts the command-1 joint references rewritten by the tool. Every source reference was within its source rig, every output reference is within Harry's target rig, and each output retained the source model's exact length.

| Choice | Model resource | Source rig used | Changed / refs | Evidence |
|---|---|---|---:|---|
| Nicole Stage 1 | `nichole` | `Nichole`, 68 joints | 165 / 236 | Named rig |
| Nicole Stage 2 | `nichole_stage2` | `nichole_stage2`, 68 joints | 168 / 242 | Named rig; same joint order as Stage 1 |
| Nicole Stage 3 | `nichole_stage3` | `Nichole`, 68 joints | 183 / 275 | Inferred; no matching rig record |
| Nicole Stage 5 | `nicole_stage5` | `Nichole`, 68 joints | 180 / 274 | Inferred; no matching rig record |
| Nicole Stage 6 | `nichole_stage6` | `Nichole`, 68 joints | 170 / 250 | Inferred; no matching rig record |
| Nicole Snow Gear | `nichole_snowgear` | `Nichole`, 68 joints | 177 / 248 | Reproduces the existing known-answer patch |
| Leech | `leechmodel` | `Leech`, 63 joints | 121 / 171 | Named rig |
| Mole | `themole` | `Mole`, 60 joints | 106 / 137 | Named rig |
| Native Chief | `chief` | `chief`, 73 joints | 261 / 372 | Named rig; `Bip02` normalization |
| Pusca | `pusca` | `Pusca`, 74 joints | 178 / 178 | Named rig |
| Renegade Native | `renegadenative` | 52 joints | 90 / 90 | Named rig |
| Shaman | `ShamanModel` | 53 joints | 142 / 142 | Named rig |
| Spinja | `spinjamodel` | 52 joints | 103 / 103 | Named rig |
| Henchman | `henchmanmodel` | 52 joints | 111 / 141 | Named rig |
| Explorer 1 | `ExplorerModel` | 53 joints | 96 / 141 | Named rig |
| Explorer 2 | `explorermodel_type2` | 53 joints | 92 / 137 | Named rig |
| Explorer 3 | `explorermodel_type3` | 53 joints | 104 / 149 | Named rig |
| Bush Ninja | `bushninja` | 70 joints | 113 / 115 | Named rig |
| Renegade Bush Ninja | `renegadebushninja` | 70 joints | 265 / 274 | Named rig |
| StClaire | `stClair` | 64 joints | 153 / 153 | Named rig |
| Generic Native | `genericnative` | 52 joints | 93 / 93 | Named rig |
| Bittenbinder | `bernardmodel` | 61 joints | 110 / 159 | Named rig |
| Micah | `micay` | 65 joints | 118 / 158 | Named rig |
| Graham | `Pilot` | 63 joints | 217 / 252 | Named rig |

Nicole Stage 3, 5, and 6 are provisional: the PC archives have no corresponding named skeleton records. Their references fit the 68-joint Nicole layout, so that layout was used to produce reversible candidates. Stage 4 has no matching model entry in the PC archive and cannot be repaired from the available files.

The other biped candidates have named source rigs. Their body joints map by name; extra joints with no Harry counterpart fall back to the nearest mapped parent. Inspect their per-character CSV maps before assuming facial or accessory animation will look correct.

## Cases this repair does not address

- `Native Athlete` already has Harry's exact player joint order, so no mesh edit is needed.
- `Harry Super` also already has Harry's joint order. Its invisible result is a separate visibility/resource problem, not a joint-index mismatch.
- `mcallister_dead` has no command-1 skin-joint references and no matching character rig in the PC archive. It is a static dead-body mesh; reindexing cannot make it playable.
- The missing `SnowBowler` candidate has no full model/rig pair in the PC archive.

## Disposable profile and rollback

The profile lives at `D:\Games\Pitfall - TLE - disposable\Game\data\_Gizmo86-Humanoid-Retargeting`. It contains the pre-change payload for every candidate, the retargeted payloads, per-model CSV bone maps, a hash/offset manifest, and an apply/restore script. Applying it changed 23 of 24 model entries; Snow Gear already matched the known-answer target. The `models.arc` length stayed `236,917,119` bytes, and the archive table still parses with the original offsets and sizes.

With Pitfall closed:

- Apply or verify the profile: `powershell -ExecutionPolicy Bypass -File .\Apply-Profile.ps1 -Action Apply`
- Restore the exact state captured before this batch: `powershell -ExecutionPolicy Bypass -File .\Apply-Profile.ps1 -Action Restore`

The script refuses unknown mesh hashes, validates every payload before writing, uses an atomic same-volume archive replacement, verifies all 24 ranges afterward, and rolls back if verification fails. An isolated fixture run applied and restored all ranges while preserving a sentinel byte outside the model entries and the overall archive length. No game assets or modified archives are committed to the source repository.

## Gizmo guard

The experimental character options in Gizmo now verify the selected install's exact `models.arc` entry name, resource key, and retargeted payload hash before sending the character selection to game memory. This prevents an unpatched install from silently reusing the broken mesh. Harry Super and the static Kevin mesh receive explicit explanations instead of being treated as retarget candidates.

## In-game validation still needed

The retargeted assets have only passed structural and archive checks. Test one choice at a time in the disposable game: idle, walk/run, jump, crouch, equip/use an item, enter a new area, then return to Harry. Stage 3, 5, and 6 Nicole variants deserve extra scrutiny because their source joint-name lists were inferred. If deformation persists, investigate mesh bind matrices, per-chunk joint palettes, and the second player-associated resource rather than adding more name aliases.

## User visual test update (2026-10-15)

The user reports that the retargeted Harry and available Nicole choices now look good. Nicole Stage 4 is still missing from the PC archive. Micah and StClaire also looked good. Micah should use the Nicole player path while keeping its own `micay` model resource; Gizmo now sets the Nicole selector for Micah as well, so the normal player recreation path can retain that choice across area loads. This path change still needs an in-game area-transition confirmation.

The retargeted Leech, Mole, Bittenbinder, Native Chief, Pusca, and Graham choices still show arm/hand problems. Mole, Bittenbinder, and Native Chief have broader authored proportions than Harry. The 156-byte joint records contain candidate transform data, but this reader only skips those records; their complete layout and relationship to mesh bind data are not decoded. Do not scale those characters toward Harry's silhouette based on the current evidence.

A read-only sample of the first three float fields stored with the left arm joints gives these X coordinates for upper arm / forearm / hand: Harry `0.539 / 1.274 / 2.018`; Mole `0.851 / 1.666 / 2.560`; Bittenbinder `0.959 / 1.689 / 2.605`; Native Chief `0.904 / 1.853 / 2.898`; Graham `0.959 / 1.688 / 2.552`; Leech `0.432 / 1.383 / 2.214`; Pusca `0.457 / 1.072 / 1.996`; StClaire `0.770 / 1.523 / 2.512`; Micah `0.469 / 1.125 / 1.937`. The user reports StClaire and Micah looked good despite one or more coordinates extending farther than Harry, while Leech and Pusca still had issues despite closer values. This is comparative raw data only: the 156-byte record layout is not fully decoded, and these values are not a proven body-width measurement. The comparison rules out a single arm-span scale factor as the fix; investigate bind/rest transforms and mesh influence data instead.

The parent links in the generated maps also match Harry's clavicle-to-upper-arm-to-forearm-to-hand chain for the tested source rigs. Pusca's extra `HandCenterL/R` bones are the exception: both fall back to their forearm. Neck/head parent links differ on several rigs, including Micah and StClaire, which looked good in the user's test, so that difference alone does not explain the arm results. The primary arm chain is not simply mapped to the wrong named bones.

Some Native variants looked good, while some masked variants had larger issues; the user will retest to identify the successful names. Spinja's legs remained in a seated pose, which points to an animation/pose mismatch in addition to any skinning issue. The current index-only remap does not adjust rest transforms, per-vertex weights, or animation data. These remain separate investigation paths.

## Provenance

- Source: `D:\Games\Pitfall - TLE - disposable\Game\data\models.arc` and `characte.arc`; the model entries were re-extracted from the current disposable archive before profile creation.
- Rig findings and candidate inventory: [U09 humanoid rig compatibility](RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md).
- Implementation: `CharacterRigReader`, `ModelRigRetargeter`, and the `gizmo86 model retarget` CLI command.
- Profile creation preserved exact current entry payloads as rollback data; the user-installed/main game copy was not changed.
