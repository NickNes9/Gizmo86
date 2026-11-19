# TXFL texture format

Read-only specification of the `TXFL`-magic texture files in the PC and
PlayStation 2 editions of *Pitfall: The Lost Expedition*. The PC coverage is the
1,703 entries of `textures.arc` and the matching files of the loose `PC\textures`
tree. PS2 support covers the three Sony formats listed below; sample previews
still need visual confirmation in Gizmo.

**Status:** PC decode verified for all four shipped formats; PS2 Sony palette 4,
Sony palette 8, and Sony RGBA32 decode paths are implemented, but have not yet had
visual preview acceptance. DXT1 encode
verified for round-trip stability, header identity, and pixel parity against the
reference converter's own output (spec:
[the codec design](../superpowers/specs/2026-09-28-txfl-codec-design.md)).
**Replacement remains unproven.** None of the evidence below establishes that the
game plays back a modified texture; that needs the repeatable in-game check on a
disposable copy described at the end of this document.

Every field below is marked `confirmed` (reproduced from the real bytes) or
`unresolved` (present and read, meaning unknown). Those two marks describe the read
side only, and they say nothing on their own about what a write does. An
`unresolved` value is read into the header, and the shipped writer deliberately
does **not** reproduce it: `EncodeDxt1` builds a fresh canonical header rather than
reusing a parsed one, emitting `subFormat` 0, `flags` 0 with the mip bit clear,
`mipmaps` 0, and zero in both reserved blocks. (`TxflHeader.Save` on its own does
echo whatever the header object holds, so a parse-then-save round trip keeps those
values — no shipped writer takes that path.) The *Unresolved fields* section below
says this field by field, and *How these claims were verified* says what the
round-trip test does and does not prove. Nothing marked `unresolved` should be
validated, recomputed, or trusted by a future writer without new evidence.

Where a constant in this document disagrees with the shipped codec, the codec is
the authority and this document is the bug.

## Provenance

- Source: `D:\Games\Pitfall - TLE`, read-only, never modified. The loose tree
  `C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures` matches `textures.arc` by
  name, size, and SHA-256, and is what the measurements below were taken on.
- Reference tool: Helco's open-source `TexConvert` (`TextureHeader.cs`,
  `Formats/DXT1.cs`, `Formats/DXT3.cs`, `Formats/BytePalette.cs`,
  `Formats/RGBA32.cs`, `Formats/SonyPalette4.cs`,
  `Formats/SonyPalette8.cs`, `Formats/SonyRGBA32.cs`). The Sony format codes and
  palette/index layout follow that independent reader:
  [`SonyPalette4.cs`](https://github.com/Helco/Pitfall/blob/master/TexConvert/Formats/SonyPalette4.cs),
  [`SonyPalette8.cs`](https://github.com/Helco/Pitfall/blob/master/TexConvert/Formats/SonyPalette8.cs),
  and [`SonyRGBA32.cs`](https://github.com/Helco/Pitfall/blob/master/TexConvert/Formats/SonyRGBA32.cs).
  It produced the reference `quickclaw_body.dds` and
  `quickclaw_body.png` in the research tree
  `C:\Users\Nick\Downloads\Sort\PITFALL\Pitfall PC Research`, and `Morton` is a
  port of its `ZOrder2DIndex` including the tall-texture transpose.
- Measurements taken 2026-09-28 against all 1,703 loose `TXFL` files: every header
  field read, every payload measured against its format's size rule.
- Live tests read these paths by default and skip when they are absent;
  `GIZMO86_FIXTURE_ROOT`, `GIZMO86_LOOSE_TREE`, and `GIZMO86_RESEARCH_TREE`
  point them elsewhere.
- No game asset is stored in this repository.

The reference tool is not a reference *writer*. It was read to test hypotheses
about the read side; the writer in this repository is `Dxt1Encoder`, and nothing
about the game's own compressor is claimed to be reproduced.

## Layout

```
offset 0        uint32  magic = 'TXFL'     confirmed, little-endian
offset 4        n       name                confirmed, NUL-terminated, no length prefix
offset 5+n      uint16  formatId           confirmed, little-endian
offset 7+n      uint16  width              confirmed, little-endian
offset 9+n      uint16  height             confirmed, little-endian
offset 11+n     uint8   subFormat          **unresolved**
offset 12+n     3       reserved           **unresolved**, never validated
offset 15+n     uint32  flags              confirmed as a field, only bit 0x20 interpreted
offset 19+n     uint16  mipmaps            confirmed as a field, counts levels, never decoded
offset 21+n     4       reserved           **unresolved**, never validated
offset 25+n     ...    payload region      confirmed
end of file
```

## PlayStation 2 formats

The PS2 USA texture ARC uses the same `TXFL` magic and header layout, with Sony
format IDs distinct from the PC IDs. Gizmo now recognizes and decodes:

| Format ID | Name | Preview decode |
| --- | --- | --- |
| `0x0400` | Sony palette 4-bit | Low nibble first; 16-entry RGBA palette at payload end |
| `0x0800` | Sony palette 8-bit | One-byte palette indices; 256-entry RGBA palette at payload end |
| `0x2001` | Sony RGBA32 | Four bytes per pixel; Sony alpha expanded from 0–128 to 0–255 |

The PS2 sample `a_ls_figleaf2` is 128x128 with ID `0x0800` and a payload of
16,384 index bytes plus a 1,024-byte palette. This confirms the payload sizing
for that sample; the source-derived pixel order and alpha conversion still need
visual comparison against the game or an independently rendered reference.
Gizmo decodes mip level zero for display and leaves original payloads untouched.

The byte-reversed `LFXT` magic belongs to the GameCube/Wii path and remains
unsupported here.

`n` is the name length in bytes. The payload therefore starts at
`25 + name.Length` — 29 bytes for the name `test` — and runs to EOF. `Parse`
returns that offset to the caller rather than assuming it.

| Offset in block | Width | Field | Status |
| --- | --- | --- | --- |
| 0 | 4 | `magic`, `0x4C465854` read little-endian | confirmed |
| 4 | n | `name`, Latin-1, NUL-terminated | confirmed |
| 4+n | 1 | NUL terminator | confirmed |
| 5+n | 2 | `formatId` | confirmed |
| 7+n | 2 | `width` | confirmed |
| 9+n | 2 | `height` | confirmed |
| 11+n | 1 | `subFormat` | **unresolved** |
| 12+n | 3 | reserved | **unresolved** |
| 15+n | 4 | `flags` | confirmed, meaning mostly **unresolved** |
| 19+n | 2 | `mipmaps` | confirmed, level contents **unresolved** |
| 21+n | 4 | reserved | **unresolved** |

**Endianness is magic-driven, and the magic is four bytes on the wire.** The PC
file starts `54 58 46 4C` — the ASCII `TXFL` — which is `0x4C465854` read as a
little-endian `uint32`. The GameCube build starts `4C 46 58 54` (`LFXT`), which
is the byte-reversal; the reference converter recognises that value and flips its
byte order before reading any further field (`TextureHeader.cs:18-19`). The codec
detects `LFXT` explicitly and refuses it with a message naming the PC edition,
rather than trying to parse that path. Every field after the magic in a PC file is
little-endian.

**`flags` bit `0x20` is the only bit the codec reads**, exposed as
`TxflHeader.HasMipmaps`. Real files set fifteen distinct values (`0x0480`,
`0x0481`, `0x0482`, `0x0483`, `0x0490`, `0x0491`, `0x0493`, `0x049C`, `0x04A0`,
`0x04A1`, `0x04A3`, `0x04B1`, `0x04B3`, `0x0C80`, `0x0C93`); the other bits are
`unresolved`. Do not invent semantics for them, and do not copy them on write.

**The reserved blocks are skipped, not checked.** `Parse` reads neither the three
bytes at `12+n..14+n` nor the four at `21+n..24+n`; a file with anything in them
parses. `Save` writes zeros there.

**`subFormat` correlates perfectly with the format id** in the shipped data, and
the codec still treats it as opaque: 957 files carry `0` and 746 carry `2`, and
the 746 are exactly the BytePalette files (`0x088D`). No shipped file pairs
`subFormat = 2` with another format, or `subFormat = 0` with BytePalette. That
correlation is a measurement, not a specification — nothing establishes that the
game validates it, and the encoder writes `0` regardless of the input.

**The name is decoded as Latin-1** because that is lossless for every byte
`0x00`-`0xFF`, so a name never fails to round-trip through .NET. Bytes above
`0x7E` are then rejected: the game's names are ASCII, and a control character or
high byte in a name would reach terminal output. The limit is 1024 bytes
(`TxflHeader.MaximumNameLength`); the longest real name is 43 bytes, so the limit
is headroom, not a measured constraint. The encoder applies the same 1024 limit
and additionally rejects bytes below `0x20`, which the decoder tolerates.

## Payload region and alignment

There is no alignment and no padding. The payload begins immediately after the
20-byte block and runs to the end of the file; there is no table, no trailing
index, and no offset to be authoritative about. A writer's only obligation is
that the payload is exactly as long as the format's size rule says.

| Format | `formatId` | Level-0 payload | Encoder |
| --- | --- | --- | --- |
| DXT1 (BC1) | `0x048E` | `(w/4) * (h/4) * 8` bytes | yes |
| DXT3 (BC2) | `0x0890` | `(w/4) * (h/4) * 16` bytes | no |
| BytePalette | `0x088D` | `w*h` index bytes + a 1024-byte palette at the tail | no |
| RGBA32 | `0x208C` | `w*h*4` bytes | no |

Both dimensions of a DXT texture are multiples of 4; all 929 DXT1 and 18 DXT3
files satisfy this, and the codec refuses any that do not rather than padding a
partial block.

**Mip chains.** The number of levels is `max(1, mipmaps)`, so `mipmaps = 0` means
level 0 alone. Each subsequent level halves both dimensions by integer division —
`w /= 2`, `h /= 2`, with **no clamp at 1**, so a level reached at dimension 0
contributes nothing. Measured over the whole loose tree, every one of the 1,703
payloads is **exactly** level 0 plus the remaining `max(1, mipmaps) - 1` levels,
using that rule. 180 files carry a real chain and all 180 are longer than level 0
by precisely their chain.

**What happens to a level below 4x4 is unmeasured.** The shallowest chain level
anywhere in the tree is 8x8, and every level in every chain is a multiple of 4, so
for all 1,703 files a rule that floors the per-level DXT block count at one 4x4
block and a rule that lets the count fall to zero predict the same total. The
shipped data therefore cannot distinguish the two, and no claim is made about which
the game uses.

The codec only ever **decodes level 0**. The DXT decoders bound the payload at the
level-0 size and ignore whatever follows; the BytePalette decoder bounds the
whole chain (so the tail palette is found correctly regardless of `mipmaps`) and
reads level-0 indices only. The `mipmaps` count therefore affects the BytePalette
size check and nothing else.

The RGBA32 decoder is the one that requires an exact payload length
(`payload.Length == w*h*4`). The other three accept a payload longer than the
rule requires; the suite does not assert exactness for them.

**The BytePalette palette is the last 1024 bytes of the payload**, 256 RGBA
entries, index `i` selecting `payload[paletteStart + i*4 .. +3]`. It is
therefore *after* every mip level's index bytes, not at the head. Alpha comes
from the palette entry; nothing is premultiplied.

## Pixel formats and pixel order

**The two block formats use ordinary D3D block order**: 4x4 blocks iterated
row-major, 8 bytes per block for DXT1 and 16 for DXT3. Nothing surprising there.

**The two byte formats do not.** `BytePalette` and `RGBA32` store their pixel
stream in **4x4 Z-order (Morton order)**, not row-major, and
`Morton.ToPayloadIndex(scanlineIndex, width, height)` is the single deinterleave
entry point both decoders go through.

**4x4 Z-order is not the identity, and an earlier plan claim that it was is
wrong.** A 2x2 texture happens to map identically (0, 1, 2, 3), but a 4x4 does
not: scanline 0 goes to payload 0 and scanline 1 to payload 1, yet scanline 2
(`x=2, y=0`) goes to payload **4** and scanline 3 (`x=3, y=0`) to payload **5**,
while scanline 4 (`x=0, y=1`) goes to payload **2**. Copying the stream
row-major therefore produces a visibly wrong image that is easy to mistake for a
colour-space or channel-order bug. Those vectors are pinned in `MortonTests`.

`Morton` is a port of the reference `ZOrder2DIndex`, **including its tall-texture
transpose**: when `height > width` the coordinates are swapped before the bits are
interleaved. Dropping the transpose decodes every tall texture wrong.

For some shapes — wider than tall, or a non-power-of-two square — the Z-order
span reaches or exceeds the pixel count, so a computed offset can land outside
the level-0 index stream. Both decoders refuse that case with a distinct error
rather than reading into the BytePalette tail palette or past the buffer. No
shipped file has such a shape: all 1,703 decode.

## Alpha semantics

- **DXT1 carries no alpha field.** It is the standard BC1 one-bit test, decided
  by the endpoint comparison: `c0 > c1` selects the four-colour opaque mode
  (every palette entry opaque, decoded alpha 255), and `c0 <= c1` selects the
  three-colour mode whose fourth entry, index 3, is fully transparent (alpha 0).
  Endpoints are RGB565 expanded by exact bit replication — `(v << 3) | (v >> 2)`
  for each 5-bit channel, `(v << 2) | (v >> 4)` for the 6-bit green — which
  reproduces the stored bits with nothing discarded. The truncating divisions are
  all in the interpolated entries: `(2*c0 + c1) / 3` and `(c0 + 2*c1) / 3` in the
  four-colour mode, plus the midpoint `(c0 + c1) / 2` that fills entry 2 in the
  three-colour mode — all in 8-bit space. The encoder reproduces that expansion
  and those divisions exactly, which is what makes it a fixed point of its own
  decode.
- **DXT3 carries explicit 4-bit alpha** in the leading 8 bytes of each block,
  LSB-first: even-numbered pixels take the low nibble of `byte[i/2]`, odd ones
  the high nibble. A nibble is expanded to 8 bits by `nibble * 17`. The trailing
  8 bytes are exactly a BC1 colour block and are decoded by the same routine, so
  the `c0`/`c1` comparison still picks a palette — but only the first three
  colour entries matter, because alpha comes from the nibbles and never from
  index 3.
- **BytePalette** takes 8-bit alpha from the palette entry; **RGBA32** carries
  8-bit alpha directly alongside its interleaved RGB.
- **Nothing is premultiplied**, in any format.

## Command line

```
gizmo86 texture info <file>
gizmo86 texture decode <file> <out.rgba> [<out.ppm>]
gizmo86 texture export <file> <out.png>
gizmo86 texture encode <in.rgba> <out.txfl> --name <n> --width <w> --height <h> [--no-alpha]
gizmo86 export <game-dir> --out <dir> [--category <X>] [--entry <Y>] [--formats raw,png,dds] [--no-manifest] [--dry-run] [--search <text>]
gizmo86 verify <game-dir> --out <dir>
```

- `info` prints the dimensions, the format id in hex and by name, `subFormat`,
  `flags` in hex, the mip count, and the decoded RGBA byte count.
- `decode` always writes the raw row-major RGBA buffer. The optional third
  argument adds an ASCII P3 PPM sidecar, which is enough to eyeball a texture
  without any image library.
- `texture export` writes a BCL-only 8-bit RGBA PNG (color type 6) from the
  decoded texture: Core ships a small `PngWriter` with no image-library package
  reference, so a decoded texture can be stored and viewed directly. The whole-game
  `gizmo86 export` under [Decoded outputs](#decoded-outputs) writes the same file type
  through the same writer — it calls `PngWriter.Encode`, which is
  `PngWriter.WritePng` over a `MemoryStream`, and `PngWriterTests` pins the two to the
  same bytes — so the two verbs produce byte-identical PNGs. There is one PNG encoder
  in this tool.
- `encode` is DXT1 only. It takes the flags in exactly that order and arity:
  `--no-alpha` is the eleventh argument, and any other arity or order falls
  through to the usage block and exits 2. Arity and position are the whole check,
  never spelling: every comparison is case-insensitive, so `--NO-ALPHA` encodes
  exactly as `--no-alpha` does. That strictness is the point — the arguments are
  positional, and a silently reordered flag would encode a different texture. The
  input buffer must be exactly `width * height * 4` bytes, with both dimensions
  positive multiples of 4 that fit the header's 16-bit fields.
- The encoded name is the **embedded** name, taken from `--name`. Nothing
  derives it from the output path, so a writer must pass the game's name
  deliberately.
- Encode always writes a canonical header: `subFormat` 0, `flags` 0 with the mip
  bit clear, `mipmaps` 0, and zeros in both reserved blocks.
- `verify` is not a texture verb and does not decode anything: it exports the whole
  game and re-reads both the install and the export, comparing SHA-256 on every
  file, so the raw mirror is provably faithful rather than assumed to be. Its
  count is the whole game's, 16,326 files, not this format's 1,703. The full
  contract, and what a green run does *not* establish, is in
  [arc.md](arc.md#verify-preservation-as-a-checked-fact).

## Decoded outputs

`gizmo86 export` writes the raw archive bytes for every entry, always, and adds
decoded artifacts beside them for whichever of `png` and `dds` `--formats` names.
Raw is not a format choice: it is the archive's own block, so a decoded artifact is
a convenience next to it, never a replacement for it. BMP and JPEG were removed as
unwanted. The 24-bit BMPs the game itself ships as `brush.arc` and `Splash.arc` are
the game's own files rather than our output, and
[arc.md](arc.md#the-games-own-bmps) covers those.

- **PNG** is re-encoded from the decoded RGBA by `PngWriter`, this repository's own
  BCL-only writer (`PngWriter.Encode`, converter id `gizmo86-image-1`). PNG is
  lossless, so an exported PNG holds exactly the pixels the codec decoded, and the
  single-file `texture export` verb writes byte-identical output through the same
  writer — see [Encoders](#encoders) below.
- **DDS** (`gizmo86-dds-1`) is a passthrough, not an encode: for a non-mipmapped
  DXT1 or DXT3 texture the `TXFL` block body is carried verbatim after a
  128-byte header, so no transcoding happens in either direction. See
  [dds.md](dds.md) for the layout and the caveats.

Every other texture is skipped for DDS with a note, never an error: 892 of the
1,703 entries in a `--formats raw,dds` export over `textures.arc`, being 746
BytePalette, 136 mipmapped, and 10 RGBA32. **The 136 are the *DXT* mipmapped
ones** — 134 DXT1 and 2 DXT3 — because the exporter tests the pixel format before
the mip flag, so a mipmapped BytePalette is reported as "not a DDS format" rather
than as "mipmapped" and lands in the 746. That is why this and the inventory's 180
mipmapped files are both correct rather than in conflict: the 44 mipmapped
BytePalette files are counted once, inside the 746. That leaves **811 exported
`.dds` — 795 DXT1 and 16 DXT3**. The 16 DXT3 are `a_dr_a02b_sky_bkground`,
`book_map_icon_normal_inside`, `book_overlay_null`, `bt_nightsky_bkground`, the ten
`harry_run_01`..`harry_run_10`, `wall_stone_brace`, and `___null`.

*Provenance for the 811/892 split, re-measured 2026-09-29.* `AssetExporter.Export`
over `D:\Games\Pitfall - TLE` with `category: "Textures"` and `WritePng` +
`WriteDds` both set, with the exporter's `note` callback tallied rather than
printed: **1,703 raw artifacts, 1,703 PNG artifacts, 811 DDS artifacts, 4,217 in
the manifest**, and **892 notes, none of them a decode note** — 136 carrying
`mipmapped`, 746 carrying `BytePalette textures export as PNG only`, 10 carrying
`Rgba32 textures export as PNG only` — the last two are the real note text, with
`TxflPixelFormat` rendered by its enum member name. Reading the fourCC at offset 84 of
all 811 `.dds` files the run wrote reproduces the **795 DXT1 / 16 DXT3** split above. The
zero decode notes matter as much as the split: they are why the 892 is a
DDS-eligibility count and not a decode-failure count, and they are the reason the
whole `--formats png` figure is 1,703 rather than fewer.

**Exporting a `.dds` is not evidence that a viewer accepts it.** The 811 headers
were measured once, on 2026-09-29, by a throwaway parser written from the offset
table in [dds.md](dds.md) rather than from the writer, and every payload was
byte-identical to the raw block. That is a dated one-off, not a test, and **none
of the 811 has been opened in an external viewer.** That check needs a human and
is still outstanding. *How these claims were verified* below records what the
one-off checked and why `DdsWriterTests` cannot stand in for it.

**Every artifact above is recorded in the export's `manifest.json`, and reading
that file back is gated rather than trusted.** A consumer joins the manifest's
`relativePath` onto an output directory, so an unchecked one is a path-escape
primitive, not a wrong answer. `ExportManifestJson.Deserialize` refuses a
`schemaVersion` other than `1`, a null `source`, a null `artifacts`, a null entry
inside it, a `relativePath` that is empty, rooted or carries a `..` segment, a
`sha256` that is not 64 lowercase hex, a `storedCrc` that is not 8 uppercase
hex, and a negative `size` — each by name. The full list, the reason it is
forced, and the one known gap are in
[arc.md](arc.md#reading-an-export-manifest-is-a-trust-boundary).

## Encoders

Two decoded formats, two writers, both this repository's own; the raw copy needs
neither. **Writing an image needs no package at all, and neither does reading
one: `Gizmo86.Core` carries no imaging package.** It carried the Public Domain
decode-only `StbImageSharp` 2.30.16 until 2026-09-30, when it was removed along
with the `DependencyHygieneTests` fact that guarded it — it had no caller at all,
because the catalog browser's preview pane decodes the game's own BMPs and
greyscale images through `Gizmo86.Core.Images` (see
[arc.md](arc.md#the-games-own-bmps)) and `gizmo86 verify` covers all 16,326
files without it. See [arc.md](arc.md#the-games-own-bmps) for the reasoning and
for what a future slice has to do to bring a general-purpose decoder back.

| Format | Writer | Licence | Native code |
| --- | --- | --- | --- |
| PNG | `PngWriter` (`src/Gizmo86.Core/Textures/Encoding/PngWriter.cs`) | this repository, BCL only | none, no package |
| DDS | `DdsWriter` (`src/Gizmo86.Core/Textures/Encoding/DdsWriter.cs`) | this repository, BCL only | none, no package |
| raw | none — the archive's own bytes, copied | — | none, no package |

BMP and JPEG were removed as unwanted. Their writer, `StbImageWriteSharp` 1.16.7
(Public Domain / Unlicense, pure managed), existed only to produce them and went
with the formats; `ImageExporter`, the façade that fronted all three encoders, is
gone too. The manifest's `alphaDropped` field survives as a constant `false` on
every artifact, because the *written* field set is frozen, not because a reader
needs it.

**ImageSharp went for its licence, not its behaviour.** `SixLabors.ImageSharp`
3.1.12 is under the Six Labors Split License v1.0: Apache 2.0 applies when consumed in
open-source or source-available software, as a transitive package dependency, by a
for-profit party with under 1M USD annual gross revenue, or by a non-profit; otherwise
a paid commercial licence is required, and v3 is not redistributable at all. From
ImageSharp 4.0.0 onward a direct dependency needs a Six Labors licence key at build
time, so an unattended version bump is a build-breaking hazard on top of that.
`DependencyHygieneTests` now fails if `SixLabors` returns to a project file, a source
file, or a build output directory.

**Encoder and decoder are deliberately different codebases.** PNG is verified by
`TestPngReader`, a BCL-only PNG decoder written for the reference-tool comparison and
sharing no code with anything that writes a PNG, so a round trip through the two is
evidence rather than a library agreeing with itself.

**Measured over the real game.** `LivePngExportParityTests.EveryFormatSurvivesARealGameTexture`
runs the one encoder that re-encodes pixels over the twelve
alphabetically-first decodable textures of `textures.arc` at least 64 bytes long,
and asserts the result as an **exact RGBA equality**, not a budget, because PNG is
lossless and it is read back by a decoder that shares no code with the writer. A
count assertion after the loop is what stops the fact passing having checked
nothing. The whole-category run that sits alongside it is the **892/811** split
above.

**A whole-category export.** `--category Textures --formats raw,png,dds` wrote
**1,703 raw and 1,703 PNG and 811 DDS** and recorded 4,217 artifacts in the
manifest, with no entry failing to decode. Every one of the 1,703 `textures.arc`
entries decodes, because `AssetExporter` applies no size floor; the 64-byte floor
in `LivePngExportParityTests` is that test's own, to skip directory noise. The
**892** quoted elsewhere in this document is *not* a decode-failure count — it is
the number of entries that are not **DDS**-eligible (746 BytePalette, 136
mipmapped, 10 RGBA32), a different filter at a different point in
`AssetExporter.ExportEntry`.

**The PNG encode is the whole cost of an export, and that is a compression-level
choice.** Same command shape, one format at a time, Release build, warm file cache, on
this machine: raw only **2.1 s**, raw + PNG **~36 s** (raw + BMP 2.5 s and raw + JPEG
4.5 s were measured the same way, before those formats were removed). The pre-change
baseline recorded 1,703 PNGs in 13.8 s, so `PngWriter` costs about
**2.6×** what the ImageSharp path did (36 ÷ 13.8). Timing the writer's two stages over the same
1,703 textures puts the adaptive filter search at **5.95 s** and the zlib pass at about
**24 s** of that ~34 s; the remainder is chunk framing and the byte-at-a-time CRC32 over
the IDAT. Re-measuring the same export with `CompressionLevel.Optimal` instead of
`SmallestSize`: **13.35 s against 30.30 s**, for **69,418,548 B against 68,680,031 B** — so
`Optimal` is **2.3× faster and 1.07% larger** (the zlib pass alone is 3.3× faster).

**Settled: `PngWriter` now uses `CompressionLevel.Optimal`.** These PNGs exist to be *read* —
by the editor's preview pane, and by a human opening one in an image viewer — not to be shipped
as compressed assets, so paying 2.3× the time for 1.07% of file size is the wrong trade for the
purpose. Confirmed on the real data after the change: a `--category Textures --formats raw,png`
run wrote 1,703 PNGs totalling **66.3 MB**, against 65.5 MB at `SmallestSize` — 1.2% larger,
matching the measured 1.07%. The adaptive per-row filtering does most of the size work either
way; the zlib level is the last 1%. Anyone who needs the last percent has the measurement above
to decide from.

## Unresolved fields

- **`subFormat`** — see above. Read into the header; the encoder writes `0`
  regardless of the input value.
- **The two reserved blocks** — never read, always written as zero. Whether the
  game reads them is unknown.
- **`flags` bits other than `0x20`** — fifteen distinct values ship, and only
  `0x20` is read. The encoder writes `0`.
- **`mipmaps`, levels 1 and beyond** — the count is read and the byte length is
  consistent with a chain, but no level after 0 is ever decoded, so the
  *contents* of a chain are unverified. Whether the count includes level 0, and
  whether the game requires a chain to be present or well-formed, are both open.
  The encoder never emits one.
- **Whether the payload length beyond level 0 is always a chain.** The size rule
  holds for all 1,703 files; that the extra bytes are the levels they appear to
  be has not been checked against a decoder.

## Texture inventory

1,703 entries in `textures.arc` — one of them the `___null` placeholder, a DXT3 8x8
with a 64-byte payload — 1,704 files in the loose directory, and the 1,704th file
is `files.list`.

| Format | `formatId` | Files | Share | Decode | Encode |
| --- | --- | --- | --- | --- | --- |
| DXT1 (BC1) | `0x048E` | 929 | 54.5% | yes | yes |
| BytePalette | `0x088D` | 746 | 43.8% | yes | no |
| DXT3 (BC2) | `0x0890` | 18 | 1.1% | yes | no |
| RGBA32 | `0x208C` | 10 | 0.6% | yes | no |

No other `formatId` appears in the tree. 180 files are mipmapped (134 DXT1, 44
BytePalette, 2 DXT3, none RGBA32), and the 180 that set `flags` bit `0x20` are
exactly the 180 with a nonzero `mipmaps` field — the two agree on every shipped
file, though they are independent fields. Dimensions run up to 512x512.

The distribution is a live test, not a note: `LooseTreeFormatCountsHold` walks
the whole tree and asserts 929/746/18/10. A new variant, a renamed file, or a
damaged file moves those numbers, which is the point — the catalog's shape is
pinned, and a drift is a change in the data rather than a codec regression.

## Alpha: what the game actually stores

Measured 2026-09-30 by decoding all 1,703 and reading every alpha byte. This
answers "why is `wall_stone_brace` invisible in the preview", and the answer is
**the file, not the codec**.

| Format | Files | Alpha 0 in every pixel | Alpha 255 in every pixel | Alpha varies |
| --- | --- | --- | --- | --- |
| DXT1 | 929 | 10 | 919 | 0 |
| BytePalette | 746 | 1 | 20 | 725 |
| DXT3 | 18 | 7 | 10 | 1 |
| RGBA32 | 10 | 3 | 6 | 1 |

**21 textures carry alpha 0 in every pixel while their colour plane is fully
populated.** Seven are DXT3, ten DXT1, three RGBA32 and one BytePalette. The
names say what the game does with them: `___null`, `book_overlay_null`,
`book_map_icon_normal_inside`, `bt_nightsky_bkground`,
`a_dr_a02b_sky_bkground`, `s_jm_cave rock_frost`, `wall_stone_brace`, `s_kg_cliffs`,
`c_dr_falling_star_reflection`, and ten `lightmap_lev_*` files. A sky
background, a placeholder and a lightmap are all things a renderer draws without
consulting alpha, so the zero reads as a placeholder the game ignores rather
than as a claim that the texture is invisible.

**This is not a claim about the renderer.** It is what the bytes hold, plus what
the names imply. What the game actually does with the alpha channel cannot be
measured without running it, and the repository has no copy of the executable —
the same limitation as the greyscale row order below.

`wall_stone_brace` is the clearest case and was checked byte by byte: 128x128
DXT3, and **all 8,192 bytes of its alpha plane are zero** across all 1,024
blocks, while its colour plane carries ordinary RGB565 blocks
(`05 52 84 41 2b ab bd 75` and so on). `Dxt3Decoder` reads the alpha plane from
the first 8 bytes of each 16-byte block and the colour from the second 8, which
is the layout; the decoder is right and the file is empty.

### DXT1's 1-bit alpha is never used by this game

DXT1 carries 1-bit alpha — BC1's "punch-through" mode — when `colour0 >
colour1` as RGB565, and `Dxt1Decoder` does not implement it: it treats every
block as four-colour and opaque. **Measured 2026-09-30 across every block of
all 929 DXT1 files: zero blocks have `colour0 > colour1`.** So on this game's
data the omission costs nothing, and the row above showing *no* DXT1 file with
varying alpha is the correct result rather than a gap in the decoder.

It is still a limitation, and it is a real one for any other source: a DXT1
texture using punch-through alpha would render here as fully opaque. Recorded
rather than implemented, because implementing a mode no shipped file uses would
be an untested branch, and the one thing this repository has learned fourteen
times this session is the cost of a rule nobody measured.

### What the app does about it

Nothing to the data. The preview pane draws a **checkerboard behind every
image**, so a transparent pixel is visibly transparent rather than showing the
pane's own background — which is the same grey an empty or undecodable pane
shows, so before the checkerboard the two could only be told apart by reading
the caption. A texture whose alpha really is zero shows as checkerboard, which
is the truth about the file. There is no override, and the export path is
untouched: `gizmo86 export` writes the archive bytes verbatim and has always
done so.

## `files.list` is the extractor's manifest, not a texture

`PC\textures\files.list` is a 35,819-byte CRLF list of entry names. It is **not**
an entry of `textures.arc` and **not** a `TXFL` file — `textures.arc` holds 1,703
entries against 1,704 loose files. It is the only file in the directory that does
not start `54 58 46 4C`, and the live decode scan filters on those four bytes
rather than on the extension, precisely so the manifest is skipped instead of
decoded. See [arc.md](arc.md) for the same asymmetry in the `fonts` tree.

## Entry names and the filesystem

**These files carry no extension.** `TXFL` is a magic number, not a filename suffix:
the loose tree holds `quickclaw_body`, `a_bt_pathdirt`,
`c_dr_falling_star_reflection`, and not one of them ends in `.TXFL`. Do not add
one, and do not infer the format from a name.

**One exception, and it is display only.** The desktop browser *lists* an entry with the
format's suffix appended — `quickclaw_body.txfl` — because 1,703 bare names cannot be scanned
for what they hold, and the same stored name appears in several archives where it means
different things: on this install `quickclaw_body` is a shader in `shaders.arc` and a texture
in `textures.arc`, and the suffix is what tells them apart at a glance. It is a property of
the row, `CatalogEntryRow.DisplayName`, and the stored `Name` it sits beside is untouched.
**Nothing writes that string to a file**: exports carry the game's own names verbatim, the
thumbnail cache keys on the stored name, and the rule above still holds for every byte this
repository puts on disk. A live census pins what is actually handed out — see
[assets.md](assets.md#display-extensions-are-not-filenames).

Two names in that directory do contain a dot, and neither is an extension:
`a_aj_trench_edge.no_alpha` is a texture whose *name* happens to end in
`.no_alpha`, and `files.list` is the extractor's manifest. That is precisely why
format detection is by the four magic bytes and never by the extension — a
suffix-based reader would call both of them something they are not. It is also why the
display suffix is appended **only when the stored name has none**, so that texture keeps its
bare name rather than reading `a_aj_trench_edge.no_alpha.txfl`; it is the one texture of
1,703 that is left alone.

**`.TNT` is a different thing entirely.** It is this application's own mod
package extension (see `README.md` and the roadmap's package contract). It has
nothing to do with `TXFL`, and the game is not known to read it.

The name *inside* the header and the file's name on disk are separate facts and
the codec never cross-checks them. `texture info` reports the embedded one. The
encoder writes whatever `--name` is given, so a writer must pass the game's own
name deliberately; nothing derives it from the output path.

Because these files have no extension, an extraction writes bare names into the
target directory. That is the same collision surface `arc.md` describes for
trailing spaces and dots, and the same rule applies: preserve the archive's name
rather than round-tripping through what the filesystem returned.

## `index.ind`

No `TXFL` work depends on `index.ind`, and nothing in this document's codec reads
it. It is listed here because a texture **replacement** changes the size of an
entry inside `textures.arc`, which is the open question `arc.md` records for
`index.ind`: whether a writer must update it when a container's size or contents
change. That question is unanswered, and a replacement cannot be attempted until
it is.

## How these claims were verified

- **All 1,703 files decode.** `AllLooseTexturesDecode` walks the loose tree,
  accumulating every `TxflException` rather than stopping at the first, and
  asserts the failure list is empty — reporting up to 60 of them if it is not.
  The magic filter could in principle reject every file and pass vacuously, so the
  test pins the population at 1,703 — the same split the count test asserts.
- **The distribution is asserted live**, per format, over the whole tree
  (929/746/18/10).
- **Payload sizes are exact for all 1,703 files.** Measured for this document by
  parsing every header and comparing `fileLength - (25 + nameLength)` against the
  level-0 plus mip-chain rule for its format; this is a one-off measurement, not a
  committed test, so re-measure if the tree changes. The RGBA32 subset is
  additionally exact by construction, because that decoder rejects any other
  length.
- **Reference parity.** `QuickclawDecodeMatchesReferencePngWithinBudget` decodes
  the 256x256 DXT1 `quickclaw_body` and diffs it against the reference
  converter's own PNG, per channel, within a worst-case budget of 12 and a mean
  of 2.0. Measured: **worst 1, mean 0.2121** over 196,608 RGB samples. The
  comparison is row-for-row, **not** v-flipped: the flipped comparison gives a
  worst of 223 and a mean of 58.16, so the reference PNG is not v-flipped and the
  original planning assumption that it was, is wrong. The pixel authority is the
  PNG rather than the DDS because the DDS embeds the same DXT1 bitstream this
  decoder reads, which would make the diff circular; the PNG came from the
  reference converter's independent encode path.
- **Header identity on encode.** `QuickclawRoundTripIsStableAndHeaderIdentityHolds`
  re-encodes `quickclaw_body` and re-parses: name, format, width, height, and
  `subFormat` survive, and `flags`/`mipmaps` come back canonical (`0`/`0`, mip
  bit clear). Note that `subFormat` is `0` in this file, so its identity is not
  evidence that the encoder preserves a nonzero `subFormat` — it does not.
- **Round-trip stability.** Re-encoding that game-authored file is
  lossy-but-close, not byte-exact: measured worst per-channel delta **28**, mean
  **0.2921**, against the budgets in `ReencodeBudget.WorstPerChannel` and
`ReencodeBudget.MeanPerChannel` (32 and 0.5, set before the measurement rather than after it).
This is expected, not a defect. A
  BC1 encoder is not a bijective inverse of a decoder for blocks a *different*
  compressor authored: the game chose its own equally valid 565 endpoints, ours
  differ by a hair, and the 1/3- and 2/3-interpolated palette entries shift. The
  endpoints themselves round-trip exactly. The exact fixed point —
  `Decode(Encode(x)) == x` and `Encode` idempotent — is asserted separately, and
  only on blocks **this** encoder produced.
- **Per-format live coverage.** One real BytePalette file, two real RGBA32 files,
  and one real DXT3 file decode, with a count assertion afterwards so the fact
  cannot pass having decoded nothing.
- **The 811 exported `.dds` headers were checked once, on 2026-09-29**, by a
  throwaway script (since deleted) written from `dds.md`'s offset table and
  **not** from `DdsWriter`, so it could not agree with a wrong writer by
  construction. It located the `TXFL` payload in the sibling raw file by its own
  four-byte magic, a NUL-terminated name and 20 fixed bytes, rather than by
  calling `TxflHeader.Parse`. All 811 passed every offset in that table, plus
  `dwFlags == 0x81007`, zeroed `dwDepth`/`dwMipMapCount`/`dwReserved1[11]`/RGB
  bitcount-and-masks/`dwCaps2..4`, `dwPitchOrLinearSize` equal to the body length
  and to `(w/4) * (h/4) * blockSize`, dimensions that are multiples of 4 and that
  agree with the `TXFL` header, and a byte-for-byte payload comparison against the
  raw block. FourCC read from the files: **DXT1 = 795, DXT3 = 16**. **This is a
  dated one-off measurement, not a test** — re-measure if the layout changes.
  `DdsWriterTests` pins what the writer *writes*, at the offsets the writer
  itself chose, which is the class of test that once pinned a wrong offset here
  and called it correct (see `dds.md`); it does not parse an exported file against
  the documented layout. Nothing committed does that today.
- **The PNG encoder over real game data.**
  `LivePngExportParityTests.EveryFormatSurvivesARealGameTexture` (`[GameFact]`)
  walks `textures.arc` in name order, taking the first twelve decodable entries of at least
  64 bytes, and
  asserts PNG as an exact RGBA equality, with a count assertion at the end so it
  cannot pass having checked nothing. The whole-category export it sits alongside,
  and the 811/892 DDS split, are in [Decoded outputs](#decoded-outputs) and
  [Encoders](#encoders).
- **Synthetic coverage** (committed, no game install needed) pins the header
  layout and every truncation point, the `LFXT` rejection, the Z-order vectors
  including the tall transpose, the DXT1 and DXT3 block layouts and nibble
  order, the BytePalette tail offset, the encoder's determinism and idempotence,
  and the PPM sidecar.

## Open questions for the writer

1. **Does the game load a modified texture?** Unanswered, and it is the only
   question that decides replaceability. It needs a disposable copy, one
   conspicuous DXT1 texture, a small reversible visual change, the game launched,
   and then disable-and-restore confirmed. Nothing in this document substitutes
   for that: decode fidelity, encode/decode parity, and a reference PNG diff all
   speak to the codec, never to the loader.
2. **BytePalette, DXT3, and RGBA32 cannot be written back.** 774 of 1,703 files —
   45.5% — decode but have no encoder. Each is its own problem: palette
   quantization, BC2's 4-bit alpha, and lossless Morton passthrough respectively.
3. **Mipmaps are dropped on encode.** Decode reads level 0 and records the count;
   encode emits a canonical `flags = 0, mipmaps = 0` header and a single level.
   For the 180 mip-carrying files a replacement is therefore not a like-for-like
   substitution, and whether that is visible in the game is unknown. Regenerating
   a chain is gated on the roadmap's visual and binary validation.
4. **What do the unknown `flags` bits and `subFormat` mean, and does the loader
   check them?** A writer that invents semantics for them is guessing; carrying
   them verbatim is the only defensible option until there is evidence, and
   carrying them is not what the encoder currently does.
5. **Does a replacement require an `index.ind` update?** See above; unanswered
   since the arc work.
6. **Which of these fields does the game's loader actually read?** A file that
   decodes here may still be rejected for a header reason this codec never
   interprets.

Each needs a repeatable in-game check on a disposable copy before any asset type
is declared replaceable.
