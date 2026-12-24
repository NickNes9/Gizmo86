# Playable character roster and retarget status

Recorded 2026-10-15 and updated with the user's visual test results. This document separates PC runtime model resources from characters present only in the external Blender collection. An archive model entry proves that the resource exists; it does not prove that it is a valid player skin or shares Harry's rig.

## Mapping rule

- Default Harry appearances use the Harry player rig.
- Nicole appearances use the Nicole player appearance/flag path. Micah (`micay`) also uses that player path by user request; its visible appearance resource remains Micah. Only `nichole_as_harry` is confirmed to use the same 40 named animation bones as Harry; the clothing-stage models remain experimental until fully checked.
- Other humanoid candidates target the default Harry player actor, but currently retain their own resource rig. A model-resource switch is not a skeleton remap. The experimental label is intentional until skin weights, bone hierarchy, bind transforms, attachments, and runtime behavior are validated.
- Quickclaw is excluded from the player choices because it is quadrupedal.

## Runtime choices currently exposed in Gizmo

All hashes below were independently calculated as CRC-32 of the uppercase resource name and checked against the `Models` section of the disposable PC `index.ind`. The listed full-quality model entry exists in the disposable PC `models.arc`; `_lod` variants were not selected.

| Gizmo choice | PC model resource | Resource key | Intended player target | State |
|---|---|---:|---|---|
| Pitfall Harry | `harrymodel` | `C9252A08` | Harry | Existing supported choice |
| Nicole | `nichole_as_harry` | `7BBEDDE3` | Nicole | Existing supported choice; exact Harry bone-name/order match |
| Old School Harry | `harrymodel_original` | `BF8D2C68` | Harry | Existing cheat choice |
| Native Athlete | `nativeathletemodel` | `182A7689` | Harry player / Native Outfit path | Runtime-confirmed existing choice |
| Harry Super | `harrymodel_super` | `C51DB329` | Harry | User observed invisible; live request blocked pending fix |
| Harry Snow Gear | `harrymodel_snowgear` | `94DB2F98` | Harry | Experimental exact-rig variant |
| Nicole Stage 1 | `nichole` | `C140A75E` | Nicole | User reports the retargeted Harry/Nicole choices looked good; Stage 4 is absent from the PC archive |
| Nicole Stage 2 | `nichole_stage2` | `FD2D7939` | Nicole | User reports the retargeted Harry/Nicole choices looked good; Stage 4 is absent from the PC archive |
| Nicole Stage 3 | `nichole_stage3` | `8A2A49AF` | Nicole | User reports the retargeted Harry/Nicole choices looked good; Stage 4 is absent from the PC archive |
| Nicole Stage 5 | `nicole_stage5` | `83C118D3` | Nicole | User reports the retargeted Harry/Nicole choices looked good; Stage 4 is absent from the PC archive |
| Nicole Stage 6 | `nichole_stage6` | `FA40BD20` | Nicole | User reports the retargeted Harry/Nicole choices looked good; Stage 4 is absent from the PC archive |
| Nicole Snow Gear | `nichole_snowgear` | `68706640` | Nicole | User reports the retargeted Harry/Nicole choices looked good; Stage 4 is absent from the PC archive |
| Leech | `leechmodel` | `E27FA508` | Harry | Session A: hands are misplaced and feet penetrate the ground |
| Mole | `themole` | `712CB2E9` | Harry | Session A: hands are misplaced and feet penetrate the ground; user notes broader body proportions |
| Native Chief | `chief` | `EA2B4CFC` | Harry | Session A: shoulder alignment is wrong; user notes broader body proportions |
| Pusca | `pusca` | `B6973A6F` | Harry | Session A: shoulder alignment is wrong |
| Renegade Native | `renegadenative` | `46E863CA` | Harry | Retargeted Native result pending the user's exact-variant retest |
| Shaman | `ShamanModel` | `4D0ADF40` | Harry | Session A mesh/pose group reported broken; looked less broken after a level change, but not fixed |
| Spinja | `spinjamodel` | `BF755D88` | Harry | Session A mesh/pose group reported broken; prior report noted legs in a seated pose |
| Henchman | `henchmanmodel` | `57966E68` | Harry | Retargeted; result not individually identified in the current report |
| Explorer 1 | `ExplorerModel` | `CE27FEF9` | Harry | Session A: shoulder alignment is wrong |
| Explorer 2 | `explorermodel_type2` | `7DA47CF2` | Harry | Session A: shoulder alignment is wrong |
| Explorer 3 | `explorermodel_type3` | `0AA34C64` | Harry | Session A: shoulder alignment is wrong |
| Bush Ninja | `bushninja` | `8A0B3E7A` | Harry | Retargeted Native result pending the user's exact-variant retest |
| Renegade Bush Ninja | `renegadebushninja` | `F849ACBA` | Harry | Retargeted Native result pending the user's exact-variant retest |
| StClaire | `stClair` | `035980CA` | Harry candidate | User reports it looked good in the retargeted test |
| Generic Native | `genericnative` | `05C04BDC` | Harry candidate | Session A Native/mesh group reported broken; exact Native variant not identified |
| Bittenbinder | `bernardmodel` | `8874E1AE` | Harry candidate | Session A: shoulder alignment is wrong; user notes broader body proportions |
| Micah | `micay` | `0954D8DF` | Nicole player path | User reports it looked good; Gizmo now retains the Nicole player selector for this appearance |
| Graham | `Pilot` | `7A4A9DE2` | Harry candidate | Session A: model reported totally broken, but feet contact the ground |
| Kevin McCallister - Dead Model (untested) | `mcallister_dead` | `BA009D9A` | Nicole candidate per prior mapping request | Full-quality resource exists; confirm rig and live test; this is the dead-model asset |

Retargeted profile assets are staged in the disposable copy and Gizmo verifies their exact hashes before enabling them. Visual results are recorded per choice above where the user's report identifies the name; the exact native variants that looked good remain pending a retest. A model key by itself does not rewrite skin palettes or skeleton indices.

The PC `models.arc` inventory has no `nichole_stage4`/Nicole Stage 4 entry. Gizmo therefore does not offer a Stage 4 choice. The missing asset is separate from the user's broken-mesh result for the available Nicole variants.

## Remaining model-import candidate

The external collection at `<local-path>` still provides useful Blender-side references. Kevin is no longer classified as import-only because `mcallister_dead` exists in the PC model archive; that archive resource still needs rig/runtime validation. SnowBowler remains import-only until a full-quality PC player-model resource is found.

| Requested character | Current PC archive evidence | Roster decision |
|---|---|---|
| SnowBowler | Challenge head and textures; no full player body resource found | Keep listed as a humanoid candidate; needs a verified/exported PC model |
| Quickclaw | Full game model exists, but it is quadrupedal | Excluded from humanoid player choices per the user's scope |

“Native Athlete” remains the existing confirmed appearance. The Nicole clothing variants stay documented as separate source meshes, but their direct player swaps are blocked after the broken-mesh report. Kevin's default target is Nicole per the earlier mapping request; his dead-model resource has not been validated against the Nicole skeleton.

## Work still required for true playable retargeting

1. Decode the PC model skin palette and the character hierarchy mapping, then validate Harry's source indices against named bones.
2. Produce a reusable remap from each candidate's source rig onto the Harry player skeleton, preserving vertex weights and bind transforms; map Nicole variants onto the Nicole player rig where appropriate.
3. Verify the imported Kevin mesh's armature binding and convert/package it as a PC model resource in the disposable copy.
4. Validate each candidate in-game for deformation, animation, movement, collision, camera, attachments, inventory, and area-transition persistence before removing its experimental label.

## 2026-10-15 retargeted model test update

The user reports that the Harry and available Nicole choices looked good after retargeting. Nicole Stage 4 remains absent from the PC archive. Micah and StClaire also looked good; Micah is now configured to recreate through Nicole's player-selection path while retaining the `micay` appearance resource. Area-transition persistence for Micah still needs confirmation.

The user's retargeted-model test still showed arm/hand issues on Leech, Mole, Bittenbinder, Native Chief, Pusca, and Graham. Mole, Bittenbinder, and Native Chief have visibly broader proportions than Harry. Treat that silhouette as an authored character difference to preserve; it does not by itself indicate a bad bone-name match. The user also reports that some Native variants looked good, some masked Native variants had larger issues, and Spinja's legs stayed in a seated pose. The exact successful Native variant names are pending another test.

The current retargeter changes joint indices but does not transform the source rest pose, skin weights, or per-bone bind data. Further arm/hand work therefore needs a pose/skinning analysis, and Spinja needs an animation-compatibility check; adding arbitrary name aliases is not supported by this evidence.

## Provenance

- PC resource presence and keys: disposable `<local-path> - TLE - disposable\Game\data\models.arc` and `index.ind`; all listing and CRC checks were read-only.
- Rig comparisons and counts: [U09 humanoid rig compatibility](RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md).
- External source collection: `Pitfall_Characters.blend` and adjacent character texture directories; inspected as read-only binary metadata. No Blender application was available during this pass, so object-to-armature links remain unverified.
- No game archive or runtime process memory was changed during this pass.

## 2026-11-29 carry-forward from the latest visual run

The user subsequently reported that character facing and ground locations were now acceptable. Treat the per-character yaw and ground-contact correction as accepted; do not ask for another check or replace it with a shared offset.

The remaining reports are separate: a switched character can look malformed until the player presses a key; a vine-swing transition can leave the alternate character model invisible while the camera follows the player; and switching while running can briefly spin the feet rapidly. These are live animation/actor-state issues, not evidence that the accepted ground offsets are wrong. No newer per-character failure evidence was supplied for individual roster members, so the older roster table above remains useful for identifying candidates but should not be used to override the later accepted location result.

The realtime cutscene actor is still unresolved for the reason in [G86-36 cutscene trace status](G86-36-CUTSCENE-ACTOR-TRACE-STATUS.md): the player-scoped retarget cannot safely be extended to all draws sharing a model resource. Capture one cutscene with a non-default character and correlate component, palette, rig, and draw identities before routing a separate actor. No build or runtime test was performed for this note.

## 2026-10-20 current acceptance update

The latest live StClair run confirms the StClair appearance is active and animated. The user confirmed the canteen now sits correctly in his hand. The latest pelvis-anchor retarget is accepted as much better, with a tiny residual jump and slight ground penetration; preserve this baseline and do not revert the rotation/root behavior that fixed roll, crouch, and ledge movement.

The user later reported that the Harry and available Nicole models worked well, Micah looked good on Nicole's player path, and StClair looked good. Nicole Stage 4 remains absent from the PC archive. Harry Super's earlier invisible result remains a separate unresolved resource issue; the later broad acceptance does not establish that specific choice.

Still reported for targeted retest/fix: Leech, Mole, Bittenbinder, Native Chief, Pusca, Graham/Pilot, and Explorers had arm/hand placement or proportion problems; Native Villager, Pilot, and Shaman showed broken meshes in the supplied screenshots; Spinja's legs remained in a seated pose; masked Native variants had larger issues. The exact Native variants that worked have not yet been identified. Nicole Stage 3's earlier broken-mesh report is superseded by the later user report that the available Harry/Nicole choices looked good.

StClair's current item attachment is accepted, but finger pose and the small ground-contact residual should be checked without disturbing its accepted animation behavior. Kevin McCallister's dead model still has no skin-joint references; it is not playable unless a separate rigged model is found or imported. SnowBowler still needs a verified PC player model, and Quickclaw remains excluded as a quadruped.

Session A follow-up: all tested Harry/Nicole/Micah/StClair reference choices passed. The selected character also remained selected after returning to the main menu and loading again. Leech and Mole have hand-placement and ground-contact faults; Bittenbinder, Native Chief, Pusca, and Explorer variants have shoulder-alignment faults; Graham is broken despite grounded feet. The Native/Shaman/Spinja mesh/pose group was reported broken; Shaman improved after a level change but still has no passing result. The exact Native variants and individual mesh/pose results were not named, so keep those outcomes at group level until identified.

The helper retains the selected experimental resource across actor recreation by checking the active actor/resource every 250 ms and refreshing only a self-consistent actor. That source path is present in native/d3d9proxy/live_character.h; user acceptance across the current package and a level transition remains part of this closeout.

## 2026-10-21 Harry Snow Gear structural candidate

Offline reader comparison found that `harrymodel_snowgear` resolves to the
existing Harry 76-bone rig. Its 76 target bones have direct, parent-compatible
name matches to the Harry source rig, with no fallback mappings. Both meshes
reference the same 59 unique global palette indices, all valid within the
76-bone rig; skin-weight data parses. The separate model has different mesh and
weight arrays, as expected for its clothing/appearance.

This is a deterministic identity profile, so it needs no guessed bone aliases,
segment scales, or offsets. The candidate already exists in Gizmo as
experimental. Keep that label until a live test confirms visibility, movement,
attachments, and area transitions. This static comparison is not gameplay
acceptance.

**Provenance:** the current PC `models.arc`/`characte.arc` candidate data was
read through Gizmo's offline model and rig readers by the roster audit. No
installed archive or game process was modified; no live test was performed.

## 2026-10-23 Archived retarget-map audit

The offline map review found that the older roster profile only rewrote mesh joint indices and preserved model bind transforms and weights. Core arm/hand names mostly correspond already; root and end-marker fallbacks are recorded per model. This does not prove compatible bind poses or skin influences, and does not replace the accepted StClair native render-rig route. No runtime mapping was changed. See [the detailed audit](ROSTER-RETARGET-AUDIT.md).
