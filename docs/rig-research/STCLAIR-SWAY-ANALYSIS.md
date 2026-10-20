# StClair torso and head sway analysis

Status: source-data measurements remain informative, but the grouped matrix-transfer candidate failed gameplay review on 2026-10-19; target-local channel transfer is staged and awaits visual confirmation.

## Corrected grouped-segment candidate

StClair's shorter torso chain receives Harry's rotations over the matching rest-position spans. Each span runs from one matching anchor to the next; the rotations along that Harry path are composed onto StClair's corresponding joint. The matrix-based implementation of this grouping failed in gameplay and is superseded by the target-local output described in [the runtime report](../RUNTIME-U17-PLAYER-ANIMATION-RETARGET.md#2026-10-19-target-local-channel-candidate):

| StClair target | Harry rotations combined | Harry span root | Mapped end channel | Next-joint endpoint | Harry reach |
|---|---|---|---|---|---:|
| `Bip01 Spine` (4) | Spine (3) + Spine1 (14) | Spine (3) | Spine1 (14) | Spine2 (15) | 0.616845 |
| `Bip01 Spine1` (15) | Spine2 (15) + Spine3 (19) + Neck (20) | Spine2 (15) | Neck (20) | Neck1 (37) | 0.998547 |
| `Bip01 Neck` (16) | Neck1 (37), direct | Neck1 (37) | Neck1 (37) | Head (38) | 0.346572 |

The corresponding StClair reaches are 0.732200, 0.877445, and 0.329027. The candidate applies `Harry reach / StClair reach` to each composed angular delta, yielding factors 0.842, 1.138, and 1.053. The earlier selection stopped the second source path at Harry Spine3 and used the wrong boundary; the corrected path includes Harry Neck and begins StClair Neck at Harry Neck1. The existing motion-slider routine and its prior per-target calibration remain unchanged. This is an offline candidate; idle, run, crouch, and double-jump still need an in-game check.

## Earlier rig-chain comparison (superseded)

| Harry animation chain | StClair render chain | Earlier source mapping |
|---|---|---|
| ?Bip01 Spine (3) | ?Bip01 Spine (4) | Harry Spine → StClair Spine |
| ?Bip01 Spine1 (14) | ?Bip01 Spine1 (15) | Ignored |
| ?Bip01 Spine2 (15) | — | Harry Spine2 → StClair Spine1 |
| ?Bip01 Spine3 (19) | — | Ignored |
| ?Bip01 Neck (20) | ?Bip01 Neck (16) | Ignored |
| ?Bip01 Neck1 (37) | — | Harry Neck1 → StClair Neck |
| ?Bip01 Head (38) | ?Bip01 Head (17) | Harry Head → StClair Head |

The target hierarchy has fewer torso joints. The earlier bridge kept the omitted Harry joints in the source hierarchy with neutral animation, then transferred the mapped world pose into StClair's own chain. The corrected grouped-segment candidate above combines the rotations along each anchor-to-anchor source path.

## Motion measurements

Provenance: read-only entries HarryAnimIdle, HarryAnimRun, and HarryAnimIdleScratch from the installed PC Game/data/animatio.arc, decoded by Gizmo86's AnimationClipReader and AnimationClipChannelDecoder. For the comparison, each clip was sampled at 201 evenly spaced normalized times. The metric is the maximum angular change from the first sample of the composed joint orientation; it measures rotation, not mesh displacement. The Harry column composes the original Harry chain, while StClair uses the currently configured collapsed mapping.

| Clip | StClair Spine1 vs Harry Spine2 | StClair Neck vs Harry Neck1 | StClair Head vs Harry Head |
|---|---:|---:|---:|
| Idle | 2.01° vs 2.01° | 2.01° vs 2.01° | 0.04° vs 0.04° |
| Run | 71.64° vs 72.45° | 60.78° vs 61.65° | 41.73° vs 40.23° |
| IdleScratch | 46.58° vs 46.58° | 32.13° vs 32.14° | 42.31° vs 43.29° |

These values describe the earlier mapping only. They cannot establish the motion of the corrected grouped-segment candidate because it composes rotations along each source path and applies an endpoint-derived reach factor. The source clips themselves contain large rotations: individual Harry tracks reach 44.33° on Spine, 39.18° on Spine2, 21.59° on Neck1, and 59.16° on Head during Run; IdleScratch reaches 22.72° on Spine, 25.83° on Spine2, 31.64° on Neck1, and 54.07° on Head.

## Earlier interpretation (superseded by the paired-segment candidate)

StClair's rest segments are not the same proportions as Harry's. The documented Spine segment is about 1.32× Harry's, and StClair Spine1's segment is 0.7322 units compared with 0.3084 units for the mapped Harry Spine2 segment, about 2.37×. The same angular movement can therefore move StClair's upper torso farther through space, even though the rotation transfer itself is not amplifying it.

This was the hypothesis before the grouped-segment candidate. The candidate now explicitly combines the rotations and measures each segment across the full Harry span. Retest it at the existing 100% slider setting first so the mapping change can be judged on its own; do not infer a new slider value from the earlier measurements.

## Limits

This analysis uses extracted clip channels and rig rest offsets. It does not capture a live game pose, model skin weights, camera perspective, or in-game animation blending. The results identify the likely source of the visible sway but do not constitute visual acceptance of a damping value.
