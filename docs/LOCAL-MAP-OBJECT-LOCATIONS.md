# PC local-map object locations and trigger links

## Current status — data is wired into the Local map, coverage is partial

`Gizmo86.Next` now reads the selected level's same-named `levels.arc` placement stream and draws authored idol, explorer, shaman, and exit-candidate pins over the offline level preview. Harry's live X/Y marker remains separate. Dragging and wheel zoom continue to work, the Z cut hides higher pins, and hovering a pin reports its label and XYZ. Exit labels are explicitly marked as static script candidates and are not presented as verified routes.

This is not yet a complete 90-level placement catalog. The offline survey distinguishes the supported streams instead of treating every empty result as the same thing: 81 of 90 level streams have the recognized framed-group layout. Seventy contain at least one supported map-pin type; the other eleven decode successfully but contain no idol, explorer, shaman, or effector records that Gizmo currently displays. The remaining nine `0-*` developer/test scenes do not have the recognized terminal group marker and remain unsupported. Their map status now says that their placement-stream format is not decoded, rather than implying that the level has no placed objects.

The extracted folder also has an extra `0jacobm` stream outside the 90-level map inventory. A read found five effector records and one idol candidate in it, but there is no verified human level identity or normal level-selection entry for it; it is kept out of the 90-level totals.

### Alternate developer-scene stream triage — 2026-11-20

Read-only inspection of the extracted PC `levels` files identified the nine unsupported 90-level streams precisely: `0-alan` (25,658 bytes), `0-brad` (218,181), `0-bunn` (2,272), `0-joe` (35,721), `0-karl` (4,524), `0-quentin` (2,924), `0-richard` (7,223), `0-sneath` (6,147), and `0-tom` (855). None ends with the standard little-endian `0x900DBEEF` group marker required by `PcLevelPlacementReader`, which explains the current unsupported status but does not by itself prove that the files are corrupt or identify their alternate record layout.

The byte strings in `0-brad`, `0-quentin`, and `0-sneath` include `MAX_exported_world`; `0-quentin` also includes `default_subspace`, `RBCollection01`, `Plane02`, and `PlanarPrimitive_1`. This suggests those streams may contain exported-world or geometry records alongside any placements. Treat that as a format lead only: no record boundaries, object transforms, or idol/explorer/shaman placements have been decoded from these strings. The other six streams did not expose the same marker in a quick printable-string scan.

### Compact hashed-type table lead (2026-11-20)

A second static pass found a compact type table in all nine unsupported PC streams. Its start varies by file (observed from `0x36` through `0x4A`); each ten-byte row has a little-endian count, CRC32 type key, and two zero bytes. The classified rows sum to one less than the DWORD at offset `0x04` in each stream. A final apparent row has a nonzero trailer and is actually following stream data, not another type entry; Gizmo now stops at the zero-trailer boundary and reports one additional unclassified record separately.

| Stream | Header count | Type rows | Matched types |
| --- | ---: | ---: | --- |
| `0-alan` | 252 | 6 | `ERLevel`, `EIStaticSubModel`, `EIStaticSubModelShader`, `EIAmbLight`, `EIPointLight`, `ELightOctreeSmall` |
| `0-brad` | 834 | 8 | `ERLevel`, `EIStaticSubModel`, `EIStaticSubModelShader`, `EIBezierSpline`, `EIAmbLight`, `EISpotLight`, `EIPointLight`, `ELightOctreeSmall` |
| `0-bunn` | 33 | 3 | `ERLevel`, `EIStaticSubModel`, `ELightOctreeSmall` |
| `0-joe` | 350 | 7 | `ERLevel`, `EIStaticSubModel`, `EIStaticSubModelShader`, `EIAmbLight`, `EISpotLight`, `EIPointLight`, `ELightOctreeSmall` |
| `0-karl` | 71 | 4 | `ERLevel`, `EIStaticSubModel`, `EIStaticSubModelShader`, `ELightOctreeSmall` |
| `0-quentin` | 8 | 4 | `EIStaticSubModelShader`, `EISpotLight`, `EIPointLight`, `ELightOctreeSmall` |
| `0-richard` | 116 | 5 | `ERLevel`, `EIStaticSubModel`, `EIStaticSubModelShader`, `EIAmbLight`, `ELightOctreeSmall` |
| `0-sneath` | 8 | 5 | `ERLevel`, `EIStaticSubModel`, `EIStaticSubModelShader`, `EIAmbLight`, `ELightOctreeSmall` |
| `0-tom` | 9 | 3 | `EIStaticSubModelShader`, `ELightOctreeSmall` |

The type names are CRC32 matches against the preserved PC module and DaveUltra's Ghidra type export; this identifies the listed classes only. These class rows describe static scene objects, lights, a spline, and the level root. They do not reveal the payload records' transforms or resolve the one additional record per file. Gizmo's diagnostic summary now stops at the zero-trailer table boundary and reports that extra record without inventing a type. The reader still does **not** decode coordinates or claim these streams contain no idols, explorers, shamans, or exits. Next, identify the payload schema and decode transforms before adding map pins.

The header comparison now narrows the investigation. All nine share the same first 40 bytes as the standard `a01` stream, including the DWORD at offset `0x08` (`0xF76B628F`), but none contains the standard group terminator `0x900DBEEF`. The first two DWORDs are recorded below as raw values; their meaning is not established. In particular, the first DWORD is not consistently the total file length or `file length - 12`, so it must not be used as a placement-table boundary without more evidence.

| Stream | Bytes | DWORD `+0x00` | DWORD `+0x04` | `0x900DBEEF` occurrences |
| --- | ---: | ---: | ---: | ---: |
| `0-alan` | 25,658 | `0x0000642E` | `0x000000FC` | 0 |
| `0-brad` | 218,181 | `0x0003523E` | `0x00000342` | 0 |
| `0-bunn` | 2,272 | `0x000008D4` | `0x00000021` | 0 |
| `0-joe` | 35,721 | `0x00008B7D` | `0x0000015E` | 0 |
| `0-karl` | 4,524 | `0x000011A0` | `0x00000047` | 0 |
| `0-quentin` | 2,924 | `0x00000996` | `0x00000008` | 0 |
| `0-richard` | 7,223 | `0x00001C2B` | `0x00000074` | 0 |
| `0-sneath` | 6,147 | `0x00000346` | `0x00000008` | 0 |
| `0-tom` | 855 | `0x0000034B` | `0x00000009` | 0 |

This comparison rules out a simple “append the usual group terminator and reuse the current reader” workaround. The revised table scan is read-only and follows the observed two-zero-byte row boundary; it does not decode the payload after the type table. Next, compare field references and object-type dispatch in the PC loader against these developer-scene streams, then identify whether their contents are instance records, export geometry, or a mixture before extending the parser. Do not infer “no pins” from these nine files. Source bytes came from `<local-path>`; no installed game archive was modified and no build/test was run.

The parser can recognize direct gold-idol model placements if present. It also recognizes a gold-idol reward key on some explorer records, but marks it at the explorer's position as a reward reference only. It does not establish the physical gold-idol pickup spawn.

### Observed pickups

Gizmo hides a local-map idol pin when the live balance rises by one (regular) or five (gold) and exactly one matching authored placement with a unique ID lies within two world units in XYZ. The tracker uses the current level and stores the inferred placement ID with the active Gizmo profile and save. Gold reward references on explorers stay visible. Ambiguous matches, balance changes during Gizmo edits, and levels without decoded placements leave pins visible. This uses live position and balance observations. It does not read Pitfall’s native collected flags or backfill pickups from an existing save.

### One-record tail evidence — 2026-11-20

The first bytes after each accepted hashed-type table were compared across all nine streams. Each tail begins with a DWORD value of `1`, followed by a different payload. In `0-quentin`, the payload begins with the ASCII string `0-quentin`. In the other eight, the first six little-endian floats consistently form three values followed by three values, with each first value less than or equal to its corresponding second value. That strongly suggests an AABB-like min/max triplet, but the owning field, axes, units, and relation to playable bounds are still unverified.

| Stream | Tail offset | Candidate min XYZ | Candidate max XYZ |
| --- | ---: | --- | --- |
| `0-alan` | `0x7C` | `-48.98, -70.58, -2.63` | `50.44, 49.37, 41.05` |
| `0-brad` | `0x9A` | `-659.05, -567.22, -141.57` | `275.67, 237.62, 600.93` |
| `0-bunn` | `0x54` | `-42.91, -37.93, -7.68` | `74.04, 1.90, 65.98` |
| `0-joe` | `0x86` | `-123.53, -100.00, -2.46` | `110.72, 100.00, 94.93` |
| `0-karl` | `0x5E` | `-175.04, -181.48, -9.69` | `174.82, 182.42, 112.30` |
| `0-richard` | `0x72` | `-160.01, -71.78, -46.04` | `202.23, 78.56, 0.00` |
| `0-sneath` | `0x72` | `-27.08, 4.43, -19.09` | `26.48, 31.09, -4.85` |
| `0-tom` | `0x54` | `-124.73, -124.73, -242.35` | `124.73, 124.73, 77.00` |

These are candidate bounds only, not map pins or trusted crop limits. The table's one-record count difference may be related to a separate root or metadata record, but that interpretation is still a hypothesis. No map marker is emitted from these tail bytes.

### Cross-check against the PC runtime entity loader — 2026-11-20

The preserved DaveUltra Ghidra export includes pseudocode for `ERLevel_LoadEntities` and its caller `LoadLevelFromStream`. This is useful as a serialization-pattern reference only: the analyzed executable has a different hash from the installed European build, so its addresses are not runtime patch addresses.

The loader's entity section reads a 32-bit remaining-entity count. Each group then contains a null-terminated type name, a 16-bit serialization version, a 32-bit instance count, and a 32-bit payload byte size. For each instance it reads a 32-bit unique ID and dispatches through that class's `Deserialize` method. It then consumes a four-byte group trailer and subtracts the group's count. This matches the named, framed group family recognized by `PcLevelPlacementReader`.

The nine `0-*` streams instead expose a compact table of ten-byte rows (`count + CRC32 type key + two zero bytes`) at varying offsets, with no standard `0x900DBEEF` group terminator. The table types found so far are static scene models, shaders, lights, a spline, and sometimes the level root; there is no recognized idol, explorer, shaman, or effector class in the table. This table is therefore **not** the entity-group sequence described by the runtime loader. It may be an editor/export representation or a different preprocessed scene container, but its purpose is not established.

**Implementation consequence:** do not feed the hash rows or the six-float tail through the retail placement parser, and do not label the files as empty or corrupt. Continue with the `EIStaticSubModel` stream reader and the enclosing file/container boundary; only add pins if an independently bounded instance record yields a validated transform and a known gameplay class. Until then the nine streams remain explicitly “alternate layout, placements undecoded.”

## Evidence and provenance

- Read-only source corpus: `<local-path>`. The extracted PC `levels`, `models`, `datasets`, and `quickdat` entries were read without changing game data.
- `src/Gizmo86.Core/Assets/PcLevelPlacementReader.cs` decodes standard `EITreasureIdol`, `EIExplorer`, `EIShaman`, and `EIEffector` group records and their serialized positions. Equipment and artifacts sharing the treasure class are excluded by model key.
- The surveyed corpus totals were: 195 player-start records, 90 treasure-class records, 21 explorer records, 44 shaman records, and 1,548 effectors. Of the treasure records, 71 use the ordinary idol model; other records include equipment/artifacts. These are raw record counts, not unique collectible totals or confirmed live-game counts.
- `src/Gizmo86.Next/MapWorkspace.cs` loads the placement stream for the selected ID, maps recognized effector script CRCs to `docs/data/pc-load-script-candidates.json`, and labels every such destination candidate-only. Unknown and multi-destination branches remain unresolved or show all candidate names.
- `src/Gizmo86.Next/LiveLocalMapCanvas.cs` renders distinct symbols, the legend, and pin tooltips. Pins come from offline authored level data, not live collected/rescued state.
- `docs/PC-ENTRANCE-EXIT-ATLAS.md` summarizes the 90-level transition survey. Runtime-verification status is tracked separately from static script candidates.
- `src/Gizmo86.Next/LocalLevelMapRenderer.cs` projects level-model triangles and uses collision-material IDs only to estimate a playable-area crop. This is not collision-shape decoding.
- The static script index has 133 `LoadLevel` call candidates; 110 inputs were resolved by the typed static stack walk, while no candidate route is yet runtime-verified. See `docs/data/pc-load-script-candidates.json`.

## Remaining work

1. Identify and decode the nine alternate `0-*` test-scene layouts, or record a per-file reason if a stream is intentionally unsupported. The current UI distinguishes these from the eleven successfully decoded streams that simply contain no currently supported pin types.
2. Determine actual gold-idol pickup placements from scripts or verified runtime transforms. Do not convert explorer reward references into pickup pins.
3. Validate effector destinations and entrance IDs against natural transitions and runtime arrival traces. Keep unresolved branches visibly unresolved.
4. Compare rendered markers against representative live maps, including one with multiple exits and one with no placements. The source is wired but the revised application has not been visually accepted.

### Altar of Huitaca water preview check — 2026-12-15

Read-only inspection of the disposable PC copy found the `models.arc` level entry `a04` (Altar of Huitaca), 4,311,304 bytes, decoded as 1,348 parts and 68,234 triangles. The only material name classified as water is `a_ws-waterfallfog`, on 12 triangles. I rendered the production `LocalMapTerrainClassifier` and `LocalLevelMapRenderer` paths from that copied model at both the preview midpoint Z cut and the maximum Z cut; neither image contains a substantial blue water surface. The images are `artifacts/verification/terrain-water-a04/output/altar-a04-midpoint-zcut.png` and `.../altar-a04-maximum-zcut.png`.

This reproduces why the terrain-color classifier cannot make the Altar's full live water appear from the level mesh alone. It is not evidence that water is absent from the game: animated effects and static submodels in the alternate `levels.arc` instance stream are not included in this surface preview. The alternate stream's `EIStaticSubModel` records and transforms remain undecoded; do not add guessed blue areas or treat its hashes as placement coordinates. Live Local Map water remains open until the water source is identified and rendered from validated geometry.
5. Keep authored coordinates distinct from dynamic world state, including collected idols and rescued explorers.
6. Continue the separate collision-geometry investigation. Instance AABBs and the built-in effector drawing are not exact collision meshes.

The level-change trigger checkbox currently requests the built-in effector flag only when toggled, as requested to avoid per-frame writes. A level-load reset can require toggling off and on. Its visual result remains a gameplay acceptance item.

### Authored PC water surfaces and Local Map follow

Source: read-only RC159 disposable Game/data archives, and the previously archived supported PC analysis image <local-path> The engine strings EIWaterPatch and EIWaterType have versioned readers at 0x65B2F0 (version 10) and 0x5E6970 (version 1). Both read two three-float vectors, then call 0x66C420 with the first vector's X/Y and the second vector. This routine stores the center at object offset 0xEC and computes XY minimum and maximum by subtracting/adding half the width and length. The constant at 0x86A6CC is 0.5. In the framed level group records, these fields are ID +0, width +4, length +8, and XYZ center +16/+20/+24. Verified record lengths are 112 bytes (patch) and 102 bytes (type). The serialized patch IDs for waterproc_waves (0x7C2C281A) and waterproc_reflect (0xBFF9DFA2) resolve in both textures.arc and shaders.arc. Waterwaves (0x49742992) and waterproc_reflect_frozen (0x5E7C077D) also resolve. The procedural geometry is separate from the static model triangle stream.

The existing framed group reader now decodes validated water rectangles from both versions. Local Map Terrain colors appends flat water planes at authored XYZ and size, with the same Z cut and depth rendering as the static model. It preserves the original textured preview. A production-code read-only probe of all 90 entries returned 39 levels with 70 patches, 42 decoded levels without water objects, and the same 9 unsupported alternate streams. Chameleon Temple (a01) yielded five patches and 2,095 water-color pixels at full height, 11,635 at Z cut -16.30. o04 yielded five patches, zero visible at full height because upper geometry occludes them, and 548 water-color pixels at Z cut +0.08. gym yielded one patch. Altar of Huitaca (a04) yielded zero of either water object class, so its separate waterfall/other source remains unresolved. This shows authored footprints and does not establish exact animated wave shape or gameplay visibility.

Follow Harry is a Local Map checkbox. With a live matching-level player, the paint, hit-test and detail-render projections use the same player-centered pan and wheel zoom stays centered. Manual level browsing switches follow off. Turning it off preserves the current camera pan. Natural level arrivals continue to use the existing local-level selection path. The probe verified that the point maps to the viewport center at three scales; the Debug application compiled. Live UI acceptance is pending. See artifacts/verification/water-follow/results4.log and Program.cs. RC191 remains the previously shipped test candidate; these are subsequent source changes.

