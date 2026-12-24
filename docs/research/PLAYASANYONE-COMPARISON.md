# PlayAsAnyone reference and Gizmo86 character retargeting

Reviewed DaveUltra's public Gizmod 0.3.1 source at [commit 3f7ed7da](https://github.com/DaveUltra/ptle/commit/3f7ed7daabf9b6bbb19bcb2e7d13e4fb93948073), specifically [PlayAsAnyone](https://github.com/DaveUltra/ptle/tree/3f7ed7daabf9b6bbb19bcb2e7d13e4fb93948073/Mods/PTLE_Mods/src/PlayAsAnyone) and its character descriptions. The analysis did not run the plugin or change Pitfall. Prior Gizmo86 comparison: [live roster audit](../G86-36-LIVE-ROSTER-RETARGET-AUDIT.md).

## Implementation

PlayAsAnyone changes the player's appearance using a different character resource and model. It keeps Harry's animation/controller behavior, copies the game's Harry pose channels, remaps the channels to the replacement rig, applies character-specific pose adjustments, asks the native animation controller to compute the model matrices with the replacement character resource, and temporarily supplies that resource when rendering. It preserves Harry's right-hand hold matrix (joint 71) in the original palette. Configuration selects one disguise at plugin enable. NPC disguise code and level-load tracking exist as well; parts of the inverse/alternate mapping and final-pose wrappers are still unfinished.

Gizmo86's existing path builds a model/rig-validated GZRT profile from archive data and transfers the live actor pose through both hierarchies at the player-owned draw. Ground contact, facing, target bind positions, and connection to the actual active actor are explicit concerns. The most useful reference improvements are the manually identified joint aliases and the character-specific torso/neck corrections. Directly substituting an engine controller or applying its fixed-address hooks requires separate build and lifetime evidence.

## Copied PC rig comparison

Read-only comparison against the RC157 disposable copied characte.arc (SHA-256 222e745eb4603b28be3eaeb5a7ba228df69edd89a0448906adae13ab7dc4e669). Harry's rig has 76 joints. The reference's declared character rig keys resolve to the following real archive entries. Unique-name candidates normalize only numeric biped prefixes, matching the relevant generic Gizmo profile rule. Counts compare against Harry even for Micay, whose accepted Gizmo route currently uses Nicole's Harry-compatible rig.

| Character | Rig joints | Explicit source map length | Nonnegative reference links | Name-match candidates | Reference agrees | Additional reference aliases | Disagreement |
|---|---:|---:|---:|---:|---:|---:|---:|
| Chief | 73 | 73 | 53 | 35 | 35 | 18 | 0 |
| Micay | 65 | 65 | 54 | 35 | 35 | 19 | 0 |
| Spinja | 52 | 52 | 46 | 36 | 36 | 10 | 0 |
| Bittenbinder | 61 | 61 | 53 | 35 | 35 | 18 | 0 |
| Bush Ninja | 70 | 70 | 45 | 36 | 35 | 9 | 1 |
| Leech | 63 | 63 | 59 | 55 | 55 | 4 | 0 |
| Shaman | 53 | 53 | 44 | 35 | 35 | 9 | 0 |
| Mole | 60 | 1 | 1 | 35 | 1 | 0 | 0 |

The alias evidence is especially useful for Chief's differently named eye/face bones, Bittenbinder's brows, eyes and facial joints, and the finger and toe terminal nodes for Leech, Shaman, and Spinja. Bittenbinder combines additional spine and neck segments. Micay performs a different spine/neck adjustment and root-position offset. These operations use the source mod's local-pose conventions; they must be interpreted against Gizmo's target-pivot solver before adoption.

Harry's right-hand hold is also a known Gizmo seam. The [StClair attachment and contact evidence](../rig-research/STCLAIR-ATTACHMENT-AND-CONTACTS.md) records a user-accepted canteen grip transport from Harry's hand frame to the target hand frame; preserve that per-character baseline. Bush Ninja's right-hand attachment is a clear difference. The reference maps it to Harry's hand joint rather than Harry's same-named hold joint; its mapping also reuses a source index. This is an experimental attachment decision, so Gizmo's current item readback and hand attachment should be measured before replacing the current mapping. The Mole reference map is only one element even though the class declares 60 bones, and the main disguise selector neither constructs nor selects Mole. It is unsuitable as a complete Mole profile. The seven active reference characters are a useful comparison subset of Gizmo's larger roster.

## Recommended next implementation and acceptance

- Use the copied rig identities and verified semantic aliases to test a separate target-specific profile for Chief or Bittenbinder. Keep the current name mapping and actor ownership guards.
- Compare rest-pose and animated matrices for the added aliases, torso/neck chain, head orientation, and hand hold. Avoid mapping arbitrary unmatched accessory bones or transferring terminal-node translations without evidence.
- Evaluate the character-specific pose correction in Gizmo's own coordinate system and compare existing real contact/attachment evidence. Preserve the selected gameplay rig and current StClair/Micah baseline.
- Test the resulting profile on a disposable save for idle, run, jump, crouch, ledge, item equip, level transition and a realtime cutscene. Record model identity, rig identity and owner. The reference code does not establish ground contact, cutscene actor coverage or native NPC control in Gizmo.

Source links: [main plugin](https://github.com/DaveUltra/ptle/blob/3f7ed7daabf9b6bbb19bcb2e7d13e4fb93948073/Mods/PTLE_Mods/src/PlayAsAnyone/PlayAsAnyone.cpp), [character mappings](https://github.com/DaveUltra/ptle/tree/3f7ed7daabf9b6bbb19bcb2e7d13e4fb93948073/Mods/PTLE_Mods/src/PlayAsAnyone/Characters).


## Gizmo integration

The managed GZRT packet builder now adds independently derived semantic links for six exact model/rig pairs: Chief, Bittenbinder, Leech, Bush Ninja, Shaman, and Spinja. The source is the 76-joint Harry rig. Unique anatomical endpoints require the matching parent joint, and the accepted facial aliases require their measured head/jaw hierarchy. Existing direct-name links and target-rest pivot handling remain authoritative, including the existing Bush Ninja hold channel. Micah/Nicole and StClair retain their existing switching paths. This integration deliberately avoids transplanting the reference plugin's hardcoded native addresses, controller substitution, local-pose operations or unfinished Mole map. Visual in-game verification of the newly mapped channels is pending.
