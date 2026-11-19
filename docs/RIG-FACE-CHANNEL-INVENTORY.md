# Native head and face rig inventory — 2026-10-25

This report compares the native rigs associated with every model choice listed in the runtime roster. It is an offline archive-name inventory; it does not alter retarget settings or prove that a named control deforms the face correctly.

## Results

- The roster contains 31 choices. Thirty resolve to a native rig through the current asset lookup. `mcallister_dead` is the one unresolved resource and remains untested.
- Harry's `harrymodel` and Nicole's `nichole_as_harry` each resolve to a 76-bone rig with the same 14 head/neck/face-token names in the archive records.
- StClair resolves to a 64-bone native rig. It shares exact `Bip01 Neck` and `Bip01 Head` names with Harry, while its face controls use different names: `BONE_Brow_Left_01`, `BONE_Brow_Right_01`, `BONE_Eye_Left_01`, `BONE_Eye_Right_01`, `BONE_Eyelids_01`, `BONE_Jaw_01`, and four `BONE_Lip_*_01` controls. The exact-name comparison therefore finds no Harry counterpart for those ten StClair face-specific controls.
- Bernard/Bittenbinder's 61-bone `bernard` rig also has differently named brow, eye, eyelid, jaw, and lip controls. The full roster table records exact native names and any exact-name overlap for every choice.

This supports keeping StClair's own skeleton and using a deliberate semantic face-channel map for the named controls. A name resemblance such as Harry `L_EyeBrowBone` versus StClair `BONE_Brow_Left_01` is a candidate correspondence, not a verified mapping. The inventory does not change the accepted runtime baseline.

## Reproducible artifacts

- [`roster-face-rig-inventory.csv`](data/roster-face-rig-inventory.csv): one row per runtime roster choice, with model, resource key, rig association, bone count, native head/face names, exact name overlap, and source fingerprints.
- [`Export-RosterFaceRigInventory.ps1`](../scripts/research/Export-RosterFaceRigInventory.ps1): regenerates the table from the current schema-19 lookup and the roster document.
- Source roster: [`RUNTIME-U10-PLAYABLE-CHARACTER-ROSTER.md`](RUNTIME-U10-PLAYABLE-CHARACTER-ROSTER.md).
- Source archive lookup: [`Current Release asset snapshot`](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json), SHA-256 `15DB1339ABF67B226EE98B506C464AC1A1A614EC636CE57C6A494A18FCCD16A9`.

The name-token inventory is intentionally conservative. It does not infer bone semantics from numeric indices, use weights to claim facial influence, or imply that animation channels are safe to transfer.
