# PC model surfaces — 2026-10-05

## Before and after

Before: heuristic vertex scanning produced rotating point clouds. The handoff treated faces and texture association as unresolved. After: a structured PC model reader produces triangle strips and links base textures through shader IDs. The desktop preview has textured surfaces, drag rotation and double-click reset. The legacy point preview remains a fallback when structured geometry is unsupported.

Sources were read as research data, never executed as instructions. The installed game and original research collection were not modified.

## Blender script audit

Inspected every source in `C:/Users/Nick/Downloads/Sort/PITFALL/q`, plus root `ObjectScriptV0.txt` and `LevelsPC.py`. Source/AST inspection was used; Blender scripts were not executed.

| Source | Useful behavior / limitation |
| --- | --- |
| `ObjectScriptV0.txt` | Searches for an index marker; falls back to alternating sequential triangle strips. No texture or UV import. |
| `ObjectScriptV1.3.1.txt` | Same strip approach; creates image texture nodes; includes a character UV multiplier of 32, which is a heuristic rather than a general format rule. |
| `ObjectScriptV2_UV.py`, `Pitfall Import Model.py` | Strip fallback and UV handling; no image texture node wiring. |
| `working_v1.py`, `working_v2.py`, `working_v2.5.py`, `working_v3.py`, `working_v4.py`, `working_v5.py`, `working_v6.py` | Variants of the vertex/index scanner with strip fallback; none establishes a general texture association. |
| `rig test 1.txt` | Rig parsing/mesh exploration, not a face or texture importer. |
| `LevelsPC.py` | Searches for plausible index counts and 16-bit strips; handles restart markers and has sequential-strip fallback. No texture association. |
| `quickclaw.txt` and other binary/image samples | Asset/reference data, not Python source. |

The strongest clue was the alternating strip fallback: independent triples are not the only possible implicit topology. Marker searches and plausible-float scans are insufficient for reliable parsing.

## Structured layout

Primary reference: [Helco ERModel.cs](https://github.com/Helco/Pitfall/blob/5f1b9412d760bb99e2ab48410e8f9b52932e1025/Pitfall/Storables/ERModel.cs), with `pit-model.bt`, `pit-shader.bt` and its Unity model importer at the same commit. This project's implementation is independent. The reference importer has implicit-index allocation and first-triangle issues that were not reproduced here.

Header: six zero bytes, NUL-terminated model name, zero byte, float, submodel count. Each submodel contains an unknown u32 and variant count. Each variant starts with material ID, geometry flags and reported geometry count, followed by commands:

- 0: geometry, beginning with u32 vertex count and float4 positions.
- 1: u16 index plus byte value.
- 2/4: enable extra per-vertex stream; 3/5: disable it.
- 6: end of variant stream.

Geometry flags control UV float2 (0x02), packed colors (0x04), packed normals (0x08) and indexed strips (0x20 unless 0x10000000 is set). Optional streams precede the index count and u16 indices. Otherwise indices are sequential. Alternating winding, degenerate triangles and 0xFFFF indexed restart markers are handled. Half precision (0x10) is explicitly unsupported. Tiled UV coordinates are preserved. Post-geometry transforms/rig data remain unparsed.

## Material and texture association

Variant material ID matches `shaders.arc` table `StoredCrc`; this field acts as an identity for this association, not a calculated payload checksum. Shader data starts with name NUL, layer count, 41 bytes of fixed fields and the first layer's u32 texture ID. Texture ID matches `textures.arc` table `StoredCrc`. Ambiguous duplicate IDs are not guessed.

Quickclaw: `0x9B9BEB5A` resolves to `quickclaw_head`; `0xE7C01674` resolves to `quickclaw_body`. All 56 material IDs in a50 matched shader entries; 49 resolved base textures. An alias such as shader `a_jj_groundleaves_illuminated` resolves texture `a_jj_groundleaves`, demonstrating why filename matching is insufficient.

## Evidence and limits

Read-only CLI parsing of installed `models.arc`: 1,797 entries, 90,425 geometry parts, 4,417,077 vertices and 3,622,214 nondegenerate triangles; zero parse failures or out-of-range indices. An independent Python structural pass also parsed all 1,797 entries successfully.

Quickclaw: 79 parts, 3,546 vertices, 2,080 triangles and two linked textures. a50: 2,443 parts, 97,818 vertices, 78,787 triangles and 49 linked textures. These counts differ from old heuristic chunk counts because the structured reader follows actual stream boundaries.

C# rasterizer output at two angles was generated for both samples. Quickclaw's inspected frame shows a recognizable solid textured character. The initial a50 frame exposed collision/occlusion helper boxes. Preview filtering now hides collision-named shaders and exact names `gp_occluder`, `gp_effector`, `gp_wall_native`; this is an explicit naming heuristic, not decoded engine visibility flags. The final expanded helper filter has not been visually rechecked.

The preview uses an orthographic camera, depth buffering, double-sided triangles, repeating nearest texture sampling, alpha cutout and simple face shading. Only the first shader layer is displayed; vertex colors, engine blending/lighting, skinning and animation are deferred. No mesh export or mod replacement support is claimed by this change. Rendered-frame verification is separate from live desktop interaction, which has not been exercised this session.

Automatic approval review rejected adding focused regression tests under the user's testing restriction. No new test file was added and the suite was not run this session. Historical 1,037-test claims belong to the previous build.

## Correction to the prior handoff

The prior negative experiments remain historical evidence about the heuristic scanner, not exclusions of the structured format. In particular: the consecutive-triples test does not exclude strips; optional attribute streams were misidentified as weights; 0x06 is a stream terminator; material association is available through shader archive IDs. There is no need to invent a per-model index pool to render the surveyed PC assets.

## Level entries and thumbnails follow-up

`levels.arc` is an instance/container format rather than ERModel geometry. Helco's `LevelFile.cs`, `ERLevel.cs` and `EIStaticSubModel.cs` describe its graph and model-resource references. Read-only archive-table inspection found all 90 installed level entry names have a same-named `models.arc` entry. Selecting a level now previews that matching static level mesh with the same textured renderer; metadata/status explicitly state that placed level instances are not assembled. Raw inspection/export still targets the selected original level payload. This name association is a preview convenience, not a decoded instance graph or proof of resource-ID relationships.

Model and level thumbnails now use the surface rasterizer at the existing thumbnail size, same starting angle and same material/helper handling as the pane. Existing thumbnail cancellation, concurrency limit and LRU cache remain in use. Unsupported models retain their previous point-thumbnail fallback. Live thumbnail/level acceptance remains pending; no test suite was run for these adjustments.
