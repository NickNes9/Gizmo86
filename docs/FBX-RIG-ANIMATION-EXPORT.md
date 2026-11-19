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

## Blender bone-axis correction follow-up — 2026-10-25

The optional **Align bone axes for Blender** export setting now applies to both the bind pose
and every sampled animation pose. For each bone, the exporter derives one correction from its
original converted bind transform `G` and Blender-oriented bind transform `A`, then applies
`A * inverse(G)` to each converted posed global transform `P`. With the writer's row-vector
matrix convention, the skin transform remains invariant:
`inverse(A) * (A * inverse(G) * P) = inverse(G) * P`. This keeps the mesh deformation tied to
the exported weights while changing the displayed bone frame; animation no longer has to be
dropped when the option is enabled.

The desktop **Include matching character animations** option and Blender bone-axis option can
now be selected together. Blender-oriented bone frames are the default for FBX export so the
usual Blender workflow gets the corrected display axes. The original frames remain available
through **Align bone axes for Blender** being unchecked or the CLI `--fbx-native-bone-axes`
override; `--fbx-blender-bones` remains an explicit compatibility flag. Matching animation
export remains opt-in to avoid unexpectedly writing large animation sets.

This is source/build-level evidence only. Blender is not installed in the available environment,
so mesh assembly, displayed bone axes and animated deformation still need a real Blender import
before this item can be accepted. In particular, this change does not merge source mesh parts.

### Branch-aware Blender bone-frame selection — 2026-10-25

An offline StClair hierarchy check exposed a flaw in the old bone-axis aim: it averaged every
child direction. StClair `Bip01 Spine` has the two thigh branches plus `Bip01 Spine1`; the old
average points opposite `Spine1` (dot product -1.00), even though `Spine1` is the straight
continuation of the incoming spine axis. `AimBoneFramesAtChildren` now picks the child most
aligned with the incoming parent-to-bone direction and uses child length only to break near-equal
ties. Roots and coincident joints use the original local +Y axis as the alignment hint. This keeps
branch limbs from steering the displayed bone frame away from the main chain. It changes FBX
display frames and their matching bind/animation corrections only; it does not change the game's
runtime rig or skin palette.

The result is a source-level correction supported by the archived hierarchy geometry. The current
schema-18 StClair FBX predates this change and must be freshly exported from the rebuilt CLI before
it can be reviewed. No Blender import or visual acceptance is claimed.

### Fresh branch-aware StClair FBX and axis audit — 2026-10-25

The Release solution built with zero errors, then the CLI exported StClair from the installed PC
data into a new research folder with the branch-aware selector and matched animations enabled.
[`stClair.fbx`](../artifacts/research/fbx-stclair-branch-aware-20261025/Models/stClair.fbx) is
18,842,772 bytes (SHA-256
`6BFEBC43C03601D9A78AF9D4B2175C3FEDE2DBD97B2489091B15B5FC4E82B003`) and contains 64 limb
nodes, 18 animation stacks, 135 bind-pose nodes, and two decoded texture sidecars. The zero-track
`stclair` archive entry remains omitted with an explicit CLI note.

[`Test-FbxBoneAxes.ps1`](../scripts/research/Test-FbxBoneAxes.ps1) reconstructs the ASCII FBX
LimbNode hierarchy and checks each exported local +Y bone axis against its direct child joints.
All 36 StClair bones with non-coincident child joints align to at least one child within dot
tolerance 0.01 (36/36); in particular, exported `Bip01 Spine` points to `Bip01 Spine1` with dot
1.00 and 0-degree angular difference. The existing
[`Test-FbxSkinBindings.ps1`](../scripts/research/Test-FbxSkinBindings.ps1) also passes on this
fresh file: 68 geometries/deformers, 153 clusters, 4,274 weighted vertices, zero unweighted
vertices, maximum influence-sum deviation `6e-8`, and 135 BindPose nodes/matrices. These checks
show the exported FBX data is internally aligned and its skin/bind records remain consistent.
They do not prove Blender's visual interpretation; Blender import, mesh assembly, and visible
deformation still need acceptance.

An unanimated Harry control export was generated with the same Release writer at
[`harrymodel.fbx`](../artifacts/research/fbx-harry-bone-axis-control-20261025/Models/harrymodel.fbx)
(1,341,746 bytes; SHA-256
`27D73445054654709531DD041B841DC3815237A93623F852CE03423911669F47`). Its independent axis
audit aligns all 47 bones with non-coincident child joints within dot tolerance 0.01 (47/47).
Its skin/bind audit passes with 83 geometries/deformers, 229 clusters, 5,350 weighted vertices,
zero unweighted vertices, maximum influence-sum deviation `6e-8`, and 162 BindPose nodes/matrices.
This second hierarchy supports that the branch-aware selector is not StClair-specific. Both
exports remain structurally inspected only; neither has been opened in Blender.

## Rig reference-matrix audit — 2026-10-25

A static comparison across all 4,372 bones in the 268-rig schema-7 catalog found that each stored ReferenceMatrix exactly matches the matrix reconstructed from that bone's RestRotation at the decoded float precision. Each InverseReferenceMatrix also multiplies with its ReferenceMatrix to identity with zero measured residual. The archived matrices therefore do not carry a second bone-axis correction that the FBX writer is missing.

FbxWriter.BuildRigData currently constructs the exported bind transforms from RestRotation and RestPosition, then optionally aims each local +Y frame toward its children for Blender. That source path agrees with the archived reference rotations. Applying ReferenceMatrix as an extra rotation would duplicate the same orientation and is not justified by this evidence. The sideways/odd Blender bone presentation remains unresolved; further diagnosis should inspect axis conversion, local/global transform interpretation, FBX bone-roll display, and cluster bind-space together in an actual importer. No Blender visual acceptance is claimed.
## FBX axis metadata correction — 2026-10-25

An independent parse of fresh schema-19 exports overturned the earlier axis assumption recorded
above. The PC model/rig data is Z-up: in the stored StClair export, Pelvis, Spine, Spine1, Neck,
and Head have their vertical progression along +Z. The selected legacy transform
`(x, y, z) -> (x, z, -y)` maps that source +Z to serialized +Y, so the converted FBX is Y-up,
not Z-up. The `YupToZup` enum/CLI label is retained for compatibility, but it does not describe
the actual source-to-file coordinate mapping.

The prior writer metadata was reversed in both modes. It claimed Y-up/+Z-front for `AsStored` and
Z-up/+Y-front for the transformed file, even though the corresponding node and bone transforms
were Z-up/-Y-front and Y-up/+Z-front. `FbxWriter` now emits metadata that matches the serialized
coordinates: `AsStored` is +Z-up/-Y-front; the legacy transform is +Y-up/+Z-front. Mesh, rig,
weights, bind poses, and animation transforms are unchanged by this metadata-only correction.

This was checked with [ufbx](https://github.com/ufbx/ufbx) v0.0.5, which supports both ASCII and
binary FBX; the reusable report script now records bone-position bounds, pelvis-to-head direction,
declared axes, and child-bone alignment. Autodesk's [FBX axis-system API
reference](https://help.autodesk.com/cloudhelp/2018/ENU/FBX-Developer-Help/cpp_ref/class_fbx_global_settings.html)
documents that scene coordinate axes are set/read through `FbxGlobalSettings`, and Autodesk's
ASCII FBX example stores `UpAxis`, `UpAxisSign`, `FrontAxis`, and `FrontAxisSign` together. See
[the credited research links](RESEARCH-LINKS.md) for both sources.

Two fresh no-animation StClair exports from the corrected Release CLI were parsed independently:
[AsStored axes](../artifacts/research/fbx-axis-metadata-corrected-stored-20261025/Models/stClair.fbx)
(SHA-256 `70092CEA2E25B506A114F92724422979EEB7DA0562F3C20358C8F4ECCAD4C662`) and the
[legacy transformed axes](../artifacts/research/fbx-axis-metadata-corrected-transformed-20261025/Models/stClair.fbx)
(SHA-256 `048134035B2A29FD113F8BF7F5A35E318FF00F9B780E053BA8D436D3E3CC50BF`). ufbx reports
the first as +Z-up/-Y-front, with pelvis-to-head progression along Z, and the second as
+Y-up/+Z-front, with pelvis-to-head progression along Y. Both retain 64 bones, 68 skin deformers,
153 clusters, and 36/36 aligned non-coincident child axes. Full [stored-mode report](../artifacts/research/fbx-axis-metadata-corrected-stored-20261025/ufbx-import-report.json)
and [transformed-mode report](../artifacts/research/fbx-axis-metadata-corrected-transformed-20261025/ufbx-import-report.json)
are saved beside the exports.

The full corrected StClair animation candidate is also available at
[stClair.fbx](../artifacts/research/fbx-stclair-axis-metadata-corrected-animations-20261025/Models/stClair.fbx)
(87,579,299 bytes; SHA-256 `22F06AE84F06999E87E994AD237BA8EE8F65A117DAA8415E538A944F76D335D6`). The CLI matched 23
animation resources, correctly omitted the zero-track `stclair` resource, and wrote 22 stacks;
ufbx reports 22 layers, 4,293 curves, Y-up metadata, 68 skins, 153 clusters, and 36/36 child axes
aligned. See the [animated export report](../artifacts/research/fbx-stclair-axis-metadata-corrected-animations-20261025/ufbx-import-report.json).

Blender 5.2.3 rejects these ASCII FBX files, so a Blender visual import is still unavailable from
this export path. The Blender FBX add-on's [`parse_fbx.py`](https://github.com/blender/blender-addons/blob/main/io_scene_fbx/parse_fbx.py)
is a binary parser: `parse_version()` returns zero when the binary header is absent, and
`parse()` raises `Invalid header` for that same case. This points to a format-support gap in the
Blender importer, rather than proving these ASCII files are malformed. The ufbx parse verifies
file declarations and serialized transforms; it does not establish how Blender displays the rig.
The remaining implementation step is a binary FBX output path; after that, inspect bone
directions, mesh binding, and a representative animation in Blender. The current writer still
emits ASCII and should not be described as Blender-importable until a binary path exists.

## Representative Frog model export — 2026-10-25

A no-animation CLI export of the archive resource frogmodel was generated at artifacts/research/fbx-frogmodel-schema10/Models/frogmodel.fbx, using the schema-10 palette-resolved FrogModel rig, Z-up conversion, and Blender bone-axis option. The accompanying source-texture PNG is in the FBM sidecar folder.

A static inspection of the ASCII FBX found 14 skin deformers, 34 bone clusters, and 34 skeleton limb nodes. Its metadata declares Z-up and +Y front, which was the old writer declaration for the selected conversion. The later ufbx axis audit above shows that metadata did not match the serialized Y-up transforms; retain this file as a historical sample rather than an axis-correct export. The reusable audit also found that this schema-10 file has no BindPose object. Blender visual inspection remains open.

## Structural FBX skin and bind-pose audit — 2026-10-25

[`Test-FbxSkinBindings.ps1`](../scripts/research/Test-FbxSkinBindings.ps1) audits exported ASCII FBX files without opening Blender. It checks skin-to-geometry and cluster-to-skin links, matching index/weight array lengths, vertex index ranges, finite normalized influence totals, BindPose node/matrix counts, and pose membership for skinned mesh nodes and cluster links. It also compares each cluster's `Transform` and `TransformLink` matrices with the corresponding mesh and bone BindPose matrices. Matrix and influence tolerances are configurable; vertices with no influences are reported separately as warnings. This verifies file structure; it cannot prove the target DCC imports or deforms the character correctly.

The audit passed on the fresh schema-18 StClair FBX: 68 mesh geometries, 68 Skin deformers, 153 clusters, 4,274 weighted vertices, zero unweighted vertices, maximum per-vertex weight-sum deviation `6e-8`, and 135 BindPose nodes with 135 matrices. It also passed on a fresh no-animation Frog export at `../artifacts/research/fbx-frogmodel-bindpose-schema18/Models/frogmodel.fbx` (101,996 bytes; SHA-256 `D687DA08EAF979B6FCFDC3266D5D8E5D348899222156462263BD617141793241`): 14 geometries, 14 Skin deformers, 34 clusters, 113 weighted vertices, zero unweighted vertices, maximum deviation `6e-8`, and 34 BindPose nodes/matrices. Both audits found all skinned mesh model nodes and linked bones in the bind pose. Neither export has been visually accepted in Blender.

## StClair character export for Blender review — 2026-10-25

The CLI exported the archive model stClair with its native rig, skin weights, matching animations, the legacy axis transform, and Blender bone-axis option to artifacts/research/fbx-stclair-animations-schema11/Models/stClair.fbx. Two source-texture PNG sidecars were emitted. The 18,797,898-byte ASCII FBX contains 68 Skin deformers, 153 bone clusters, 128 skeleton model/node-attribute records for the 64-bone hierarchy, 18 animation stacks, 18 layers, and 3,498 animation curves. Its Z-up/+Y-front metadata uses the old writer declaration; the corrected metadata mapping is documented below.

The archive lookup associates 19 entries with StClair; the FBX contains 18 stacks. A fresh diagnostic export reports that the omitted `stclair` resource has no channel with multiple keys (zero animated tracks), so it is not a motion clip and does not need an FBX stack. The exporter now reports this reason instead of silently skipping it. The diagnostic FBX is `artifacts/research/fbx-stclair-diagnostic-schema11/Models/stClair.fbx`.

This gives Blender a representative player model and animation set to inspect. It is structural export evidence only: no Blender import or visual deformation/axis acceptance was performed.

## Schema-12 inferred rig export samples — 2026-10-25

Using the schema-12 palette/name aliases, the CLI exported five additional skinned resources into `artifacts/research/fbx-schema12-inferred-rig-samples/`. Static FBX inspection confirms that each file contains the selected skeleton and skin clusters:

| Model | Resolved rig | Skin deformers | Clusters | Limb nodes |
| --- | --- | ---: | ---: | ---: |
| [pogomodeln](../artifacts/research/fbx-schema12-inferred-rig-samples/pogomodeln/Models/pogomodeln.fbx) | PogoStickN | 21 | 22 | 21 |
| [hidingbush](../artifacts/research/fbx-schema12-inferred-rig-samples/hidingbush/Models/hidingbush.fbx) | ninjabush | 4 | 12 | 15 |
| [jm_gysier](../artifacts/research/fbx-schema12-inferred-rig-samples/jm_gysier/Models/jm_gysier.fbx) | geyser | 6 | 9 | 5 |
| [junglea_groundcover_01](../artifacts/research/fbx-schema12-inferred-rig-samples/junglea_groundcover_01/Models/junglea_groundcover_01.fbx) | __junglea__type2_groundcover | 2 | 7 | 8 |
| [a03b_breakable_tree_idle](../artifacts/research/fbx-schema12-inferred-rig-samples/a03b_breakable_tree_idle/Models/a03b_breakable_tree_idle.fbx) | a03b_breakable_tree_falling | 13 | 13 | 8 |

This demonstrates that Gizmo can carry the resolved rig and per-part skin palette into FBX for these resources. It does not prove that Blender displays the bind pose, weights, or axes correctly. All five remain pending visual inspection.

## Schema-16 JungleA foliage review exports — 2026-10-25

The inferred `__junglea__type2` aliases for `junglea_figleaf_01`, `__junglea__palmbush01`, and `__junglea__plant01` now have bounded FBX examples in [the rig-association evidence note](RIG-ASSOCIATION-OPEN-CASES.md#fbx-review-exports). Static inspection confirms skin deformers and clusters in all three. Their source textures are sidecar PNGs, with no Gizmo viewport lighting baked in. These exports establish structural output only; import, bind pose, deformation, and bone-axis review remain open.
## Refuse skin export when the rig cannot represent the palette — 2026-10-25

The model-to-rig resolver now checks every referenced skin-palette joint before selecting even a unique model-name or inferred-alias rig. The preview reports when that association is withheld. During export, a mismatched palette no longer proceeds with the undersized rig: Gizmo leaves the resource as static geometry and reports that the skeleton and skin clusters were omitted. Nicole's documented cross-rig fallback is used only when every missing source index has a unique same-name joint in the target rig. This prevents a structurally invalid skeleton/weight export from being presented as a successful binding. It does not address Blender display differences for already-valid FBX files, and no Blender visual check was performed in this batch.

## Explicit FBX bind-pose record — 2026-10-25

`FbxWriter` now emits an FBX `Pose` object of type `BindPose` whenever a resolved rig has skinned parts. It records the global matrices for every skinned part model, the asset and skeleton roots, the scene root, and all exported bones. Bone entries use the same converted, Blender-oriented bind matrices already written as the cluster `TransformLink`; mesh entries are identity because the exported mesh model nodes are identity. This closes a missing structural piece in the skin export and keeps the pose record consistent with the existing cluster matrices.

This follows Autodesk's [FBX SDK skin export example](https://help.autodesk.com/cloudhelp/2019/ENU/FBX-Developer-Help/cpp_ref/_export_scene01_2main_8cxx-example.html), which stores global bind matrices for linked bones and their ancestors plus the skinned geometry node, and the [`FbxPose` API](https://help.autodesk.com/cloudhelp/2020/ENU/FBX-API-Reference/cpp_ref/class_fbx_pose.html). The Release solution build succeeds with this change; no test suite or Blender import was run. Bone display and live deformation remain unverified. The pose metadata does not itself change the bone-axis calculation.

## Validation

- Core, Desktop, CLI and test assemblies build in Release.
- `FbxWriterTests`: 11/11 pass, including rig/weight and animation output fixtures.
- `AssetExporterTests`: 26/26 pass; the complete suite ran 1,111 tests with 12 environment-dependent skips and one unrelated failure in `CatalogViewModelTests.NoModelTypeDerivesFromAvaloniaOrExposesAnAvaloniaType` (`PreviewPane._animationTimer` exposes `DispatcherTimer`).
- Desktop release published to `artifacts/publish/Gizmo86/win-x64`.
- Game archives are read-only; this change writes only exported artifacts and application code.


## User inspection — 2026-10-21

The user reports that the exported rigs work and the models look okay overall, but some meshes appear broken into separate parts. Skeleton bones also display differently from the mesh/rig logic. Keep visual acceptance open until mesh assembly and bone display are corrected and checked in Blender.

## Fresh StClair export with explicit bind pose — 2026-10-25

Rebuilt the Release CLI from current source, then exported `Models/stClair` from the read-only PC install with `--fbx-animations` into [the schema-18 research output](../artifacts/research/fbx-stclair-bindpose-schema18/Models/stClair.fbx). The ASCII FBX is 18,826,708 bytes (SHA-256 `8160E4789B70494978A9052A8ACAB4DE76AD40EB912B5B6F0D49AA7CF06353EF`) and contains one `BindPose` with 135 `PoseNode` entries and 135 matrices, 64 limb nodes, 68 Skin deformers, 153 bone clusters, 18 animation stacks/layers, and 3,498 animation curves. Two original source-texture PNGs are emitted beside the FBX. Its Z-up/+Y-front metadata is the old declaration and disagrees with the file's transformed Y-up bone positions.

The source archives were `Game/data/models.arc` (236,917,119 bytes, SHA-256 `F6C29545001DECB78B051DE6B576524071C465718139D8B995A4B01198A1D963`), `characte.arc` (821,871 bytes, SHA-256 `222E745EB4603B28BE3EAEB5A7BA228DF69EDD89A0448906ADAe13AB7DC4E669`), and `animatio.arc` (32,860,890 bytes, SHA-256 `D3424B1F5AAEFCD7F50AA01E3000E737629C8D0DFCB5FB2DE529D73357F7BECD`). These hashes identify the installed inputs used for this capture.

The CLI reports that the indexed animation resource `stclair` itself has no multi-key channels (zero animated tracks), so it is omitted as a motion clip; the other 18 matched stacks are included. This is structural file inspection only. Blender import, bind deformation, mesh assembly, bone axes, and motion playback have not been checked in this capture. The source archive and FBX are retained without modifying the game install.

### Facial rig channels in the same export

The same FBX contains StClair's 12 weighted head/face controls: head and neck, both brows, both eyes, eyelids, jaw, and four lip joints. The exported skin data connects these joints through 47 cluster records. Across the 18 StClair animation stacks, static FBX connection inspection found 255 transform-channel links to these face/head/neck bones. Even `stclairanimrun` contains head, neck, and both eye rotation tracks; the idle, dizzy, strike, TNT, and turn-slide clips contain broader facial channels. This confirms that the face rig and its source animation channels are included in the export, not that a DCC displays their deformation correctly. The user's earlier in-game report that facial transfer was present but imperfect remains the runtime evidence; this FBX inspection does not replace it.

## Monkey yoyo-vine skin and animation review — 2026-10-25

The model-specific -4 palette offset is now carried into a fresh [yoyo-vine FBX](../artifacts/research/fbx-monkey-yoyo-palette-offset-animation-diagnostic-schema19/Models/monkeyanimvineswingyoyo.fbx), generated from the read-only PC archives with Blender-oriented bone axes and `--fbx-animations`. The file contains 62 Skin deformers, 166 bone clusters, and three animation stacks: `monkeyanimvineswingdeploy`, `monkeyanimvineswingsideways`, and `monkeyanimvineswingyoyo`. Two source texture PNGs are in its `.fbm` sidecar folder, and the manifest records their source CRC and SHA-256 fingerprints.

The exporter reports four resources matched to the `monkeyvine` set; `monkeyvinemodel` is correctly omitted because it has zero multi-key tracks. This is structural export evidence only. Blender import and the yoyo-vine's visible deformation/motion remain unreviewed. FBX SHA-256: `CF77FE46BF46075C292A187BD981F9DA9F68578B5D21B3409DC935CC40BB3D58`.

## Bounded animation streaming — 2026-11-16

The earlier writer retained every matched animation source, every sampled pose, and every curve array until the model FBX was assembled. `FbxWriter.Write` now accepts a lazy animation sequence. `AssetExporter` resolves the matching entry list, then decodes one source payload at a time. The writer samples and serializes that clip immediately, writes its object and connection fragments to temporary files, and releases the in-memory clip data before moving on. The final FBX writer copies those fragments in fixed-size chunks. Temporary spool files are removed when the export completes or fails.

The conversion guards are explicit: a source payload over 16 MiB is not decoded for this FBX conversion; one clip may contain at most 250,000 source track keys and 250,000 target-bone sample operations. These limits only govern the combined FBX convenience export. The standalone Animation category still allows users to export the original ARC payload and the decoded text view. The installed PC `animatio.arc` census contains 1,518 entries; the largest stored payload is 1,023,033 bytes, below the source-size guard. The key and pose-work limits do exclude some valid matched clips, and the exporter reports that reason.

Targeted writer verification passes 15/15 tests, including lazy source enumeration, animation object counts, and a synthetic oversized-key list that must be rejected before its keys are enumerated. The Release CLI builds with no warnings or errors.

A fresh `Models/stClair` export from the installed PC files matched 24 animation resources: 22 were written as stacks, one had no multi-key motion, and one exceeded the pose-work limit. The 78,033,736-byte FBX has 1,435 curve nodes and 4,305 curves. Its manifest records the source entry (`models.arc`, stored CRC `035980CA`), converter version, output hash, and two PNG sidecars. The output hash is `E3EB795E601F7A4CF387E601B1718D1CE0978BBC6F75F52F886C02E4DB6586F9`. The writer left no animation spool directories behind. This proves generation and provenance, not DCC import or playback.

A full `Datasets/HarryPlayer` run matched 404 animation resources and produced 357 stacks, 26,369 curve nodes, and 79,107 curves in a 1,004,453,677-byte FBX. Forty-seven matched resources were absent from that combined FBX; observed causes included clips with no multi-key motion and the per-clip pose-work guard. Their original entries remain available from `animatio.arc`. The FBX is too large for routine interchange, and peak working memory was not captured. A future split-export workflow is still needed for practical complete-set conversion.
