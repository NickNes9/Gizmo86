# TXFL texture codec — design

**Date:** 2026-09-28
**Roadmap ticket:** WP #4 — "Texture codec fixture: decode and encode one `TXFL` variant; verify
dimensions/format/alpha and visual comparison."
**Status:** design agreed; ready for implementation planning.

## Problem

The loose `PC\textures` tree and `textures.arc` entries are `TXFL` files, the game's texture
package format. A local converter already decoded one sample (`quickclaw_body`) to a visually valid
DDS/PNG, so *decode* is demonstrated. *Encoding back to `TXFL`* is unverified — which is exactly the
half AGENTS.md's parity rule ("encode/decode parity and a repeatable in-game check") requires before
any asset type is marked replaceable. The in-game check is a later milestone (needs a disposable copy
and launch check); this ticket delivers the parity half for the codec itself.

The ticketed wording says "one `TXFL` variant". The PC edition ships four pixel formats. This design
**decodes all four** (the fixture should not silently refuse 44% of textures in the catalog) and
**encodes one** (`DXT1`, dominant at 929/1703 files and the format of `quickclaw_body`, the proof
file). Encoding the other three is future work.

## Scope and why nothing more

What this ticket proves, per variant:

| Format | id | Decode | Encode | In-loose-tree count |
|--------|-----|--------|--------|---------------------|
| DXT1 (BC1) | `0x048E` | yes | yes | 929 |
| BytePalette | `0x088D` | yes | no | 746 |
| DXT3 (BC2) | `0x0890` | yes | no | 18 |
| RGBA32 | `0x208C` | yes | no | 10 |

Decoding all four is cheap: two are block codecs (BC1/BC2), two are index/raw byte streams with the
same Morton de-interleave. Encoding DXT1 is the one genuinely novel piece (a hand-rolled BC1
compressor).

Deliberately deferred:

- **Mipmaps.** 180 of the 1703 files carry a real mip chain (flags bit `0x20`, `Mipmaps` 3–6);
  the rest are single-image. `ROADMAP.md` gates mipmap work behind "visual and binary validation".
  This ticket decodes level 0 silently and records `Mipmaps` in the header; encode never emits mips.
- **Encoding BytePalette / DXT3 / RGBA32.** Not needed to prove the loop and each has its own
  constraints (palette quantization, BC2 alpha, lossless passthrough order).
- **`LFXT` (GameCube) textures.** PC edition first, per ROADMAP agreement. The codec rejects `LFXT`
  with a PC-specific message rather than guessing the big-endian path.
- **In-game acceptance.** The disposable-copy + launch check is `M0 item 4`; this ticket does not
  mark DXT1 replaceable, only decodable-and-encodable with round-trip stability.

## Ground truth

The format facts below come from the PC game data (loose tree, verified to match `textures.arc`
entries byte-for-byte by hash) and from Helco's open-source `TexConvert` reference
(`TextureHeader.cs`, `Formats/DXT1.cs`, `Formats/DXT3.cs`, `Formats/BytePalette.cs`,
`Formats/RGBA32.cs`), which produced the reference DDS/PNG.

### Header (little-endian)

```
+----------------------+
| uint32 magic = 'TXFL'|  0x5458464C little-endian on the wire "TXFL"
+----------------------+
| char[] name          |  C-string, NUL terminated, Latin1
+----------------------+
| uint16 formatId      |
| uint16 width         |
| uint16 height        |
| uint8  subFormat     |
| 3 bytes skip         |
| uint32 flags         |  bit 0x20 = has mipmaps
| uint16 mipmaps       |
| 4 bytes skip         |
+----------------------+  pixel payload follows
```

Two easy-to-miss details:

1. **Endianness is magic-driven.** Reading `TXFL` as bytes `54 58 46 4C`, the reference toggles to
   little-endian; `LFXT` (`4C 46 58 54`) keeps big-endian (GameCube). So a **PC `TXFL` header is
   little-endian**.
2. **The pixel layout is not always scanline.** `BytePalette` and `RGBA32` store pixels in a
   **Morton/Z-order** (i.e. `data[ZOrder2DIndex(i, w, h)]` is the pixel at scanline position `i`),
   with the reference's subtle **transpose when height > width**. DXT variants are standard D3D
   block order (row-major 4×4 blocks).

### Payload sizes

| Format | Payload size (level-0 only) | Notes |
|--------|------------------------------|-------|
| DXT1 | `w*h/2` bytes | 8 bytes per 4×4 block; `PixelCount*8/4/4` in the reference |
| DXT3 | `w*h` bytes | 16 bytes per 4×4 block; `PixelCount*16/4/4` in the reference |
| BytePalette | `w*h` index bytes + **256×4-byte RGBA palette at the tail** | indices are 1 byte each, Morton-interleaved |
| RGBA32 | `w*h*4` bytes | Morton-interleaved, direct RGBA bytes |

The BytePalette payload size uses all mip levels for the index region bound (the reference adds
`width*height` per level, halving) *plus* the palette, and reads the palette from
`data[^(256*4)..]`. Level-0 decode reads only level 0's indices but the decoder must bound the
stream and locate the palette correctly regardless of mip count.

### Alpha semantics

- DXT1: opaque mode (`color0 > color1`, 4 colors), transparent mode (`color0 <= color1`, 3 colors +
  index 3 = full transparent). Opaque pixels decode to `A=255`; transparent-mode index 3 to `A=0`.
- DXT3: per-pixel 4-bit alpha in the leading 8 bytes of each block.
- BytePalette / RGBA32: alpha is whatever the palette/bytes say.
- Nothing is premultiplied.

## Components

All in `Gizmo86.Core`, BCL-only, no Avalonia, no OS-specific APIs, no XML doc comments, no third-party
packages (the project has zero package references). Consistent with the existing `Archives`
namespace layout.

### `Gizmo86.Core/Textures/` — new folder

```
TxflFormat.cs           // enum { Dxt1=0x048E, Dxt3=0x0890, BytePalette=0x088D, Rgba32=0x208C } + FromFormatId
TxflHeader.cs           // name, formatId, width, height, subFormat, flags, mipmaps; Parse/Save
TxflTexture.cs          // Header + byte[] Rgba32 (row-major, level 0)
TxflException.cs        // bad magic, LFXT, unsupported format, truncated payload, dims/name misuse
TxflCodec.cs            // Decode(...), EncodeDxt1(...), DecodeForView(...)
Morton.cs               // ZOrder2DIndex + scanline<->Z deinterleave, incl. tall transpose
Decoding/Dxt1Decoder.cs // BC1 block decode
Decoding/Dxt3Decoder.cs // BC2: 4-bit alpha + BC1 color half (reuses Dxt1Decoder)
Decoding/BytePaletteDecoder.cs
Decoding/Rgba32Decoder.cs
Encoding/Dxt1Encoder.cs // hand-rolled BC1 compressor
View/PpmWriter.cs       // tiny ASCII P3 PPM writer for human visual checks
```

Namespace `Gizmo86.Core.Textures`.

### `TxflCodec` surface

```csharp
static TxflTexture Decode(ReadOnlySpan<byte> source)
    // validates magic, routes by formatId, throws TxflException on truncation;
    // decodes level 0; records header.Mipmaps without decoding them.
    // LFXT -> TxflException with a PC-specific message.

static byte[] EncodeDxt1(ReadOnlySpan<byte> rgba, int width, int height, string name,
                         bool writeAlpha)
    // requires width,height > 0 and multiples of 4; rgba.Length == width*height*4;
    // name.Length <= 1024. Single-mip TXFL, formatId 0x048E, canonical flags.
    // Throws ArgumentException family on misuse (writer-style, no byte offset context).

static byte[] DecodeForView(ReadOnlySpan<byte> source)
    // convenience: Decode + return the raw Rgba32 buffer for the PPM sidecar.
```

### `TxflHeader`

- `Parse(ReadOnlySpan<byte>)` returns the header plus the payload start offset.
- `Save(...)` reproduces the wire bytes (magic, name C-string, fields, skips) — the byte-identity
  contract for encode.
- Field order and sizes exactly as in the ground-truth diagram above.

### Decoders

- **`Dxt1Decoder`** — BC1. Per block: two 565 endpoints, 32 index bits; 4-color or 3+transparent
  interpolation. Emits R,G,B,A bytes; `A=255` opaque, `A=0` for transparent index 3.
- **`Dxt3Decoder`** — BC2. First 8 bytes per block = per-pixel 4-bit alpha (LSB-first nibbles); next
  8 bytes = exactly the BC1 color block, decoded by `Dxt1Decoder`.
- **`BytePaletteDecoder`** — validates payload length against the full mip-inclusive size; reads the
  tail 1024-byte palette; walks level-0 indices through the Morton map.
- **`Rgba32Decoder`** — validates `payload.Length == w*h*4`; Morton de-interleave to row-major.

### `Morton.cs`

Pure port of `ZOrder2DIndex`: interleave `x` and `y` with the `0x55555555/0x33333333/0x0F0F0F0F/0x00FF00FF`
masks, transposing first when `height > width`. `BuildIndexMap(w,h)` produces the scanline→payload
offset table used by both byte consumers.

### `Dxt1Encoder` (hand-rolled BC1)

Per 4×4 block, deterministic, block-state-independent, pure C#:

1. **Alpha scan** — if `writeAlpha` and any `A < 128`, use transparent mode (`color0=0x0000`,
   `color1=0x0001`, one interpolation step, index 3 = transparent). All-transparent blocks write
   the canonical transparent block directly.
2. **Opaque path** — bounding box in RGB; project each color on the luma axis
   (`0.299R+0.587G+0.114B`); min/max pixels are endpoint candidates; clamp to 565.
3. **Order fix** — a valid opaque block requires `color0 > color1`; resolve any i-collision
   deterministically (degenerate equal endpoints) rather than by swapping to transparent.
4. **Endpoint refinement** — try swapping the two endpoint candidates, keep the lower total-squared
   RGB error across the 16 pixels (endpoints + the two interpolations).
5. **Index assignment** — per pixel, nearest of the four candidate colors by squared distance;
   no dedup/3-color conversion for opaque blocks.

Output is deterministic: the same input bytes always produce the same output bytes. That is what
makes the fixed-point parity claim (below) a real property rather than luck.

**Flags on encode are canonical:** mip flag clear, other bits zeroed, `Mipmaps=0`. Unknown flag bits
are not preserved, on the ground that inventing semantics for `0x490`'s other bits (seen on real
files) would be guessing. The parity fixture therefore asserts byte-identity for the fields with
defined meaning (magic, name, formatId, width, height, subFormat, mips) and canonical flags, not the
full original 32-bit flags value.

### CLI verb `texture`

Follows the `Program.cs` verb-group pattern from `arc`:

```
gizmo86 texture info <file>                     # name, format id, dims, subFormat, flags hex, mips
gizmo86 texture decode <file> <out.rgba>        # raw row-major RGBA32 bytes
gizmo86 texture decode <file> <out.rgba> <out.ppm>   # + ASCII P3 PPM sidecar for human eyes
gizmo86 texture encode <in.rgba> <out.txfl> --name <n> --width <w> --height <h> [--no-alpha]
```

Core stays BCL-only: no PNG writer in Core. The PPM sidecar is an ASCII P3 writer (`View/PpmWriter`),
~30 lines, zero dependencies, and sufficient for the ROADMAP "visual comparison" step (image viewers
can open PPM natively or via convert).

## Parity bar (acceptance)

For the encode-backed fixture, lock these numbers:

1. **Header identity:** re-encode of a decoded real file yields a TXFL whose magic, name,
   formatId, width, height, subFormat, and mips are byte-identical; flags carry a canonical
   (mip-clear, other bits zero) value.
2. **Fixed point:** `Decode(EncodeDxt1(Decode(x).Rgba32, w, h, name))` is **byte-identical** to the
   first `Decode(x)` — decode, re-encode, decode again must reproduce the same pixels exactly
   (deterministic encoder; measured, not assumed).
3. **Error budget:** first decode → second decode per-pixel `|delta| <= 12` per channel for all
   pixels on the DXT1 live set (5→8-bit expansion has quantization floor ≤8/channel; the 12 caps
   interpolation drift).
4. **Visual comparison:** the reference `quickclaw_body` decode is diffed as RGBA against the
   existing reference **PNG** (same dims, DXT1) in a live test; per-pixel and mean-abs-error bounds
   are asserted. A PPM sidecar makes the human eyeball check trivial.

   The pixel authority is the PNG, not the DDS: the DDS embeds the same DXT1 bitstream our decoder
   reads, so diffing against it would be circular (our block decoder vs. our block decoder). The
   PNG was authored by the reference converter's independent encode path, so pixel agreement with it
   is real external validation. The live test reads the PNG from the installed research tree and
   decodes it with a **minimal PNG reader implemented inside the test project** (~100 lines: BCL
   `ZLibStream` for the IDAT zlib stream + PNG filter reversal), so Core stays BCL-only, the repo
   commits no pixel dump or game asset, and nothing depends on a NuGet image library. The test also
   derives from `PixelFormat` that the PNG is genuinely RGBA (IHDR check) so the diff compares like
   for like.

## Tests

Split exactly like the arc suite: synthetic unit tests (no game install) plus `Live*` tests gated on
`GameFixture` for the real-tree checks. Live tests are read-only: they never write to the game tree.

**Synthetic (in-repo, committed):**

- `TxflHeaderTests` — parse hand-built TXFL bytes (all field values, 0/1/nonzero skips); every
  truncation point throws; `LFXT` message; wrong magic.
- `MortonTests` — `deinterleave(interleave(x)) == x` property over a grid of (w,h) incl. `h>w`;
  known Z-order vectors.
- `Dxt1DecoderTests` — hand-built blocks: opaque 4-color, transparent mode, `color0==color1`
  degenerate, alpha 255/0 edges, index bit order.
- `Dxt3DecoderTests` — nibble extraction order, alpha applied over BC1 color.
- `BytePaletteDecoderTests` — built palette + Morton indices, tail offset for several (w,h) and
  mip counts; `h>w`.
- `Rgba32DecoderTests` — Morton passthrough round trip.
- `Dxt1EncoderTests` — solid, gradient, checkerboard; transparency mode selection; `--no-alpha`
  override; determinism (encode twice, byte-identical); dims/name/length validation.
- `TxflCodecTests` — synthetic full TXFL round trip; header byte-identity; fixed point;
  per-channel budget; canonical flags.
- `PpmWriterTests` — header line, row order, bounds.

**Live (gated on `GameFixture`/loose tree):**

- `LiveTxflVariantScanTests` — every file in the loose `PC\textures` tree decodes with a supported
  format id; the format/dimension/mip distribution is recorded (guards the catalog's shape).
- `LiveTxflParityTests` — representative real files across all four formats decode; DXT1 samples
  satisfy the identity/fixed-point/budget bars; the `quickclaw_body` decode is RGBA-diffed against
  the reference PNG (by way of the test-only PNG reader) with per-pixel and mean-abs-error bounds.
- `TestPngReader` — the minimal BCL-only PNG decoder used by the parity test (IDAT via
  `ZLibStream`, RGB/RGBA filter reversal), kept inside the test project, never in Core.

## Deliverables

1. `Gizmo86.Core/Textures/` — all components above, BCL-only.
2. `gizmo86 texture info/decode/encode` CLI verbs.
3. Synthetic codec tests (committed) + live parity/variant tests (gated).
4. `docs/formats/txfl.md` — the ground-truth format doc (header, payload sizes, Morton, palette,
   alpha semantics, reference provenance).
5. `ROADMAP.md` — mark WP #4 codec-fixture reasoning as advanced (decode all four, encode DXT1,
   mips deferred) without claiming replaceability.

## Rejected alternatives

- **Encode via a BCnEncoder NuGet dependency.** Core is deliberately package-free (zero references);
  the reference uses BCnEncoder but the project ethos is owning every format it writes. A hand-rolled
  BC1 encoder is ~300–400 lines and fully sufficient for a round-trip parity bar.
- **Encode all four formats now.** Palette quantization (BytePalette) and BC2 alpha are separate
  quality/validation questions; YAGNI for a fixture whose proof file is DXT1.
- **Bit-exact payload clone.** Requires matching the game's own compressor bit-for-bit — a property of
  their encoder, not the format — and is neither achievable nor needed for "can we replace one
  texture" (M1 item 4).
- **PNG in Core.** Would add a dependency the project forbids.
- **Only decode one variant.** Would make the catalog 44% blind; decode-everything is nearly free.
- **Refuse mip-carrying files on decode.** 180 textures would be undecodable without adding safety;
  level-0 decode + recorded mips serves every downstream consumer.
- **Preserve all original flags on encode.** Those bits (e.g. `0x490` on real files) have unverified
  meaning; copying them bakes in guesses.

## Open items for a later ticket

- BytePalette, DXT3, RGBA32 encoding (each with its own validation).
- Mipmap decode/regenerate, after the ROADMAP visual+binary validation gate.
- The in-game acceptance check (disposable copy, launch, one visible texture swap + rollback) before
  any asset type is marked replaceable.
- `LFXT` big-endian support if GameCube assets ever enter scope.