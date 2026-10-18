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
| Leech | `leechmodel` | `E27FA508` | Harry | Retargeted test still has arm/hand deformation |
| Mole | `themole` | `712CB2E9` | Harry | Retargeted test still has arm/hand deformation; user notes broader body proportions |
| Native Chief | `chief` | `EA2B4CFC` | Harry | Retargeted test still has arm/hand deformation; user notes broader body proportions |
| Pusca | `pusca` | `B6973A6F` | Harry | Retargeted test still has arm/hand deformation |
| Renegade Native | `renegadenative` | `46E863CA` | Harry | Retargeted Native result pending the user's exact-variant retest |
| Shaman | `ShamanModel` | `4D0ADF40` | Harry | Retargeted; result not individually identified in the current report |
| Spinja | `spinjamodel` | `BF755D88` | Harry | Retargeted test leaves the legs in a seated pose |
| Henchman | `henchmanmodel` | `57966E68` | Harry | Retargeted; result not individually identified in the current report |
| Explorer 1 | `ExplorerModel` | `CE27FEF9` | Harry | Retargeted; result not individually identified in the current report |
| Explorer 2 | `explorermodel_type2` | `7DA47CF2` | Harry | Retargeted; result not individually identified in the current report |
| Explorer 3 | `explorermodel_type3` | `0AA34C64` | Harry | Retargeted; result not individually identified in the current report |
| Bush Ninja | `bushninja` | `8A0B3E7A` | Harry | Retargeted Native result pending the user's exact-variant retest |
| Renegade Bush Ninja | `renegadebushninja` | `F849ACBA` | Harry | Retargeted Native result pending the user's exact-variant retest |
| StClaire | `stClair` | `035980CA` | Harry candidate | User reports it looked good in the retargeted test |
| Generic Native | `genericnative` | `05C04BDC` | Harry candidate | Retargeted Native result pending the user's exact-variant retest |
| Bittenbinder | `bernardmodel` | `8874E1AE` | Harry candidate | Retargeted test still has arm/hand deformation; user notes broader body proportions |
| Micah | `micay` | `0954D8DF` | Nicole player path | User reports it looked good; Gizmo now retains the Nicole player selector for this appearance |
| Graham | `Pilot` | `7A4A9DE2` | Harry candidate | Retargeted test still has arm/hand deformation |
| Kevin McCallister - Dead Model (untested) | `mcallister_dead` | `BA009D9A` | Nicole candidate per prior mapping request | Full-quality resource exists; confirm rig and live test; this is the dead-model asset |

Retargeted profile assets are staged in the disposable copy and Gizmo verifies their exact hashes before enabling them. Visual results are recorded per choice above where the user's report identifies the name; the exact native variants that looked good remain pending a retest. A model key by itself does not rewrite skin palettes or skeleton indices.

The PC `models.arc` inventory has no `nichole_stage4`/Nicole Stage 4 entry. Gizmo therefore does not offer a Stage 4 choice. The missing asset is separate from the user's broken-mesh result for the available Nicole variants.

## Remaining model-import candidate

The external collection at `C:\Users\Nick\Downloads\Sort\PITFALL\06-blender-and-linked-textures\CHARACTERS\Pitfall_Characters.blend` still provides useful Blender-side references. Kevin is no longer classified as import-only because `mcallister_dead` exists in the PC model archive; that archive resource still needs rig/runtime validation. SnowBowler remains import-only until a full-quality PC player-model resource is found.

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

- PC resource presence and keys: disposable `D:\Games\Pitfall - TLE - disposable\Game\data\models.arc` and `index.ind`; all listing and CRC checks were read-only.
- Rig comparisons and counts: [U09 humanoid rig compatibility](RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md).
- External source collection: `Pitfall_Characters.blend` and adjacent character texture directories; inspected as read-only binary metadata. No Blender application was available during this pass, so object-to-armature links remain unverified.
- No game archive or runtime process memory was changed during this pass.
