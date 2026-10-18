# U12 skeleton preview

## Purpose

Show the corresponding character rig's reference-pose joints and hierarchy over each static model so limb proportions can be compared without making the user search the entire rig archive. This preview does not deform the mesh or prove that an association is correct.

## Coordinate evidence

The PC `characte.arc` reader previously skipped each 156-byte joint transform record. A read-only archive sweep found 268 character entries and 4,372 joints; the first three floats in every record are finite. Interpreting those values as model-space reference-pose positions produces close bounds for Harry's rig and full-quality `harrymodel`:

| Source | X | Y | Z |
| --- | --- | --- | --- |
| Harry rig | -3.0734 to 3.0943 | -0.6682 to 1.6753 | 0 to 5.9749 |
| `harrymodel` mesh | -3.1292 to 3.1217 | -0.6957 to 2.2018 | 0.0031 to 6.1411 |

That close match supports the joint-position interpretation and coordinate conversion used by the viewer. It does not decode the remaining 144 bytes of each record, skin weights, inverse-bind matrices, or animation tracks. The preview displays parent-to-child lines and joint markers in orange; it is a reference-pose diagnostic only.

## Viewer behavior

- The model pane loads and caches the adjacent `characte.arc` rigs.
- A unique normalized name match is selected automatically. Known archive aliases connect Explorer 2/3 to `explorer2`/`explorer3`, Generic Native to `native_gen`, and the Harry/Nichole Snow Gear meshes to their base rigs. Nicole stages 3, 5, and 6 use the documented base `Nichole` rig because no dedicated rig entry exists for those stages.
- The picker is collapsed by default. `Change rig...` exposes the full list after an automatic match; `Choose rig...` opens it only when no automatic match was found. Unknown models do not silently receive an unrelated rig.
- The status line distinguishes name matches, known archive aliases, inferred base-rig associations, and manual choices.
- Model-to-rig associations currently verified against the installed archive inventory and U09/U11 records:

| Model entry | Automatically selected rig | Match basis |
| --- | --- | --- |
| `harrymodel` | `Harry` | Name |
| `harrymodel_original` | `HARRYMODEL_ORIGINAL` | Name |
| `harrymodel_super` | `Harrysuper` | Name |
| `harrymodel_snowgear` | `Harry` | Known player rig |
| `nichole_as_harry` | `nichole_AS_HARRY` | Name |
| `nichole` | `Nichole` | Name |
| `nichole_stage2` | `nichole_stage2` | Name |
| `nichole_stage3`, `nicole_stage5`, `nichole_stage6` | `Nichole` | Inferred shared clothing rig |
| `nichole_snowgear` | `Nichole` | Known source rig |
| `nicholewchutemodel` | `NicholeWchuteModel` | Name |
| `leechmodel`, `themole`, `chief`, `pusca`, `renegadenative` | Matching named rig | Name |
| `ShamanModel`, `spinjamodel`, `henchmanmodel` | `Shaman`, `SpinjaModel`, `henchmanmodel` | Name after model suffix normalization |
| `ExplorerModel`, `explorermodel_type2`, `explorermodel_type3` | `Explorer`, `explorer2`, `explorer3` | Name / known variant aliases |
| `bushninja`, `renegadebushninja`, `stClair` | Matching named rig | Name |
| `genericnative` | `native_gen` | Known archive alias |
| `bernardmodel`, `micay`, `Pilot` | `bernard`, `micay`, `Pilot` | Name |
| `nativeathletemodel`, `snbowlermodel`, `Supai`, `quickclaw` | `nativeathletemodel`, `snbowler`, `Supai`, `quickclaw` | Name |

`mcallister_dead` has no matching character rig or skin-joint references in the PC model data, so the resolver leaves it unmatched rather than drawing an unrelated skeleton.
- A checkbox toggles the overlay. The selected rig's bone names and parent names appear in a scrollable list.
- Changing only the selected rig keeps the mesh, render mode, and camera state; the overlay is redrawn over the same mesh.
- If the character archive cannot be read, the model preview remains available and the pane reports the skeleton read error.

## User-reported model results to compare against the skeletons

The user marked Harry rig bones 16–18 (`BackPackBone`, `BackPFlapBone_1`, `BackPFlapBone_2`) and 73–75 (`SlingBone_1`–`SlingBone_3`) as unnecessary for the shared humanoid mapping. Treat them as optional accessory bones when comparing or building mappings for other characters; keep each character's own accessory bones when its mesh needs them.

The user's live-swap screenshots classify the current failures as follows. These are symptoms, not proof that each issue comes from a wrong skeleton association:

| Symptom | Model choices |
| --- | --- |
| Arms inside torso | Bittenbinder, Explorers, Native Chief, Pusca |
| Lower arms/hands too long | Leech, Mole, StClaire |
| Broken/distorted mesh | Nicole 3, Pilot, Shaman, Native Villager |
| Needs another look | Henchman |

Earlier observations also call out broader proportions on Bittenbinder, Native Chief, and Mole. Compare shoulder, elbow, wrist, and hand positions in the orange overlay before deciding whether a mesh needs a different rig or a later proportional retarget. The photos cannot determine weights or runtime model-to-rig links.

## Separate live-switch pose issue

The 2026-10-15 paired screenshots show an extremely narrow, side-on player immediately after a live character switch and a normal pose after a key press. The helper invokes the primary actor appearance-resource refresh on the keyboard-poll thread. The second character-associated resource and animation-pose refresh path have not been identified, so no additional memory writes are justified yet. See [CHEAT-LAUNCH.md](CHEAT-LAUNCH.md) for the current evidence and the next discriminating observation.

## Verification state

Source parses the joint positions, draws the optional orange skeleton overlay, automatically associates known model entries with rigs, keeps the full rig list behind an override control, exposes bone names, and displays archive-read errors even when no rig choices load. Focused renderer and view-model tests pass, and the Desktop app has been published to the canonical Gizmo86 output folder. No game assets or process memory were changed. Visual UI acceptance and the separate live-switch pose issue remain pending.

## Provenance

- PC archives and bounds: read-only inspection of `D:\Games\Pitfall - TLE - disposable\Game\data\characte.arc` and `models.arc`, using Gizmo's ARC and full-quality model readers.
- Live-switch appearance: the user's paired screenshots from 2026-10-15 and `native/d3d9proxy/live_character.h`'s verified resource-refresh path.
- Model symptom categories: the user's screenshots and labels from 2026-10-15.
