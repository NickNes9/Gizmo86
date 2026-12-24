# Asset classification and identity

What the 16,326 entries of the PC edition actually *are*, and how an asset is
identified across the game's four platforms.

**Status:** read side settled. The categories in an archive name **what the game
uses an asset for**, not what format it is in, and the two disagree in ways that
matter. A file-type column in a browser must therefore report a *kind* derived
from the content, not an extension read from the name.

## The names are not extensions

**33 of 16,322 PC entry names contain a dot at all** (0.2%), and 18 of those have
no trailing extension. What looks like an extension is usually part of the name:

```
5quickclawline1   5harryline2   5puscaline1   5harryline1
```

These are the fifth variant of a five-character thing, or an authoring prefix.
Only 2 entries really are `.tga`, 1 is `.icn`, 2 are `.xbx`. A browser that
read an extension off a name would therefore be inventing one, which is why
[`AssetFormatDetector`](#classification) reports a kind.

## Display extensions are not filenames

The desktop browser *lists* an entry with a suffix, and that is not the thing the
paragraph above warns about. The difference is which side of the arrow the
suffix comes from: a suffix read **off a name** is invented, and nothing here
does that. A suffix read **off the detected format** is a fact about the bytes,
and it is only ever shown where that format genuinely has one.

Measured over all 16,322 entries of the fifteen readable archives
(`LiveAssetExtensionCensusTests`, 2026-10-02): the set of suffixes handed out is
**exactly `{".txfl"}`**, applied to **1,702 of 1,703** textures. The one left
alone is `a_aj_trench_edge.no_alpha`, whose stored name already ends
dot-shaped — the suffix is appended only when the name has none, so nothing can
read `a_aj_trench_edge.no_alpha.txfl`. The five entries that really do carry a
suffix keep theirs.

`.wav`, `.bmp`, `.png`, `.bik` and `.lfxt` are mapped in
`AssetFormat.Extension` and none of them fires on this install, because the
formats behind them are loose files that already have real names (`*.geb`,
`*.dee`, `*.smo`) or the four bitmaps behind `*.arc` names. The census asserts
the whole set rather than a total, so a recogniser appearing later fails the
test instead of passing quietly.

**Nothing writes the suffix to a file.** It is `CatalogEntryRow.DisplayName`,
sitting beside the untouched `Name`: exports carry the game's own names
verbatim and the thumbnail cache keys on the stored name.

## The categories are not file types

The single most important finding for the browser. `sounds.arc` does not contain
waveforms, and `datasets.arc` does not contain one thing:

| Archive | Entries | What the entries are |
| --- | ---: | --- |
| `textures` | 1,703 | **TXFL** textures — the one category that matches its name |
| `models` | 1,797 | Mesh data: 6 zero bytes then an internal name at offset 6 (100% of entries), geometry chunks inside |
| `sounds` | 1,813 | **Sound cue definitions, not audio.** 127–161 bytes each: name at offset 0, then the name again lowercased |
| `samples` | 2,084 | **The actual audio.** ~29-byte header then a compressed codec |
| `audiostr` | 68 | Music and ambience streams, each tagged with a small integer 1–43 |
| `datasets` | 266 | **Compound containers**: nine zero bytes, little-endian section count at offset 9, NUL-terminated bundle name at offset 13; six entries have zero sections |
| `animatio` | 1,518 | Compressed animation clips; payload leads with its own name, lowercase; Text view decodes channel tracks |
| `shaders` | 2,404 | Shader definitions, name-led; structured PC layout, 106 bytes typical; see [shader definitions](shaders.md) |
| `particle` | 650 | Particle parameter records, name-led; numeric word meanings unresolved |
| `characte` | 268 | Character skeletons and rest-pose data, name-led; all 268 now export as standalone skeleton-only FBX plus raw and optional text. One 127-byte matrix block per bone remains unresolved; external DCC import is not yet verified. |
| `levels` | 90 | **Level payloads** — raw export, bounded JBSP map and optional 3D preview of empirically reconstructed spatial-partition polygons; the matching `models.arc` entry is also previewable as a static mesh. Neither view assembles the rendered level. |
| `quickdat` | 72 | All 72 begin with measured little-endian marker 24; 67 have marker 24 at offset 4, five have 48; 69 contain the measured `0x00500000` candidate address base at offset `0x14`. Optional JSON exports map aligned in-range address candidates without claiming their field meanings; see [PC ARC coverage](pc-arc-coverage.md). |
| `scripts` | 3,584 | 3,453 carry a small-integer tag 1–24: binary bytecode, not text |
| `fonts` | 2 | Fingerprinted PC font metrics and glyph references; each atlas key resolves to a unique TXFL in `textures.arc` and matching dimensions, so the metadata and atlas can be previewed/exported. Unicode mapping, kerning meaning and TTF reconstruction remain open; see [PC ARC coverage](pc-arc-coverage.md). |
| `binaries` | 3 | PS2 `.ICN` 3D save icon and two Xbox XPR0 `.xbx` save textures; see [console save icons](console-save-icons.md) |

A level's geometry lives in `levels.arc` while its scripts and samples live inside
a `datasets.arc` entry. Nothing in the archive layout says so.

## `storedCrc` is a global asset identity

`arc.md` carried the entry `storedCrc` as **unresolved** — "not a reproducible
checksum" — since 2026-09-26. It is now resolved in the only way that matters
practically: **it is an engine-assigned asset ID used as a foreign key across
archives and across platforms.** It is not a checksum of anything.

The evidence, in the order it arrived:

1. **2,059 of 2,061 files in the loose `PC\WAV` folder are named by CRC.**
   `003970b6.wav`, `004ec972.wav`, `00c4fcc5.wav` — every name is the hex
   `storedCrc` of an entry, and **every one of those 2,059 is a `samples.arc`
   entry**. The two exceptions are `cdcdcdcd.wav` and `ffffffff.wav`, which are
   the two entries carrying placeholder CRCs (`0xCDCDCDCD` is the MSVC debug fill
   pattern, `0xFFFFFFFF` is −1).
2. **Models reference textures by it.** A model marks each material group with the
   4 bytes preceding a `4A 00 00 20` marker; those 4 bytes are a CRC, and 35.9% of
   the 548 references (375 distinct) resolve to a `textures.arc` entry name.
3. **Sound cues reference samples by it.** 334 CRC values appear in *both*
   `sounds.arc` and `samples.arc`.
4. **It is identical on all four platforms.** Every PC entry's CRC matches the
   corresponding GameCube, PS2 or Wii entry, in every category. Builds spanning
   roughly 2003 to 2008 agree exactly.

So `storedCrc` is identity, placement is `offset`/`size`, and the two are
independent: see [`platforms.md`](platforms.md#cross-platform-identity).

This is what the roadmap's M2 "relationship views" needs, and it is a real
foreign key rather than name similarity. The roadmap's instruction "do not infer a
link solely from similar names" is satisfiable here because the link is stored.

### Measured relationships

| From | To | Link | Count |
| --- | --- | --- | ---: |
| model material group | texture | `storedCrc` | 197 of 375 distinct CRCs resolve in `textures.arc` |
| sound cue | sample | `storedCrc` | 334 shared CRC values |
| sample | decoded WAV | `storedCrc` | 2,059 |

The 178 unresolved model material CRCs are not in any of the fifteen PC archives.
They may be GameCube-only, may live in a `datasets.arc` section rather than a
top-level entry, or may be dead references. **Unresolved** — do not treat an
unmatched CRC as an error.

## Classification

`AssetFormatDetector` probes the first 256 bytes of a file or archive entry and
never decodes a payload or throws on arbitrary input, because a listing probes
thousands of entries. It reports an `AssetKind` and a short label.

| Signature | Kind | Notes |
| --- | --- | --- |
| `TXFL` | Texture | Carries name, dimensions and format from the header |
| `LFXT` | Texture | GameCube magic; the PC edition uses `TXFL` |
| `VAGp` | Audio | Sony VAG. PS2 and GameCube `samples.arc`; **2,084 entries** |
| 6 zero bytes + ASCII name at offset 6 | Model | **100% of the 1,797 `models.arc` entries** |
| Geometry chunk `01 00 00 00 00` + plausible `uint32` count | Geometry | Measured in model data; use in levels is a community-importer hypothesis, not a verified Gizmo decoder |
| Small leading integer 1–64 | Script | `quickdat` 72/72, `scripts` 3,453/3,584, `audiostr` 64/68 |
| Payload leads with its own name | Script | `shaders`, `animatio`, `particle`, `characte` — **9,686 entries** |
| `RIFF`/`WAVE` | Audio | 16 kHz mono 16-bit PCM dominates (91.5%) |

Anything else reports `Unknown` and says so. The detector does not guess.

### The name-echo group

**9,686 of 32,648 observed entries (29.7%) begin with their own entry name**,
lower-cased:

```
shaders.arc      2,404 / 2,404
animatio.arc     1,518 / 1,518
particle.arc       650 / 650
characte.arc      268 / 268
fonts.arc           2 / 2
```

This is a classification signal *and* a candidate integrity check — a file whose
embedded name disagrees with its entry name is suspicious. It is a stronger
identity signal than any magic number for these five categories.

### The zero-lead group

**7,699 entries (23.6%) begin with four zero bytes** — `datasets` 266/266,
`models` 1,797/1,797, `sounds` 1,813/1,813. `datasets` and `models` were
cracked (see below); `sounds` is a cue definition. This is the residue of the
original census and is now fully accounted for.

## Formats decoded in detail

### Model and level geometry

The collection contains Blender importers with overlapping geometry hypotheses.
Agreement is a useful lead, not proof of independence or a complete format.
The 2026-09-30 review found the two latest Q model importers are near duplicates;
see [collection research](../COLLECTION-RESEARCH.md). Treat the following layout
as a hypothesis until bounded structural parsing and representative parity checks establish it.

A model geometry chunk is:

```
01 00 00 00              bone matrix entry 0   (a run of these: dword = index+1)
01 00 00 00 02 00 00 00  ...                  (high byte 0 marks the run)
00                       run terminator
uint32                   vertexCount          3..4000
float32[count] x,y,z     positions
[4 bytes padding per vertex — 16-byte stride]
float32[count] u,v       UVs, immediately after the positions
```

- **Vertex stride is 16 bytes** (three `float32` plus 4 bytes padding).
- UV origin is **top-left (DirectX)**, so V must be flipped for OpenGL/Blender.
- The two importers disagree on whether characters have a 16-byte block between
  positions and UVs. One uses a 32-byte stride for characters, which is consistent
  with per-vertex bone weights. **Unresolved.**
- Face data is found by scanning for the index magic `8F 62 6B F7`. The model
  importer reads commands `0x18` (triangle, 3 single-byte indices) and `0x20`
  (quad, 4 indices). The level importer instead expects a `uint32` count followed
  by that many `uint16` indices, with `0xFFFF` as a strip separator. **The two
  index conventions are not reconciled.**

The third-party level importer hypothesis is not established for Gizmo: a full
conversion attempt against the installed PC build rejected all 90 entries at
the model header check. In the extracted corpus, every level begins with the
four bytes `8F 62 6B F7` at offset 8, but the preceding eight bytes vary. The
collected script at
`<local-path>`
scans for candidate vertex blocks, guesses nearby 16-bit index lists, and makes
fallback triangles if none are found. Those choices are not safe evidence for
level topology; the script is retained as a research lead only.

Separately, Gizmo recognizes the length-prefixed `JBSP` block using a bounded,
measured count/stride equation, reports five record-group ranges and the
inter-array byte run, and can export the exact block. The Files preview can
switch between the matching static `models.arc` mesh and empirically
reconstructed JBSP spatial-partition polygons. The partition view is not the
rendered terrain, assembled level, or Havok collision geometry; remaining
record fields and entity data are not decoded. The Ghidra lead and 90-entry
corpus verification are recorded in
[`pc-arc-coverage.md`](pc-arc-coverage.md) and
[`DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md`](../research/DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md).

A separate bounded scan of the 90 extracted files (each matched the installed
source inventory by size and SHA-256) followed the script's candidate marker,
3–4,000 vertex-count and 16-byte position-stride checks, with finite XYZ values
inside ±5,000. It found candidate blocks in 42 levels, each declaring 256
vertices. None had an index list that passed the stricter checks of ending
before the next marker/search boundary, containing at most six indices per
vertex, and using only in-range indices or `0xFFFF`. This does not prove that
level topology is absent elsewhere in the payload; it does show why the
script's triangle-soup fallback is not sufficient evidence to publish a mesh.

Measured on the real `models.arc`: an internal name at offset 6 in **1,797 of
1,797** entries, geometry chunks in 1,687, and 548 material-group markers across
266 entries.

A caution about those importers: the model importer's face scanner is not bounded
to its own chunk, and reports 35 million triangles for a 237 MB archive. Its
*chunk* reading is corroborated; its face counts are not usable.

### `datasets.arc` bundle header

Every one of the 266 PC dataset entries in the archived raw export has nine
zero bytes, a little-endian section count at byte offset 9, then a printable,
NUL-terminated bundle name at offset 13. The count ranges from 0 to 11; six
named entries have zero sections. An earlier note treated the first ten bytes
as a zero array and read the count at offset 8, which was off by one byte and
could report values such as 1,024 where the actual count is 4. The content
detector now validates this header shape before classifying a dataset bundle.

The archive and source establish that these are compound bundles. The current
bounded reader recognizes twelve measured section types and traverses the full
declared section list. The actual C# reader was checked against all 266 PC
bundles; every section count and final file boundary matched, and every payload
span stayed within the source file. Selected bundle export preserves nested raw
records and can additionally convert embedded textures to PNG, PC samples to
WAV, and supported models to FBX. Structural traversal is established; every
payload is not semantically decoded or convertible. See [dataset bundle
research](datasets.md) and the [PC ARC coverage matrix](pc-arc-coverage.md).

### PC `samples.arc` is Xbox IMA ADPCM

All 2,084 PC entries use a validated 29-byte game header followed by block-aligned Xbox IMA ADPCM. `PcSampleWave` checks the format tag, rate, channel count, byte-rate formula, block alignment and sample count, then wraps the compressed data in RIFF/WAVE. It does not decode or repack the samples. FFmpeg identifies the output codec as `adpcm_ima_xbox`. WAV export covers selected `Samples` entries and embedded Samples records in selected `Datasets` bundles. It also exports a `Sounds` cue's confirmed linked `.geb` clips and decodes a linked Bink `.dee` stream for `AudioStreams` entries through a locally installed FFmpeg. Original payloads remain available separately; unresolved links or unavailable decoders are reported rather than guessed. Details, measurements and comparison limits are in [PC audio identities, cues and playback](pc-audio-links.md).

A real installed PC sample with no loose `.geb` file exported as both raw bytes and WAV. FFprobe recognized the WAV as mono 16 kHz Xbox IMA ADPCM. Selecting the embedded Samples section of `004 icepickwinlose` produced five WAV artifacts; FFprobe recognized the representative output. The desktop project compiled; interactive UI acceptance remains unverified.

The four PC `.arc`-named standalone images are not ARC containers. Gizmo previews
their supported BMP and greyscale Targa payloads and can export the original bytes,
PNG, or JPEG. This path uses the same measured image decoders as the Files preview;
it does not infer a new image layout. Current per-family scope and open gaps are
tracked in the [PC ARC coverage matrix](pc-arc-coverage.md).

## Naming

Only 33 names contain a dot, and the four platforms disagree about case in a way
that reverses by category. The measured per-category best source is in
[`platforms.md`](platforms.md#entry-names-differ-per-platform-and-per-category);
in short, GameCube for `sounds` and `characte`, Wii for `models`, `animatio` and
`audiostr`, PC for `shaders` and `samples`, and PS2 for none.

Because `storedCrc` is identical across platforms, a CRC-keyed merge is exact
rather than heuristic, and the editor records which platform each name came from.
The preference table lives in `AssetNameIndex`, and `gizmo86 names` reports what a
merge would change — see [Naming, in practice](#naming-in-practice) below for the
measured result against the real trees.

## Code

- `Gizmo86.Core.Assets.AssetFormatDetector` — the content probe.
- `Gizmo86.Core.Assets.AssetKind` — `Unknown`, `Texture`, `Image`, `Model`,
  `Geometry`, `Audio`, `Script`, `Font`, `Data`.
- `Gizmo86.Core.Indexing.AssetIndexParity` — positional index/archive comparison.
- `Gizmo86.Core.Indexing.AssetNameIndex` — CRC-keyed name resolution across platforms,
  with the measured per-category platform preference. The join is exact, so
  `Compare` reports real disagreements rather than lookup misses.
- `Gizmo86.Core.Archives.AssetCategory` — the one category/archive table, including
  the Wii's twice-truncated language variants (`f_datase.arc` is `f_` plus the first
  six letters of `datasets`).
- `gizmo86 classify <dir>` — the census above, run against an install.
- `gizmo86 names <dir> --against <dir> [<dir> ...]` — what a merged naming would
  change, and which platform each merged name came from.

## Naming, in practice

Run against the PC install, the GameCube and the Wii:

```
13,616 assets resolved across 3 platform tree(s)

platform   shared  would change  won by others
PC         13,481           645          5,317
GC         13,485         3,024         12,115
Wii        13,401         2,353          9,319

merged names, by platform:
  PC      8,164
  Wii     4,082
  GC      1,370
```

Two things to read carefully rather than at a glance:

- **"resolved" is fewer than the 16,322 PC entries.** The index is keyed by
  `storedCrc`, so entries that share one — the `cdcdcdcd` and `ffffffff`
  placeholders, and any other duplicates — collapse to a single name. That is
  correct for a name lookup and would be wrong for a count of files.
- **The per-category preference does real work.** The GameCube wins 1,370 names
  and the Wii 4,082, against the PC build's 8,164, which is only possible because
  the preference is per category rather than per platform. Listing the GameCube
  first does not make it win shaders.

## Open questions

1. ~~What is the PC `samples.arc` codec?~~ **Resolved:** all 2,084 entries have a validated Xbox IMA ADPCM header and WAV wrapper; exact PCM equivalence to every loose reference WAV is still not established. See [PC audio identities, cues and playback](pc-audio-links.md).
2. **Do character models carry a bone-weight block between positions and UVs?**
   The two importers disagree; only one can be right and neither is proven.
3. **Which index convention applies to model faces** — `0x18`/`0x20` commands or a
   `uint16` index run? Do level and model geometry genuinely differ, or is one
   importer wrong?
4. **What are the 178 model material CRCs that resolve to nothing?**
5. **What do the small-integer tags 1–64 mean?** They mark `quickdat` (all 72),
   most of `scripts`, and most of `audiostr`, and correlate with nothing mapped yet.
6. **What is `storedCrc` computed over?** Known to be an identity, not a checksum;
   the derivation is still unknown and probably unrecoverable.

Each needs a repeatable check on a disposable copy before an asset type is
declared editable.
