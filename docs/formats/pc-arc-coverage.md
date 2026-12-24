# PC ARC asset read, preview and export coverage

Updated 2026-12-04. Scope: the PC edition only. GameCube, PlayStation 2 and Wii
archives are out of scope for this pass.

## Install census

The PC `Game/data` folder has twenty files with an `.arc` name. Sixteen are
readable ARC containers: fifteen hold 16,322 entries in total and `movies.arc`
is empty. The other four (`Splash.arc`, `brush.arc`, `damp.arc`, `fade.arc`) are
standalone BMP or greyscale Targa images, not ARC containers. The PC `index.ind`
describes four movie entries that are absent from this install; the discrepancy
is documented in [the index specification](index.md#the-movies-discrepancy-is-real).

The matrix distinguishes a file being listed or copied from having a useful
format-specific interpretation. **Identified** means the source entry and family
are catalogued. **Decoded** means the payload has a bounded, format-aware
interpretation; `Partial` means only a subset or structural fields are understood.
**Previewable** means Gizmo shows the asset content as geometry, image, audio, or
animation. A text/JSON diagnostic view alone does not count. **Usable export**
means a verified converted or structured output beyond original raw bytes; it does
not imply game-ready reimport. **Raw-only** calls out records without that useful
converted/structured output. **Unresolved** names the remaining gap. `—` means
not applicable or no known record in that family.

Evidence levels are kept separate: corpus/source checks establish reader and
export behavior; copied-asset acceptance below tests the RC164/RC165 packaged
Core exporters; source builds do not prove packaged UI or live installed-game
behavior.

## Per-family coverage

| PC family | Entries | Identified | Decoded | Previewable in Gizmo | Usable export | Raw-only | Unresolved |
| --- | ---: | --- | --- | --- | --- | --- | --- |
| Textures | 1,705 | Yes | Yes for TXFL; XPR0 subset supported | Partial: TXFL; XPR0 appearance not accepted | Partial: all 1,703 TXFL PNGs verified; XPR0 conversion outputs hash-checked | None recorded | Visual acceptance of two XPR0 icons; material-to-texture rendering is separate. |
| Models | 1,798 | Yes | Partial: 75 compact records remain opaque | Partial: mesh-bearing entries and ICN | Partial: static FBX for 1,722 entries plus sidecar PNGs verified | 75 compact 114–134-byte records | Compact record meaning; DCC appearance/import acceptance. Indexed base-texture relationships are mapped, but visual renderer parity is open. Combined HarryPlayer animation FBX is about 1 GB. |
| Levels | 90 | Yes | Partial: bounded JBSP structure and measured partition fields | Partial: matching static mesh or partition polygons, not assembled terrain | Yes: raw, JSON/text, exact JBSP and partition OBJ where geometry exists | None recorded | Not a rendered full level or Havok collider; terrain/material/entity meanings remain open; two `a03b` polygon residuals are anomalous. |
| Scripts | 3,584 | Yes | Partial: compiled event-script disassembly | No asset preview; text disassembly only | Yes: raw and text disassembly with references | No | Not source code or an interpreter; two opcode occurrences remain unknown. |
| Animations | 1,518 | Yes | Yes: channels and keys | Partial: requires a compatible rig/model | Partial: matched clips can be included in FBX | Some: static/over-limit clips lack animation interchange output | Rig compatibility, practical split export, and representative visual acceptance. |
| Character rigs | 268 | Yes | Yes: names, hierarchy and rest-pose fields | Partial: hierarchy/rest-pose inspection; external appearance not accepted | Yes: all 268 skeleton-only FBX files verified | No | The 127-byte per-bone matrix block is opaque; external DCC import/appearance acceptance remains open. |
| Shaders | 2,404 | Yes | Partial: material/layer fields | No rendered shader preview | Yes: raw and text reports | No | Numeric layer semantics are partly inferred; not compiled GPU shader source. |
| Particle types | 650 | Yes | Partial: bounded numeric records | No particle simulation preview | Yes: raw and text reports | No | Most numeric parameters have no confirmed meaning. |
| Sound cues | 1,813 | Yes | Yes: cue definitions and ordered sample links | Partial: linked-sample playback; cue parameters are not simulated | Yes: raw, text and sample-link JSON | No | Visible player/waveform acceptance and cue behavior beyond linked sample playback. |
| Samples | 2,084 | Yes | Partial: Xbox IMA ADPCM is wrapped, not converted to PCM | Yes: playback/waveform path | Yes: raw and WAV wrappers; full-corpus wrapper checks passed | No | WAV retains compressed IMA ADPCM; exact parity against every loose reference WAV is not established. |
| Audio streams | 68 | Yes | Partial: ARC entry is metadata; `.dee` media is external | Partial: linked media path depends on local FFmpeg and pairing | Partial: metadata sidecars plus WAV from linked `.dee` when available | ARC entry itself has no audio payload | Complete stream pairing/timing and visible preview acceptance; FFmpeg is local, not bundled. |
| Datasets | 266 | Yes | Partial: twelve measured section types | Partial: selected embedded media can be previewed | Yes: raw nested records, JSON/text, and supported embedded exports | Some nested section payloads | Remaining section schemas and packaged GUI acceptance. |
| QuickDatas | 72 | Yes | No semantic schema; candidate references only | No content preview; bounded candidate map only | Partial: raw plus candidate text/JSON map | Semantic contents remain effectively raw | Field meanings and references are unconfirmed; map is not a schema. |
| Fonts | 2 | Yes | Partial: fingerprint-gated metadata and atlas link | Yes: linked atlas preview | Yes: raw, metadata JSON and atlas PNG | No | Glyph-to-Unicode mapping, orientation, kerning and installable TTF/OTF remain unresolved. |
| Binaries | 3 | Yes | Partial: ICN model and XPR0 texture formats | Partial: model/texture preview paths exist; appearance not accepted | Yes: supported FBX/PNG/DDS outputs were hash-verified | No | Visual acceptance of ICN/XPR0 previews and converted appearance. |
| Movies | 0 in PC ARC | Yes: empty archive confirmed | — | — | — | — | `index.ind` lists four movie assets absent from this PC ARC install. Loose `.smo` is supplemental, outside the ARC count; see copied RC164/RC165 exports below. |
| Loose Bink cinematics (.smo; outside ARC) | 6 in copied PC source | Yes | Partial: bounded Bink 1 header; all six converted outputs fully decoded | Files > Loose movies source route added; preview uses existing Bink path, not visually accepted | Yes: six RC164/RC165 Core conversions to verified MKV | None for these six files | `.dee` acceptance, packaged visual/playback acceptance, and game reimport. |
| Standalone images | 4 files, not ARC entries | Yes | Yes: measured BMP and greyscale Targa layouts | Yes: four supported images are browseable | Yes: raw, PNG and JPEG outputs verified | No | No broader image formats are implied. |

## Evidence already collected

- `ArcArchiveReader` and the install classifier identify the PC containers; the
  category counts and content families are recorded in [asset classification](assets.md).
- The dataset reader traversed all 266 supplied PC bundles with matching
  declared section counts, final offsets and in-bounds payload spans. This is
  structural verification, not a claim that every payload is decoded.
- Across that dataset corpus, all 5,947 embedded textures passed `TxflCodec`,
  all 5,230 embedded sample occurrences passed the guarded Xbox IMA WAV wrapper,
  and `ModelSurfaceReader` parsed 3,856 embedded model occurrences (3,851 with
  triangles). Those are parser/wrapper checks, not visual validation of every
  asset.
- A selected installed `HarryPlayer` dataset export produced eight nested raw
  records, three PNGs and a static FBX; Assimp independently loaded that FBX
  with 83 meshes and 3,048 faces. This does not validate every model or its
  rendered appearance.
- A selected installed PC sample exported as raw and WAV; FFprobe identified
  the WAV as mono 16 kHz Xbox IMA ADPCM. Five embedded samples from
  `004 icepickwinlose` also exported and the representative WAV was recognized.
- Selected sound cue `scene10leechline2` exported as raw and JSON. Its JSON
  references sample `6FBA25C8` (`10_LEECH_07`) in order and points to
  `Geb/6fba25c8.geb`; the raw cue remains beside it. Selected stream
  `scene 66 mx` exported as raw and JSON: the sidecar records its four payload
  bytes (`0e000000`) and maps stored identity `0009AB59` to
  `Dee/0009ab59.dee`. The payload is labeled metadata, not decoded audio.
- Export As and the CLI now reuse the existing bounded Text readers for PC
  scripts, shaders, particles, character rigs, animations, sound cues, audio
  stream references and QuickDatas. This exports the same explanatory view as
  the Files Text tab; QuickData strings are labeled as candidates, not a decoded
  schema. It does not recover editable script source or resolve unknown numeric
  fields.
- The two PC font profiles exported as original bytes plus fingerprint-gated
  metadata JSON. A selected `HarryPlayer` dataset export wrote the original,
  nine nested raw records, a JSON section map, and a `.txt` view; all four
  declared section headers parsed. A selected `harrysave` QuickData export
  preserves the raw record and writes the same bounded candidate-string view
  as Files Text; it does not decode the schema. Across ten representative
  export runs, all 33 output artifacts matched their manifest SHA-256 values.
  Latest font, dataset and QuickData outputs are in
  `gizmo-pc-font-metadata-final-20261116`,
  `gizmo-pc-dataset-section-final-20261116` and
  `gizmo-pc-quickdata-text-final-20261116` in the local research archive.
- Both fingerprinted PC font resources now resolve their atlas texture through
  `AtlasTextureKey` → unique `textures.arc` `StoredCrc`, with the decoded TXFL
  dimensions required to match the font record. The Files preview uses the
  existing TXFL renderer; PNG export is optional and placed beside the raw and
  metadata files. The full font export wrote two raw files, two JSON maps and
  two PNG atlases: `systemfont` 512×256 and `pitfall_harry` 512×512. All six
  manifest hashes and sizes matched. Output:
  `gizmo-pc-font-atlas-export-20261116` in the local research archive. This exposes
  the atlas pixels; it does not infer glyph Unicode, orientation or kerning.
- A read-only census of all 72 PC QuickData entries found a common first
  little-endian word of `24`, a second word of `24` in 67 entries and `48` in
  five, and a word at offset `0x14` of `0x00500000` in 69 entries (zero in
  three). Across the corpus, 30,207 aligned dwords fall inside the candidate
  address window `[0x00500000, 0x00500000 + payload length)`. This supports a
  useful pointer-candidate map, not a confirmed semantic parser. Optional JSON
  export lists the six opening words and every in-window aligned dword as
  `{field offset, raw value, candidate payload offset}`, with limitations
  stated in the sidecar. Files' Text view and `.txt` export now show the six
  opening words and up to 48 candidate references, then point to the JSON for
  the full list. The raw payload remains beside the sidecars. All 72 raw copies
  matched the prior census by SHA-256; all 72 JSON maps parsed, all 72 text
  reports contained the bounded structure summary, and all 216 artifacts were
  recorded in the manifest. Output:
  `gizmo-pc-quickdata-full-export-20261116` in the local research archive.
- FBX writing streams UTF-8 to a sibling temporary file and commits only after
  completion. Animation inputs are now enumerated lazily; each matching clip is
  decoded, sampled, and written before the next is decoded. Animation objects
  and connections use temporary file spools, so the exporter no longer retains
  every decoded clip and sampled curve array at once. Per-clip safety limits are
  16 MiB source payload, 250,000 source track keys, and 250,000 target-bone
  sample operations. Skips include a reason and the original animation remains
  independently raw-exportable. Fifteen targeted `FbxWriterTests` pass,
  including lazy source consumption, correct definition counts and rejection
  before enumerating an over-limit key list.
- A real `models.arc` export of `Models/stClair` matched 24 decoded clips and
  wrote 22 animation stacks; one source had no multi-key motion and one exceeded
  the per-clip pose-work limit. The FBX is 78,033,736 bytes (SHA-256
  `E3EB795E601F7A4CF387E601B1718D1CE0978BBC6F75F52F886C02E4DB6586F9`), with
  1,435 curve nodes, 4,305 curves, two sidecar PNGs, and three manifest
  artifacts. The export completed with no animation-spool directories left in
  the temp folder. This verifies current-PC conversion structure and provenance,
  not import or playback in Blender.
- A real `Datasets/HarryPlayer` FBX run matched 404 animation resources and emitted
  357 animation stacks. The resulting FBX was 1,004,453,677 bytes with 26,369
  curve nodes and 79,107 curves. The per-clip checks omitted the remaining 47
  matched resources from that combined FBX; some were reported as having no
  multi-key motion and some exceeded the per-clip pose-work limit. Their ARC
  entries remain available through the Animations raw-export path. The large output is evidence the memory change
  handles the set, but its peak process memory was not captured and its size is
  not convenient for routine interchange. A future split-export mode is still
  needed before calling the whole set practical.
- A full PC texture export produced 1,703 PNGs totalling 69,515,619 bytes. Every
  file existed at its manifest path and matched its recorded size and SHA-256;
  the exporter reported no conversion skips. This verifies export completion
  and output integrity, not visual correctness or material binding.
- A full PC sample export produced 2,084 WAV wrappers totalling 40,498,824
  bytes. Every wrapper matched manifest size and SHA-256 and had a valid RIFF
  size, `RIFF`/`WAVE` signature, and the game's `0x69` Xbox IMA ADPCM format
  tag. This verifies the wrapper structure, not PCM conversion or audible
  parity against each external loose sample.
- A full installed-PC static model export produced 1,722 FBX files and 5,374
  sidecar PNG textures (7,096 artifacts, 1,274,782,231 bytes total). Every
  artifact matched its manifest path, size and SHA-256; there were no duplicate
  paths or missing files. The 75 model-category entries without FBX output are
  all 114–134-byte records. Sixty-seven names contain `camera`; the remaining
  names include spline, collision, stand-in and particle-like records. They were
  preserved by the full raw export, but their compact record schema has not
  been decoded and they should not yet be presented as ordinary mesh models.
  The model conversion also emitted many unresolved texture-ID notes, leaving
  material association as an open coverage gap. This audit proves generated
  file integrity, not correct FBX rendering or import into a DCC application.
- A full installed-PC level FBX attempt inspected all 90 `levels.arc` entries
  and produced no converted artifacts: the generic model reader rejected each
  with `Not a supported Pitfall model header.` The raw level entries are still
  present in the verified full-archive raw export. All 90 extracted level
  payloads share bytes `8F 62 6B F7` at offset 8, while their first eight bytes
  vary; each extracted file matched the installed-source inventory by size and
  SHA-256. This is a measured signature, not yet a decoded header. The collected
  `LevelsPC.py` Blender script scans for candidate geometry chunks and guesses
  vertex/index runs, but it is heuristic, can synthesize fallback triangles,
  and does not establish trustworthy level topology or materials.
- DaveUltra's Ghidra analysis identified a length-prefixed `JBSP` block and five
  count/stride arrays in the PC level loader. The installed `levels.arc` was
  checked independently: all 90 entries contain one uniquely bounded `JBSP`
  candidate, and the measured block-size equation matches every declared block
  size. Gizmo now exposes the measured offsets/counts/strides as a structural
  Text/JSON map and can optionally extract the exact block as `.jbsp`. A full
  levels-only export generated 90 raw files, 90 maps, 90 text summaries and 90
  block extracts. All 360 manifest hashes matched; each of the 90 JSON maps
  parsed, and every extracted `.jbsp` exactly matched the corresponding byte
  slice in its raw level entry and began with `JBSP`. This confirms bounded
  structural reading and byte-preserving extraction, not record semantics or a
  rendered level mesh. Verification output:
  `<local-path> Projects\Gizmo86-test-copy\level-export`.
- A separate empirical pass over those same 90 byte-matched level entries
  identifies a subset of JBSP fields used by the Files spatial-partition
  preview: partition descriptors divide polygon records, polygon owner IDs
  match those descriptors, signed polygon references select oriented planes,
  and polygon vertex spans address the XYZ vertex array. The corpus contained
  730 polygons and 2,888 vertices; descriptor ranges partitioned every polygon
  exactly once, vertex spans covered the vertex array exactly once, polygon
  sizes were three to six vertices, and plane membership was within 0.1 units
  for 2,882 of 2,888 vertices. Two polygons in `a03b` had a maximum residual
  of 3.132 and remain anomalous. This is corpus-checked spatial-partition
  geometry, not proof of rendered terrain or Havok collider geometry. The
  preview validates all ranges, finite coordinates and record ownership before
  constructing a surface.
  Detailed methods, the two `a03b` residual anomalies, and remaining limits are
  recorded in [`PC-JBSP-PARTITION-PREVIEW-2026-11-17.md`](../research/PC-JBSP-PARTITION-PREVIEW-2026-11-17.md).
- A full installed-PC Binaries export produced ten artifacts: three raw files,
  a PNG and FBX with one texture sidecar for the PS2 ICN save-book model, and
  PNG/DDS outputs for each of the two Xbox XPR save icons. All ten artifacts
  matched manifest paths, sizes and SHA-256 hashes. The attempted DDS conversion
  of the ICN was skipped because it is a model payload, not a TXFL texture. The
  extracted ICN texture shows the brown cover and Pitfall logo; that confirms
  the texture export, not Gizmo's rendered model lighting or orientation.
- A full `characte.arc` export produced 268 raw records and 268 skeleton-only
  FBX files. All 536 manifest paths, sizes and SHA-256 hashes matched. Every FBX
  had balanced braces, matching limb-node and skeleton-attribute counts, and no
  fabricated geometry. Focused writer/exporter tests passed. Blender, Assimp and
  ufbx were not available as importers in this run, so this proves generated-file
  structure and provenance, not external DCC import or appearance. Output:
  `artifacts/research/pc-character-rig-fbx-20261116`.
- The full-corpus structured export pass also covered 1,518 animation text
  reports, 3,584 script reports, 2,404 shader reports, 650 particle reports,
  268 rig reports, 1,813 sound-cue text/JSON pairs, 68 stream-reference
  text/JSON pairs, and 266 dataset text/JSON pairs. Across the ten family
  audits above, all 16,505 artifacts matched manifest paths, sizes and
  SHA-256 hashes; there were no duplicate output paths, and all 2,147 JSON
  sidecars parsed. This verifies the report converters and exported files, not
  the inferred game semantics of fields described as candidates.
- A full raw export produced 16,326 files (16,322 ARC entries plus the four
  standalone images) totalling 875,391,663 bytes. Every output matched the
  manifest size and SHA-256, and all 16,326 hashes also matched the earlier
  read-only install census. There were no unmatched payloads or duplicate
  output paths. This verifies source-preserving export coverage; it does not
  claim every converted preview is visually correct.
- The four standalone image files exported as four byte-identical raw copies,
  four PNGs (64×64, 128×128, 128×128 and 512×512), and four JPEGs. Output was
  written to a new folder outside the game install:
  `<local-path> Projects\gizmo-pc-standalone-image-export-20261116`.
- The current installed PC `binaries.arc` has three separately detected entries:
  `memory card icon_ps2.ICN` is a PS2 ICN model, while
  `xbox_memcard_icon.xbx` and `xbox_memcard_icon_small.xbx` are Xbox XPR0
  textures. They are why the measured global model and texture counts are now
  1,798 and 1,705 respectively; the native PC `models.arc` and `textures.arc`
  counts remain 1,797 and 1,703. Conversion and preview appearance still need
  visual acceptance in the app.

The selected export path and conversion failures preserve raw bytes when raw is
requested. This matrix is a coverage map, not a claim that every family is fully
decoded, every bulk export has been run, or every desktop view has been accepted.

## Provenance

This inventory was derived from the local PC install and the linked format notes
in `docs/formats/` (`assets.md`, `datasets.md`, `pc-audio-links.md`, `text-views.md`,
`animations.md`, `character-rigs.md`, `scripts.md`, `shaders.md`, and
`particles.md`). Implementation references include `ArcArchiveReader`,
`PcDatasetFirstSectionReader`, `PcSampleWave`, `TxflCodec`, `ModelSurfaceReader`,
`AssetExporter`, and the Files preview providers. DaveUltra's Ghidra database is
tracked separately in `docs/research/DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md`;
its embedded executable hash differs from the installed game, so its addresses
were not used as ARC layout evidence or applied to converters.

### PC model material audit - 2026-11-17

A fresh lookup from the stock PC install indexed all 1,797 model entries. Across 7,417 model/material pairs (one per distinct material per model), 5,904 pairs use one of 1,718 material IDs with a unique base texture. The other 1,513 pairs use 111 IDs whose shaders have a single layer with texture key zero. There were no missing or ambiguous shader or nonzero base texture IDs in this audit. This is a link check, not a renderer or shader-equivalence check. The generated index is `gizmo-pc-material-census-20261117/asset-function-lookup.json` in local research archive; it includes archive fingerprints.

The Files preview and FBX export now distinguish an explicit absence of a base texture from a missing link. The exact shader name `occluder` is hidden by default in the viewport and remains available through the helper view and in the export. The audit found this material on 27 models. Shader aliases sharing the same texture now share one decode per loaded model.

Both CLI and Desktop built without warnings or errors. The updated `a01` export dropped five incorrect missing-texture notices while preserving all 50 artifacts: the raw file and 48 PNGs were byte identical to the published exporter, and the FBX matched after normalizing its timestamp and output path. The FBX contains all 1,250 geometry parts and 28,586 triangles from the lookup; Assimp imported 1,140 meshes and 27,336 triangles in both versions. That existing importer difference still needs investigation. Gizmo viewport appearance was not checked live. The 75 compact entries without FBX and the large animated FBX usability issue remain separate.

### FBX import of geometry without UVs - 2026-11-17

Compared Assimp mesh names with the written Geometry records in `a01`. Every one of the 110 omitted parts carried triangle indices and an empty UV array; no other part was omitted. Gizmo now leaves out both the UV layer and its layer declaration when there is no complete per-vertex UV array. It keeps the geometry, normals, materials and existing texture export.

The rebuilt CLI exported `a01` and Assimp imported all 1,250 named meshes and 28,586 triangles, up from 1,140 meshes and 27,336 triangles. Every part's imported face count matched the FBX and the previously imported parts retained their counts. The raw model and 48 PNG sidecars matched the prior export byte for byte. This verifies the fix with one mixed textured and untextured PC model in Assimp. It does not verify Blender or the separate compact models that lack an FBX export.

### Copied-PC Bink export acceptance - `001.smo` - 2026-12-04

A single loose cinematic was accepted through the `BinkVideoExporter` Core DLL
included in RC164, using local FFmpeg. The source was the disposable copy
`artifacts/verification/RC159-playtest/Game/data/smo/001.smo`; it was copied into
a one-file fixture before export. The source and fixture-copy SHA-256 both equal
`93D3D0B40C69BF0F9FCE375803F0EFD49D152B7CEEB6051920658327551F5844`.

The packaged exporter produced
`artifacts/verification/g86-80-smo-001-rc164-20261204/output/smo/001.mkv`
(10,258,019 bytes; SHA-256
`ED35071B5404EC7B5C207C2BA24F92F5D0F17B94A5F3FED31F93A57AC481BC26`). Its
manifest identifies Bink 1 to Matroska with FFV1 video and 32-bit float PCM
when audio exists. Independent `ffprobe` reported 640×480, 29.97 fps, 323 frames,
10.798 seconds, and 44.1 kHz stereo audio; a full independent FFmpeg decode
completed without errors. The original copied PC asset and RC164 package were
not changed.

This is packaged-Core plus copied-asset evidence, not RC164 UI acceptance. At
that point it covered one of six loose `.smo` files. The remaining five were
checked separately with the RC165 Core exporter below. It does not change the PC
ARC movie count (zero) or imply that the absent `index.ind` movie assets are
present.

### Copied-PC Bink export acceptance - remaining loose movies - 2026-12-04

The remaining five files were copied from
`artifacts/verification/RC159-playtest/Game/data/smo/` into a fresh one-file-tree
fixture and converted with the `BinkVideoExporter` Core DLL shipped in RC165.
The original copied assets were read-only inputs. All five conversions completed;
the exporter fully decoded each generated MKV before publication. Independent
`ffprobe` checks confirmed the video and audio streams below. Source and output
SHA-256 values in the conversion manifests matched the original/fixture inputs
and generated files; the verification output is under
`artifacts/verification/g86-80-smo-002-006-rc165-20261204-run2/output/smo/`.

| File | Bink frames | Output video | Duration | Audio | Input → output bytes |
| --- | ---: | --- | ---: | --- | ---: |
| `001b.smo` | 241 | 640×480, 24 fps | 10.058 s | 44.1 kHz stereo, float PCM | 2,940,440 → 10,411,694 |
| `001c.smo` | 120 | 640×480, 24 fps | 5.007 s | 44.1 kHz stereo, float PCM | 1,663,472 → 6,927,054 |
| `002.smo` | 641 | 512×448, 30 fps | 21.382 s | 44 kHz stereo, float PCM | 5,410,156 → 16,001,390 |
| `003.smo` | 1,860 | 640×480, 30 fps | 62.007 s | 44 kHz stereo, float PCM | 24,209,496 → 227,752,734 |
| `004.smo` | 901 | 512×448, 29.97 fps | 30.066 s | 44 kHz stereo, float PCM | 7,843,240 → 111,213,770 |

Together with the separately accepted `001.smo`, this covers exports and full
decode checks for all six loose `.smo` files in the copied PC source. This proves
the RC164/RC165 Core conversion path and its output integrity; it does not prove
that RC165 displays the new Files > Loose movies route, that the Bink preview is
visually correct, that `.dee` streams are supported, or that these MKVs can be
reimported by the game.

### Loose-movie Files discovery - source acceptance - 2026-12-04

The normal PC Files > Assets browser lists ARC categories and standalone images,
so it did not expose top-level loose `.smo` files beside the empty `movies.arc`.
The WinForms source now adds Files > Loose movies, rooted at the selected PC
install's `Game/data` folder, and reuses the existing Bink preview and original
byte-export actions. A bounded catalog identifies `.smo` as Bink 1 only when its
header passes the existing dimensional checks; unrelated/unsupported files are
not labeled as Bink. The feature compiled in an isolated WinForms source build.
Its focused synthetic test project compiled, but the test runner was blocked
before executing tests by a denied named-pipe access. RC165 itself was not
modified or rebuilt, so packaged UI discovery, visual preview and export still
need a later packaged acceptance.
