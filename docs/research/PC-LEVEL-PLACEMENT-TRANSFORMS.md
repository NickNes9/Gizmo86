# PC authored placement transforms

The PC level editor supports position, native authored orientation, and the scale field of version-5 effectors. These fields can be edited without resizing the level entry or changing an entity ID. Scope is the already decoded placement groups. A disposable in-game check of each supported transform is still required.

## Engine reader evidence

Read-only Capstone 5.0.7 disassembly of the preserved `<local-path>` image. Its SHA-256 and historical capture caveats are recorded in [pickup placement research](../RANDOMIZER-PICKUP-PLACEMENT.md#offline-entity-registration-trace). No process was launched or modified.

| Type/version | Reader VA | Orientation field | Scale field |
| --- | --- | --- | --- |
| `EITreasureIdol` / 3 | `0x597360` | record + 16 | none |
| `EIEffector` / 5 | `0x668C70` | record + 16 | record + 52 |
| `EIExplorer` / 0 | `0x4830C0` | position + 12 | none |
| `EIShaman` / 0 | `0x581000` | position + 12 | none |
| `EIWebEffector` / 0 | `0x5E9010` | record + 16 | none |

The stream helpers at `0x6F2E00` and `0x6F0160` consume three and four consecutive little-endian dwords, respectively. The class loaders above read the position followed by the four-component orientation. Explorers and shamans have variable-length names before their position, so their offsets are relative to the decoded XYZ. `EITreasureIdol` passes the orientation to its initializer at `0x597400`, where it is converted to a matrix using `0x6EF420`.

`EIEffector` passes its four-component orientation to `0x6EF420` and its final three-component value to `0x6EDE40`, multiplying the three local basis vectors by their corresponding scale components before it writes the translation and calls the transform setter. The matrix formula at `0x6EF420` matches row-vector `System.Numerics.Matrix4x4.CreateFromQuaternion` for XYZW. A `+90°` Z rotation sends native local +X toward +Y. Gizmo's preview can therefore use scale, rotation, then position. A class-specific mesh pivot or runtime adjustment can still change its visible placement.

The web-effector reader also consumes three floats after the quaternion, but passes those values to `0x5E9300` to construct a sensor box from unit-box corners. They are not exposed as model scale. The remaining classes do not have a validated serialized scale field in the supported record layouts.

## Copied data cross-check

Read-only scan of the previously extracted PC levels in `artifacts/research/level-export-test-copy-20261113/Levels`, matching the versioned length-delimited groups, parsing all corresponding record boundaries, and requiring the group-end marker `0x900DBEEF`. Actual little-endian quaternion norms observed:

| Class | Records | Minimum–maximum quaternion norm |
| --- | ---: | --- |
| Treasure idol | 90 | 0.999999413–1.000000529 |
| Effector | 1548 | 0.999999125–1.000000685 |
| Explorer | 21 | 0.999999576–1.000000341 |
| Shaman | 44 | 0.999999563–1.000000423 |
| Web effector | 9 | 0.999999399–1.000000252 |

All 4,644 effector scale components were positive, ranging from 0.048472 to 251.118393. A unit quaternion is required within a squared-norm tolerance of 0.0001. New scale components must be finite and within 0.0001–100000. A source quaternion or scale outside these limits leaves that transform unavailable for editing, while previously supported position editing remains available. The native effect of zero or negative scale has not been established.

The existing `.croc` placement entries continue to accept ID and XYZ; optional `rotation` (x, y, z, w) and `scale` (x, y, z) objects describe absolute native field values. Missing optional fields preserve base bytes. A rotation is composed as one 16-byte field, and launch validation re-parses the resulting unchanged-size stream before staging. This is offline field and format evidence, not in-game acceptance of rotations or scaling.

## Separately keyed treasure-mesh candidate (2026-12-21)

The version-3 treasure row has a model key at `+32`. The native reader at `0x597360` passes that field to `0x597400`, then to the model-binding call at `0x61FBE0`. The final word at `+44` is stored at `self+0x1E8` and used as the inventory award key at `0x598036`; zero follows the idol path at `0x598004`. That provides independent evidence of separate model and award references for this class.

A read-only ARC table scan of the European PC models archive confirmed that every one of the 1,429 names matching `[A-Za-z][A-Za-z0-9_]*` has a stored key equal to standard reflected CRC32 of its uppercase ASCII name. All six recognized treasure model keys match, including `KH_Collect_Idol` (`816D97BF`), `kh_collect_idol_gold` (`FC8E375F`), and the four artifacts. Names using other characters or leading digits are outside this measured contract.

`PcTreasureModelClone` is an internal offline candidate assembler. It uses a new canonical, collision-checked name of equal length, scales decoded unskinned vertex positions uniformly, preserves the original mesh and the opaque bytes, inserts the cloned entry using the existing ARC writer, and changes only the selected row's four-byte model key in a separate level payload. Existing `.croc` validation continues to reject a changed model reference. The placement reader still classifies treasure using the six original model keys, so re-parsing the candidate level omits the selected cloned row; the other treasure rows remain visible. Reopening and editing a cloned row requires an independently validated type or authored clone identity mapping.

All six retail treasure models contain opaque trailing bytes (ordinary idol 7,959; gold 7,867; four artifacts 2,413–2,673). Initial tail bytes decode to finite center/radius/bounds-like values, and their runtime semantics are unresolved. Uniform vertex scaling alone therefore does not establish safe in-game model bounds or gameplay scale. The retail dataset census also found 72 embedded copies of the six treasure model keys, in 51 bundles that contain Levels. The staging path currently updates equal-size existing payloads, including byte-identical embedded copies; it cannot insert a new resource. The ARC candidate is offline evidence only. Do not install it or expose native treasure Scale until model bounds, dataset resource insertion/routing, editor re-open and disposable live behavior are verified.

## Native model scale and launch composition (2026-12-21)

The earlier vertex-only candidate has been superseded by the native ERModel uniform scale scalar at offset `8 + embedded model name length`. The engine applies the scalar to the instance transform basis before transforming the original local bounds. Copied PC resources confirm the six supported treasure models have unit scale and internally consistent local bounds. The candidate keeps the original geometry and award data intact, creates a distinct canonical model key, and changes only the selected placement's model key. Embedded model/level sections in `datasets.arc` are updated using bounded, exact-source validation and sorted resource insertion.

The Level Editor exposes numerical position, native authored orientation and validated scale fields. Effectors permit independent local axes; supported stock idols and artifacts permit uniform scale. A treasure-scale contribution stores the original level and model SHA-256 hashes and can be reopened against the original archives. Launch preparation composes ordinary mod layers in scratch storage, stages the coordinated model, level and dataset archives through the owned ARC journal, and restores the verified originals on recovery. One distinct scaled treasure is supported per active mod stack in this candidate. Competing scales for the same placement follow first priority; incompatible source-model edits fail during preparation.

Verification: 41 focused Core checks passed, 1 unrelated Harry sample fixture skipped; the copied retail model and dataset fixtures and the copied three-archive preparation/recovery transaction passed. Fourteen focused desktop transform, inspector and gizmo checks passed. Results: `artifacts/verification/Level-Editor-Playtest-16/Proof/core-tests.log` and `desktop-tests.log`. Actual treasure appearance, collision/collection, and a normal gameplay launch and exit remain live playtest gates.
