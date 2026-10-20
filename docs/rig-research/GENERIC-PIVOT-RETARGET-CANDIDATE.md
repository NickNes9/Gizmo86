# Generic pivot-delta retarget candidate — 2026-10-19

Status: source candidate and offline native helper only. Nothing was installed in either game copy or the normal Gizmo release. No game or desktop application was launched.

## Contract and correction

The verified U15 runtime contract is `D_i = T(-p_i) S_i R_i T(p_i + t_i) D_parent`, with model-space rest pivots `p_i`. The animation channels are deformation deltas. Stored reference quaternions are not established as local animation coordinate frames. The previous per-bone reference-quaternion conjugation and inverse-length angular scaling therefore have no demonstrated basis in this contract and have been removed from the candidate.

Let `A` be the verified target-model-to-source-model facing rotation (StClair: -90 degrees about Z). Compute source global deformation orientations through every source ancestor, including omitted torso joints. In row-vector matrix notation:

- `G_s[i] = R_s[i] G_s[parent(i)]`.
- `G_t[j] = A G_s[map(j)] A^-1`.
- `R_t[j] = G_t[j] G_t[parent(j)]^-1`.
- An unmapped target joint gets identity local rotation and inherits its target parent's orientation.

Hamilton quaternion products reverse these row-matrix products. The implementation uses `q_s_global = q_parent * q_local`, `q_t_global = inverse(a) * q_s_global * a`, and `q_t_local = inverse(q_t_parent) * q_t_global`. The test verifies actual point action: target deformation followed by facing equals facing followed by source deformation, including noncommuting axes and mismatched parent branches.

Only orientations are transferred globally. Target translations stay local and are transformed into target model axes, with the existing per-mapping translation scale. Target pivots remain entirely target geometry. Source affine matrix translations are never copied, preventing the source-pivot offsets that dislocated the previous matrix-transfer candidate. Fixed/unanimated source roots contribute neutral rotation, translation and scale.

The corrected solver has no character name, bone count, bone length angle multiplier, or hand-tuned movement percentage. Character-facing alignment is currently supplied by the existing verified StClair model metadata. The packet's source/target hierarchies and mapping endpoints drive the solver.

## Contact placement from both rigs

Packet flags now identify paired contact landmarks (`0x20`) and one target placement root (`0x40`). The packet builder marks exact left/right `Bip01 ... Toe0` names, excluding `Toe0Nub`, and `Bip01` as the placement root. Native math uses these flags, not names or fixed bone indices. Other naming conventions will need explicit semantic landmark mapping.

For paired source/target rest-contact centroids `c_s`, `c_t`, target placement pivot `p`, and row-vector alignment `A`, the root translation is:

`offset = c_s - ((c_t - p) A + p)`.

This retains the actual pivot term; simply rotating a toe centroid about the world origin is insufficient for rigs with a nonzero root pivot. At least two distinct paired landmarks under the placement root are required. Missing or degenerate pairs give zero contact translation, not the old constant lift. Ambiguous placement-root flags cause placement to be skipped. The profile loader requires exactly one flagged placement root and therefore rejects old v2 packets lacking the new metadata; use the candidate packet builder with the candidate helper.

Measured from the original PC `characte.arc`, read-only, using `CharacterRigReader` and independently checked by the native implementation:

| Value | X | Y | Z |
| --- | ---: | ---: | ---: |
| Harry Toe0 centroid (indices 7,12) | 0.000504017 | -0.239042730 | 0.107958466 |
| StClair Toe0 centroid (indices 8,13) | -0.000023246 | -0.342571380 | -0.000170126 |
| StClair Bip01 pivot (index 1) | 0 | 0 | 0 |
| Derived placement after verified facing | 0.343075395 | -0.239065975 | 0.108128592 |

The `2.715008` lift is removed. Root rotation is composed with the solved root, rather than overwriting it. This is rest-contact registration, not dynamic foot locking, terrain contact, or an IK solver. Different leg proportions can still produce different animated foot heights; live acceptance is required.

## Slider preservation

`BridgeRetargetScaleSourceMotion` is byte-identical after newline normalization, SHA-256 `5c2d981cb108ae617b239910a05e44a6c6bedfa1723df0fec96904e428e47f13`. Its calibration values, packet percentage encoding, UI, translation behavior, and 100% bypass are unchanged. Existing 511 native motion assertions pass.

The solver now consumes the original source hierarchy after that unchanged slider operation. The old destructive torso-collapse pass is removed: it erased source rotations from branches attached to intermediate joints. Omitted torso rotations are composed naturally through the source hierarchy. Consequently corrected output poses, including intermediate slider settings, can differ from the old broken poses; the slider's control law and endpoints have not been redefined.

## Offline evidence

- 50 native assertions pass, compiling the actual candidate math from the header. Cases: identity rigs, model-space delta contract despite different stored reference quaternions, fixed-root neutral channels, grouped noncommuting torso chain, differing mapped parent branch, facing-basis point action, nonzero-pivot contact alignment, missing/degenerate contacts, hierarchy cycle rejection, real Harry/StClair packet.
- 511 unchanged motion-slider assertions pass.
- Candidate C# packet builder compiled in the rig probe against the existing Core model/archive assembly. Generated packet: 4,780 bytes, 35 mappings, two paired Toe0 contacts, one placement root.
- Existing native `build.ps1` succeeds: 401,920-byte i386 DLL, undecorated Direct3DCreate9/Direct3DCreate9Ex exports, no diagnostic trace defines.
- No full desktop publish or in-game visual verification performed.

Candidate DLL: `build/native/d3d9.dll`, SHA-256 `f4ded18782367a7c1fccdfac37cd74e0a2565ab7a0078aa4da293a48582a6282`.

Candidate packet: `build/rig-probe/bin/Release/net10.0/candidate-stclair.gzrt`, SHA-256 `421daca3b1a556f3d87ea0f7353c07c6ea9d1137e467391d312675f994a797a2`.

`manifest.json` records baseline and candidate hashes. `baseline/` contains byte-exact originals for changed existing files. `candidate.patch` contains the source/test changes. The original repository is untouched.

## Reuse boundary and remaining acceptance

The orientation/contact algorithms are generic, but the existing StClair semantic torso endpoint mapping, model-facing metadata, and runtime resource acquisition remain StClair-specific. Other humanoids need validated semantic mappings/landmarks and their own render resource metadata before being enabled; this candidate does not claim all model routing is implemented.

Remaining StClair checks: neutral/idle height, run forward bend and lateral sway, arm/leg direction, crouch, jumps, slider endpoints/intermediate values, and transitions. Nonuniform animated scales and dynamic foot contact are not solved by orientation-only retargeting. The package/helper must be updated together because of the added metadata flags.
