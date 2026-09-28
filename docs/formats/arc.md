# ARC archive format

Read-only specification of the `.arc` containers shipped with the PC edition of
*Pitfall: The Lost Expedition*.

**Status:** read side settled and verified. The no-change write path is specified
in [the writer design spec](../superpowers/specs/2026-09-27-arc-writer-design.md),
implemented, and proven by byte-for-byte rebuild parity over the real containers
— that is, a rewrite that copies entries verbatim reproduces every archive exactly.
Changed content is still blocked: nothing here yet establishes that any asset may be
replaced, or that the game plays back a modified archive. Both need the repeatable
in-game check on a disposable copy described at the end of this document, and the
open questions below, before any asset is declared replaceable.

Every field below is marked `confirmed` (reproduced from the real bytes) or
`unresolved` (present, carried verbatim, meaning unknown). Nothing marked
`unresolved` should be validated, recomputed, or trusted by a future writer
without new evidence.

## Provenance

- Source: `D:\Games\Pitfall - TLE\Game\data`, read-only, never modified.
- Reference tool: `PitfallARCTool.dll` (in `_PROGRAMS\PitfallARCTool_v1.0\PitfallARCTool\`
  of the PITFALL collection; a second copy under that tool's `ref\` folder has a
  different hash), SHA-256
  `40BAC6D3CD055E4B08A5890B12277E29983BB998CFAEFE7FFB446EDBF48BF3CE`, consulted
  for hypotheses only and decompiled to test them.
- Loose hash oracle: `C:\Users\Nick\Downloads\Sort\PITFALL\PC`, used to confirm
  that extracted payload bytes equal archive payload bytes.
- Measurements taken 2026-09-26 against 15 real containers.
- No game asset is stored in this repository.

The reference tool is not a reference implementation. Its writer is known broken
and its CRC and offset logic both diverge from the real archives: the CRC the
retail archives store is not the CRC-32 the tool computes for entries it writes
(see below), so its `GetFileIndexByCRC` cannot be relied on against retail
archives. It also stamps entry timestamps from more than one source across its
own code paths, and the tool's timestamp values were not reproduced during this
work. Nothing in the tool should be read as a specification.

Where a constant in this document disagrees with the shipped reader, the reader
is the authority and this document is the bug. The layout figures are stated
here, in the design spec, and in the reader; only the first two are prose. The
third is pinned independently of both by `ArcTableMath` in the test suite, which
rebuilds each archive's geometry from the documented field widths rather than
from reader internals and asserts the table ends exactly at EOF.

The coupling is wider than the three documents, so do not assume you have found
every site: the 4-byte header width is declared here, in the spec, in the reader,
and again in the test helper `ArcBytes`, and `ArcTableMath` hardcodes both `4`
and the `21 + name.Length` record size as bare literals. `ArcBytes` lives in the
test project, a different assembly from the reader, which is exactly why a
one-sided search misses it. If you change a width, change every site and let the
suite fail until you have.

## Layout

```
offset 0        uint32  tableOffset        confirmed, little-endian
offset 4        ...    payload region     confirmed
offset T        uint32  entryCount         confirmed, little-endian
offset T+4      entryCount x record       confirmed
end of file
```

A record is 12 bytes of fields, the name and its NUL terminator, and an 8-byte
timestamp — `21 + name.Length` bytes total.

| Offset in record | Width | Field | Status |
| --- | --- | --- | --- |
| 0 | 4 | `storedCrc` | **unresolved** |
| 4 | 4 | `offset`, absolute in the file | confirmed |
| 8 | 4 | `size`, in bytes | confirmed |
| 12 | n | `name`, ASCII, NUL-terminated, no length prefix | confirmed |
| 12+n | 1 | NUL terminator | confirmed |
| 13+n | 8 | `storedTimestamp` | **unresolved** |

All integers are little-endian. There is no separate directory and no separate
trailing region: the table at `tableOffset` is the only index.

## Payload region and alignment

Payloads begin at offset 4. Offsets are **authoritative** — never derive one by
summing sizes. Eleven of the fifteen containers are byte-tight, but four pad
each payload start to a fixed alignment with zero bytes:

| Archive | Alignment | Padding bytes | Padding regions |
| --- | --- | --- | --- |
| `audiostr.arc` | 2048 | 138,992 | 68 |
| `datasets.arc` | 4096 | 621,895 | 266 |
| `samples.arc` | 4 | 6,249 | 2,083 |
| `sounds.arc` | 64 | 57,966 | 1,813 |

That is 825,102 padding bytes over 4,230 regions, and every one of those bytes
is zero. The other eleven containers have no padding at all: measured as the
gaps between consecutive payloads plus the tail up to `tableOffset`.

Each padded archive pads to its own alignment, and those four values differ
(4, 64, 2048, 4096). The only thing all four share is a multiple of 4. In
particular, `samples.arc` pads only to 4, so its entry offsets take every
multiple-of-4 residue mod 64 (`0, 4, 8, ... 60`) and a writer **must not**
assume that any entry offset is a multiple of 64.

Placement is exactly one rule, with `previousEnd` seeded at 4 for the first
payload:

```
offset(first) = roundUp(4, alignment)
offset(i)     = roundUp(offset(i-1) + size(i-1), alignment)
```

So the first payload starts at 4 when the alignment is 1 or 4, and at the
alignment itself when it is 64, 2048, or 4096 — `sounds.arc` genuinely begins at
64, not 4. A writer that hardcodes "first payload at 4" produces a wrong file
for three of the four padded archives. One alignment value per archive
reproduces all 15 containers exactly.

In all fifteen containers the last payload ends exactly at `tableOffset` and
entries appear in ascending offset order. Table order therefore coincides with
payload order today — but that is a property of these fifteen files, not
something a writer may rely on. The reader rejects any record whose offset is
below the running end of the payload region, so it refuses both descending and
overlapping entries outright. A writer must therefore **emit** records in
ascending offset order; the reader will not reorder or repair them for you.

## Unresolved fields

**`storedCrc` is not a reproducible checksum.** It is not CRC-32 of the name, of
the name plus its NUL, or of the payload, under standard reflected CRC-32. Over
all 16,322 entries: the name matches on 15 (1 in `characte.arc`, 2 in
`models.arc`, 12 in `shaders.arc` — 0.09%); name-plus-NUL matches on 0; the
payload matches on 0. A writer that tests `storedCrc == CRC32(name)` will
therefore find a handful of apparent hits and be misled. Carry the field through
unchanged; do not validate it.

**What it does mean is now settled: it is an engine-assigned asset identity, not
a checksum of anything.** This was `unresolved` until the wider collection was
examined, and the evidence is in
[`assets.md`](assets.md#storedcrc-is-a-global-asset-identity):

- 2,059 of the 2,061 files in the loose `PC\WAV` folder are *named by* the hex
  `storedCrc` of a `samples.arc` entry; the two exceptions are `cdcdcdcd` and
  `ffffffff`, i.e. the two entries carrying placeholder CRCs.
- Models reference textures by it, and 334 CRC values appear in both
  `sounds.arc` and `samples.arc`, so a cue and a sample share an identity.
- It is **identical on all four platforms** — PC, PlayStation 2, GameCube and
  Wii — for every entry that exists on both.

So the field is a foreign key the game uses to link assets across archives and
across builds. A writer carries it verbatim, and a reader can rely on it as an
identity even though it cannot reproduce it.

The 15 name matches are far too many to be chance. A 32-bit CRC would be
expected to collide by chance 16,322 / 2³² ≈ 3.8 × 10⁻⁶ times across that many
entries, so observing 15 is roughly 2²² — about four million — times the
expectation. Nor are they scattered: 12 of the 15 sit in `shaders.arc` on short
authored names (`A28`, `C07`, `HEROIC`, `A31` and eight others), and the
remaining three are `TNT` and `TNT1` in `models.arc` and `HARRYMODEL_ORIGINAL` in
`characte.arc`. That is the expected shape if the field is a hash of *something
else* that shares structure with short names. So the name-CRC hypothesis is
refuted, but the reason is the anomalous count and the clustering, **not** that
the hits are coincidences to be dismissed.

**`storedTimestamp` has no established meaning.** Its high 32 bits are nearly
constant within an archive — one distinct value across `fonts.arc`, four across
`textures.arc`, one to three across the others — so that half behaves like a
build stamp. The low 32 bits are nearly unique per entry. The reference tool
uses `DateTime.Now.ToFileTime()` on the path that adds an entry and a different
value on the path that replaces one. Carry it through unchanged.

## Archive inventory

Fifteen containers, one empty file, and four files that are not archives at all.

| File | Bytes | Entries | Note |
| --- | --- | --- | --- |
| `animatio.arc` | 32,860,890 | 1,518 | |
| `audiostr.arc` | 141,576 | 68 | 2048-byte alignment |
| `binaries.arc` | 58,103 | 3 | |
| `brush.arc` | 12,342 | — | **not an archive**: 64x64 24-bit BMP |
| `characte.arc` | 821,871 | 268 | |
| `datasets.arc` | 508,971,491 | 266 | 4096-byte alignment |
| `damp.arc` | 16,428 | — | **not an archive**: Targa 2.0, 128x128 |
| `fade.arc` | 16,428 | — | **not an archive**: Targa 2.0, 128x128 |
| `fonts.arc` | 18,636 | 2 | `systemfont`, `pitfall_harry` |
| `levels.arc` | 12,783,280 | 90 | |
| `models.arc` | 236,917,119 | 1,797 | |
| `movies.arc` | 0 | 0 | empty archive, not an error |
| `particle.arc` | 252,110 | 650 | |
| `quickdat.arc` | 985,254 | 72 | |
| `samples.arc` | 40,519,391 | 2,084 | 4-byte alignment |
| `scripts.arc` | 1,452,829 | 3,584 | |
| `shaders.arc` | 370,021 | 2,404 | |
| `sounds.arc` | 402,101 | 1,813 | 64-byte alignment |
| `Splash.arc` | 786,486 | — | **not an archive**: 512x512 24-bit BMP |
| `textures.arc` | 39,496,516 | 1,703 | |

Total: 16,322 entries across the fifteen containers, with no duplicate names
*within* any one archive, no path separators, and no non-printable bytes in any
name. Names run 2 to 60 characters. Names do repeat *across* archives — 14,123 of
the 16,322 are distinct case-sensitively, and 13,492 case-insensitively, spread
over 623 groups of names differing only in case (`pusca` and `Pusca` are one such
pair) — so a name is only an identity within its archive. Pick your comparison
rule deliberately: the reader's duplicate check is `StringComparer.Ordinal`, so a
case-only pair is two legal entries here, while a Windows-side lookup collapses
them into one.

## `files.list` is the extractor's manifest, not a game asset

`PC\fonts\files.list` and `PC\textures\files.list` list entry names as CRLF text
but are **not** entries of the corresponding archive. `fonts.arc` holds 2
entries against 3 loose files; `textures.arc` holds 1,703 against 1,704. The
`fonts` manifest is 27 bytes; the `textures` manifest is 35,819 bytes. Each
names exactly its archive's entries, with no name on either side missing from
the other. (`___null` *is* a real `textures.arc` entry at 96 bytes and matches
— it is not the extra file. The same name is also an entry of `particle.arc` at
325 bytes and of `shaders.arc` at 101 bytes.)

So the two sides are not mirrors of each other, and the asymmetry is worth stating
plainly: every archive entry has a loose file, but the reverse does not hold. The
surplus file in each directory is that directory's `files.list` and nothing else.

This resolves an earlier discrepancy: a rebuild that appeared to be two bytes
short was being compared against three payloads when only two game entries ever
existed. There was never a missing NUL terminator to find.

## Entry names and the filesystem

The reader reproduces names byte-for-byte and never trims, folds, or rewrites
them. That is deliberate — normalising here would destroy the property a writer
needs — but it means a name that Win32 cannot store verbatim will not come back
from an extraction unchanged.

**18 of the 16,322 entry names are Windows-collidable**: 16 end in a space and 2
end in a dot, in `models.arc` (1), `samples.arc` (11), `shaders.arc` (5) and
`textures.arc` (1). Win32 strips trailing spaces and dots from the final path
component, so `textures.arc` stores `p_plant_mushroom_02 ` while the extracted
file on disk is `p_plant_mushroom_02`. The trim is silent.

It is not always merely cosmetic. In `shaders.arc`, four of the five
trailing-space entries trim onto the name of a *different* entry in the same
archive, and each of those two payloads differs by exactly one byte (114 against
113, 112 against 111, 118 against 117, 114 against 113). An extraction that
lets the trim stand therefore collides two entries onto one file, and the
collision surfaces on size instead of passing unnoticed — but only because those
sizes happen to differ. The fifth, `p_plant_mushroom_02 `, trims onto a name that
is not an entry of `shaders.arc` at all; the same name is a `textures.arc`
entry.

**Reserved device names are clear today.** All 16,322 names are free of the 22
Win32 reserved device names and of `* ? " < > |`, and no name is `.` or `..`. A
writer should still check, because a reserved name resolves to a device rather
than failing loudly. Note the test suite's rule here is deliberately stricter
than Win32: it rejects the stem before the first dot, so `NUL.txt` is rejected
even though Windows would create that as an ordinary file. Over-rejecting costs
nothing when every real name is already clear; under-rejecting hands a writer a
name that silently behaves as a device.

## Platform variants

Everything above describes the PC edition, and the retail disc ships one exception
to it: `movies.arc` is a **0-byte file**, which the reader treats as an empty
archive rather than an error. That is correct for this data, and the other
fifteen containers account for all 16,322 entries.

The wider collection holds PlayStation 2, GameCube and Wii copies of the same
game, and they differ in ways the reader now handles. **They are documented
separately in [`platforms.md`](platforms.md)** — the load-bearing points are:

- The GameCube and Wii entry tables are **big-endian** while their leading
  `tableOffset` dword stayed little-endian, so those files are mixed-endian.
- The PlayStation 2 ships one archive, `movies.arc`, with the entry table
  **before** the payloads instead of after.
- Entry names differ per platform *and* per category, sometimes by case and
  sometimes not, so there is no single authoritative naming source.

`ArcArchiveReader` identifies which of the four real layouts a file uses rather
than being told a platform, and records the answer on `ArcArchive.ByteOrder` and
`ArcArchive.TablePosition`.

## `index.ind`

**Resolved; see [the `index.ind` specification](index.md).** It is not an ARC
container. It is a parallel manifest of all sixteen archives: for every entry it
records the CRC32 that archive stores, plus that entry's offset and size, in
archive order, and it holds no names. All 16,322 entries across the fifteen
non-empty containers match this file exactly on all three fields.

Two facts here bear on the questions below. First, the `storedCrc` this file
records is the **same value the archive table stores** — it copies the field
rather than hashing anything — so the index inherits the ARC CRC's unresolved
meaning instead of settling it. Second, the file lists four `Movies` entries
that `movies.arc`, a 0-byte file, does not carry, which is weak evidence that the
game does not enforce the index at load time.

Whether a writer must update it remains open, and is no longer blocked on
understanding the format.

## How these claims were verified

- The layout was accepted only because all 15 real containers parse to a table
  ending exactly at EOF, and entry counts match independently measured values.
- Payload bytes were confirmed by streaming every entry of `fonts.arc` (2) and
  `textures.arc` (1,703) and comparing SHA-256 against the loose tree. All
  matched.
- The `unresolved` verdicts are not all the same kind of negative. The CRC
  candidates were implemented and rejected against all 16,322 entries on
  re-check — with the caveat that the surviving 15 name matches are anomalous
  rather than clean, as above. The timestamp field has no candidate that
  explains it at all, which is the stronger of the two results.
- Padding and alignment were measured per archive by ordering entries by offset
  and summing the gaps, then confirming each gap is all zero bytes.
- The four non-archives were identified from their own headers, not their
  extensions: two BMPs (`BM`, 24-bit, uncompressed) and two Targa 2.0 files
  (image type 3, uncompressed, 8-bit, 128x128, with the `TRUEVISION-XFILE`
  footer).

## Open questions for the writer

1. ~~Must a rebuild reproduce the per-archive alignment padding?~~ **Resolved for
   no-change rebuilds: yes, and it is a single rule.** Each payload starts at
   `roundUp(previousEnd, alignment)`, with `previousEnd` seeded at 4, and the
   table follows the last payload unpadded. A single alignment value per archive
   reproduces all 15 containers exactly. The alignment is a writer *input* and
   must not be inferred: 11 archives are mutually indistinguishable, so inference
   would guess. See
   [the writer design](../superpowers/specs/2026-09-27-arc-writer-design.md).
   Whether the game *requires* this padding for changed content is still untested,
   and is the first thing a later content-authoring ticket must check in game.
2. What may a writer put in `storedCrc` and `storedTimestamp` — copy the
   original values, or recompute? `storedCrc` matches a CRC over the entry name
   for 15 of 16,322 entries, which is a strong signal but not yet a
   specification. A no-change rebuild carries both verbatim; anything else is
   blocked on this.
3. Must `index.ind` change when an archive's size or contents change? **The
   format is now known** — see [the `index.ind` specification](index.md) — so
   this is a measurement rather than a research task: it needs an in-game check
   on a disposable copy. It stays blocked behind question 2, because a changed
   entry has to be given a `storedCrc` value first and the index would then need
   the same one. Note that the index copies the archive's CRC rather than
   computing one, and that it already disagrees with `movies.arc` about four
   entries, so it is not self-evidently enforced.
4. Which of these fields, if any, does the game's loader actually check?
5. How should a writer handle the 18 names a filesystem cannot store verbatim:
   preserve them as the archive has them, and reconcile against a lossy
   extraction, rather than round-tripping through the extracted name?

Each needs a repeatable in-game check on a disposable copy before any asset is
declared replaceable.
