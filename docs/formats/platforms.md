# Platform variants of the ARC container and `index.ind`

Read-only specification of how the same game data is stored on the four platforms
whose retail images are available in the PITFALL collection. This document exists
because **no single platform's bytes are the whole story**: the PC edition is the
product, but the GameCube and Wii images hold data the PC install does not, and
the differences are not cosmetic.

**Status:** read side settled and verified across four platforms. Implemented in
`Gizmo86.Core.Archives` (`ArcByteOrder`, `ArcTablePosition`) and
`Gizmo86.Core.Indexing` (`AssetIndexByteOrder`).

Every field below is marked `confirmed` (reproduced from the real bytes) or
`unresolved`.

## Provenance

- PC: `D:\Games\Pitfall - TLE\Game\data`, read-only, never modified.
- PS2: `_PITFALL\_ISO\Pitfall - The Lost Expedition (USA)(PS2)\Pitfall - The Lost Expedition (USA)\DATA`
- GameCube: `_PITFALL\_ISO\gc\files`
- Wii: `_PITFALL\_ISO\wii\DATA\files`
- Prototypes: `_PITFALL\_ISO\Prototypes\Pitfall Demo\PITFALL\DATA` (two builds, one
  dated June 2003). Several of these archives do **not** parse with any layout
  tried here; see [Prototypes](#prototypes).
- Measurements taken 2026-09-28. No game asset is stored in this repository.

## The matrix

| | PC | PS2 | GameCube | Wii |
| --- | --- | --- | --- | --- |
| ARC header dword | **LE** | **LE** | **LE** | **LE** |
| ARC entry table | LE | LE | **BE** | **BE** |
| `index.ind` | LE | LE | **BE** | **BE** |
| Table position | end | end (**movies: start**) | end | end |
| `.arc` count | 15 + 1 empty | 16 | 16 | 16 + 12 language |
| Entries | 16,326 | 16,326 | 16,322 | 15,943 |
| `index.ind` bytes | 196,280 | 196,280 | 196,244 | 193,964 |
| Index vs its own archives | Movies only | **100%** | — | — |

The load-bearing oddity: **the `tableOffset` dword at offset 0 of an `.arc` file is
little-endian on every platform, including the two whose tables are big-endian.**
The GameCube and Wii builds are PowerPC, so the engine wrote their entry tables
through a big-endian path while the leading offset went through shared code. A
big-endian reader that reads the header as big-endian gets a table offset of
2,164,851,968 for a 402,101-byte file.

`index.ind` has no such split: on GameCube and Wii the whole file, header
included, is big-endian. That is a second reason not to infer one file's byte
order from the other's.

## Byte-order self-identification

Both formats carry enough redundancy to determine their own byte order, and the
editor uses that rather than asking:

- **`.arc`**: read dword 0 as LE; read the count at that offset both ways and take
  whichever yields a count whose records all fit inside the file. The count is
  followed immediately by records, so a wrong guess desynchronises within a few
  entries and is caught.
- **`index.ind`**: read dword 0 as LE and BE; the correct reading gives an even
  pair-table length, and the declared total length at `4 + 4*pairTableDwords`
  must equal the file length. On the Wii, reading it little-endian yields
  536,870,912 — the byte-swapped image of 32.

The self-check is exact rather than heuristic: the declared length is a field the
file states about itself, so a wrong byte order cannot coincidentally satisfy it.

## Table position: the table-at-first variant

`PS2\MOVIES.ARC` puts the entry table at the **start** of the file
(`tableOffset = 4`, count at 4, records from 8) with every payload after it. Every
other archive on every platform puts the table at the end with payloads before it.

```
PS2 MOVIES.ARC, 80,027,652 bytes
  offset 0   uint32  4            tableOffset
  offset 4   uint32  4            entryCount
  offset 8   record  0            crc 0x4F0C862C, offset 2048, size 20152324, "start_screen"
  ...
  the four records cover [2048, 80027652) exactly, and the table occupies [4, 128)
```

A reader that assumes payloads-precede-table rejects this file with
`entry 0 'start_screen' occupies [2048, 20154372) which leaves the payload region
[4, 4)`, which is a correct diagnosis of a layout it does not model. Movies being
pre-rendered video plausibly explains the separate packager.

## Movies

Four cutscenes, identified by CRC on every platform that ships them:

| CRC | Name | PC | PS2 | Wii |
| --- | --- | --- | --- | --- |
| `4F0C862C` | `start_screen` | absent | 20,152,324 | 29,132,000 |
| `82922BAC` | `attract` | absent | 41,631,748 | 79,400,480 |
| `BE464F2D` | `eor_logo` | absent | 14,352,388 | 9,830,752 |
| `DFC2895E` | `atvi_logo` | absent | 3,883,012 | 2,634,976 |

The PC edition ships `movies.arc` as a **0-byte file** while its `index.ind`
lists all four with these exact CRCs. The PC retail disc 1 does not carry the
cutscenes; disc 2 does. So:

- The PC `index.ind` is **not** a description of the PC install. It describes the
  platform's full archive set, of which the disc-1 install ships one part.
- **The game does not enforce the index at load time.** An install whose manifest
  disagrees with its own archives by four entries boots and plays, which is the
  strongest available evidence short of an in-game test.
- The PS2 `index.ind`, by contrast, matches the PS2 archives on **CRC, offset and
  size for all 16 categories including all four movies** — 100%.

The Wii adds four regional encodes of the same four cutscenes, suffixed `_pal`:
`start_screen_pal` (`0D14F91E`), `attract_pal` (`3BFA988F`), `eor_logo_pal`
(`EBFA56B1`), `atvi_logo_pal` (`6208BFB0`). The GameCube's `movies.arc` is
127,180,928 bytes and the Wii's is 213,748,320.

## Localization (Wii only)

The Wii "Big Adventure" ships **five language variants**: a base English set plus
French (`f_`), German (`g_`), Italian (`i_`), and Spanish (`s_`). Each variant
replaces seven archives and the index:

```
f_datase.arc  f_index.ind  f_movies.arc  f_quickd.arc  f_sample.arc  f_shader.arc  f_textur.arc
g_…  i_…  s_…                     (and the same seven for each)
```

The prefixed names follow the same eight-character truncation as the categories
(`f_datase` = datasets, `f_textur` = textures, `f_movies` = movies).

The variants differ very little, which is what makes the index legible as a
manifest: `f_textur` and `g_textur` hold 1,660 texture entries against the base's
1,660, `i_textur` and `s_textur` hold 1,658, and all four share 1,657 CRCs with
the base. The `i` and `s` indexes are 48 bytes shorter than the others — four
entries at 12 bytes each.

| Comparison | Lengths | Differing bytes |
| --- | --- | --- |
| `index` vs `f_index` | 193,964 / 193,964 | 20,971 |
| `index` vs `g_index` | 193,964 / 193,964 | 21,733 |
| `index` vs `i_index` | 193,964 / 193,916 | 87,380 |
| `f_index` vs `g_index` | 193,964 / 193,964 | 12,207 |
| `i_index` vs `s_index` | 193,916 / 193,916 | 11,739 |

Italian and Spanish differ from English roughly four times as much as French and
German do, which is consistent with a different amount of localized text rather
than a different content set.

The Wii also ships `homebutton2/homeBtn_*.arc` — one per language, under
`HOME/` on the disc — and a `strapreminder` tree of per-resolution, per-language
BMP overlays (`832x456`, `853x480`, `608x456`, `640x480`).

## Cross-platform identity

**`storedCrc` is identical across all four platforms** for every entry that
exists on both, in every category:

| Category | PC | Wii | CRC match |
| --- | ---: | ---: | ---: |
| levels | 90 | 62 | **62** |
| quickdat | 72 | 72 | **72** |
| characte | 268 | 267 | **267** |
| models | 1,797 | 1,758 | **1,758** |
| animatio | 1,518 | 1,518 | **1,518** |
| particle | 650 | 649 | **649** |
| sounds | 1,813 | 1,821 | **1,813** |
| shaders | 2,404 | 2,326 | 2,262 |
| textures | 1,703 | 1,660 | 1,602 |
| samples | 2,084 | 2,102 | 2,083 |
| scripts | 3,584 | 3,560 | **3,560** |
| datasets | 266 | 257 | **257** |
| audiostr | 68 | 68 | **68** |
| fonts / binaries | 2 / 3 | 2 / 3 | **2 / 3** |

Wii holds fewer of some categories (62 levels against 90, 1,758 models against
1,797) and more of others (1,821 sounds, 2,102 samples), and its shaders and
textures have 64 and 58 entries whose CRCs appear nowhere on PC — those are
Wii-only assets. The GameCube agrees with PC on 12 of 13 categories; `textures`
is the exception at 342 of 1,703, because GameCube textures use the console's own
pixel formats and therefore different bytes.

See [`assets.md`](assets.md) for why this matters beyond bookkeeping.

## Entry names differ per platform and per category

Names are not preserved consistently between builds, and the direction reverses by
category. Matching on `storedCrc`, comparing against PC:

| Category | Platform that restores authored case | Example |
| --- | --- | --- |
| sounds | **GameCube** — 943 of 1,813 have uppercase, 456 differ from PC | `scene61harryline5` → `Scene61HarryLine5` |
| models | **Wii** — 146 of 1,758 differ | `a03-animplat-smallwingidle` → `A03-AnimPlat-SmallWingIdle` |
| animatio | **Wii** — 23 of 1,518 differ | `quickclaw` → `Quickclaw` |
| audiostr | **Wii** — 1 of 68 differs | `jungle combat` → `Jungle Combat` |
| characte | **GameCube** | `scene10_giant treetop` → `Scene10_Giant TreeTop` |
| shaders, samples, sounds, scripts | **PC** | PC has `gp_KH_Gyro85` and `91_HARRY_291 alt NORM`; both PS2 and Wii lowercase them |
| — | **PS2 is the worst source** — only 248 of 2,084 sample names survive unchanged | |

So there is no single authoritative name source, and no single rule. A merge has to
be keyed on `storedCrc` and carry a per-category platform preference. The editor
exposes the platform a name came from rather than silently substituting one.

A third naming scheme exists inside `sounds` payloads and is *not* an entry name:
entries also contain a `cine_`-prefixed alternate (`cine_02_harry236a`,
`02_bodyfallCement`). The GameCube extraction in the collection is named from that
inner layer, not from the entry table, which is why its filenames look unrelated to
the other platforms'.

## Prototypes

`_ISO\Prototypes` holds two early builds, `Pitfall Demo` and a June 2003 prototype.
Their archives mostly **do not parse** with the layouts above, and the failures are
informative:

- `Pitfall Demo\DATA\quickdat.arc` and `levels.arc`: an entry's offset+size runs
  past the table offset — the table does not sit where the header says.
- Several `models.arc`, `sounds.arc`, `particle.arc`: an entry's offset precedes the
  previous entry's end, so the table is not in ascending offset order.
- `Pitfall Demo\DATA\movies.arc` is 4 bytes.

These are pre-release builds with a different or damaged table layout. They are
**not** evidence that the retail layout is optional, and the editor does not claim
to read them. Establishing what changed is its own research ticket.

## Code

- `Gizmo86.Core.Archives.ArcByteOrder` — `LittleEndian` / `BigEndian`.
- `Gizmo86.Core.Archives.ArcTablePosition` — `AfterPayloads` / `BeforePayloads`.
- `ArcArchiveReader` takes both, and `ArcArchiveReader.DetectLayout` implements the
  self-identification above so a caller does not have to know the platform.
- `Gizmo86.Core.Indexing.AssetIndexByteOrder` for `index.ind`, with the same
  self-check against the declared total length.

## Open questions

1. **Does the game read `index.ind` at all?** The evidence says no: the PC install
   ships a manifest that disagrees with its own archives by four entries and still
   runs. Settling it needs an in-game check on a disposable copy.
2. **Must a writer update the index?** Now answerable in principle — see
   [`index.md`](index.md#open-questions) — and the answer is that a no-change
   rebuild needs no update, because CRC is platform-invariant and a rebuild carries
   offset and size verbatim.
3. **What is `storedCrc` computed over?** Still **unresolved**. It is now known to
   be an engine-assigned identity used as a cross-archive key, not a checksum of
   the name, the name plus NUL, or the payload.
4. **What are the `_pal` encodes?** Whether they are a different codec or only a
   different region flag is not established.
5. **Which of these fields does the game's loader validate?** Open.

## PS2 ARC folder recheck (2026-11-04)

Scope for the current cross-edition task is ARC containers only. No ISO,
executable, index, or non-ARC data was inspected for this check.

The supplied extracted PS2 US DATA folder at
C:\Users\Nick\Downloads\Sort\PITFALL\02-other-editions\playstation-2\Pitfall - The Lost Expedition (USA)\DATA
contains 16 ARC files. The existing published Gizmo Core reader parsed all 16
read-only, listing 16,326 entries in total. Every table was detected as
little-endian; MOVIES.ARC was correctly detected as the PS2 front-table
exception, while the other 15 put their tables after the payloads.

This confirms ARC container/table reading for this PS2 sample. It does not mean
all entry payloads have a preview decoder. In-app acceptance remains: open the
extracted DATA folder in Files & Assets and confirm ARC entries display in the
browser, including MOVIES.ARC. Payload preview/export should be tracked by
asset format separately.

The first preview blockers are now addressed in source: TXFL decoding recognizes
the PS2 Sony palette-4, palette-8, and RGBA32 format IDs, and model geometry
preview reads flag-0x10 fixed-point positions and UVs. A paired same-model PC/PS2
measurement established signed 16-bit values divided by 4096. The desktop app compiled and an
isolated Windows x64 candidate was packaged. The `nichole_as_harry` PS2 entry now
parses as 96 parts, 5,063 vertices, 4,391 triangles, and four linked base textures
through the same reader used by Gizmo's preview. This is structural validation,
not yet visual acceptance in the app. The reference for the Sony byte layout is
Helco's open-source TexConvert reader; see [txfl.md](txfl.md#playstation-2-formats)
for format IDs, sample payload sizing, and attribution. The extracted PS2 game
files remain read-only.
