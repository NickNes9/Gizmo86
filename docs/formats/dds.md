# DDS export container

Read-side note on the DDS files Gizmo86 writes for DXT1/DXT3 textures. This is
an **export** container: the game never reads `.dds`, and Gizmo86 treats it as
the passthrough vessel for TXFL DXT payloads so external tools can view them.

**Status:** header layout settled against Microsoft's `DDS_HEADER`
specification and confirmed by a reviewer against the same spec. The DXTC
payload itself is the TXFL block payload carried verbatim (see
[`txfl.md`](txfl.md)); no transcoding happens in either direction, so
"DDS exportable" is not evidence the game can load it.

## Provenance

- Discovered 2026-09-29 while implementing the DDS writer. The plan's original
  header offsets (64/68/72/92 for the pixel format and 92 for `dwCaps`) were
  wrong — those bytes fall inside `dwReserved1[11]` — and a validating reader
  that checks `ddspf.dwSize == 32` would reject the file. The plan's own test
  asserted the FourCC at offset 72, pinning the bug rather than catching it.
- The corrected layout below was verified against Microsoft's `DDS_HEADER`
  documentation (learn.microsoft.com "DDS_HEADER", "Programming Guide for DDS")
  and confirmed independently by a reviewer against the same spec.

## Layout (128-byte header, little-endian)

| file offset | field | value written |
| --- | --- | --- |
| 0 | `dwMagic` | `0x20534444` ("DDS ") |
| 4 | `dwSize` | 124 |
| 8 | `dwFlags` | `0x81007` = `DDSD_CAPS 0x1 \| HEIGHT 0x2 \| WIDTH 0x4 \| PIXELFORMAT 0x1000 \| LINEARSIZE 0x80000` |
| 12 | `dwHeight` | texture height |
| 16 | `dwWidth` | texture width |
| 20 | `dwPitchOrLinearSize` | whole compressed body length (single mip) |
| 24 | `dwDepth` | 0 |
| 28 | `dwMipMapCount` | 0 |
| 32..75 | `dwReserved1[11]` | all zero |
| **76** | `ddspf.dwSize` | **32** |
| **80** | `ddspf.dwFlags` | **`0x4` (`DDPF_FOURCC`)** |
| **84** | `ddspf.dwFourCC` | **`"DXT1"` / `"DXT3"`** |
| 88..104 | `ddspf.dwRGBBitCount`, masks | all zero (unused for FOURCC) |
| **108** | `dwCaps` | **`0x1000` (`DDSCAPS_TEXTURE`)** |
| 112..124 | `dwCaps2..4`, `dwReserved2` | all zero |
| 128 | payload | TXFL DXT body verbatim |

Why the offsets are what they are: `dwReserved1[11]` occupies 44 bytes, file
offsets 32..75, so `DDS_PIXELFORMAT` starts at 76 and `dwCaps` lands at 108.
Gizmo86 128 = 4 magic + 124 header. `DDS_PIXELFORMAT` must declare `dwSize == 32`
and `DDS_HEADER` `dwSize == 124` for validating loaders to accept the file.

`DdsWriter.BuildDds` refuses anything else: it only handles DXT1/DXT3, only
single-mip, only dimensions that are multiples of four, and only a body whose
length is exactly `(w/4) * (h/4) * blockSize` (8 for DXT1, 16 for DXT3).

## Caveats

- Header conformance is not loadability. `DdsWriterTests` pins what the writer
  *writes*, at the offsets the writer itself chose: it catches an offset moving,
  and it does **not** check those offsets against the specification, parse an
  exported file, or say the game accepts one — which is the class of test that
  once pinned a wrong offset here and called it correct (see *Provenance*). The
  specification check was done once, on 2026-09-29, by a throwaway parser written
  from the table above and run over all 811 exported files; that is a dated
  one-off, not a test. **No exported `.dds` has been opened in an independent
  viewer**, that check needs a human, and it is still outstanding — so the format
  is not declared fully exportable.
- Mipmapped or non-multiple-of-4 textures are **not** written as DDS; the
  exporter must route those elsewhere (e.g. PNG or raw).