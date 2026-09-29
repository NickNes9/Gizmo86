# `index.ind` asset manifest

Read-only specification of `index.ind`, the game's asset manifest in the `data`
directory of the PC edition of *Pitfall: The Lost Expedition*.

**Status:** read side settled and verified. The whole file is parsed, and every one
of its 16,326 entries is checked against the archive entry table it describes. A
writer is **not** specified yet, but the load-time question now has an empirical
answer (see [the probe below](#the-probe-verified-this-on-a-disposable-copy)): a
same-size, same-offset replacement needs no `index.ind` update, and any change
that moves or resizes an entry does.

Byte order is **not** the same on every platform: the GameCube and Wii files are
big-endian throughout, the PC and PlayStation 2 files little-endian. See
[`platforms.md`](platforms.md).

Every field below is marked `confirmed` (reproduced from the real bytes) or
`unresolved` (present, carried verbatim, meaning unknown).

## Provenance

- Source: `D:\Games\Pitfall - TLE\Game\data\index.ind`, read-only, never modified.
- 196,280 bytes, 16 categories, 16,326 entries.
- Measurements taken 2026-09-28 by reading the file directly and comparing every
  entry against the corresponding `ArcArchiveReader` output.
- No game asset is stored in this repository.

## What the file is

A **parallel manifest of every archive in the game**. For each of sixteen
categories it records, for every entry of the matching archive, the CRC32 that
archive stores, and that entry's offset and size. It holds no names.

That makes it a redundancy check rather than a lookup table: the archive's own
entry table already says the same things, and `index.ind` says them a second
time in a separate file. Its value is that a disagreement between the two
localises a damaged or edited entry, and the comparison needs neither a payload
hash nor a name.

It also means the correspondence is **positional**. Entry *N* of a category is
entry *N* of the archive that category names, and that is the only link the two
files express. A comparison that matched entries by value would report a
reordered archive as intact while its offsets pointed at the wrong payloads, so
`AssetIndexParity` compares strictly by position and treats a reordering as a
difference in every field.

An earlier reading of this file — that sections were 12-byte records and that the
values were name hashes — was wrong, and wrong in a way that produced confident
nonsense rather than an error. See [the red herring](#the-red-herring) below.

## Layout

```
offset 0                    uint32  pairTableDwords    confirmed = 2 * categoryCount
offset 4                    uint32  nameOffset    }   confirmed, one pair per category,
offset 8                    uint32  sectionOffset}   in pair-table order
offset 4 + 4*pairCount      uint32  declaredLength     confirmed == file length
... then, per category, laid out in pair-table order:
                            char[]  name                confirmed, ASCII, NUL-terminated,
                                                            padded up to a 4-byte boundary
                            uint32  entryCount          confirmed
                            uint32  storedCrc[count]    confirmed, in archive entry order
                            uint32  offset[count]       confirmed, interleaved with
                            uint32  size[count]         confirmed, the size above
end of file                                            declaredLength
```

All integers are little-endian. A category's section occupies
`4 + 12 * entryCount` bytes: four for the count, then four per CRC, then eight per
offset/size pair.

The shipped file declares `pairTableDwords = 32`, giving sixteen categories, a
136-byte header, and a first name block at offset 136.

### The two entry blocks are separate

The CRCs occupy one contiguous run of `entryCount` words and the offset/size
pairs another. This is the single most important thing to get right, because
reading the section as an interleaved array of 12-byte triples consumes the same
number of bytes and is *almost* right: it produces correct results whenever
`entryCount` is a multiple of three, and shuffled nonsense otherwise.

`fonts.arc` shows the real shape. Its two entries are `systemfont` at offset 4,
size 10000, CRC `0x5BD8A6CC`, and `pitfall_harry` at offset 10004, size 8563,
CRC `0x87764092`, and the whole 24-byte section reads:

```
5BD8A6CC  87764092   <- the two stored CRCs, in archive order
00000004  00002710   <- offset, size   of entry 0
00002714  00002173   <- offset, size   of entry 1
```

## The red herring

The twelve bytes per entry invite a triple read, and for the larger categories
the first few triples look **ascending** — in `textures.arc` the first eight
records run `004371B2, 00496223, 007EF2BA` and keep climbing. That is what
suggested the values were sorted offsets, and a sorted table would have implied
the game binary-searches it.

The tell is arithmetic. Reading `textures.arc`'s 1,703 records as three columns
put exactly 568 archive CRCs in column 0, 568 in column 1 and 567 in column 2 —
**568 + 568 + 567 = 1,703**, every entry, spread evenly across three columns.
That is the signature of a flat array being read in the wrong stride, not of three
kinds of field. The `Fonts` section is the clearest case: its first two dwords are
`5BD8A6CC` and `87764092`, which are precisely the stored CRCs of the two
`fonts.arc` entries.

`4 + 12 * entryCount` per section is the only geometry that fits all sixteen.

## Sections tile the file

In the shipped file each category's name block and section are written back to
back, so one section ends exactly where the next name begins, and the last
section ends exactly at `declaredLength` (196,280 = the file length). Every one of
the sixteen boundaries checks out, which is why the file is self-describing.

**This is a property of this build, not a requirement the format states.** The
pair table stores both offsets independently, so `AssetIndexReader` reads each
section from wherever the table points and does not require the sections to
tile. A reader that walked from one section to the next would give the right
answers for the shipped file and the wrong ones for any other arrangement, which
is the failure `ReadsSectionsWhereverThePairTablePointsRatherThanWhereTheyWouldFall`
exists to catch. The tiling is pinned by
`SectionsTileTheFileWithNoGapAndNoOverlap` as an observation, and is not enforced
by the parser.

## Category to archive mapping

The index names a category; the game truncates archive names to eight characters.
A category therefore **cannot** be turned into a file name by rule — `Animations`
is `animatio.arc`, while `Fonts` keeps all five letters. The pairing is recorded
explicitly in `KnownArchiveForCategory` in the CLI and in the live test, and
`index verify` reports any category missing from that table as `UNMAPPED` rather
than skipping it, so a category added to a future index appears as unchecked
instead of quietly going unverified.

| Category | Archive | Entries |
| --- | --- | --- |
| `Levels` | `levels.arc` | 90 |
| `QuickDatas` | `quickdat.arc` | 72 |
| `Characters` | `characte.arc` | 268 |
| `Models` | `models.arc` | 1,797 |
| `Animations` | `animatio.arc` | 1,518 |
| `Fonts` | `fonts.arc` | 2 |
| `Movies` | `movies.arc` | 4 |
| `ParticleTypes` | `particle.arc` | 650 |
| `Shaders` | `shaders.arc` | 2,404 |
| `Textures` | `textures.arc` | 1,703 |
| `Sounds` | `sounds.arc` | 1,813 |
| `Binaries` | `binaries.arc` | 3 |
| `Samples` | `samples.arc` | 2,084 |
| `AudioStreams` | `audiostr.arc` | 68 |
| `Scripts` | `scripts.arc` | 3,584 |
| `Datasets` | `datasets.arc` | 266 |

## The Movies discrepancy is real

The index lists four `Movies` entries and `movies.arc` is a **0-byte file**. So
`gizmo86 index verify` reports one mismatch against a pristine install and exits
1, and that is the correct answer rather than a bug: the manifest and the
install genuinely disagree about Movies. The other fifteen categories account for
16,322 entries and all 16,322 match exactly on CRC, offset and size.

Both the live test and the CLI state this rather than hiding it, and the live
test asserts Movies is the *only* such category, so a future install that ships
the movies, or drops them from the index, is reported as what it is instead of
arriving as a new unexplained mismatch.

The four are `start_screen`, `attract`, `eor_logo` and `atvi_logo`, and they are
the same assets on every platform that ships them:

| CRC | Name | PS2 size | Wii size |
| --- | --- | ---: | ---: |
| `4F0C862C` | `start_screen` | 20,152,324 | 29,132,000 |
| `82922BAC` | `attract` | 41,631,748 | 79,400,480 |
| `BE464F2D` | `eor_logo` | 14,352,388 | 9,830,752 |
| `DFC2895E` | `atvi_logo` | 3,883,012 | 2,634,976 |

The Wii adds four regional encodes of the same four, suffixed `_pal`. The PC
retail disc 1 does not carry the cutscenes at all; disc 2 does.

**The PlayStation 2 and GameCube installs are fully self-consistent.** The PS2
index matches the PS2 archives on CRC, offset *and* size for all sixteen
categories including all four movies — 100%. The GameCube index matches the
GameCube archives 16,323 of 16,323 — 100%. Only the PC install ships a manifest
that disagrees with its own archives, and only by those four entries.

Two things follow, and both matter more than the mismatch itself:

- The index is generated **per platform**, from that platform's full archive set.
  The PC one describes a set the disc-1 install does not fully ship.
- **The game does not enforce the index at load time.** An install whose manifest
  disagrees with its own archives by four entries boots and plays, which is the
  strongest available evidence short of an in-game test.

## What differs between the two indexes

The PC and PS2 `index.ind` files are both 196,280 bytes and hold the same sixteen
categories and 16,326 entries, but they are not the same file. Compared entry by
entry in table order:

| | CRC | offset | size |
| --- | --- | --- | --- |
| Characters, Animations, Fonts, ParticleTypes, Shaders, Sounds, Binaries | **100%** | **100%** | **100%** |
| Levels, QuickDatas, Models, Movies, Textures, Samples, AudioStreams, Scripts, Datasets | **100%** | mostly 0 | mostly 0 |

**Every CRC matches in every category — 16,326 of 16,326.** The two files differ
only in offset and size, and only in the nine categories whose payloads were
re-encoded per platform. The 32,486 differing bytes fall entirely inside those
nine sections. `storedCrc` is platform-invariant; placement is not.

## Must a writer update the index?

Now answerable in principle, from that evidence rather than by experiment:

**A no-change rebuild needs no update.** `storedCrc` is identical across four
platforms for every shared entry, so carrying it forward reproduces the index
exactly, and a rebuild that preserves offset and size verbatim touches neither of
the fields that differ. This is a testable claim, not yet a tested one — it still
needs a rebuild of `textures.arc` and a byte comparison against the original
`index.ind`.

Only a change that **moves or resizes** an entry requires an update, and only that
change does. And because `storedCrc` is an identity rather than a checksum
(see [`assets.md`](assets.md#storedcrc-is-a-global-asset-identity)), a writer
changing payload bytes has nothing to recompute: the field is carried, not
derived.

## The probe verified this on a disposable copy

A spike harness rebuilt the tiny `fonts.arc` in several ways and launched the
game against each, screenshotting boot/menu behaviour. The harness and screenshots
live in `C:\Users\Nick\AppData\Local\Temp\opencode\probe\` (uncommitted; the game
copy used stays pristine). Probes:

- **baseline** — untouched install: boots to the menu.
- **samesize** — `fonts.arc` rebuilt with `systemfont` payload bytes altered but
  the **same size**, `index.ind` untouched: boots like baseline.
- **grow** — `fonts.arc` rebuilt with `systemfont` grown by 8 bytes,
  `index.ind` untouched: boot/menu observably different from baseline.
- **stalesize** — install untouched except one `Fonts` size record in
  `index.ind` patched to a wrong value (the archives agree with each other, the
  index does not): boot/menu observably different from baseline.
- **noindex** — `index.ind` removed: boot/menu observably different.

Two things follow:

- **The game reads `index.ind` at load time.** A manifest that disagrees with its
  own archives changes boot behaviour even when the archives are intact
  (`stalesize`) — the strongest evidence so far that the earlier "not enforced at
  load time" reading, which came only from the tolerated Movies mismatch, needs
  qualifying. The Movies case still boots, so disagreement is tolerated *within
  limits*, but an entry whose size or offset is wrong is observable. Any content
  change that moves or resizes an entry must therefore carry the `index.ind`
  rewrite alongside the archive rebuild.
- **The same-size rule holds empirically.** A same-size rebuild with the index
  untouched behaves like baseline, so a same-size, same-offset replacement needs
  no index write at all.

## What the CRC field is, and is not

`storedCrc` here is the **same value the archive stores**, not a hash of anything
computed from the entry. `fonts.arc` entry 0 records `0x5BD8A6CC` in its own
table and `5BD8A6CC` in the index. That is a new fact since
[the ARC specification](arc.md) marked the field `unresolved`, and it is worth
stating precisely: the index **copies** the archive's field, so it inherits
whatever that field means rather than settling it.

What the wider collection then settled is what that field *is for*. It is an
engine-assigned **asset identity**, not a checksum:

- **2,059 of 2,061** files in the loose `PC\WAV` folder are *named by* the hex
  `storedCrc` of a `samples.arc` entry.
- Models reference textures by it, and 334 CRC values appear in both
  `sounds.arc` and `samples.arc`.
- It is **identical on all four platforms** for every entry that exists on both.

The full evidence is in [`assets.md`](assets.md#storedcrc-is-a-global-asset-identity).
What is still unknown is the derivation: nothing matches the name, the name plus
NUL, or the payload, and it is probably unrecoverable. It does not need to be —
carrying it verbatim is what a writer does either way.

The two files agreeing is still useful — it is a consistency check between two
independent writes of the same value — but it is not a payload checksum. Neither
`index verify` nor this file can detect a payload whose bytes were altered, only
one whose *table* was.

## How these claims were verified

- The layout was accepted only because all fifteen non-empty archives parse
  through `ArcArchiveReader` and then match `index.ind` **entry for entry** on
  stored CRC, offset and size: 16,322 comparisons, zero differences.
- Every category's entry count equals its archive's entry count, except Movies
  (4 against 0), which is explained by the empty file.
- The section geometry `4 + 12 * entryCount` was checked against the next
  category's name offset for all sixteen categories, and against
  `declaredLength` for the last.
- The two-block entry layout was confirmed independently on `fonts.arc`, whose
  whole 24-byte section is small enough to read against known values.

## Code

- `Gizmo86.Core.Indexing.AssetIndexReader` — parses the file. Rejects a file
  shorter than the 8-byte minimum, an odd `pairTableDwords`, a pair table that
  does not fit, a `declaredLength` that disagrees with the file, a name or
  section offset outside the file, a section overlapping its own name, a
  duplicate category name, an unterminated or over-long name, a non-ASCII or
  control byte in a name, and any entry count the file cannot hold. All the
  offset arithmetic is `long`, because a `uint` count of `0x10000001` wraps
  `count * 12` to a small value and would otherwise pass the bounds check.
- `Gizmo86.Core.Indexing.AssetIndexByteOrder` — `LittleEndian` / `BigEndian`. The
  reader detects it from the declared total length, which is a fact the file states
  about itself rather than a guess, and an explicit constructor takes it for bulk
  sweeps.
- `Gizmo86.Core.Indexing.AssetIndexParity` — positional comparison, returning
  per-field differences and treating a count difference as a difference.
- `gizmo86 index list <index.ind>` — dumps the manifest.
- `gizmo86 index verify <index.ind> --against <data-dir>` — compares the manifest
  against the archives. Exits 1 on any mismatch, unreadable archive, or unmapped
  category, and refuses to report success when it checked nothing. Verified
  against all four platforms: PS2 and GameCube report 100%, PC reports the single
  Movies discrepancy.

## Open questions

1. **Must a writer update `index.ind` when an archive's contents change?**
   **Answered: only a change that moves or resizes an entry.** A no-change or a
   same-size rebuild needs no update, because `storedCrc` is platform-invariant
   and a rebuild carries offset and size verbatim. The [disposable-copy
   probe](#the-probe-verified-this-on-a-disposable-copy) verified this against
   actual game loads: a same-size rebuild with the index untouched boots like
   baseline, and a size-changing rebuild or a stale size record observably
   changes boot/menu. A writer for a resize updates that entry's size record and
   every downstream offset record in its category.
2. **Does the game read `index.ind` at all, and does it enforce it?** **Yes, it
   is read at load time.** The probe shows that a wrong size record
   (`stalesize`) or a missing file (`noindex`) observably changes boot/menu. The
   shipped Movies mismatch is tolerated — four entries the disc-1 install does
   not carry — which is how an install with a disagreeing manifest still boots,
   so enforcement is bounded rather than total. What exactly the game validates
   against the manifest is question 4.
3. **What is `storedCrc` computed over, and is it reproducible?** It is an
   engine-assigned identity used as a cross-archive and cross-platform key, not a
   checksum of the name, the name plus NUL, or the payload. The derivation is
   still unknown and probably unrecoverable; it does not need to be, because a
   writer carries it verbatim. See [`assets.md`](assets.md).
4. **Which of these fields, if any, does the game validate?** Open.

Each needs a repeatable in-game check on a disposable copy before any asset is
declared replaceable.
