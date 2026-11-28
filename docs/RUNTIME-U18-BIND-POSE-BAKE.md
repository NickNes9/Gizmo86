# U18 humanoid bind-pose transfer

## Scope

The earlier PC humanoid profile rewrote model command-1 bone indices but left the original mesh vertices in the source character's bind pose. That is insufficient when the game renders the selected mesh on Harry's player rig: matching names does not align each mesh to Harry's reference transforms, and parent-fallback bones can produce conspicuous limb and body distortion.

This stage adds an optional bind-pose bake to `ModelRigRetargeter`. It converts each skinned vertex from the source reference pose into the mapped target reference pose, then writes the target bone indices. Existing retarget behavior remains byte-preserving unless the caller explicitly opts in.

## Transfer method

For each source bone, Gizmo builds a source-bind-to-target-bind matrix using the existing `ModelSkinning` implementation:

`inverse(source model-space rest transform) * mapped target model-space rest transform`

It applies those matrices to positions according to the model's four influence weights, normalizing by the sum of active weights. Geometry without a weight stream uses palette slot 0, matching the existing preview skinning rule. A vertex with all-zero weights remains unchanged. Vertices with no skin palette are kept unchanged and counted in the output report.

The command-1 palette is read in its original source-rig form for the bake, then reindexed to the target rig. The operation keeps the model byte length and command/chunk offsets unchanged. It rewrites XYZ only; the fourth position component remains byte-for-byte intact. Fixed-point positions use signed 16-bit values at 1/4096 units and fail with a clear error if the transformed coordinate cannot fit.

Flag `0x08` stores a four-byte packed normal. The bake rotates and re-normalizes these normals with the same skin influences. This uses the D3D9 `DEC3N` signed normalized 10:10:10 interpretation; the fourth two-bit field is preserved. This interpretation is based on the observed four-byte normal stream and the PC renderer's D3D9 format family; it still needs an in-game visual check against a known character. See Microsoft's [DEC3N vertex declaration](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3ddecltype).

## CLI use

The existing index-only command is unchanged. Add `--bind-pose` to bake source geometry onto the target rig's reference pose:

```text
gizmo86 model retarget <model> <source-rig> <target-rig> <out-model> --bind-pose
gizmo86 model retarget <model> <source-rig> <target-rig> <out-model> <map.csv> --bind-pose
```

The command also writes the existing `.map.csv` bone map and reports changed palette references, vertices baked, packed normals rotated, and unskinned vertices preserved. Output should be written to a disposable profile folder; do not replace an installed archive with a single model payload.

## Limits and next handoff

The RC93 report showed severe mesh distortion in Files and an unavailable roster switch. The WinForms Files viewer had been reading the baked mesh directly, while the runtime guard still expected hashes from the earlier palette-only profile. The disposable archive was restored using the profile's original SHA-256-checked payloads. Files now uses the original payload for main previews and thumbnails if it recognizes a previously rewritten archive. The current Gizmo launcher leaves character changes to the live controls. Generalizing StClair's native render-rig path to the other original models is still open.

- This is a geometry/profile-generation change, not proof that any roster character is playable. Per-character animation, cutscene, item, and level-transition checks remain separate. The bind-pose profile was applied to the named disposable game copy on 2026-11-28; it has not been visually accepted in game.
- A bind-pose bake aligns matched bones to the target rig and can change limb lengths toward the target proportions. It does not infer artistic body scaling or repair an incorrect bone map. Characters whose proportions should remain distinct may need a scale-preserving retarget policy rather than blindly using one target skeleton.
- The normal packing interpretation and transformed shading still need a rendered/game visual confirmation.
- The Release CLI build succeeded with zero errors in the preceding implementation step; no tests were added or run and no release candidate was built.
- The reversible profile was applied to `D:\Games\Pitfall - TLE - disposable\Game\data\models.arc` only. The apply → restore → apply cycle passed. Its 24 manifest ranges all matched a known hash afterward: 22 bind-pose payloads, one byte-identical original/retarget entry (`nichole_snowgear`), and StClair's original native-palette payload. Archive size remained 236,917,119 bytes. The prior profile was kept at `_Gizmo86-Humanoid-Retargeting.pre-bindpose-20261128`.
- The 22 generated payloads contain 93,138 baked vertices and 93,138 rotated packed normals; none reported unskinned vertices. Each payload preserved its model byte length and existing source/target bone-index mapping. These checks establish file integrity, not correct appearance, proportions, animation, cutscene behavior, or playability.
- The main game installation was not modified. The disposable game still needs a visual run to assess shading, body proportions, and each character's animations and actions.

## Provenance

- Existing implementation and model data: `ModelSkinning`, `ModelRigRetargeter`, `CharacterRigReader`, and the read-only PC `models.arc` / `characte.arc` in `D:\Games\Pitfall - TLE - disposable\Game\data`.
- Prior evidence and character outcomes: [U11 humanoid mesh retargeting](RUNTIME-U11-HUMANOID-MESH-RETARGETING.md), [U13 rig translation](RUNTIME-U13-HUMANOID-RIG-TRANSLATION.md), and [playable-character retargeting](PLAYABLE-CHARACTER-RETARGETING.md).
- Build: `dotnet build src/Gizmo86.Cli/Gizmo86.Cli.csproj --no-restore --configuration Release` succeeded with zero errors. NuGet emitted only the existing vulnerability-feed connectivity warning (`NU1900`).
