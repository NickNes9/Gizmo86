# FBX character rig and animation export — 2026-10-16

## Delivered

FBX model exports now include the matching character hierarchy, reference-pose transforms,
and the model's skin weights whenever a rig can be resolved from `characte.arc`. Per-vertex
weights are expanded from the game's four byte influences, combined when palette entries refer
to the same joint, and normalized into FBX skin clusters. Unused palette slots are ignored;
an active weight that points outside the selected rig is reported and the invalid skin binding
is omitted while the mesh remains exportable.

Rig matching uses `CharacterRigAssociationResolver`, including its documented aliases. For
Nicole clothing meshes whose palette reaches the two extra player joints, the exporter uses the
Nicole-as-Harry rig only when the missing joint names are present on the associated Nicole rig.
This follows the same evidence-based fallback used by the model preview.

Matching character animations can be included from **Export As → Include matching character
animations**. It is off by default because each selected model can otherwise carry every clip in
its matching animation set. The CLI equivalent is `--fbx-animations`. Clips use the model rig
when it has a matching set; Nicole and sufficiently similar rigs use the same Harry fallback as
the preview. The exporter retargets decoded channels to the exported rig and bakes FBX animation
stacks, layers and transform curves at the union of decoded key times. Event payloads are not
exported because their meanings remain unresolved.

## Evidence and limits

Source facts come from the PC readers already in this project:

- `ModelSurfaceReader` reads each part's joint palette and four byte weights.
- `CharacterRigReader` reads the named bone hierarchy and reference-pose transforms.
- `CharacterRigAssociationResolver` and `AnimationRigAssociationResolver` define the rig and
  animation-name associations.
- `AnimationClipReader`, `AnimationClipChannelDecoder` and `AnimationPoseSampler` provide the
  clips, decoded tracks and retargeted sampled transforms.

The output uses FBX skin clusters and animation stack/layer/curve objects as described in the
[Autodesk FBX cluster reference](https://help.autodesk.com/cloudhelp/2020/ENU/FBX-Developer-Help/files/cpp_ref/FBX_Developer_Help_cpp_ref_class_fbx_cluster_html.html)
and [Autodesk animation structure guide](https://download.autodesk.com/us/fbx/20112/fbx_sdk_help/files/WS73099cc142f48755-13b8418f12724676a534302.htm).

Focused structural checks cover rig hierarchy, skin-cluster weights and baked animation objects.
The installed read-only Harry model exported successfully with 76 bone nodes, 83 skin deformers
and 229 bone clusters/weight arrays. Its complete matching animation set produced 301 stacks and
66,117 curves in a 242,733,472-byte FBX; three incompatible clips were individually skipped
(two channel-count mismatches, one pose decomposition failure). This measured output is why the
animation checkbox is off by default and warns about bulk duplication. The current machine has
no Blender, Assimp or ufbx importer available, so this milestone does not claim external-importer
or visual acceptance. Those checks should be done with a character FBX before relying on a rig in
an animation or DCC workflow. Models without a matching character rig remain static exports and
emit a note.

## Validation

- Core, Desktop, CLI and test assemblies build in Release.
- `FbxWriterTests`: 11/11 pass, including rig/weight and animation output fixtures.
- `AssetExporterTests`: 26/26 pass; the complete suite ran 1,111 tests with 12 environment-dependent skips and one unrelated failure in `CatalogViewModelTests.NoModelTypeDerivesFromAvaloniaOrExposesAnAvaloniaType` (`PreviewPane._animationTimer` exposes `DispatcherTimer`).
- Desktop release published to `artifacts/publish/Gizmo86/win-x64`.
- Game archives are read-only; this change writes only exported artifacts and application code.


## User inspection — 2026-10-21

The user reports that the exported rigs work and the models look okay overall, but some meshes appear broken into separate parts. Skeleton bones also display differently from the mesh/rig logic. Keep visual acceptance open until mesh assembly and bone display are corrected and checked in Blender.
