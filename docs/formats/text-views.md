# Text and structured asset views

Gizmo's Text tab uses the best supported readable view for an asset. Some
formats are actual compiled instructions; most other views are structured
binary reports, not recovered source code. The Hex view, SHA-256 and raw export
always describe the original bytes.

## Views available

| Archive | Installed entries | Text view | Boundary |
| --- | ---: | --- | --- |
| `scripts.arc` | 3,584 | Compiled event-script disassembly, value objects, initial stack and string table | Not editable source or an interpreter; two opcode occurrences remain unknown. See [scripts](scripts.md). |
| `shaders.arc` | 2,404 | Header, layer fields, texture IDs, and post-layer values | Candidate material and scroll meanings remain marked as inferences. See [shaders](shaders.md). |
| `particle.arc` | 650 | Embedded name, measured word run, alternate float view, final byte | Word meanings are unknown; not source code. See [particles](particles.md). |
| `characte.arc` | 268 | Bone names, hierarchy links, rest positions, normalized quaternions and transform flags | A 127-byte matrix block per bone remains opaque. See [character rigs](character-rigs.md). |
| `animatio.arc` | 1,518 | Header values, decoded channel references/tracks/keys and stored event matrices/IDs | Unresolved header/event fields remain labelled as stored values. See [animations](animations.md). |
| `sounds.arc` | 1,813 | Cue names, sample-reference counts and linked sample names | Cue parameter blocks are not simulated. |
| `audiostr.arc` | 68 | Stored identity, four-byte metadata word and linked Dee resource | The payload is metadata, not audio samples. |

The category-specific readers validated every entry in the installed particle,
shader, character-rig, animation, sound-cue and audio-stream archives. All sound
cue sample references and stream identities resolve in the local archive index.
The reader does not claim that each asset can be previewed, imported, exported
with relationships, or replaced in-game; those are separate capabilities and
validation gates.

## Binaries that are not text formats

`quickdat.arc` contains 72 records with an identified leading tag, but its
remaining typed-data schema is unresolved. Its generic Text view can show
printable strings from the inspection prefix, marked as possible data. It does
not pretend those strings are a script or source file. `datasets.arc` now has
bounded framing for twelve measured section types, corpus-checked across all 266
PC bundles; selected bundle export writes raw nested records and supported PNG,
WAV and FBX conversions. The payload schemas outside those conversions remain
partly unresolved. See [dataset bundle research](datasets.md). `fonts.arc`
contains measured atlas and font-record metadata for the two known PC resources.
The text view labels printable ASCII and visually supported Latin-1 candidates
for keys 160–255; the non-ASCII input encoding and a usable TTF/OTF export remain
unresolved. These families remain available through Hex and raw export.

The generic binary Text view now uses neutral wording when no format-specific
decoder exists. Readable strings are explicitly labelled as candidates, not
source code.


## PC font metadata Text view — 2026-11-16

The existing SHA-256-gated `PcGameFontMetadataReader` is now connected to the Files Text view for the two measured PC font resources, `pitfall_harry` and `systemfont`. Gizmo displays their character records, atlas spans, raw spacing fields and pair data as JSON while retaining original-byte hash and Hex. Other fonts fall back to existing inspection. This is metadata, not a rendered font, Unicode mapping or TTF export. See FONT-RECONSTRUCTION-RESEARCH.md for resource hashes and native-loader evidence. Desktop source compiled successfully; no app visual check or new published build yet.
