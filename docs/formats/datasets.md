# PC dataset bundle evidence

Research date: 2026-10-21. This note records the header evidence separately
from the still-unresolved general section parser.

## Confirmed header

The archived raw export at
`artifacts/workspace-archive/PersonalProjects-20261016/Gizmo86-stage1-raw-export/Datasets`
contains 266 dataset entries. A byte scan across all 266 found this common
shape:

| Offset | Bytes | Meaning supported by evidence |
| ---: | --- | --- |
| 0–8 | nine zero bytes | Fixed header prefix |
| 9–12 | little-endian `uint32` | Section count, 0–11 |
| 13 onward | printable NUL-terminated name | Bundle/resource name |

260 entries declare 1–11 sections; six declare zero sections and still have a
valid name. For example, `HarryPlayer` is 306,837 bytes, has count 4, and has
`HarryPlayer` as its bundle name. The first section name observed there is
`Textures` and the existing lister can find texture references in supported
bundles. This is enough for recognition and a bounded texture relationship
view, not a complete parser.

## Correction and code boundary

The previous asset note described ten leading zero bytes and a section count at
offset 8. That interpretation was wrong: the count begins at byte 9. Combining
the zero byte at offset 8 with the real count shifts the integer and can turn a
count of 4 into 1,024. `AssetFormatDetector` now checks nine leading zero bytes,
the count range, and a valid bundle name at offset 13. Zero-section entries are
recognized too.

This early note was superseded by the later full-corpus framing work below.
`PcDatasetFirstSectionReader` now recognizes twelve measured section types and
walks all declared sections. The actual C# reader was checked against all 266
PC bundles; declared counts, final offsets, and payload bounds matched. That
establishes structural framing, not semantic decoding of every payload.

## Provenance

- Evidence source: the 266 individually exported PC entries in the archived
  Stage 1 raw export listed above; bytes were inspected read-only.
- Implementation: `src/Gizmo86.Core/Assets/AssetFormatDetector.cs` and
  `src/Gizmo86.Core/Archives/BundleTextureLister.cs`.
- Related coverage: [asset classification](assets.md) and [text views](text-views.md).
- This evidence describes the PC dataset export, not the other platform builds.


## First-section survey — 2026-11-16

Read-only survey of the user's PC extracted `01-target-platform-data/pc-extracted/datasets` folder inspected the printable NUL-terminated candidate following each resource name. Among files with a printable first-section candidate, counts were Textures 125, Scripts 72, Samples 62 and QuickDatas 1 (260 total). Examples respectively: `bootstrap`, `0-andy`, `004 icepickwinlose`, `legalscreen`. These are candidate section labels only; this survey does not establish subsequent section boundaries, record encoding or complete nested export. Six entries from the documented 266-entry corpus have zero sections. The current texture-only lister cannot decode the other three categories. Original game files were read-only.


## Initial section framing probe — 2026-11-16

Read-only probes of the supplied extracted PC bundles indicate that assuming one universal record stride is unsafe. In `0-andy`, Scripts declares 71 records: repeatedly advancing by the first uint32 size plus 12 bytes stays in bounds for all 71, but lands inside the bytes `Samples` rather than on a verified section boundary. In `bootstrap`, Textures declares 18 and the same naive stride similarly reaches the interior of the next section label. `004 icepickwinlose` Samples declares 5, and this naive stride fails on the second candidate. `legalscreen` QuickDatas declares one 516-byte record and an eight-byte overhead reaches the end of that file. These are observations, not a format definition: inspect the record trailers and transitions before implementing a section walker. Original resource files were not modified.


## Corrected first-section framing — 2026-11-16

The prior probe advanced four bytes too far after the final item: those four bytes are the next item key, present before each record, not a fixed trailer after every item. For Scripts, Textures and QuickDatas first sections, the observed shape is section name NUL, count u32, followed by count records of stored key u32, payload length u32, header word u32, and exactly that many payload bytes. A corpus probe walked all 125 texture-first, 72 script-first and one QuickData-first PC bundles to a printable next label or the exact end of the bundle. This supports framing, not the semantics of key/header word or a full parse of subsequent sections. Samples do not follow this same simple rule and remain unsupported.

`PcDatasetFirstSectionReader` implements this bounded first-section layout, preserving raw offsets, lengths, keys and header words. It refuses unsupported first-section types and malformed/truncated spans. Core compiled successfully; the reader is not yet connected to Gizmo UI or nested export, and the actual reader has not yet been corpus-tested. Sources are the read-only PC extracted dataset files described above.


## First-section raw export — 2026-11-16

CLI `dataset export-first <extracted-pc-bundle> --out <new-directory>` uses `PcDatasetFirstSectionReader` to export first-section raw payload bytes under numbered stored-key names and a JSON manifest containing source SHA-256, offsets, sizes, raw header words and payload hashes. Existing output directories are rejected. This is a partial export, not a complete bundle decoder or converted asset export. CLI build passed without warnings/errors. A real `HarryPlayer` PC bundle produced three Textures payloads in the workspace; later sections and Samples remain unsupported. The standalone command uses an already extracted bundle; app integration and a full corpus test remain pending. Original game data was only read.


## Consecutive section export — 2026-11-16

Read-only framing probes on `HarryPlayer` identified Textures, Shaders, Models and Characters sections; `bootstrap` identified Textures, Shaders, Fonts and QuickDatas under the same length/key framing. The reader now walks these seven known labels in order and stops before unknown, invalid or Samples framing. CLI `dataset export-sections <extracted-pc-bundle> --out <new-directory>` exports each recognized raw embedded payload, and its manifest records declared/exported section counts and next offset. It does not claim a full decode of these payloads or identify why traversal stopped. CLI compiled cleanly. Actual HarryPlayer run exported 8 entries from all 4 declared sections; each exported file was compared byte-for-byte with the indicated original source span. Broader corpus and app integration are pending. Original data was not modified.


## Files Text view — 2026-11-16

Gizmo Files now displays a structured JSON report for datasets with at least one supported consecutive section. The report lists declared/parsed section counts, stored keys, raw header words, payload offsets and lengths, and explicitly reports partial traversal. Unknown first-section formats continue to use the generic inspection. Reads are limited to 64 MiB, and the original hash/hex view remains available. Desktop compiles with no warnings/errors; GUI interaction and a new published build remain unverified. Full nested export from the desktop UI remains open.


## Sample section framing — 2026-11-16

Read-only traversal of all 62 sample-first PC dataset bundles reached a printable next-section label or file end when each Samples item occupied 12 header bytes plus the sum of the second and third u32 values. The third value varies per item and is retained as a raw header word; its semantics are not yet known. The reader now exports the entire combined payload span without interpreting it as playable audio. CLI compilation succeeded. An actual `004 icepickwinlose` export produced five sample entries, each checked byte-for-byte against its original source span. It exported one of two declared sections; the next section remains unsupported. No game data was changed.


## Full PC corpus framing survey — 2026-11-16

A separate read-only Python framing probe traversed all 266 extracted PC dataset bundles through every declared section and reached the exact end of each file. It recognized Scripts, Textures, QuickDatas, Shaders, Models, Characters, Fonts, Samples, Sounds, ParticleTypes, Animations and Levels. Samples and Sounds use the sum of both size-like header words; all other observed types use the first. The section reader now supports these labels and preserves the entire measured record span. This establishes structural boundaries only, not the meaning or usability of all payloads.

Core/CLI compiled cleanly. On `004 icepickwinlose`, the actual exporter wrote eight raw items across both declared sections, and each output matched its original byte span. The actual C# reader has not yet been run across the full corpus; the 266 figure comes from an independent Python probe. Desktop integration and usable converted exports remain incomplete.


## Actual C# reader corpus check — 2026-11-16

A temporary .NET 10 audit program invoked the compiled `PcDatasetFirstSectionReader.ReadSupportedSections` on the 266 PC extracted dataset entries. For each nonempty bundle it checked the parsed section count against the declared count, final section offset against the file length, and every reported payload span against file bounds. All 266 matched; six declare zero sections and returned an empty list. This verifies structural traversal of this corpus, not payload decoding, asset relationship correctness, or all exported bytes. The audit source is in the writable workspace `gizmo-dataset-audit-20261116/Program.cs`. The user data was read-only.


## Embedded PC sample WAV export — 2026-11-16

In all five inspected `004 icepickwinlose` sample records, the raw header word matches the count of leading zero bytes before a PC sample payload accepted by the existing `PcSampleWave` validator. The dataset CLI exporter now skips that prefix only for conversion and adds an Xbox IMA ADPCM WAV wrapper when validation succeeds; the original embedded bytes remain exported separately. Unsupported headers remain raw and carry a conversion error in the manifest. CLI compiled; a real bundle generated five WAV files and ffprobe recognized one as Xbox IMA ADPCM. Playback, full corpus validation, PCM conversion, and desktop export integration remain open. Original game files remained read-only.


## Embedded sample corpus verification — 2026-11-16

A .NET 10 audit invoked the actual dataset reader and `PcSampleWave.Wrap` for every embedded Samples record in all PC dataset files. All 5,230 sample occurrences produced validated Xbox IMA ADPCM WAV wrappers; all measured extra prefixes contained only zero bytes. A representative exported WAV was decoded successfully by the locally installed FFmpeg. This establishes wrapper compatibility for the surveyed embedded occurrences, not bit-exact PCM equivalence or desktop playback. Source audit: writable workspace `gizmo-dataset-audit-20261116/Program.cs`. Original files were read-only.


## Embedded texture PNG export — 2026-11-16

The dataset CLI export now attempts `TxflCodec.Decode` and `PngWriter.Encode` on each Textures payload, retaining the raw bytes and recording PNG filenames or conversion errors in the manifest. A real PC HarryPlayer bundle produced three PNG files alongside its eight raw entries; CLI compiled successfully. Image appearance, full corpus coverage and desktop export integration are not yet verified. Original game files were read-only.


## Selected dataset export in Gizmo — 2026-11-16

The existing selected-asset export path now includes measured nested dataset records when Original bytes is selected. It writes the original bundle plus a `.contents` folder with numbered section/key raw records, validated sample WAV wrappers, and embedded PNG textures when PNG is selected. Artifacts are recorded in the existing export manifest when enabled. Bulk and category exports keep their previous behavior. Unknown or incomplete sections stop traversal and are reported in export notes. The desktop project compiled; this path has not yet been run through the app or against a real archive in this increment, so file layout and GUI behavior remain unaccepted. Original game data remains read-only.


## Selected export on real PC ARC — 2026-11-16

The CLI invoked the same `AssetExporter` selected-entry path as the desktop on the installed PC datasets.arc, selecting HarryPlayer with raw, PNG and manifest output. It wrote the parent bundle, eight embedded records, three PNGs and 12 manifest artifacts. The exported parent SHA-256 matched the preserved extracted HarryPlayer bundle. This verifies the shared exporter and actual PC archive path, not the GUI interaction or visual image correctness. The run exposed a misleading generic PNG-skip message for the parent bundle; source now suppresses that parent-only message for selected datasets. No published build or post-message-change rerun was performed. Game data stayed read-only.


## Embedded texture decode corpus — 2026-11-16

A temporary .NET audit ran the actual `PcDatasetFirstSectionReader` and `TxflCodec.Decode` on every embedded Textures record in the 266 supplied PC dataset files. All 5,947 occurrences decoded and produced RGBA buffers matching their declared dimensions; no decoder failures occurred. A HarryPlayer boot/pack PNG was visually inspected and showed a recognizable textured atlas. This is decode and representative-image evidence, not proof of every texture's orientation, color fidelity, PNG export or model binding. Audit source: writable workspace `gizmo-dataset-audit-20261116/Program.cs`. Original files remained read-only.


## Embedded model parser survey — 2026-11-16

The actual `ModelSurfaceReader.Read` parsed all 3,856 embedded Models occurrences in the supplied PC dataset corpus without throwing. 3,851 reported at least one triangle; five parsed with none: `a02` key A5899840, `a202` AAF6203F, `a53` 35868A6B, `a62` D21B722B, and `b04` 305A6B2A. These counts do not establish that missing triangles are erroneous or that mesh fidelity, materials, animation and FBX exports are correct. The earlier legacy ModelChunkReader scanner found chunks for only 3,702; use the typed ModelSurfaceReader for future export integration. Audit source: writable workspace `gizmo-dataset-audit-20261116/Program.cs`; original files were read-only.


## Embedded model FBX — 2026-11-16

Selected dataset export now accepts FBX independently of Original bytes and exports each supported embedded model as a static FBX via `ModelSurfaceReader.Load` and the existing FBX writer. It resolves materials through the PC shader/texture archives when possible and records FBX/media artifacts in the normal manifest. It does not infer rig or animation associations; the exporter reports that limitation. A real installed PC HarryPlayer selected export in FBX-only mode produced one FBX and three texture artifacts, zero raw files, and a four-artifact manifest; the CLI compiled cleanly. External 3D application import, rigging and visual fidelity remain unverified. Original data was read-only.


## Embedded FBX independent import check — 2026-11-16

The local `assimp_py` importer loaded the selected HarryPlayer dataset FBX: 83 meshes, 83 materials and 3,048 triangulated faces. The source `ModelSurfaceReader` reports 83 parts and 3,048 triangles. Assimp reports 9,144 vertices compared with 5,350 source positions, consistent with splitting for FBX polygon attributes but not by itself proving exact vertex mapping. All three distinct imported material texture paths resolve to files beside the FBX. This validates one independent structural import, not Blender compatibility, rendered appearance, animation, rigging or the full corpus. Original game data remained read-only.


## Embedded FBX rig association — 2026-11-16

Selected dataset FBX export now uses the existing character-archive association and skin-palette validation with the embedded model's actual internal name. If enabled, existing animation export is attempted only for an associated rig. Missing or ambiguous rigs remain static. A real HarryPlayer FBX-only export associated the Harry rig, generated FBX and three texture files, and loaded in Assimp with 83 meshes and 3,048 faces. The FBX contains 76 limb nodes. This is structural importer evidence, not a visual skinning, animation or Blender acceptance. Original PC data remained read-only.
