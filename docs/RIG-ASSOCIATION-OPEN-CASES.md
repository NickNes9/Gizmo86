# Remaining skinned model to rig associations

Updated 2026-10-25 from the schema-19 archive lookup. Three JungleA foliage associations now use
the inferred type2 rig based on skin-palette compatibility, a weighted-vertex/rest-bone fit, and
the matching type2 animation family. Their displayed deformation still needs review. The yoyo-vine
mesh now has a documented palette-offset association to its matching rig. This note records the one
weighted model that remains without a selected rig.

## Newly resolved foliage models

| Model | Selected rig | Weighted parts | Fit evidence | Remaining limit |
|---|---|---:|---|---|
| `junglea_figleaf_01` | `__junglea__type2` | 4 | Normalized weighted-centroid RMS: 0.0357 for type2 versus 0.1132 for type1. | The near-duplicate `__junglea__type2_groundcover` scores 0.0364; names and the type2 clip family favor generic type2. |
| `__junglea__palmbush01` | `__junglea__type2` | 2 | 0.0721 for type2 versus 0.1487 for type1. | The groundcover variant scores 0.0731; visual confirmation remains open. |
| `__junglea__plant01` | `__junglea__type2` | 2 | 0.0669 for type2 versus 0.1433 for type1. | The groundcover variant scores 0.0681; visual confirmation remains open. |

The metric groups each vertex's position by the rig bone receiving its weight, fits one translation
between the model and candidate rig, then measures weighted bone-centroid distance normalized by
the mesh bounds diagonal. On the known `junglea_groundcover_01` control, the metric does not
distinguish `__junglea__type2_groundcover` from `__junglea__type2` (0.0868 versus 0.0864), so it is
not sufficient by itself to select between those near-duplicate branched rigs. The generic type2
choice for the three models is additionally supported by their JungleA family names and the
`junglea_type2_hit_soft` / `junglea_type2_hit_hard` clips associated with `__junglea__type2`.
Candidate scores are recorded in [junglea-foliage-rig-fit-analysis.csv](data/junglea-foliage-rig-fit-analysis.csv).

These are inferred structural links, not visual binding acceptance. The geometry and rig records
come from the installed PC `models.arc` and `characte.arc`; the animation-family evidence comes
from `animatio.arc`. No game archive was changed and no gameplay test was run.

## Full weighted-model crosswalk

The [schema-19 weighted-model crosswalk](data/skinned-model-rig-crosswalk.csv) lists all 186 skinned models, their resolver status/kind, selected rig and bone count, palette index coverage, candidate names, palette offsets, and archive/lookup fingerprints. Current counts are 105 direct model-name links, 5 known aliases, 75 inferred aliases, and 1 unresolved; all 185 selected rigs have in-range mapped palette indices. These are structural links, not visual skinning acceptance. Regenerate with [Export-SkinnedModelRigCrosswalk.ps1](../scripts/research/Export-SkinnedModelRigCrosswalk.ps1) and the current schema-19 lookup.

## Remaining unresolved models

| Model | Weighted parts | Palette evidence | Candidate evidence | Current decision |
|---|---:|---|---|---|
| `centModelAllSeg` | 132 | 110 distinct referenced indices, highest index 134 | All 132 mesh parts decompose exactly by palette into five `centModelMidSeg` sections, one `centModelFrontSeg`, and one `centModelRearSeg`; their part and triangle totals sum exactly to the combined mesh. | Component-to-palette offsets are now established, but the parent links between component roots are not. Keep unbound until the composite hierarchy is proven. |

The index separately links `junglea_groundcover_01` to `__junglea__type2_groundcover`; it served as a
nearby-geometry control for the new fit analysis.

The [schema-19 tail census](data/model-trailing-data-census.csv) records exact payload and opaque-tail fingerprints for extracted centipede and monkey-vine variants. Seven of eight centipede variants share the little-endian suffix word `0xDC1BFEC5`, which resolves to the generic `default` shader/texture record; the remaining word patterns are not decoded. These bytes do not supply the missing centipede hierarchy.

For the centipede family, the archive rig catalog contains `centModelFrontSeg` (31 bones),
`centModelMidSeg` (18), `centModelRearSeg` (20), `centModelRear` (17), `centModelMid` (11),
`centModelHead` (24), and `centModelCombined` (82). No single rig can address `centModelAllSeg`'s
referenced index 134. A new comparison below proves how every used palette index maps to a component
rig, but not how the component roots attach to one another. Keep the combined model unbound until
those parent links are evidenced; do not invent the chain from names alone.

### `centModelAllSeg` component palette decomposition — 2026-10-25

The model's 132 parts split into the exact source part counts of five middle sections, one front
section, and one rear section. For every source part, the complete referenced-bone palette occurs in
`centModelAllSeg` after the offset below. All 33 front palettes and all 14 rear palettes match; the
five middle sections each match all 17 palettes. This is stronger than an index-range fit because
the entire palette sets match. Vertex counts also match for 80 of the 85 middle parts, all 33 front
parts, and 12 of the 14 rear parts; the few differing vertex counts do not change the palette sets.

| Component occurrence | Source rig | Source palette bone indices | Destination palette index | Parts | Triangles |
|---|---|---:|---:|---:|---:|
| Middle section 1 | `centModelMidSeg` | 1–17 | source index + 0 | 17 | 212 |
| Middle section 2 | `centModelMidSeg` | 1–17 | source index + 17 | 17 | 212 |
| Middle section 3 | `centModelMidSeg` | 1–17 | source index + 34 | 17 | 212 |
| Middle section 4 | `centModelMidSeg` | 1–17 | source index + 51 | 17 | 212 |
| Middle section 5 | `centModelMidSeg` | 1–17 | source index + 68 | 17 | 212 |
| Front section | `centModelFrontSeg` | 1–30 | source index + 85 | 33 | 604 |
| Rear section | `centModelRearSeg` | 1–19 | source index + 115 | 14 | 180 |
| **Total** |  |  | **used indices 1–134; 135 slots including index 0** | **132** | **1,844** |

The component triangles total exactly `5 × 212 + 604 + 180 = 1,844`, matching the combined model.
The five middle palettes occupy 85 bone slots, then the front uses 30, then the rear uses 19; together
these account for every palette index through 134. The component rigs each have a local alignment root
at index 0. That local node is not referenced by the matching mesh palettes; this evidence therefore
establishes palette offsets for each component's deforming bones, not the destination parent of each
component root. In particular, it does not establish whether each middle root is parented to the prior
middle root, a shared root, or another bone, nor where the front and rear roots attach. The current
schema-19 animation catalog contains no clip name with a centipede/segment stem; this is only a
name-search result and does not rule out generic or otherwise named motion. No matching full-composite
animation rig is established, so the mesh remains unbound.

This decomposition was calculated from `skinPalettes` in the current schema-19 lookup and the
component rigs' ordered bone tables. It is structural archive evidence only; visual deformation and
runtime hierarchy behavior remain unverified. The existing tail probe still supplies no hierarchy or
root-parent evidence.

### Component geometry comparison — 2026-10-25

For an offline geometry check, the CLI exported `centModelAllSeg` plus its named `centModelMidSeg`,
`centModelFrontSeg`, and `centModelRearSeg` component models into a separate review folder. It also
exported the distinct `centModelCombined` model with its 82-bone rig. The AllSeg export is explicitly
static because the resolver correctly leaves its composite rig unmatched; the component exports use
their own selected rigs. These are review artifacts, not a new association.

Comparing ASCII FBX vertex arrays found that all 33 front-section parts have same-order geometry
matches in AllSeg within `1e-5` coordinate units. Sixteen of the 17 middle-section source parts also
match same-order geometry (the same 16 have matching vertex counts in each of the five component
occurrences); the body part differs by one vertex. Twelve of 14 rear parts match; the other two have
different vertex counts and no same-size geometry candidate. Matching arrays differ only by small
floating-point export noise. Crucially, the repeated section geometry retains the same coordinates in
the AllSeg file; the section spacing is not baked into those mesh vertex arrays. Geometry comparison
therefore confirms which component meshes are present, but cannot establish the missing section-root
translations or parent links. Do not synthesize a composite from these exports yet.

An exact, case-insensitive string scan of the installed game files found `centModelAllSeg` only in
`models.arc`. The `centModelFrontSeg`, `centModelMidSeg`, `centModelRearSeg`, and
`centModelCombined` strings occur in both `models.arc` and `characte.arc`. This is consistent with the
current lookup's lack of an AllSeg rig record, while the component and Combined rigs are present. It
does not rule out hashed references or runtime construction from component records; the scan only
searched readable exact names.

The `centModelCombined` FBX provides a useful comparison asset, but its 97-part mesh is separately
bound to the 82-bone `centModelCombined` rig. It is not the 132-part AllSeg mesh and does not supply
an index-compatible replacement. A same-order geometry comparison found only 26 of the 132 AllSeg
parts with any Combined part sharing both vertex and triangle counts; none of those candidates match
ordered coordinates within `1e-5` units, and the closest candidate has an RMS coordinate difference
of about 3.24 units. This does not rule out redesigned equivalent shapes, but it provides no exact
geometry correspondence for deriving AllSeg section placement from the Combined model. All exports
are linked below for manual inspection; no Blender import or game deformation was performed in this
pass.

### Why `centModelCombined` is not a direct substitute — 2026-10-25

The same schema-19 rig catalog contains an 82-bone `centModelCombined` rig, but it cannot be bound
directly to this mesh: `centModelAllSeg` references palette index 134, beyond that rig's final index
81. The component palettes also describe a different limb layout. Each of the five middle components
has four four-bone leg chains, while `centModelCombined` uses a different set of two-bone leg chains
along its body spine. Choosing the combined rig by family name or truncating the palette would
therefore misaddress weighted vertices. A future association needs an explicit per-component joint
map and root placement; the source archives currently do not prove those links. Keep this model
unbound until that mapping is established.

A bounded tail probe is recorded in [the model-surface notes](MODEL-SURFACES.md#centmodelallseg-tail-probe--2026-10-25): it found repeated default-resource identifiers but no readable rig names or hierarchy. The 27,915-byte remainder therefore does not currently supply the missing 135-joint mapping.

## Evidence and next useful evidence

The counts and names above are refreshed from the current Release
[`schema-19 model-tail lookup`](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json)
and its rig catalog. Of the 186 weighted models, 185 have a selected rig and only the centipede case in the table remains unbound. The index is generated from the installed PC archives and labels these
links as structural evidence. The three new JungleA type2 inferred aliases are included in these counts and still await visible deformation review; structural association does not imply visual acceptance.

The three inferred foliage links are applied by the model resolver and shared by preview and FBX
export; their visual bind is still unaccepted. The centipede remains the only model without an
automatic rig association.

### Separate animation association for the yoyo-vine asset

The three clips `monkeyanimvineswingdeploy`, `monkeyanimvineswingsideways`, and
`monkeyanimvineswingyoyo` each have 77 bone channels in `animatio.arc`; the only 77-bone rig in
`characte.arc` is `monkeyvine`. The shared animation resolver now associates those clips to that
rig using a prefix alias plus exact channel-count guard. This allows the clips to be selected for
preview/export, but does not assert that they deform this mesh correctly.

The yoyo mesh has now been associated with `monkeyvine` through an inferred per-model palette offset
of -4. The schema-19 lookup records the offset; the preview and FBX paths apply it before binding.
This differs from the other model's same-named animation association and is documented as structural
evidence, not visual acceptance. The refreshed Release lookup is
[`current schema-19 snapshot`](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json).

### Yoyo-vine model comparison — 2026-10-25

The schema-19 comparison of `monkeyanimvineswingyoyo` and the name-matched `monkeyvinemodel` found
that subtracting four from the yoyo mesh's palette indices maps 60 of its 62 part palettes exactly
to palette sets used by the base model. Fifty-eight of the 62 parts also have matching vertex counts;
the remaining two use additional palette combinations, but those mapped indices are still within
`monkeyvine` indices 0–76. Every yoyo palette index is in the range 6–79 before the offset and 2–75
after it. Both meshes have 1,393 triangles, and the yoyo mesh has two additional parts. Its three
same-stem clips have 77 channels, matching the unique 77-bone `monkeyvine` rig. Together, the shared
model family, uniform offset, palette overlap, and animation channel match support a -4 model-specific
palette offset; the app now applies that offset in preview and FBX export. Visual deformation still
needs confirmation. The two unique part palettes are not dropped or remapped separately.

## FBX review exports

A schema-16 review pack was exported with selected rigs and skin weights, plus decoded source-texture sidecars:

| Model | FBX | Texture | Skin deformers | Clusters | Bones |
|---|---|---:|---:|---:|
| `junglea_figleaf_01` | [FBX](../artifacts/research/fbx-junglea-type2-schema16-review/junglea_figleaf_01/Models/junglea_figleaf_01.fbx) | [PNG](../artifacts/research/fbx-junglea-type2-schema16-review/junglea_figleaf_01/Models/junglea_figleaf_01.fbm/tex_00000000_a_figleaf3.png) | 4 | 7 | 8 |
| `__junglea__palmbush01` | [FBX](../artifacts/research/fbx-junglea-type2-schema16-review/__junglea__palmbush01/Models/__junglea__palmbush01.fbx) | [PNG](../artifacts/research/fbx-junglea-type2-schema16-review/__junglea__palmbush01/Models/__junglea__palmbush01.fbm/tex_00000000_a_kg_palm_leaf03.png) | 2 | 5 | 8 |
| `__junglea__plant01` | [FBX](../artifacts/research/fbx-junglea-type2-schema16-review/__junglea__plant01/Models/__junglea__plant01.fbx) | [PNG](../artifacts/research/fbx-junglea-type2-schema16-review/__junglea__plant01/Models/__junglea__plant01.fbm/tex_00000000_jungle_jj_planta.png) | 2 | 5 | 8 |

The FBX files contain skeleton and skin-cluster records; matching animation clips were not included. Texture sidecars use archive texture pixels without Gizmo preview lighting. This confirms the exporter emitted rig/weight structures, not that an FBX importer deforms them correctly. Blender visual review remains open.

The separate centipede geometry review pack is under
[`centModel-component-geometry-20261025`](../artifacts/research/centModel-component-geometry-20261025/).
It contains static `centModelAllSeg`, the three individually rigged component exports, and a rigged
`centModelCombined` comparison export. These files preserve the source distinction and should not be
treated as a solved composite rig.

| Export | FBX | Use |
|---|---|---|
| `centModelAllSeg` | [static mesh](../artifacts/research/centModel-component-geometry-20261025/centModelAllSeg/Models/centModelAllSeg.fbx) | Inspect the full mesh split into components; it has no composite skeleton attached. |
| `centmodelmidseg` | [rigged middle section](../artifacts/research/centModel-component-geometry-20261025/centmodelmidseg/Models/centmodelmidseg.fbx) | Inspect the five repeated palette sections' source rig and weights. |
| `centmodelfrontseg` | [rigged front section](../artifacts/research/centModel-component-geometry-20261025/centmodelfrontseg/Models/centmodelfrontseg.fbx) | Inspect front palette source rig and weights. |
| `centmodelrearseg` | [rigged rear section](../artifacts/research/centModel-component-geometry-20261025/centmodelrearseg/Models/centmodelrearseg.fbx) | Inspect rear palette source rig and weights. |
| `centModelCombined` | [separate rigged comparison](../artifacts/research/centModel-component-geometry-20261025/centModelCombined/Models/centModelCombined.fbx) | Compare the distinct 97-part mesh and its 82-bone rig; it is not an AllSeg bind. |

To resolve the remaining centipede case, seek a matching full source rig or model-instance reference
in the game archives. The separate yoyo-vine offset is now supported by the sibling model's palette
layout and matching animation family, but it still needs visual preview confirmation.

## Unmatched animation review set

The current schema-19 Release lookup has 205 unmatched clips. Their largest groups are 70 one-channel assets, 33 three-channel assets, 19 52-channel clips, 14 54-channel clips, 13 five-channel clips, and 10 22-channel clips. One zero-channel entry is `KH_Collect_Idol_ExplorerAnimOfferPOSE`. The 22-channel Pogo N clips have no 22-bone rig in this catalog; `PogoStickN` has 21 bones.

The 2026-10-25 exact scene-alias follow-up resolves two formerly unmatched clips: `scene_18_qclaw_final` → `quickclaw` (54 channels, matching the model's 54-bone rig), and `scene_59_1_mole` → `themole` (60 channels, matching the model's 60-bone rig). Each association is limited to the exact normalized clip key and exact rig channel count. The same-channel alternatives (`MonkeyBabyModel` and `scarabmodel`) are excluded by the actor-name evidence. See the [refreshed schema-19 lookup](../artifacts/research/game-asset-lookup-20261025-script-resource-keys/asset-function-lookup.json). These links do not substitute for visual animation-preview acceptance.

[`unmatched-animation-rig-review.csv`](data/unmatched-animation-rig-review.csv) lists every unmatched clip with duration/event metadata, same-channel rig names/counts, and already-resolved peers in the same numbered scene. Both same-channel candidates and scene peers are context only; the report does not assign rigs. Its [manifest](data/unmatched-animation-rig-review-manifest.json) fingerprints the exact lookup and all nine source archives. Regenerate both files with [`Export-UnmatchedAnimationRigReview.ps1`](../scripts/research/Export-UnmatchedAnimationRigReview.ps1) and the current schema-19 lookup.

### Resolved offline from name and rig evidence — 2026-10-25

`scene_71_stcaire` is a spelling variant for the StClair scene clip. It has 64 channels, and StClair
is the only 64-bone rig in the catalog. Other clips in the same scene group resolve to Harry and
Pusca by their distinct names and 76/74 channel structures. The shared resolver now recognizes
`stcaire` only when the 64-channel constraint matches StClair. This is an archive-level association;
it still needs preview acceptance before claiming the animation visibly plays correctly.
