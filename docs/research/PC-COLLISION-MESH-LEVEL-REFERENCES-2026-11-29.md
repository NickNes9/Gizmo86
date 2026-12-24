# PC collision-mesh level references — 2026-11-29

## Result

The European PC `models.arc` contains named, non-skinned collision-purpose meshes, and a full scan of all 90 entries in the installed `levels.arc` found exact little-endian references to 18 of 19 known collision-mesh model IDs across seven levels. Seventeen referenced models have decoded triangles; one referenced model lacks decoded geometry. The references are outside the measured JBSP spatial-partition block. The later addenda identify their `EIGamePlatform` groups and transform fields. This establishes placed render-mesh references, but does **not** prove they match Havok's active collision shapes.

## Enclosing stream identified — 2026-11-29

A backward walk of the named, length-delimited entity groups now places every one of the 17 references inside an `EIGamePlatform` group. The containing group is validated by its type name, version/count/size header, terminal group marker, and connection to the preceding total-entity count; this is stronger than a whole-file CRC scan. The observed groups are:

| Level | EIGamePlatform count | Group data bytes | Matching collision model references |
| --- | ---: | ---: | ---: |
| `a202` | 9 | 1,119 | 7 |
| `m05` | 12 | 1,709 | 3 |
| `s01a` | 6 | 772 | 1 |
| `b60` | 10 | 1,140 | 1 |
| `a03b` | 2 | 228 | 1 |
| `s06` | 24 | 3,012 | 4 |
| `c53` | 1 | 114 | 1 |

The matching references within each group retain their repeated `0x72` spacing where multiple references occur. Their containing stream is specifically `EIGamePlatform`, not a decoded `EIStaticSubModel` group. The earlier `hit - 0x30` alignment with Helco's `ModelResID` offset is therefore only a byte-offset coincidence unless the platform record's base layout is independently shown to match that class. The later transform-field addendum decodes the narrow collision-mesh subset without treating it as a generic static-submodel layout.

This still does not identify each variable-length instance boundary or transform, and it does not prove the referenced render/collision-purpose model is the Havok shape used by the active physics world. No geometry overlay is justified yet.

No runtime overlay change is justified from this evidence alone. In particular, neither AABBs nor JBSP partition polygons are exact physics geometry.

## Data identity and method

- Installed model archive: `<local-path> - TLE\Game\data\models.arc`, 236,917,119 bytes, SHA-256 `F6C29545001DECB78B051DE6B576524071C465718139D8B995A4B01198A1D963`.
- The same size and SHA-256 are recorded in `artifacts/research/exports-20261116/gizmo-pc-material-census-20261117/asset-function-lookup.json`.
- Installed level archive: `<local-path> - TLE\Game\data\levels.arc`, SHA-256 `78739192C1D284BE8788135481A1EDBA345BF23DC65E00C70CAD4398423A71EA`.
- Read-only archive enumeration and CRC scanning used the already-existing Release `Gizmo86.Core.dll`; no build or file extraction was performed.
- `PcJbspLevelReader.TryRead` bounded a unique JBSP block for each sample level. Every listed collision-model CRC is outside the resulting block range.

## Collision mesh inventory and level references

All names, CRCs, geometry counts, and material names below come from the fingerprinted model census. References were found in the corresponding raw level payloads.

| Level entry | Model entry | Model CRC | Vertices / triangles | Material |
| --- | --- | --- | ---: | --- |
| `m05` | `m05_collision_broken_tree` | `4B410C70` | 66 / 96 | `gp_collision_eor` |
| `m05` | `m05_gyro_collision` | `C81DD933` | 470 / 264 | `gp_collision_eor` |
| `m05` | `m05_gyro_wing_collision` | `5569C9E5` | 24 / 12 | `gp_collision_weapon` |
| `s01a` | `s01a_pressure_plate_collision_barrier` | `A34DA094` | 34 / 32 | `gp_collision_eor` |
| `b60` | `b60_collision_exit_block` | `AEECCB79` | 4 / 2 | `gp_collision_eor` |
| `a202` | `a202_collision_gameplatform_group2` | `33FF7185` | 70 / 38 | `gp_collision_eor` |
| `a202` | `a202_collision_gameplatform_group3` | `44F84113` | 137 / 75 | `gp_collision_eor` |
| `a202` | `a202_collision_gameplatform_group4` | `DA9CD4B0` | 35 / 19 | `gp_collision_eor` |
| `a202` | `a202_collision_gameplatform_group2-2` | `D5DB1CBF` | 34 / 32 | `gp_collision_eor` |
| `a202` | `a202_collision_gameplatform_group1_shroom` | `7303C0D3` | 16 / 16 | `gp_collision_eor` |
| `a202` | `a202_collision_gameplatform_group5` | `AD9BE426` | 194 / 96 | `gp_collision_eor` |
| `a03b` | `a03b_collision_plane_window` | `C806E91A` | 24 / 12 | `gp_collision_eor` |
| `s06` | `s06__pressure_plate_01_collision` | `84F34279` | 20 / 20 | `gp_collision_only_harry` |
| `s06` | `s06__pressure_plate_02_collision` | `1D112478` | 20 / 20 | `gp_collision_only_harry` |
| `s06` | `s06__pressure_plate_03_collision` | `DC9FFBB8` | 20 / 20 | `gp_collision_only_harry` |
| `s06` | `s06_central_pressure_plate_collision` | `EB886B8D` | 20 / 20 | `gp_collision_only_harry` |
| `c53` | `collision box 20 x 2 x 1` | `F1655EE3` | 24 / 12 | `gp_collision_only_harry` |

The remaining decoded model, `b60_collision_turtle_eye` (`99D2EDDB`, 24 vertices / 12 triangles, `gp_collision_only_harry`), was not found in the level payload scan. This is not evidence that it is unused: it could be referenced indirectly, generated at runtime, or stored through another key.

One named collision asset, `a202_collision_gameplatform_group1` (`AAF6203F`), has no decoded vertices or triangles and cannot currently provide a surface.

## Structural observations

- `a202`, `m05`, `s06`, and `c53` each contain a structurally valid JBSP region. Example ranges: `a202` `0x735D8–0x744D0`, `m05` `0x24FFB–0x250EB`, `s06` `0x1CEDB–0x1CFCB`, and `c53` `0x1DC6C–0x1DD5C`.
- The collision-model references sit after those JBSP regions (for example, `a202` references are at `0x76786` through `0x769C0`; `m05` references are at `0x2F5B7`, `0x2F629`, and `0x2F69B`).
- Within the sampled groups, references recur every `0x72` bytes. This is an observed record-spacing clue, not yet a decoded record stride contract: the surrounding resource section and possible packing/alignment are not identified.
- Current code recognizes the compact hashed world-type table in alternate `0-*` streams and separately decodes the standard named placement stream. It does not decode the enclosing placed-model records for these ordinary levels. See `src/Gizmo86.Core/Assets/PcLevelPlacementReader.cs` and `docs/LOCAL-MAP-OBJECT-LOCATIONS.md`.
- The model census labels the geometry from names/materials. `gp_collision_*` and `_collision` strongly indicate collision-purpose assets, but do not prove the live physics implementation consumes these exact triangles.

## PC level serialization crosswalk checked 2026-11-29

Helco's public PC level converter provides a useful, version-qualified format crosswalk:

- [`LevelFile.cs`](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/LevelFile.cs) reads an `ERLevel` storable, a length-prefixed unknown/BSP byte block, an `EHavokWorld` storable, then a separate instance array.
- [`ERLevel.cs`](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Storables/ERLevel.cs) says its sections commonly point to `EBoundTreeNode` structures that build a hierarchy of mostly static submodels. [`EBoundTreeNode.cs`](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Storables/EBoundTreeNode.cs) reads two `Vector3` bounds and three storable references.
- [`EIStaticSubModel.cs`](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Storables/EIStaticSubModel.cs) places `ModelResID` after an `EInstance` base, followed by a scalar, a `Vector4`, and two integers. [`EInstance.cs`](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Storables/EInstance.cs) gives the base fields. The converter's [`LevelConvert.cs`](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/LevelConvert/LevelConvert.cs) reads its PC level files with `BinaryReader`; its vector helpers use that reader's little-endian float interpretation.

The European-install scan needs a more precise qualification. The `a202` collision model IDs occur at `0x76786`, `0x767F8`, `0x7686A`, `0x768DC`, `0x7694E`, and `0x769C0` (a repeated `0x72` spacing). At each hit, the little-endian word is the exact listed model CRC. Taking the candidate record start as `hit - 0x30` puts `ModelResID` at `+0x30`, matching Helco's declared offset after the 0x30-byte `EInstance` base. The first candidate begins at `0x76756`; its first three words, interpreted as big-endian floats, are approximately `(-74.124, 115.144, -32.000)`, and the next three are approximately `(0.5, 0.5, 0.5)`.

This improves the resource-ID alignment evidence, but does **not** validate the record as an `EIStaticSubModel`. In Helco's `EInstance.Read`, the first 0x30 bytes are IDs, a parent storable reference, flags, two `Vector3` values, and two more integers; its PC reader decodes vectors little-endian. The candidate's first words instead look like big-endian coordinates, and the later fields do not yet line up with the known base-class semantics. The repeated spacing may describe an adjacent custom render-placement record or a different serialization variant. Keep the record start, transform fields, and byte order provisional until the remaining fields and at least one independently known placed object agree. A renderer placement would still not prove that the Havok world uses those triangles.

The same crosswalk separates `EHavokWorld` from the `ERLevel` static-submodel hierarchy. Even after the render-side record is decoded, that will only establish where a named collision-purpose mesh is placed. It will not prove those triangles are the active Havok collision shape. No runtime overlay change is justified by the current data.

## Next investigation

1. Decode the opaque leading region and assign the common and `m05` 114-byte row fields; preserve unknown fields rather than assuming a generic instance layout.
2. Compare multiple platform rows and one independently known placement before accepting position/rotation/scale. The current finite big-endian values are a lead, not a decoded transform contract.
3. Resolve the runtime renderer/physics relationship separately. Determine whether the named mesh is submitted to Havok, used only as a render proxy, or limited to a particular effector/weapon interaction.
4. Once row transforms are validated, add a Files-side candidate preview labeled as *collision-purpose mesh placement*. Only then consider an opt-in depth-tested in-game wireframe overlay with level guards. Preserve the separate AABB and effector controls.

## Transform-shaped prefix sweep — 2026-11-29

A fresh read-only sweep of the same seven `EIGamePlatform` groups checked each of the 17 known collision-model CRCs. Every match has the same 48-byte prefix pattern immediately before its model key:

- bytes `+0x00..+0x0B` decode as three finite **big-endian** floats;
- bytes `+0x0C..+0x17` decode as a **big-endian** `(0.5, 0.5, 0.5)` triplet;
- bytes `+0x18..+0x27` were initially interpreted as a little-endian quaternion; that interpretation is withdrawn by the recheck below;
- the model CRC is stored little-endian at `+0x30`.

The candidate positions are level-plausible across all seven maps (for example, `a202` has `(-74.124, 115.144, -32.0)` and `s06` has `(-487.86, 32.001, 8.0)`). This is substantially stronger than one convenient alignment and supports a *transform-shaped placement prefix* hypothesis. It is still not a decoded `EIGamePlatform` record contract: `+0x30` is only the collision model reference's offset from the candidate prefix, and the following fields/variable-length names have not been assigned. In `a202`, the last candidate prefix starts with only 107 bytes left in the group; the recurring 114-byte spacing would extend seven bytes beyond the measured group end. The later fixed-row follow-up below confirms the 0x72 row stride and explains this apparent tail; the row fields remain undecoded and must not be passed into the generic static-submodel reader.

This sweep establishes neither that the collision-purpose render meshes are the active Havok shapes nor that these candidate transforms are consumed by the renderer. It does not yet justify an in-game overlay or a full Files preview. Next, identify the platform serialization's actual field boundaries/terminators, then compare one placement against an independent known transform or renderer trace.

## A202 group payload strings — 2026-11-29 follow-up

A direct read of the extracted `a202` payload confirms the `EIGamePlatform` group header at `0x76583`, with nine entries and a `0x45F`-byte data section ending at the `0x900DBEEF` group marker at `0x769FB`. Two readable strings occur in that section: `\eor\projects\pitfall\qdata\miscloddata\miscloddata.qdp` at relative `0x70`, and `EGamePlatformLods/a202 Sling Target 01` at relative `0xA8`. These establish that the stream carries a QDP reference and a named platform LOD resource, but do not establish which of the nine rows owns each string. The fixed-row follow-up below supersedes the earlier interpretation that the final transform-shaped candidate was a short record.

## Provenance limits

This is a static read of the user's installed European PC data and Gizmo's existing asset census. It did not launch Pitfall, change installed data, run a build, or verify in-game visibility or collision behavior. The external Helco asset-conversion repository is a useful format cross-reference, not the source of these model/level matches: [Helco/Pitfall](https://github.com/Helco/Pitfall).

## Fixed-row boundary follow-up — 2026-11-29

This follow-up supersedes the earlier statements above that the 114-byte row boundary was unresolved. A read-only comparison of the seven measured `EIGamePlatform` headers resolves the apparent terminal 107-byte anomaly. For every sampled group, the declared data size is exactly `count * 0x72` plus a group-specific leading region. After removing that leading region, each remaining entry is one `0x72` (114-byte) row:

| Level | Count | Data bytes | Leading region | Collision-reference row(s) | Key offset within row |
| --- | ---: | ---: | ---: | --- | ---: |
| `a202` | 9 | 1,119 | 93 | 2–8 | `+0x37` |
| `m05` | 12 | 1,709 | 341 | 7–9 | `+0x4D` |
| `s01a` | 6 | 772 | 88 | 5 | `+0x37` |
| `b60` | 10 | 1,140 | 0 | 7 | `+0x37` |
| `a03b` | 2 | 228 | 0 | 1 | `+0x37` |
| `s06` | 24 | 3,012 | 276 | 20–23 | `+0x37` |
| `c53` | 1 | 114 | 0 | 0 | `+0x37` |

Rows are zero-based. In six groups, every listed key is exactly at row offset `0x37`; in `m05`, the three keys are at `0x4D`, a distinct subtype/layout offset. The earlier transform-shaped candidate began at `key - 0x30`, which is seven bytes into the common row and 29 bytes into the `m05` row. Thus the 107 bytes remaining after that candidate in a terminal row were not a short row: its start had been placed inside the row. The exact 114-byte row boundaries and the 22-byte `m05` key-offset difference are supported by count/size arithmetic plus independently repeated model-key alignment.

This decodes a useful container boundary, not the full `EIGamePlatform` field schema. The leading region is opaque; the common and `m05` row fields are not assigned; the apparent position/scale/quaternion values are still candidates rather than an accepted transform contract. Most importantly, this does not prove that these collision-purpose render resources supply the active Havok shapes. It is now reasonable to build a *research-only Files preview* for these identified resource references once the row parser is kept explicit about unknown fields; it is still not sufficient for a truthful in-game “actual collision geometry” overlay.

## Transform-prefix quaternion recheck — 2026-11-29

A byte-level recheck against the extracted European PC `levels` payloads found that the prior little-endian quaternion interpretation at candidate-prefix offset `+0x18` is not supported. For example, `b60_collision_exit_block` has bytes `00 00 00 00 00 00 00 00 00 00 00 80 3f 00 00 00` at that span. Interpreting those 16 bytes as four little-endian floats gives `(0, 0, -0, 8.828e-44)`, not an identity quaternion. The corresponding `a202` and `m05` samples also have non-finite or implausible values in the presumed quaternion slots; `c53` includes NaN when parsed that way. Some samples also have `01` bytes in the trailing portion of the proposed prefix, so the presumed 48-byte transform block is not a clean sequence of three position floats, three scale floats and a four-float quaternion.

The three big-endian values at candidate-prefix offset `+0x00` and the three values at `+0x0C` remain plausible position/scale candidates in the common `+0x37` row layout. That is still only a byte-pattern hypothesis: the record fields, byte-order rules and renderer use are not decoded. The `m05` `+0x4D` subtype must be treated separately. Do not use any of these bytes to place collision meshes in the live map or to claim active physics geometry. This recheck supersedes the quaternion claim in the earlier transform-prefix sweep; the row-boundary result remains valid.

## EIGamePlatform transform fields cross-checked — 2026-11-29

A second pass started from the measured 114-byte row boundaries rather than aligning fields backward from each model key. It resolves the common row fields and the `m05` variant consistently across all 17 known collision-mesh references:

| Layout | Position (3 little-endian floats) | Scale (3 little-endian floats) | Rotation (x,y,z,w little-endian floats) | Model CRC |
| --- | ---: | ---: | ---: | ---: |
| Common rows (`a202`, `s01a`, `b60`, `a03b`, `s06`, `c53`) | row `+0x04` | row `+0x10` | row `+0x1C` | row `+0x37` |
| `m05` rows | row `+0x1A` | row `+0x26` | row `+0x32` | row `+0x4D` |

The `m05` layout is the same field sequence shifted by `0x16` bytes; the 22 preceding bytes are still unknown and are preserved as opaque data. Each row is within the 114-byte group stride. Across all 17 matching rows, all position and scale components are finite, scale is `(1,1,1)`, and the four rotation components have unit length within float precision. This repeated invariant, including non-identity rotations for the `m05` gyro and wing, rejects the earlier candidate offsets and is strong evidence for a little-endian position/scale/quaternion transform in these records.

| Level | Collision model | Position (X, Y, Z) | Rotation quaternion (X, Y, Z, W) |
| --- | --- | --- | --- |
| `a202` | `a202_collision_gameplatform_group2` | `(-44.453, 79.624, -117.644)` | `(0, 0, 0, 1)` |
| `a202` | `a202_collision_gameplatform_group3` | `(-60.960, -61.443, -40.827)` | `(0, 0, 0, 1)` |
| `a202` | `a202_collision_gameplatform_group4` | `(-1.310, 15.733, -34.006)` | `(0, 0, 0, 1)` |
| `a202` | `a202_collision_gameplatform_group2-2` | `(-10.006, 35.108, -115.763)` | `(0, 0, 0, 1)` |
| `a202` | `a202_collision_gameplatform_group1_shroom` | `(-35.149, 1.407, -144.279)` | `(0, 0, 0, 1)` |
| `a202` | `a202_collision_gameplatform_group5` | `(81.457, 34.816, -87.655)` | `(0, 0, 0, 1)` |
| `m05` | `m05_collision_broken_tree` | `(32.383, -51.327, 4.541)` | `(0, 0, 0, 1)` |
| `m05` | `m05_gyro_collision` | `(11.500, -86.911, 10.413)` | `(-0.25415, -0.69684, -0.23763, 0.62718)` |
| `m05` | `m05_gyro_wing_collision` | `(17.165, -90.293, 29.760)` | `(-0.01456, -0.09014, -0.08194, 0.99245)` |
| `s01a` | `s01a_pressure_plate_collision_barrier` | `(0, 0, 10.593)` | `(0, 0, 0, 1)` |
| `b60` | `b60_collision_exit_block` | `(-112.363, -224.685, -19.283)` | `(0, 0, 0, 1)` |
| `a03b` | `a03b_collision_plane_window` | `(4.377, -5.016, 41.040)` | `(0, 0, 0, 1)` |
| `s06` | `s06__pressure_plate_01_collision` | `(-215.692, 36.733, 24.000)` | `(0, 0, 0, 1)` |
| `s06` | `s06__pressure_plate_02_collision` | `(71.340, -181.635, 34.500)` | `(0, 0, 0, 1)` |
| `s06` | `s06__pressure_plate_03_collision` | `(256.421, 114.210, 83.000)` | `(0, 0, 0, 1)` |
| `s06` | `s06_central_pressure_plate_collision` | `(-1.881, 42.268, 5.876)` | `(0, 0, 0, 1)` |
| `c53` | `collision box 20 x 2 x 1` | `(-22.480, 6.008, -99.457)` | `(0, 0, 0.003, 1)` |

This supersedes the earlier statement in the row-boundary and quaternion-recheck sections that the common transform fields remained unassigned. It does **not** supersede the runtime/Havok limitation: these are placed `EIGamePlatform` records referencing collision-purpose model resources. Static evidence still does not prove the game submits those triangles as the active Havok shape, and this small platform subset does not include the level's general ground, walls, or terrain. It is now safe to implement a labeled offline preview of these collision-purpose mesh placements. An in-game overlay must remain unclaimed until the render/physics relationship is established separately.

## Direct archive recheck and offline preview implementation — 2026-11-29

A direct, read-only pass over the installed European PC `levels.arc` and `models.arc` corrected the earlier reference count. There are **19** known collision-purpose model IDs in the census. The full archive scan contains **18** `EIGamePlatform` references across seven levels: 17 point to models with decoded triangles, and `a202_collision_gameplatform_group1` (`AAF6203F`) is referenced but still has no decoded geometry. `b60_collision_turtle_eye` (`99D2EDDB`) has no matching placement in the full archive scan. This is not proof that the latter is unused.

The raw rows matched the model CRC at the established common offset `+0x37` or `m05` offset `+0x4D`; all 18 matching rows had finite position, unit scale, finite quaternion, and quaternion length within float precision of one. This includes the newly accounted-for `a202_collision_gameplatform_group1` row at `(-62.438, 32.941, -140.181)`, with identity rotation. Row alignment uses the declared group size minus `count * 0x72`, preserving each group's opaque leading bytes. No remaining fields in those rows are interpreted.

Source now includes `PcCollisionMeshPlacementReader` and a Files preview builder. When a PC level entry contains one of the measured records, Gizmo resolves its matching model resource from `models.arc`, reads geometry without decoding unrelated texture archives, applies the measured unit-scale position/rotation, and displays the 17 geometry-bearing placements where available. The preview labels them **collision-purpose platform meshes** and states that they are not confirmed as the active Havok collision geometry. A referenced model without decoded geometry, a missing resource, or a skinned resource is reported rather than silently substituted. Levels without a recognized placement continue to use the existing JBSP partition preview.

This is source implementation only; no build or visual/runtime check was run. The offline preview does not decode the level's `EHavokWorld`, does not expose general ground/wall collision, and does not justify changing the in-game collision overlay. The external PC converter keeps the level payload's Havok world separate from the JBSP/render-side records; its binary Havok parser supports inline triangle geometry, but does not cover every world/geometry subtype. See [`HavokWorld.cs`](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Havok/HavokWorld.cs), [`HavokInlineGeometry.cs`](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Havok/HavokInlineGeometry.cs), and [`HavokPrimitive.cs`](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Havok/HavokPrimitive.cs).

## Full installed level-archive census — 2026-11-29

The earlier seven-level sampling has now been extended to every entry in the fingerprinted `levels.arc` using [`survey_pc_collision_mesh_refs.py`](../../scripts/research/survey_pc_collision_mesh_refs.py). The read-only scan validated **49** `EIGamePlatform` groups and rejected one candidate group that did not satisfy the bounded structure checks. It found **18** placed references to collision-named model resources across seven levels; every key used one of the two measured offsets (`+0x37` or `+0x4D`). The archive-wide totals and each placement's level, row, model key, and measured transform are recorded in [`pc-collision-purpose-reference-census-2026-11-29.json`](../data/pc-collision-purpose-reference-census-2026-11-29.json).

| Level | Placed references |
| --- | ---: |
| `a03b` | 1 |
| `a202` | 7 |
| `b60` | 1 |
| `c53` | 1 |
| `m05` | 3 |
| `s01a` | 1 |
| `s06` | 4 |

The newly accounted-for seventh `a202` placement is `a202_collision_gameplatform_group1` (`AAF6203F`); its archive model currently has no decoded surface geometry, so it is reported but not drawn in the Files preview. The survey found no additional collision-model references elsewhere in the 90-entry archive. This closes the **archive search** for this known name/CRC set, not the collision investigation: unnamed or indirect resources and the active `EHavokWorld` remain outside the scan's claim. No installed files were changed, and no build or runtime check was performed.
