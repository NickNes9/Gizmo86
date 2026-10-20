# StClair runtime retarget transform

Status: matrix-based grouped-segment transfer failed gameplay review on 2026-10-19; a target-local channel candidate is staged and awaits visual review.

## 2026-10-19 gameplay failure and target-local candidate

The user tested the v2 matrix-fallback candidate and reported a dislocated spine, permanently displaced upper chest, broken pelvis pose, and excessive neck movement. The logged profile was active and its native 64-bone palette reached the StClair player draw.

For parent-mismatched joints, the rejected path composed Harry-space deformation matrices, solved against a StClair parent matrix, decomposed to a local pose, and rebuilt around the target pivot. This path produced unacceptable dislocation. The new candidate keeps the grouped source rotation selections but writes each mapped rotation and translation directly into the StClair target-local channel. StClair's own parent links and bind pivots are then applied by the game. The slider implementation is unchanged. See [U17 runtime report](../RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md#2026-10-19-target-local-channel-candidate).

The target-local candidate passed the native harness (15 assertions), the unchanged motion-slider harness (511 assertions), and two focused managed packet tests. It is built under artifacts/candidate-builds/stclair-target-local-20261019; in-game acceptance remains pending.

## Findings

The GZRT native profile already contains normalized source and target rest quaternions. The runtime validated and stored those values, but its transfer path did not use them. Directly mapped bones copied Harry's local animation quaternion unchanged into StClair's channel. That only preserves the physical rotation axis when the two bones use the same bind frame.

The profiles also carried one segment ratio per mapped bone, measured from each bone to its parent. Applying that ratio to the same bone's rotation attaches the correction to the preceding segment. A joint rotation moves its descendants, so its useful lever is measured from that joint to its next mapped descendant.

## Corrected segment boundaries

The archive hierarchy and rest positions show that StClair has three torso spans after the pelvis while Harry has five. Match each StClair span to the full Harry chain between the corresponding anchors:

| StClair target | Harry rotation channels combined | Harry span root | Mapped end channel | Next-joint endpoint |
|---|---|---|---|---|
| Spine (4) | Spine (3) + Spine1 (14) | Spine (3) | Spine1 (14) | Spine2 (15) |
| Spine1 (15) | Spine2 (15) + Spine3 (19) + Neck (20) | Spine2 (15) | Neck (20) | Neck1 (37) |
| Neck (16) | Neck1 (37), direct mapping | Neck1 (37) | Neck1 (37) | Head (38) |

The profile marks a mapped end and its ancestor root for the first two spans. The helper composes every local rotation along each root-to-end path, neutralizes the earlier rotations on that path, preserves all translation channels, and places the converted StClair pose at the Harry span root. The third span is the direct Harry Neck1-to-Head chain, so StClair Neck maps to Harry Neck1 without a collapsed-segment flag. StClair Head maps to Harry Head.

The earlier selection ended StClair Spine1's source segment at Harry Spine3 and then treated Harry Neck1 as the next mapped joint. That skipped Harry Neck's rotation when defining the StClair Spine1 span and assigned the wrong lever endpoint. The corrected boundary ends the source rotation path at Harry Neck and uses Harry Neck1 as the downstream endpoint; StClair Neck then begins at Harry Neck1.

The existing motion slider function is unchanged. The profile still derives its per-target slider calibration from the previous source joints; the grouped segment endpoint ratio is a separate frame/reach correction. Test the corrected mapping first at the existing 100% setting so its effect is isolated from slider tuning.

## Frame and reach correction

At profile load, the helper precomputes a local-frame basis quaternion for each mapped segment from the composed source rest rotations along its path and the target rest rotation. For basis `b = inverse(sourceRest) * targetRest`, it converts the composed animation delta with `inverse(b) * sourceDelta * b`.

It measures each grouped source span from its first joint to the endpoint listed above, then compares that with the corresponding StClair rest span. The angular travel factor is `sourceReach / targetReach`. A longer target span therefore reduces the same source rotation proportionally.

Measured from the installed `characte.arc` rigs:

| Mapped segment | Harry reach | StClair reach | Rotation factor |
|---|---:|---:|---:|
| Pelvis → Pelvis | 0.2728 | 0.3596 | 0.759 |
| Spine + Spine1 → Spine | 0.616845 | 0.732200 | 0.842 |
| Spine2 + Spine3 + Neck → Spine1 | 0.998547 | 0.877445 | 1.138 |
| Neck1 → Neck | 0.346572 | 0.329027 | 1.053 |
| Left UpperArm → Left UpperArm | 0.7402 | 0.7530 | 0.983 |
| Left Forearm → Left Forearm | 0.7528 | 0.9898 | 0.761 |

The segment reach uses the span root and the first joint after its mapped end. For example, Harry Spine to Harry Spine2 is compared with StClair Spine to StClair Spine1. The slider's previous source calibration and implementation remain unchanged.

## Verification and limits

The corrected native conversion harness compiles the actual helper functions and passed 10 assertions, including three-joint quaternion composition, endpoint-length scaling, fixed-root preservation, and translation preservation. The focused profile packet regression passed 1/1. The slider routine was not changed. The 32-bit helper built as i386 with the required undecorated D3D9 exports and is staged in the normal Desktop package at `artifacts/publish/Gizmo86/win-x64/Data/gizmo86-d3d9-shim.dll`; the built and staged SHA-256 values match (`0C446077572A19108F742F4BE96A65BE11FF9CB37FF42309F9FD4C5A2030E145`).

This verifies the quaternion algebra and the selected rig measurements offline. StClair still needs an in-game check for idle, running, crouch, and double-jump. Root placement and foot contact remain separate from the local rotation conversion.
