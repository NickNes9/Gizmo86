# Playable character retargeting and face attachments

This note records the current PC model/rig evidence and the implementation rules used for humanoid retargeting. “Rigged in the archive” means a model has a named bone relationship; it does not mean the character has passed a live gameplay run.

## Rigid mask bones

| Model resource | Source rig bone | Source parent | Mesh parts using it | Harry target joint |
|---|---|---|---:|---|
| `ShamanModel` | `Bone_Mask` (31) | `Bip01 Head` (29) | 1 | `Bip01 Head` (38) |
| `renegadenative` | `Face_MaskBone` (31) | `Bip01 Head` (29) | 2 | `Bip01 Head` (38) |
| `genericnative` | `Face_MaskBone` (31) | `Bip01 Head` (29) | 2 | `Bip01 Head` (38) |
| `bushninja` | `Face_MaskBone` (32) | `Face` (31) | 2 | `Bip01 Head` (38) |
| `renegadebushninja` | `Face_MaskBone` (32) | `Face` (31) | 6 | `Bip01 Head` (38) |
| `spinjamodel` | `Face_MaskBone` (33) | `Bip01 Head` (31) | 1 | `Bip01 Head` (38) |

The Bush Ninja rigs have an intermediate `Face` helper, but Harry's player rig has no matching helper. Harry has no bone literally named `Face`; index 38 is `Bip01 Head`. The game format here exposes weighted model-to-bone references rather than a per-model hierarchy to rewrite. Gizmo therefore preserves each source rig's original parent relationship and redirects the mask mesh's palette reference to Harry's head joint. This is an effective rigid attachment in the player rig, not a literal hierarchy edit or a bind-pose correction. `ModelRigRetargeter` applies it as an explicit mask rule before generic name/parent matching.

The same palette-mapping pass now recognizes unique, clear cross-rig aliases for facial joints (jaw, upper/lower lip, left/right eye, brow, and lip). An alias is used only when the source semantic is unique and the target resolves to one joint, optionally disambiguated by its mapped parent. If a rig has several candidate controls for the same semantic, Gizmo falls back to the nearest mapped ancestor instead of arbitrarily merging them. This helps rigs such as Explorer, Graham/Pilot, Micah, Pusca, and Native variants whose face joints use different labels from Harry's. Palette mapping alone does not invent facial animation channels or change a character's bind pose.

## Bind-pose transfer implementation (2026-11-28)

The CLI retargeter now has an opt-in `--bind-pose` mode. It bakes weighted mesh positions and packed normals from the source rig's rest pose into the target rig's rest pose before palette indices are changed. The default `model retarget` behavior remains index-only for compatibility. This is a geometry transformation available to the reversible profile workflow; it has not yet been applied to the disposable game archive or visually accepted in game. Details and the current packed-normal evidence are in [U18 bind-pose transfer](RUNTIME-U18-BIND-POSE-BAKE.md).

Related records that are not part of this playable-mask rule:

- `scarecrowHA` has `native_mask03` (1) under `TargetRoot` (0). It is a separate static asset, not a humanoid roster choice.
- `snbowlermodel` has `Face_MaskBone` (32) under `Bip01 Head` (30), but the Snow Bowler player resource bundle is not verified as complete.
- Native Chief’s `Bone_Headdress` is not named as a mask; it remains a head accessory candidate and is not forced through the mask rule.
- `Native Athlete` shares Harry's 76-bone layout and does not need palette reindexing for the mask rule.

## Roster scope and limits

The reversible PC profile covers model-palette retargeting for the available humanoid choices, including Nicole variants, Leech, Mole, Native Chief, Pusca, Renegade Native, Shaman, Spinja, Henchman, three Explorer models, Bush Ninja variants, StClair, Generic Native, Bittenbinder, Micah, and Graham/Pilot. Harry Super is a visibility/resource problem rather than a joint-index mismatch. Kevin’s dead model is static and has no skin-joint references. Nicole Stage 4 is absent from the PC archive. Native Athlete already uses Harry’s 76-joint order.

The older offline palette rewrite fixes bone-index compatibility only. It does not repair different bind poses or proportions, so the earlier reports of shoulder/arm/hand issues remain real limitations. StClair uses a separate runtime render-rig path and should not be replaced with the generic palette patch. Every roster choice must be evaluated independently for idle, run, jump, crouch/roll, ledge actions, item use, cutscenes, and a level transition before it can be called playable.

## Selected-install guard

### Live native rigs for the PC roster

The Windows live character switch now builds native-rig profiles for 23 additional model entries. The original payload fingerprints come from the saved original ranges in the disposable profile manifest. The launcher opens the selected installation's archives read-only, checks the original model hash and skin palette, then resolves the separate rig resource key from `characte.arc`. The native helper's GZRT v6 packet puts the rig key after the two bind hierarchies. StClair retains its v2–v5 path and existing contact and facing corrections.

The helper verifies the target rig's resource identity and bone count, builds its render palette from the live gameplay pose, and routes that palette to the current player draw. Harry or Nicole retains the gameplay rig. The selected mesh uses its original bone weights and hierarchy, including any rigid mask branches. The helper estimates facing alignment from the two mapped toe positions in each bind pose and uses the existing toe-based rest placement. Per-character facing, animation, foot contact, item alignment, and realtime cutscenes still need gameplay acceptance.

The 23 entries are the six Nicole variants, Leech, Mole, Native Chief, Pusca, Renegade Native, Shaman, Spinja, Henchman, the three Explorer variants, both Bush Ninja variants, Generic Native, Bittenbinder, Micah, and Graham/Pilot. Harry Super still has a visibility problem. Kevin's dead model is static. Nicole Stage 4 and Snow Bowler still need a suitable PC player model.

Use the full 76-joint `nichole_AS_HARRY` source rig for the Nicole appearance path and Micah. The earlier 40-name comparison was a subset. The newer [palette map](data/model-bone-palette-map.csv) lists 67 as the highest palette index for each of the six original Nicole variants, within their 68-joint target rigs.

Gizmo validates the model and its palette when sending a live character change. Launch uses the game's default character. The disposable copy was restored to the original model ranges after the archive bake experiment. That experiment and its backups are documented in [U18](RUNTIME-U18-BIND-POSE-BAKE.md).

## Source data

- `docs/data/model-bone-palette-map.csv` — model parts, source rig bone indices, and source parent names.
- `docs/data/roster-face-rig-inventory.csv` — runtime roster names, rig associations, head and face bone names.
- `RUNTIME-U11-HUMANOID-MESH-RETARGETING.md` — reversible mesh-palette profile provenance and per-character outcomes.
- `RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md` — runtime pose transfer details and StClair’s separate render path.
