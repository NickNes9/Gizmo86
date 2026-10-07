# Export As — format choice plan

Updated 2026-10-06. Latest requirements and implementation order are in [SETTINGS-AND-EXPORT-PLAN.md](SETTINGS-AND-EXPORT-PLAN.md). The user explicitly requested JPEG and FBX with embedded or companion textures, superseding their earlier deferral. Remove toolbar PNG/DDS flags when the replacement chooser works. Current code and primary-source format limits: [EXPORT-FORMAT-RESEARCH.md](EXPORT-FORMAT-RESEARCH.md). Planning only; no exporter/UI implementation in this pass.

## User flow

Selected file → Export As → format choice appropriate to detected asset → destination → review output filenames/related files → export. Keep an explicit Export raw original choice for every readable payload. For conversions, state whether they preserve data, normalize it or discard features. Default to usable, non-lossy output where supported; never guess an extension to imply conversion.

Current Core ExportOptions is WritePng/WriteDds/WriteManifest; AssetExporter writes raw plus optional derivatives. Desktop uses directory export and checkboxes, not a per-file Save As chooser. Extend that safely; preserve bulk/raw behavior rather than replacing it.

## Format matrix

| Asset | Choices | Readiness and constraints |
| --- | --- | --- |
| Any file | Original/raw | Available; byte-exact, preserve original name/extension or explicitly describe extensionless files |
| Images / textures | PNG; DDS for supported TXFL payloads | Existing converters; offer DDS only when its writer supports the source encoding/mips. PNG is a decoded derivative, not a reversible TXFL re-encode |
| Loose PCM .geb / decoded audio | WAV | Planned with task04B; format/sample semantics and malformed RIFF lengths must be handled explicitly |
| Compressed archive audio | Raw until codec is proven; WAV after decoding | No samples.arc playback/conversion promise from header parsing |
| Audio later | FLAC, OGG/MP3 if explicitly needed | Optional encoder/licensing/dependency work; lossy formats need clear quality/sample-rate options. Do not add now merely to fill a menu |
| Models | GLB; glTF with sidecar images/buffers | Planned task12A; real positions/topology/UV/materials, useful in Blender |
| Models optional later | OBJ plus MTL/images | Static mesh only; no standard rig/animation support. Offer only after a real need and converter implementation |
| Rigged/animated models | GLB/glTF with skin/selected clips | Planned task12B; disabled until rig/weights/timing are proven |
| Actual readable text/scripts | TXT with explicit encoding | Keep original/raw separate; identify decoding and newline normalization |
| Binary scripts | Annotated disassembly TXT; structured JSON | Planned task07 after task06 evidence; output is labelled partial disassembly, not original source. Preserve unknown bytes/offsets |
| Unknown scripts | Raw only | No invented Lua/C#/Python export |
| Levels | Raw now; assembled glTF/GLB or a documented relationship package later | Task13B; static mesh convenience must not be labelled full level export |

JPEG and FBX are now explicit requested formats. JPEG needs quality and alpha-background handling; FBX needs a real scene writer and demonstrated texture embedding or relative companions. GLB/glTF remain planned alternatives, not implemented writers or substitutes for the FBX request. Other image choices appear only when supported by actual writers. Existing video raw export remains; movie-format choices require task14 decoder work.

## Relationships and settings

- Model export options: include available textures, include/exclude provisional helper geometry, mesh selection, coordinate/unit policy; rig/animation options appear only when supported. Preserve documented relationships, report missing textures/bones/tracks. Default native-asset exports are not screenshots of the pane; image/camera export is a separate explicitly named feature if wanted.
- GLB is a convenient single file where supported; glTF previews the list of .gltf/.bin/images to write together. Scripts JSON includes decoded structure, source offsets, confidence and unknown records.
- WAV export preserves supported source sample rate/channels/precision by default; avoid hidden resampling or silence substitution. Repaired RIFF copy is a disclosed derivative; raw remains exact.
- Capability choices come from actual converters and decoder outcomes, not only AssetKind or an extension. Omit or disable unavailable formats with a concise reason.

## Single versus bulk export

Single selection uses a Save As destination and appropriate extension. Bulk/mixed export keeps a directory destination, a per-family format profile (e.g. PNG/WAV/GLB/disassembly TXT) and optional Include originals. For backwards compatibility keep existing original-preserving bulk mode as default. Never force all families through one format or silently skip unsupported conversions.

Before export, summarize compatible/conversion/raw-only counts and related outputs. After export, report written/skipped/failed/cancelled items. Partial disassembly support counts as partial, not full script decoding.

## Preservation and failure behavior

Keep existing source-overlap/new-or-empty-destination protections. Single Save As supports explicit file-collision handling, but never overwrites original game/research source. Build related outputs in a temporary sibling, publish only after success, and clean incomplete temporary output on cancellation; choose/document all-or-nothing behavior per asset/package. Never leave a GLB/glTF marked complete while images or buffers are missing.

Record source archive/entry/stored identity, payload SHA-256, converter/version, format, coordinate/encoding choices, losses/normalization, unresolved fields and output hashes in the export manifest/optional sidecar. Stored IDs are not assumed to be calculated checksums. Do not copy source asset data into tracked documentation.

## Implementation order

E01: capability-based Export As contract and chooser, retaining raw/bulk paths.
E02: image raw/PNG/DDS chooser with actual converter constraints.
Then reuse existing tasks rather than duplicate converters:04B WAV,07 disassembly/text,12A static GLB/glTF,12B skin/clips,13B level relationships. Each adds format choices only when its output is demonstrated. Finish with task15 coverage matrix.

Acceptance: choice/extension matches actual bytes; unsupported conversion states are clear; output opens in appropriate software; relationships are complete; cancellation/source preservation work. Follow the user's restriction on checks/tests for simple changes and obtain authorization for the previously rejected regression suite. No tests/build run during planning.

Open Code brief: implement only E01 or E02 when authorized; read this plan plus AGENTS/tasks; preserve existing exporters, uncommitted work and original data; do not add unknown converters, modding or the next stage; report before/after and unverified acceptance.
