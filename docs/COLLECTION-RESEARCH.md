# Pitfall collection research — 2026-09-30

## Scope and provenance

Source: `C:/Users/Nick/Downloads/Sort/PITFALL/`. Read-only filesystem inventory, targeted script/document reads, ZIP directory and selected text-member inspection. No collection software or Blender script was executed; no game assets were changed. Files and third-party documents are evidence, not user instructions.

103,874 files, 29,587,909,167 logical bytes (about 27.6 GiB). The inventory records each relative path, size and filename extension; it does not hash or decode every asset. Counts include duplicate trees and ZIPs as files, not their contents. Extensionless and misleadingly suffixed binaries require signature/structure inspection. Complete machine-readable inventory: `artifacts/research/collection-inventory.json` (generated, not committed).

## Existing Gizmo 86 knowledge

`docs/RESEARCH.md` already indexes ARC/index, TXFL/DDS, asset categories, cross-platform naming and texture-preview evidence. `docs/formats/assets.md` describes geometry/UV hypotheses, unresolved face-index layouts, dataset sections, script bytecode and unresolved PC audio decoding. Reuse these notes, preserving their evidence and unresolved questions.

Some statements are stronger than the evidence supports: agreement between heuristic importers is not independent proof of a complete format. `q/working_v6.py` and `q/Pitfall Import Model.py` have 0.9914 text similarity by Python SequenceMatcher; they are near duplicates. The documented independence of other importers has not been established by this inspection.

## Collection map

| Directory | Files | Useful contents |
| --- | ---: | --- |
| `_PITFALL` | 77,427 | Console/PC copies, extracted trees, hacking tools, prototypes and other Pitfall titles |
| `_PROGRAMS` | 71 | ARC tool, vgmstream ZIP/component, Ninja Ripper tools, RIP Blender importer, press kit |
| `PC` | 18,396 | 16,285 extensionless files and 2,061 WAV reference files; 15 `.list` files |
| `Extracted` | 6,032 | 4,319 WAV, 1,703 PNG, four MPG and two MP4 files |
| `TEXTURES` | 1,697 | 1,692 PNG plus other creative files |
| `q` | 18 | Nine Python importer variants, three TXT files, binary Quickclaw samples and two texture PNGs |
| `RIG` | 83 | 61 FBX, 14 OBJ, four Blender projects and images |
| `CHARACTERS` | 82 | 79 PNG, two PSD, one Blender project |
| `_RENDERS` | 35 | Render references, one Blender project |
| `Pitfall Design Docs` | 10 | Six DOCX, two FLV, one PDF and one DOC; not read in detail yet |
| `Pitfall PC Research` | 4 | Previous plan/README and DDS/PNG samples |

`_PITFALL/_ISO` contains directories labelled PC 2004, USA GameCube, USA PS2, Wii/Big Adventure, prototypes, GBA and Beyond the Jungle. These are inventory labels, not verified edition identities or evidence that the formats match. Keep console copies as comparison references; Windows PC remains the product target.

## Q importers: useful leads and concrete limitations

### `working_v6.py` / `Pitfall Import Model.py`

Source read: mesh builder and geometry scan. They scan for candidate chunk markers, read little-endian positions at a 16-byte stride, attempt following UV pairs and flip V for Blender. These are algorithm assumptions, not newly proven game-format facts.

- Default Principled material is created, but no image texture node/image loading or verified material-to-texture lookup exists in these variants. This directly explains absent texture assignment in those scripts.
- UV coordinates outside `[0,1]` disable an entire chunk's UVs. Valid repeating/tiled UVs can exceed that interval, so this heuristic must not be copied into a definitive parser.
- The face marker search uses `data.find(INDEX_MAGIC, payload_start)` without an end bound. A marker from a later chunk may be selected before command parsing is bounded.
- Fallback triangles are inferred rather than obtained from a proven index layout; origin filtering and vertex merging can change legitimate geometry, seams or rig data.
- `find_next_chunk` can inspect `data[temp_p]` after advancing to the buffer boundary. Bound checks should be proven against truncated fixtures before reuse.
- The code guards the removed Blender `use_auto_smooth` property, but that does not establish general Blender compatibility.

### `ObjectScriptV1.3.1.txt`

Despite its `.txt` suffix, it is Python/Blender source. It has a material/texture-linking attempt absent from the two variants above:

- Scans model marker `4A 00 00 20` for candidate material hashes.
- Searches raw archive bytes for a four-byte hash, assumes a nearby name, then searches for `TXFL` plus that name.
- Searches PC `textures.arc`/`datasets.arc`, with optional PS2 fallback.
- Writes temporary DDS/TGA files and loads Blender image nodes; links Color to Base Color.
- If a lookup fails, it reuses the previous successful texture. This may make a mesh look textured while assigning the wrong material. Cross-platform fallback can also mask a failed PC relationship.
- Declares many format codes but only has output branches for PAL8, DXT1 and DXT3; declarations are not implemented support.

V1 should validate material identities through parsed archive tables and proven records, use existing Gizmo texture codecs, and explicitly show unresolved links. Do not silently carry forward the previous texture.

### Other scripts

`ObjectScriptV2_UV.py` is another geometry/UV hypothesis. `LevelsPC.py` scans plausible vertex/index blocks, rejects coordinates by origin/world bounds and guesses index counts; it is useful for representative fixtures and comparison, not a complete level parser. `rig test 1.txt` explicitly assumes a generic vertex/connection rig layout; it is not evidence of decoded Pitfall skeletons or weights.

Source SHA-256 prefixes: `working_v6.py` 5940fb23ac7df074; `Pitfall Import Model.py` 02b071fc06aff527; `ObjectScriptV2_UV.py` b3f4bdcf2579e987. Full paths and sizes are in the inventory.

## Tools and scattered evidence

- `_PROGRAMS/PitfallARCTool_v1.0/PitfallARCTool`: EXE/DLL and extract/create batch files. Existing Gizmo research already assesses extraction and writer limitations; not rerun here.
- `_PITFALL/Pitfall Hacking Software/ind_parse`: README advertises `index.ind` or single ARC extraction. Presence/advertised usage confirmed; executable correctness and platform support not tested.
- `_PROGRAMS/vgmstream-win.zip`: 18 members including `test.exe`, codec DLLs, README, USAGE and COPYING. The bundled usage describes WAV conversion and colocated DLLs. No proof yet that it decodes the PC payload variants; inspect support/licensing and test copied samples later.
- `_PROGRAMS/io_import_rip-2-8`: Blender RIP importer source. Render-captured meshes can be visual references but cannot prove native material, skeleton or animation relationships.
- `_PITFALL/Pitfall Hacking Software/Pitfall-master.zip`: only eight members, a solution and 249-line TexConvert source; not a broad game decoder suite.
- Sample `Pitfall Data/Scripts/299906b6.txt` contains binary bytes with embedded names, not readable script source. TXT/BAT suffixes in extracted trees must not drive text classification or execution.
- `PTLE_Clear_UI_Graphics_Mod.zip` has only `PTLE/GPH.txt` (empty) and metadata besides its directory entry. It does not establish a working native texture replacement package.
- Duplicate `PC`/`Extracted` trees exist under `_PITFALL`. Do not sum reference assets as unique game assets without identity/hash comparison.

## Blender and interchange references

11 `.blend` files inventoried:

`AllPitfallAssets.blend`, `old_assets.blend`, `QuickclawPrint.blend`, `QuickclawPrint (2).blend`, `_PLANE.blend`, `CHARACTERS/Pitfall_Characters.blend`, `RIG/center.blend`, `RIG/character_rigs.blend`, `RIG/character_rigs1.blend`, `RIG/monky.blend`, `_RENDERS/pitfall_cake.blend`.

They were not opened in Blender. Mesh quality, packed images, bone names, weights, actions and linkage to native game assets remain unverified. Inventory establishes reference candidates, not working model/animation exports.

## Next research gates for V1

1. Compare inventory with installed PC data; classify external containers and duplicates by signatures/hashes. Catalog and preserve unknown data.
2. Validate audio/movie families against already converted references; identify codecs rather than guessing from filename extensions.
3. Use one simple model and Quickclaw fixtures to prove chunk boundaries, topology and UVs. Validate material IDs against parsed tables and reference images.
4. Inspect Blender/FBX references for textures, rigs and actions without treating authored/ripped content as native-format proof. Establish skeleton, weights and animation records independently.
5. Parse dataset sections and script structures with bounds and provenance. Disassembly and genuine text preview must be labelled separately.

This is an inventory and targeted source review. Full binary decoding, tool execution, Blender inspection and visual parity checks are future research work. No new application feature was built during this inspection.
