# ARC archive format

Read-only specification of the `.arc` containers shipped with the PC edition of
*Pitfall: The Lost Expedition*.

**Status:** read side settled and verified. The no-change write path is specified
in [the writer design spec](../superpowers/specs/2026-09-27-arc-writer-design.md),
implemented, and proven by byte-for-byte rebuild parity over the real containers
— that is, a rewrite that copies entries verbatim reproduces every archive exactly.
**Reading the game's archives is now proven to be lossless end to end**: `gizmo86 verify`
re-reads the install and a whole-game export independently and compares SHA-256 on
all 16,326 files — the 16,322 entries of the sixteen archives plus the four files the game
keeps behind `.arc` names. See [`verify`: preservation as a checked
fact](#verify-preservation-as-a-checked-fact). **That guarantee is scoped to those files and does
not cover the rest of `Game\data`**, which also holds 2,137 files — 2,061 `.geb` under `Geb\`,
68 `.dee` under `Dee\`, 6 `.smo` under `smo\`, plus `index.ind` and an `.ico`, 338 MB in all. None
of those is exported or verified, because the walk covers top-level `.arc` files only. They are
model and audio streams in containers this repository does not read, and bringing them inside the
guarantee is open work rather than a claim. Changed content is still blocked:
nothing here yet establishes that any asset may be replaced, or that the game
plays back a modified archive. Both need the repeatable in-game check on a
disposable copy described at the end of this document, and the open questions
below, before any asset is declared replaceable.

Every field below is marked `confirmed` (reproduced from the real bytes) or
`unresolved` (present, carried verbatim, meaning unknown). Nothing marked
`unresolved` should be validated, recomputed, or trusted by a future writer
without new evidence.

## Provenance

- Source: `<local-path> - TLE\Game\data`, read-only, never modified.
- Reference tool: `PitfallARCTool.dll` (in `_PROGRAMS\PitfallARCTool_v1.0\PitfallARCTool\`
  of the PITFALL collection; a second copy under that tool's `ref\` folder has a
  different hash), SHA-256
  `40BAC6D3CD055E4B08A5890B12277E29983BB998CFAEFE7FFB446EDBF48BF3CE`, consulted
  for hypotheses only and decompiled to test them.
- Loose hash oracle: `<local-path>`, used to confirm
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
| 13+n | 8 | `storedTimestamp` | **resolved — a Windows FILETIME; see [below](#storedtimestamp-is-a-filetime-and-it-dates-the-2003-12-18-build)** |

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

## Unresolved: `storedCrc`'s derivation

`storedTimestamp` used to sit under this heading. It is **resolved** — it is a
Windows FILETIME dating the 2003-12-18 build — and now has its own section below.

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

## `storedTimestamp` is a FILETIME, and it dates the 2003-12-18 build

**Measured 2026-10-05** across all 16,322 entries of the fifteen containers, read-only.

The field was previously `unresolved`. It is a **Windows FILETIME**: 100-nanosecond
intervals since 1601-01-01 UTC, stored little-endian. Every value in the game falls
inside a **single 2 h 15 min window on 2003-12-18, 17:08:03 → 19:23:06 UTC** — the
whole asset set of a game announced in 2004 and released that October.

| Container | Entries | Earliest | Latest | Span |
| --- | ---: | --- | --- | ---: |
| `quickdat.arc` | 72 | 17:08:03 | 18:28:39 | 4,836.8 s |
| `characte.arc` | 268 | 17:08:13 | 18:28:50 | 4,836.9 s |
| `models.arc` | 1,797 | 17:08:38 | 18:36:48 | 5,289.9 s |
| `textures.arc` | 1,703 | 18:24:38 | 18:54:01 | 1,763.3 s |
| `shaders.arc` | 2,404 | 18:24:38 | 18:51:46 | 1,628.0 s |
| `levels.arc` | 90 | 18:25:10 | 18:28:37 | 206.9 s |
| `animatio.arc` | 1,518 | 18:36:49 | 18:49:10 | 741.3 s |
| `fonts.arc` | 2 | 18:49:20 | 18:49:45 | 24.7 s |
| `particle.arc` | 650 | 18:49:51 | 18:50:08 | 16.7 s |
| `sounds.arc` | 1,813 | 18:54:01 | 18:55:00 | 58.6 s |
| `samples.arc` | 2,084 | 18:55:00 | 18:56:02 | 62.0 s |
| `binaries.arc` | 3 | 18:55:00 | 18:55:00 | 0.1 s |
| `audiostr.arc` | 68 | 18:59:34 | 18:59:35 | 1.6 s |
| `scripts.arc` | 3,584 | 19:06:11 | 19:20:44 | 873.2 s |
| `datasets.arc` | 266 | 19:21:03 | 19:23:06 | 122.8 s |

Three things follow that were not previously known.

**1. The boundaries chain, so this is a build pipeline in order.** `textures.arc`
ends at 18:54:01.5468752 and `sounds.arc` begins at 18:54:01.6718756 — 0.125 s later.
`sounds` ends 18:55:00.3124992; `samples` begins 18:55:00.5468752. `scripts` ends
19:20:44.73; `datasets` begins 19:21:03.29. Assets, then scripts, then datasets. A
writer does not need this, but it is the strongest available evidence that the field
records a real authoring event rather than a synthetic constant.

**2. The timestamp is quantised to 1/128 s, with 318 first-write exceptions.**
16,004 of 16,322 values are exact multiples of **78,125** ticks = 7.8125 ms. The
remaining **318** — 242 in `characte.arc`, 62 in `quickdat.arc`, 14 in `models.arc`
— all fall in the first 23 seconds of the build and carry full 100 ns precision.
That is a clock that had not yet settled onto its grid, i.e. the earliest writes.
A writer must not assume the field's low bits are ever zero.

**3. Timestamps are not a key and not an ordering.** Only 16,191 of 16,322 are
distinct — `audiostr` 65/68, `datasets` 263/266, `particle` 595/650, `samples`
2046/2084, `shaders` 2376/2404, `sounds` 1812/1813 — and the sequence is **not
ascending within any container except `fonts.arc`**. Table order coincides with
payload order, not with write order.

This supersedes the earlier note that the field "has no established meaning", which
observed the right shape — high 32 bits nearly constant per archive, low bits nearly
unique — but stopped at the shape. The reference tool writes
`DateTime.Now.ToFileTime()`, and the retail bytes agree with that reading.

**For a writer: carry the field through unchanged.** Copying it verbatim reproduces
every container, which is what the byte-exact rebuild parity already proves. Nothing
here says to recompute it, and the original authoring time is not recoverable once an
asset is replaced.

## `storedCrc` is not a reproducible checksum

Re-tested 2026-10-05 on both `fonts.arc` entries, after a CRC-32 bug in an earlier
probe of mine was fixed. No match on any axis:

| Entry | `storedCrc` | CRC-32(name) | CRC-32(name+NUL) | CRC-32(payload) |
| --- | --- | --- | --- | --- |
| `systemfont` | `0x5BD8A6CC` | `0x5047BBF3` | `0xF6E60B90` | `0x0CEAF4D1` |
| `pitfall_harry` | `0x87764092` | `0xA6964741` | `0xD37F08CC` | `0x3683A9CD` |

The original note, retained because it still holds: the field's high 32 bits are
nearly constant within an archive, the low 32 bits are nearly unique per entry, and
the reference tool stamps it from more than one code path. Carry it; do not validate
it.

## Payload preambles are category-specific

**Measured 2026-10-05.** Checked, per container, whether a payload begins with a copy
of its own ARC entry name. It does for five containers and not for the other ten, and
the exceptions are as informative as the hits.

| Container | Payload starts with its own entry name | Shape at the payload head |
| --- | --- | --- |
| `animatio.arc` | **yes**, 250/250 | name, then data |
| `characte.arc` | **yes**, 250/250 | name, then data |
| `particle.arc` | **yes**, 250/250 | name, then data |
| `shaders.arc` | **yes**, 250/250 | name, then data |
| `fonts.arc` | **yes**, 2/2 | name, NUL-padded to 4, then a small descriptor |
| `textures.arc` | **with a `TXFL` header first** | `TXFL` + name, e.g. `a_ls_figleaf2` → `TXFLa_ls_figl` |
| `models.arc` | 8 bytes then the name, **recapitalised** | `a03-animplat-smallwingidle` → 8 bytes + `A03-AnimPlat-S` |
| `sounds.arc` | 6 zero bytes then the lowercase name twice | Fully verified across1813 cues; see pc-audio-links.md |
| `audiostr`, `samples`, `scripts`, `levels`, `quickdat`, `datasets`, `binaries` | **no** | unrelated bytes |

Three consequences worth having:

- **`TXFL`'s name field duplicates the ARC entry name**, at the payload head rather
  than in a side table. That is a cheap independent check on
  [`txfl.md`](txfl.md)'s name field, and a mismatch between the two names would be a
  corruption signal neither file currently looks for.
- **Sound cue preamble correction:** sounds.arc starts with6zero bytes, then two lowercase name echoes; its linked sample schema is documented in pc-audio-links.md. Model layout is independently described in MODEL-SURFACES.md; the older shared8-byte inference is not authoritative.
  Any name-keyed model lookup must not assume the two spellings match.
- **`binaries.arc`'s three entries are console memory-card icons**, which is the
  whole content of that container: `memory card icon_ps2.ICN` (43,624 B) and
  `xbox_memcard_icon_small.xbx` (4,096 B) / `xbox_memcard_icon.xbx` (10,240 B), the
  latter two carrying the magic `XPR0`. A PC install ships PlayStation 2 and Xbox
  save icons, which is further evidence for the cross-platform archive set recorded
  in [`index.md`](index.md) § "What differs between the two indexes". Gizmo now classifies,
  previews, and converts the ICN mesh and XPR0 textures; format limits and source credits are in
  [`console-save-icons.md`](console-save-icons.md).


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
| `damp.arc` | 16,428 | — | **not an archive**: 8-bit greyscale in a Targa 2.0 container, 128x128 |
| `fade.arc` | 16,428 | — | **not an archive**: 8-bit greyscale in a Targa 2.0 container, 128x128 |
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

**The exporter renames rather than letting the trim stand.** `gizmo86 export`
compares candidate names through a fold — `TrimEnd(' ', '.')` then
`ToUpperInvariant()` — scoped to one category directory at a time, and suffixes
from `_2`. It never observes the filesystem, so it never claims how a filesystem
resolves a name: the archive's own name is what gets written, and only a genuine
collision is suffixed. Nothing is merged and nothing is lost. Over a real
`--category Shaders` export that fold fired four times, and 2,404 entries produced
2,404 files. The four pairs, by stored name, with the name the *second* of the
pair in table order was given:

| Stored name, first in table order | Stored name, collides with it | Written as |
| --- | --- | --- |
| `jungle_rt_dirt_path ` | `jungle_rt_dirt_path` | `jungle_rt_dirt_path_2` |
| `b_kg_dirt overlay ` | `b_kg_dirt overlay` | `b_kg_dirt overlay_2` |
| `jungle_rt_dirt_path_end` | `jungle_rt_dirt_path_end ` | `jungle_rt_dirt_path_end _2` |
| `a_kg_palmtr_topbark ` | `a_kg_palmtr_topbark` | `a_kg_palmtr_topbark_2` |

Note where the space lands in that third row: the suffix is appended to the whole
stored name, so a collision on a *trailing* space produces a space in the
**middle** of the target. A consumer matching on file names has to expect that.
Five of the 2,404 files on disk were not verbatim entry names — those four, plus
`p_plant_mushroom_02`, whose stored name ends in a space that Win32 stripped on
create.

**The manifest keeps the stored name, and it still resolves — literally.** The
manifest's `relativePath` is built from the name as stored, so a whole-game
export leaves 15 of its 16,322 paths ending in a space: one in `Models`, nine in
`Samples`, four in `Shaders` (`jungle_rt_dirt_path `, `b_kg_dirt overlay `,
`a_kg_palmtr_topbark ` and `p_plant_mushroom_02 `), and one in `Textures`
(`Textures/p_plant_mushroom_02 `). The sixteenth trailing-space entry,
`Shaders/jungle_rt_dirt_path_end `, is the one whose `relativePath` does *not* end
in a space, because the fold moved its space into the middle as above.

**All 15 resolve, and a consumer must not normalise them.** Verified on Windows:
`File.Exists` on the literal `relativePath` is true for every one, and the SHA-256
read *through* the literal path matches the manifest's own `sha256` for every
one. Win32 strips a trailing space on create and again on open, so the literal
path lands on the stripped file there; on a filesystem that keeps the name
verbatim (Linux, macOS) the file is created with the space and the same literal
path lands there instead. A `relativePath` is therefore literally resolvable on
every target platform, and trimming or normalising one is a bug, not a
cleanup.

**One trailing-space name ships in two archives with no partner.**
`p_plant_mushroom_02 ` is a `shaders.arc` entry (114 B) *and* a `textures.arc`
entry (32,813 B). Nothing folds onto it in either archive, so it is written
unsuffixed in both. The trailing space is part of the *stem*, not of the
extension the exporter appends, so the `textures.arc` entry's decoded artifact is
`p_plant_mushroom_02 .png` — space, then `.png`.

**The fold's case half is unused on shipped data, and its dot half does not
collide.** Measured over all 16,322 names: zero within-category pairs differ only
by case, so the `ToUpperInvariant` half fires on nothing this game ships. It is
defence for the other platforms, not a fix for a real collision. The 2
trailing-*dot* names are both `samples.arc` and both 12,521 B
(`a53_Harry_Falls_wArtifact.` and `cine_a53_Harry_Falls_wArtifact.`), and they do
*not* collide with each other because their stems differ. Trailing spaces are the
only one of the fold's three dimensions that this data actually exercises, so do
not read the other two as covered by a measurement.

**The fold does not trim a *leading* space, and nine names have one.**
`samples.arc` carries nine names that begin with a space: ` 20_6_STCLAIR_04`,
` 20_6_STCLAIR_05`, ` 20_6_STCLAIR_06`, ` 20_6_STCLAIR_07`, ` 20_6_STCLAIR_09`,
` 20_6_STCLAIR_09 alt`, ` 20_6_STCLAIR_10`, ` 20_6_STCLAIR_10 alt2` and
` 20_6_STCLAIR_11` (there is no `_08`). None of them has a space-less sibling, so
the gap is not exercised by this data, and Win32 preserves a leading space, so
exporting them is safe. Two names differing *only* in a leading space would
**not** be folded, though — `TrimEnd` trims the tail only. Treat that as a known,
deliberate limit, not as evidence the fold is complete.

Provenance: `GameDataCatalog.Discover` and `AssetExporter.Export` over
`<local-path> - TLE\Game\data`, measured 2026-09-29; every count above is a
fresh count over that install, not a copy of an earlier run.

**Reserved device names are clear today.** All 16,322 names are free of the 22
Win32 reserved device names and of `* ? " < > |`, and no name is `.` or `..`. A
writer should still check, because a reserved name resolves to a device rather
than failing loudly. Note the test suite's rule here is deliberately stricter
than Win32: it rejects the stem before the first dot, so `NUL.txt` is rejected
even though Windows would create that as an ordinary file. Over-rejecting costs
nothing when every real name is already clear; under-rejecting hands a writer a
name that silently behaves as a device.

## The game's own BMPs

Two files in `Game\data` are bitmaps wearing an `.arc` extension:
`brush.arc` (12,342 bytes) and `Splash.arc` (786,486 bytes). They are the
`brush.arc` and `Splash.arc` rows of the [archive
inventory](#archive-inventory) above, and they are the game's data, not this
project's output. Read from the first 54 bytes of each on 2026-09-29 against the
installed `<local-path> - TLE`, and the last three rows re-read 2026-09-30:

| | `brush.arc` | `Splash.arc` |
| --- | --- | --- |
| Magic | `BM` | `BM` |
| File size field | 12,342 | 786,486 |
| DIB header size | 40 (`BITMAPINFOHEADER`) | 40 (`BITMAPINFOHEADER`) |
| Pixel offset | 54 | 54 |
| Dimensions | 64x64 | 512x512 |
| Planes | 1 | 1 |
| Bit depth | **24** | **24** |
| Compression | 0 (`BI_RGB`) | 0 (`BI_RGB`) |
| `biSizeImage` | **12,288** (its exact payload) | **0** (its payload is 786,432) |
| Pixels per metre | 3,779 both ways (96 dpi truncated) | 0 both ways |
| `biClrUsed` / `biClrImportant` | 0 / 0 | 0 / 0 |

So the payload is `BGR`, three bytes per pixel, with **no alpha
channel and no channel masks**. 54 + 64·64·3 = 12,342 and 54 + 512·512·3 =
786,486, which is both files' exact length: there is no palette and no trailing
data, so the arithmetic closes on the sizes without a further assumption. At
both widths the row is 192 and 1536 bytes, and **neither is padded to a
four-byte boundary because neither needs to be** — the padding rule is real
(3 wide pads a 9-byte row to 12) and neither game file exercises it.

### The rows are stored TOP-DOWN, and the positive `biHeight` says otherwise

Both files declare a **positive** `biHeight` (+64 and +512), and the BMP format
says a positive height means the rows are stored bottom-up. **These two files
are not stored that way, and the picture is what proves it.**

Measured 2026-09-30, by running the installed `Splash.arc` through this
repository's own preview pipeline and looking at it: the PITFALL logo, the
ACTIVISION and ASPYR marks, the ESRB box and every line of body text all
rendered **upside down**. A game's own title screen is not shipped inverted, so
the file's first row is its first image row. `brush.arc` cannot carry the
evidence — it holds exactly one distinct channel triple across all 4,096
pixels, so it is a flat colour either way up.

**No byte comparison can settle this, and that is the whole point.** A reader
and a writer that both reverse the rows are the identity on each other, so
`gizmo86 verify` reported a byte-exact round trip on both files while every
preview was inverted. The earlier version of this codec did exactly that:
`BmpImage.Decode` reversed, `BmpWriter` reversed, two reversals cancelled, and
the round trip stayed green. The same trap is open for the two greyscale Targa
files below, and it is still open there — see [the open question](#open-questions-for-the-writer).

So `BmpImage` and `BmpWriter` now pass the rows straight through, which is
top-down, and `gizmo86 verify` still reports 16,326 of 16,326 with 4
non-archive codec round trips: identity on both sides reproduces the install
byte for byte. The preview follows from that, since the decoded pixels are the
file's rows in the file's order — and was confirmed by running the app on
2026-09-30, after the change, and looking at the splash again.

This is a fact about **these two files**, not about the BMP format. A
spec-conformant positive-height bitmap from anywhere else is still stored
bottom-up, and this codec will render that one inverted. Nothing in this
repository produces or consumes such a file, and the run gate is the only
thing that can tell the two cases apart, so the limitation is recorded here
rather than papered over. `BmpImage` **refuses** a negative `biHeight` — the
format's own way of declaring top-down — and the message names the value and the
rule that produced it, because neither game file declares one and there is no
evidence here about which order such a file would arrive in.

The last three rows are the reason a writer has to be careful. `brush.arc`
declares its true payload size and a resolution; `Splash.arc` declares zero for
both, and a writer that recomputes those fields produces a file that differs
from the shipped one first at **byte 36**. These are the game's data, so
`BmpImage`/`BmpWriter` read those three fields and write back what the file
says, and only `BmpImage.Create` — a bitmap this repository has not read from
disk — declares a computed size. See [§ This repository's own BMP
codec](#this-repositorys-own-bmp-codec).

## This repository's own BMP codec

`Gizmo86.Core.Images` decodes and writes these two files with the BCL alone:
`BmpImage.Decode`, `BmpWriter.Write24` (also reachable as `BmpImage.Encode`),
and `BmpImage.Create` for an image that did not come from a file. It handles
**24-bit `BI_RGB` and nothing else**, and every guard names the field, its offset
and the value it found: a wrong magic, a pixel offset other than 54, a DIB header
that is not the 40-byte `BITMAPINFOHEADER`, a non-positive width, a zero or negative
height (a negative one is how a bitmap declares top-down rows), more or fewer than one plane, any
bit depth but 24, any compression but 0, a non-zero `biClrUsed` or
`biClrImportant`, a file too short for its own headers, and a payload shorter
than `height · stride`. Between them those guards are also what makes the
round-trip unconditional for the **header**: every header field the writer emits is
either derived from the pixels or carried from what the file declared, so a file this
codec accepts has a header it can write back unchanged.

Two things in the file body are deliberately not carried, and "header" is doing real
work in the sentence above. The 4-byte reserved word at offset 6 is required to be zero
and is written as zero, and row padding bytes are skipped on read and zero-filled on
write, because their content is legally undefined. Both are zero in the game's own
files, so the byte-exact round trip below holds — but a BMP that stored something in
either place would come back with zeros rather than intact. `biSizeImage` is the field
that makes the point sharpest: `brush.arc` declares its true payload (12,288) and
`Splash.arc` declares **0**, so the writer reproduces whatever was declared rather
than recomputing it, and `BmpImage.Create` — for an image that did not come from a file —
declares the real size.

`LiveBmpRoundTripTests` is the acceptance criterion and it is a byte-equality
test: decode `brush.arc` or `Splash.arc` and re-encode it, and the result is
compared to the installed file byte for byte. Both pass, which is a stronger
statement than "the pixels survive" — it means the header, the row order, the
byte order and the padding all agree with the bytes the game wrote. Verified
2026-09-30 against the installed `<local-path> - TLE`, read only.

Neither file is **replaceable** yet, and this codec does not change that. A
24-bit `BI_RGB` bitmap has no alpha byte, so a translucent pixel written to one
comes back fully opaque, and the repeatable in-game check this project reserves
for every asset type has not been run against a bitmap the game loads.

**BMP export was removed; decoding these is kept.** The tool no longer writes a
bitmap as an *export format* — see [txfl.md](txfl.md#encoders) — but a tool for
this game should be able to *show* the bitmaps the game ships, and
`Gizmo86.Core.Images` does that in the BCL alone: `BmpImage.Decode` and
`BmpWriter.Write24` round-trip `brush.arc` and `Splash.arc` byte for byte, which
`LiveBmpRoundTripTests` asserts. **`StbImageSharp` 2.30.16 was removed from
`Gizmo86.Core` on 2026-09-30**, along with the `DependencyHygieneTests` fact
that guarded it. It had no caller at all once the catalog browser shipped: the
preview provider decodes both of these files through `Gizmo86.Core.Images`, not
through that package, so the comment the csproj carried — that it was waiting for
"the preview pane that will display them" — was false rather than merely stale,
and a guard test whose only assertion was that the reference *exists* protected
nothing but itself. `gizmo86 verify` proves all 16,326 files without it. The
package is Public Domain, dependency-free and cheap to carry, so keeping it was
defensible; keeping it was also a standing invitation, and the reason it went is
that every future session otherwise re-reads the paragraph and re-decides. If a
future slice genuinely needs a general-purpose decoder, it adds the package and
the caller together, and deletes
`DependencyHygieneTests.NoProjectReferencesAnImagingPackage` **and**
`NoSourceFileImportsAnImagingPackage` in the same change — both guard the
absence, and the first cannot see a decoder arriving transitively.

**Closed 2026-09-30.** `AssetFormatDetector` now recognises both shapes from
their leading bytes, so a content-sniffed listing calls all four of these files
`Image` rather than `data` / `Unknown`. It reads the 40-byte `BITMAPINFOHEADER`
for the bitmaps and the 18-byte Targa header for the greyscale files, and it
names them from what the bytes carry — `pixel_depth` 8 with `colour_map_type` 0
is greyscale because the file holds no palette for a level to select from. The
new rules claim **nothing** inside the fifteen containers, which is pinned by
`NoArchiveEntryIsClaimedAsAnImage` over all 16,322 entries.

**How much of a bitmap the detector needs before it claims one.** `BM` alone is
not enough, in the same way eight bytes of PNG signature or twelve of RIFF/WAVE
are needed before those rules claim their formats: the dword at offset 14 names
the DIB header, and the fields **this rule reads** end at **34** bytes, so a
probe below either of those lengths is left `Unknown` rather than reported as an
`Image`. A short probe is not a refusal either — nothing has been read to blame,
so `Detail` stays null, the same answer the Targa rule gives below its 18-byte
header.

The 40-byte `BITMAPINFOHEADER` does not end at 34. Its own eleven fields run to
**54**: `biSize` at 14, `biWidth` 18, `biHeight` 22, `biPlanes` 26, `biBitCount`
28, `biCompression` 30, `biSizeImage` 34, `biXPelsPerMeter` 38,
`biYPelsPerMeter` 42, `biClrUsed` 46, `biClrImportant` 50. So 34 is this rule's
floor and not the header's length, and the five fields past it are read by
nothing here. Both game files were re-read at those offsets on 2026-09-30:
`brush.arc` declares `biSizeImage` 12,288 — which is 64 × 64 × 3, its own pixel
count — and 3,779 pixels a metre both ways; `Splash.arc` declares 0 for all
five.

Within a 40-byte `BITMAPINFOHEADER`, `biWidth`, `biHeight` and `biBitCount`
are the fields with a defined set, and a value outside it is a refusal naming
the field, its offset and the value, exactly as `pixel_depth` is for a Targa.
The bit counts the format defines for pixel data are 1, 4, 8, 16, 24 and 32;
both game files declare 24.

**`biBitCount` and `biCompression` are one decision, not two checks.** Zero is
the one value outside that set which the format still defines, and it defines it
*only* beside `BI_JPEG` (**4**) or `BI_PNG` (**5**) compression, where the pixel
data is a JPEG or a PNG stream rather than rows of BGR and the depth is implied
by that stream instead of stored. The numbers are the SDK's own, not the game's:
read 2026-09-30 from the `/* constants for the biCompression field */` block of
`wingdi.h` as published at
`generation/WinSDK/RecompiledIdlHeaders/um/wingdi.h` in
`github.com/microsoft/win32metadata`, which defines `BI_RGB` 0, `BI_RLE8` 1,
`BI_RLE4` 2, `BI_BITFIELDS` 3, `BI_JPEG` 4 and `BI_PNG` 5 — six values and no
other, so there is no compression 6 at all. The pairing is Microsoft Learn's
`BITMAPV5HEADER` reference, whose `bV5BitCount` table gives 0 the meaning
"specified or implied by the JPEG or PNG file format" and whose `bV5Compression`
table names those same six. **An earlier revision of this document recorded
`BI_JPEG` as 3 and `BI_PNG` as 6**, which are `BI_BITFIELDS` and a value the
header does not define; it was corrected on 2026-09-30. `BI_BITFIELDS` is
uncompressed pixels described by colour masks at 16 or 32 a pixel, so it carries
its own depth and is **not** part of the exemption. So:

| `biBitCount` | `biCompression` | Reported |
| --- | --- | --- |
| 1, 4, 8, 16, 24, 32 | anything | `Image`; a non-zero compression is named in `Detail` |
| 0 | 4 (`BI_JPEG`) or 5 (`BI_PNG`) | `Image` — a real bitmap whose pixels are a compressed stream, with the compression named in `Detail` |
| 0 | anything else, including 3 (`BI_BITFIELDS`) | refusal naming `biBitCount` at 28, the value 0, and the compression found at 30 |
| any other value | anything | refusal naming `biBitCount` at 28 and the value |

The third and fourth rows are faults: nothing in the header explains a zeroed
pixel depth, or a depth outside the six the format defines, and reporting either
as an image would put "0-bit" or "7-bit" in a browser listing. The second row is
the case a field-by-field reading gets wrong — a `compression` value that has
already been read *explains* the zero, and refusing on the strength of a field
another field has explained would report a genuine image as `data` for a reason
that is false about the format in exactly that case. This was corrected on
2026-09-30: the rule read `biCompression` and never consulted it. Neither game
file is a probe for it — both declare 24 beside compression 0 — which is why no
live fact catches it and
`AZeroBitCountBesideJpegOrPngCompressionIsABitmapRatherThanARefusal` is
hand-built from the SDK's constants rather than from the game's bytes.

## The game's own greyscale images

`damp.arc` and `fade.arc` are the other two of the four, and they are the two
whose format is easy to state wrongly. Each is **16,428 bytes** laid out as:

| Offset | Bytes | What it is |
| --- | --- | --- |
| 0..17 | 18 | a **Targa** header |
| 18..16,401 | 16,384 | level data, 128 × 128, **one byte a pixel** |
| 16,402..16,427 | 26 | a **Targa 2.0 footer** |

The size arithmetic closes on the length with nothing left over:
**18 + 16,384 + 26 = 16,428**, each file's exact length. So there is no colour
map, no second channel, no padding between the levels and the footer, and no
trailing data of any kind.

The 18 declared header bytes are identical in both files, re-read 2026-09-30
from the installed `<local-path> - TLE`:

```
00 00 03 00 00 00 00 00 00 00 00 00 80 00 80 00 08 08
```

| Offset | Field | Value |
| --- | --- | --- |
| 0 | `id_length` | 0 |
| 1 | `colour_map_type` | 0 |
| 2 | `image_type` | **3** |
| 3..4 | `colour_map_origin` | 0 |
| 5..6 | `colour_map_length` | 0 |
| 7 | `colour_map_depth` | 0 |
| 8..9 | `x_origin` | 0 |
| 10..11 | `y_origin` | 0 |
| 12..13 | `width` | 128 |
| 14..15 | `height` | 128 |
| 16 | `pixel_depth` | **8** |
| 17 | `descriptor` | **0x08** |

**The container is Targa and the image is not.** The header is a Targa header
and the 26 trailing bytes are a Targa 2.0 footer, so calling these files "not
Targa" is false — the correction this section records, because an earlier draft
of this document and an earlier draft of the codec's own comments both said it.
What the image is, and why, is the subject of the next section.

**The 26 trailing bytes are a footer, not padding.** 26 is the length of the
Targa 2.0 footer: a 4-byte extension-area offset, a 4-byte developer-directory
offset, the 17-character `"TRUEVISION-XFILE."` and its NUL. Both offsets are zero
in both files, so the region is eight zero bytes and then that signature, and the
signature starts at **16,410** while the levels end at **16,402**. Both offsets
are 2 past a four-byte boundary, which is the measurement that rules out the
padding reading: nothing here moves the trailer onto an alignment, because it is
not aligned. A writer built to the Targa specification drops this region and
emits a 16,402-byte file, so the round trip fails at 16,402.

### Correction: `image_type` 3 is greyscale, and the header is not self-contradictory

**The paragraph this replaces said `image_type` 3 declares *uncompressed
true-colour*, and that the field therefore contradicts `pixel_depth` 8. That was
wrong, and the two declarations agree.** In the Targa 2.0 image-type table, 3 is
**uncompressed greyscale**, which is one byte a pixel — so `image_type` 3 and
`pixel_depth` 8 say the same thing, and there is no contradiction to resolve.

| Value | Meaning (Targa 2.0) | Bytes a pixel in the image data |
| --- | --- | --- |
| 0 | no image data | — |
| 1 | uncompressed colour-mapped | 1 index, colour from the map |
| 2 | uncompressed true-colour | 3 |
| **3** | **uncompressed greyscale** | **1** |
| 9 | run-length encoded colour-mapped | 1 index, variable |
| 10 | run-length encoded true-colour | 3 |
| 11 | run-length encoded greyscale | 1, variable |
| 32 | run-length encoded colour-mapped (2.0 extension) | 1 index, variable |
| 33 | run-length encoded greyscale (2.0 extension) | 1, variable |

The old reading came from the Targa 1.0 habit of calling 2 "RGB" and numbering
from a different list; `2` is the true-colour type and `3` is not. So the
**49,152**-byte figure that used to appear here — 128 · 128 · 3, the payload a
reader would ask for if it believed `image_type` 3 meant true-colour — describes
a reader that misread the field, not a fault in the file. **16,384** is what both
files hold, `18 + 16,384 + 26 = 16,428` is their exact length, and every
declaration in the header accounts for it.

Provenance: the image-type table is the published Truevision Targa 2.0
specification as reproduced by Paul Bourke (`paulbourke.net/dataformats/tga`,
Data Type field) and the PS/DEV wiki, cross-checked against Pillow's
`TgaImagePlugin`, a production reader: it maps `(3, 8) → "L"` (greyscale),
`(1, 8) → "P"` (palette), `(2, 24) → "BGR"` and `(2, 32) → "BGRA"`, and rejects a
header unless `colour_map_type` is 0 or 1 and `pixel_depth` is 1, 8, 16, 24 or
32. The file's own bytes were re-read 2026-09-30 from the installed
`<local-path> - TLE`; no byte of either file changed, and `image_type` 3 at
offset 2 was, and still is, 3.

**What is affected, and what is not.** The conclusion every part of this
repository already reached is unaffected: the files hold 8-bit greyscale, the
codec reads `pixel_depth` and believes it, and refusing any other `image_type` is
still right. Reading `pixel_depth` was never a workaround for a broken field — it
is simply the field that says how many bytes a pixel is, and reading it is correct
whether or not `image_type` agrees. The reading also made a stronger claim than
the evidence supports, because "the game pairs two contradicting declarations
anyway" said something about the game that is not true; the game wrote a
consistent header.

**No site in `src/` repeats the old claim, and none of the four places it lived
still carries it.** The class comment of `Gizmo86.Core.Images.GreyscaleImage` and
the header comment of `LiveGreyscaleRoundTripTests` both said it and now say that
type 3 is greyscale and agrees with `pixel_depth` 8; the `image_type` guard message
in `GreyscaleImage.Decode` said it and was corrected earlier; the header table in
`Gizmo86.Core.Images.GreyscaleWriter` never made it — its `image_type 3` line is a
field table and says nothing about what the type means. Two lines outside `src/`
repeated it in the same words and are corrected too: this index and
`ROADMAP.md`'s milestone 3h. The plan documents under `docs/superpowers/plans/`
quote the old reading in several places and are left as written, being the record
of what was believed when they were written; `2026-09-29-preserve-every-game-file.md`
carries its own correction of it. `AssetFormatDetector` names the two files
"greyscale" from `pixel_depth` 8 together with `colour_map_type` 0 and never
consults `image_type` for the name, so it does not repeat the claim either way —
the byte that makes them greyscale is the one saying there is no palette for a
level to select from.

## This repository's own greyscale codec

`Gizmo86.Core.Images` reads and writes both files with the BCL alone:
`GreyscaleImage.Decode`, `GreyscaleWriter.Write` (also reachable as
`GreyscaleImage.Encode`), and `GreyscaleImage.Create` for an image that did not
come from a file. It handles **this one shape and nothing else**: `pixel_depth` 8,
one level byte a pixel, and the trailer present. Every guard names the field, its
offset and the value it found — a non-zero `id_length` or `colour_map_type`, an
`image_type` other than 3, any colour-map field or image origin set, a zero
width or height, a `pixel_depth` other than 8, a descriptor with the origin bit
set, a payload shorter than `width · height`, and a file that does not end in the
18-byte signature. The signature is checked byte by byte rather than trusted to be
at a fixed offset, which is what lets the trailer start at 16,402 instead of at
18 + 16,384 rounded up to anything.

**Two things are carried rather than recomputed, and both are the same decision
the BMP codec makes.** The descriptor is written as the file declared it —
`0x08`, whose origin bit is clear and whose low nibble claims eight attribute
bits a one-byte-a-pixel payload cannot carry — and the trailer is copied verbatim,
all 26 bytes. A writer that "corrected" the descriptor or dropped the footer
would rewrite bytes the game shipped, and the round trip would fail at byte 17 and
at byte 16,402 respectively. Levels are kept as levels rather than expanded to
RGBA, because a level has exactly one inverse and a pixel whose three channels
differ has none, so an RGBA round trip would either refuse these files or quietly
average three channels into one.

`LiveGreyscaleRoundTripTests` is the acceptance criterion and it is a byte-equality
test: decode `damp.arc` or `fade.arc`, re-encode, and compare to the installed file
byte for byte. Both pass. Verified 2026-09-30 against the installed
`<local-path> - TLE`, read only.

**This proves the codec is lossless. It does not prove which way up the game
draws these rows, and the round trip cannot.** A decoder and a writer that agreed
on the *wrong* row order would still round-trip exactly, so a green result here is
evidence about the codec and nothing at all about the image. The only evidence
either way is the descriptor's origin bit — bit 5, `0x20`, clear in `0x08`, which
is how the format declares a bottom-left origin and so a bottom-up first row. The
codec therefore writes bottom-up rows, and that is an inference from one
declaration rather than a measurement of what the game displays. **This is
recorded as open question 6 below.**

**This is about `damp.arc` and `fade.arc` only, and the two bitmap files are not
in the same state.** The equivalent question for `brush.arc` and `Splash.arc` has
been *answered*, by looking at the splash screen: they are stored top-down
despite a positive `biHeight`, and their codec has been corrected. See
[§ The rows are stored TOP-DOWN](#the-rows-are-stored-top-down-and-the-positive-biheight-says-otherwise).
The greyscale files have no such picture to look at — `damp.arc` and `fade.arc`
are transition effects, and an asymmetric still frame of one has never been
captured from the running game — so their question stays open.

## The four non-archives are exported, and what that costs the manifest

### Current reader, browser, and export behavior (2026-12-03)

`brush.arc`, `Splash.arc`, `damp.arc`, and `fade.arc` are not ARC containers. Discovery recognizes
only these four exact basenames and routes them to bounded image readers: the first two are 24-bit
BI_RGB BMPs; the latter two are 8-bit grayscale images in Targa 2.0 containers. Their bytes are
limited to 64 MiB before reading, and each codec refuses images over 16 Mi pixels before allocating
pixel buffers. The ARC archive parser itself remains strict and is not taught to accept images as
archives.

The Files > Assets browser lists each file under `Images`, previews it, and exposes image metadata,
hex, and text views. Export preserves the original file byte-for-byte and can also write PNG/JPEG.
The CLI catalog labels them as standalone images, not as zero-entry archives. Direct `arc list` gives
the same distinction and directs the user to the Images category. A known filename with a wrong or
malformed header is reported as corrupt/unsupported and omitted from catalog/export; an arbitrary
`.arc` is never guessed to be an image from its first bytes.

Source tests include malformed BMP/Targa headers, oversized dimensions, a sparse file over the
read-size limit, invalid filename/format combinations, and corrupt-image export diagnostics. A
2026-12-03 read-only export of the four installed files wrote 4 raw, 4 PNG, and 4 JPEG artifacts to a
new disposable directory. All four raw SHA-256 hashes matched the source; PNG/JPEG decoded at
64x64, 512x512, 128x128, and 128x128 respectively. This validates the codecs and CLI/export path; a
packaged Files > Assets export is recorded separately in the release checklist.

`gizmo86 export` used to write 16,322 raw files and silently drop all four of
`brush.arc`, `Splash.arc`, `damp.arc` and `fade.arc`. The exporter kept only
discoveries with a non-null category, and `GameDataCatalog` can only produce a
category by reading an archive's entry table — which is exactly what these four
files do not have. The filter worked as written; the filter was wrong about what
the data directory holds, and the four files it lost are the ones a person opens
the tool to see.

They are now copied whole for raw export — never parsed as an archive and never
re-encoded for the original-byte output — and filed under one category, **`Images`**.
The image readers separately decode them for preview and optional PNG/JPEG output.
One category rather than
one per format, on the "where the game uses the file" reading of a category: all
four are standalone display images the game loads by name, so one name for the
same thing beats two nearly empty directories. What each of the four actually is
is specified in [The game's own BMPs](#the-games-own-bmps) and
[The game's own greyscale images](#the-games-own-greyscale-images), and both are
round-tripped by the codecs described there.

A whole-game raw export is therefore **16,326** artifacts, not 16,322. Measured
2026-09-30 against the installed `<local-path> - TLE`, read only: each of
the four written files is SHA-256 identical to the install, and each `storedCrc`
below is the CRC-32/ISO-HDLC of those same bytes.

| | `brush.arc` | `Splash.arc` | `damp.arc` | `fade.arc` |
| --- | --- | --- | --- | --- |
| Bytes | 12,342 | 786,486 | 16,428 | 16,428 |
| Format | 24-bit `BI_RGB` BMP, 64x64 | 24-bit `BI_RGB` BMP, 512x512 | [8-bit greyscale in a Targa 2.0 container](#the-games-own-greyscale-images), 128x128 | [8-bit greyscale in a Targa 2.0 container](#the-games-own-greyscale-images), 128x128 |
| SHA-256, first 16 hex | `78947ae35cdf2f1d` | `bcb4f821d1f3972d` | `924b04f7ff3ff3ba` | `65efb843f2ce4c8e` |
| `storedCrc` | `606C50FD` | `CEF57ABF` | `55ECD355` | `AA4E8564` |

The four `storedCrc` values were confirmed against an independent `zlib.crc32`
and not only against this repository's own implementation, because a value in
that column is read as an archive's.

**`storedCrc` on a non-archive artifact is the file's own CRC-32, and a reader
has to know that.** A non-archive has no entry table and so no stored CRC. The
column is `string`, not `string?`, and `Deserialize` refuses anything that is not
8 uppercase hex, so `null` is not reachable without a schema change — which the
manifest's own versioning treats as a separate, deliberate decision, not
something to slip in while adding a file. What goes in is therefore the CRC-32 of
the copied file's whole content: a measurement of the copy, not a stand-in for an
archive's field. **Do not compare it against an archive's entry table.** The file
is its own archive — `archive` and `entryName` are both the file's own name, and
`conversion` is `null` because the bytes were copied rather than converted.

**A file that is neither a readable archive nor one of these four is still
dropped.** The category is keyed by file name
(`AssetCategory.ForStandaloneImageFileName`), not sniffed, so a corrupt `.arc`
cannot come back as a raw copy under an invented category. Each known file must
also pass its matching bounded decoder; a corrupt `brush.arc`, for example, is
not exported merely because its name is recognized. This name-keyed dispatch is
deliberate: it allows these measured standalone files without making arbitrary
archive payloads eligible for image export.

## `verify`: preservation as a checked fact

```
gizmo86 verify <game-dir> --out <dir>
```

Exports the whole game into `<dir>` and then checks the export against the
install, file by file, so "the export preserved the game" is a measurement rather
than a claim. A clean run prints one line and exits 0; any difference prints every
offending file and exits 1.

**It is a separate verb and not a flag on `export`, and the reason is that the two
answer different questions.** An export writes files. A verify re-reads an export
that already exists and compares it to the install — so `PreservationVerifier`
does not export at all, and the verb calls `AssetExporter.Export` and then
`PreservationVerifier.Verify` as two separate steps. A `--verify` flag on the
export could only ever compare a run against itself, which is the one comparison
that cannot fail. Splitting them is also what lets the tests produce a *broken*
export on purpose and check that it is caught.

**Both sides are read independently, and that is the load-bearing decision.** The
verifier re-streams every archive in the data directory and re-hashes every entry
payload, and separately hashes the file the export wrote, and compares those two
SHA-256 values. It does **not** compare the export's `manifest.json` against the
install, and it does not trust the `sha256` the manifest records: the manifest is
the exporter's own account of the run, so a verifier that believed it could not
catch an exporter that hashed the wrong bytes. This is the expensive half —
`datasets.arc` alone is 508 MB — and it is the honest one.

**It compares by SHA-256 and never by `storedCrc`.** See
[the trust-boundary note above](#reading-an-export-manifest-is-a-trust-boundary)
for why that column has two meanings; a verifier that treated it as a checksum
would be right for 16,322 rows and wrong for the four that matter most.
`PreservationVerifier` does not read the column at all.

Four states are reported apart, because they mean different things to whoever has
to fix them, and every one of them is collected rather than thrown on:

| State | Means |
| --- | --- |
| **mismatched** | present in both, different bytes |
| **missing** | the install holds it and the export produced no file for it |
| **extra** | in the export with no game file behind it |
| **roundtrip** | preserved byte for byte, but the codec cannot re-encode it |

`missing` covers both ways a file can go absent — no manifest row at all, which
is the failure the pre-preservation exporter actually had, and a row naming a
path with no file there. The two stay disjoint from `extra`: a file on disk that
is not where any game asset's own file belongs is `extra`, so a manifest row that
was never written describes one file and is reported once, as `missing`.

The four non-archives get a fifth check on top of the byte comparison: each is
decoded and re-encoded through the codec this repository would use to save a
replacement, and the result is compared to the install. That is what puts
`BmpWriter` and `GreyscaleWriter` under test in the same command a user runs, and
it is counted separately from the preservation counts — a codec that cannot
reproduce a game file is a codec problem, not a broken export, and the report
does not let one hide behind 16,326 matched files.

**Measured 2026-09-30 against the installed `<local-path> - TLE`, read only,
every byte written under `%TEMP%`:**

```
16,326 files, 16,326 matched, 0 mismatched, 0 missing, 0 extra, 4 non-archive codec round trip(s)
```

16,326 is 16,322 archive entries plus the four non-archives; if a run reports
16,322, the exporter is dropping those four again. This is pinned by
`EveryInstalledGameFileMatchesTheInstallAndTheFourNonArchivesRoundTrip` as well
as by the command, so the number cannot quietly regress.

**What a green run does not establish.** It says the export is byte-identical to
the install. It says nothing about whether the game *plays* an archive this tool
wrote, nothing about whether any of these files is **replaceable** — a 24-bit
bitmap has no alpha byte, so a translucent replacement comes back opaque — and
nothing at all about the greyscale row order, which a round trip cannot settle
([open question 6](#open-questions-for-the-writer)).

## Reading an export manifest is a trust boundary

> **`storedCrc` has two meanings, and the row tells you which.** On every row produced from an
> archive entry, `storedCrc` is the entry's CRC as the archive table records it — global asset
> identity, *not* a checksum of the file, and therefore stable across re-exports. The four
> standalone image files the game keeps behind `.arc` names are not archives, so they have no
> entry table and no entry CRC; those four rows carry **CRC-32/ISO-HDLC over the file's own
> bytes**, which is a checksum. Tell them apart by `entryName == archive`, which is true only
> for a whole-file row. Do not tell them apart by category: a category describes the game tree,
> not the row's provenance. A verifier that compares a `storedCrc` against an archive entry table
> will therefore be right for 16,322 rows and wrong for four, and the four are exactly the files
> most worth checking.

`gizmo86 export` writes a `manifest.json` beside the mirror layout, and reading it
back is the *intended* use: a consumer joins `relativePath` onto an output
directory and re-hashes the file that lands there. That makes a read an act on
the manifest's fields rather than a report of them, so
`ExportManifestJson.Deserialize` refuses what it cannot interpret instead of
handing it back.

**This was forced, and the reason is `Path.Combine`.** It discards its first
argument the moment the second is rooted, so a manifest carrying
`"relativePath": "C:/elsewhere"` resolves outside the export directory on the very
platform that would reject it as malformed; a `..` segment is the same escape
written out by hand. A consumer that trusts either one is handed a
path-escape primitive by a file it assumed it wrote itself. Every field below is
in the same position — `sha256` is compared and a silent mismatch reports the
export as corrupt with no cause, `storedCrc` is a spelling, `size` is arithmetic
— so the gate refuses by name rather than believing.

Every refusal throws `InvalidDataException` and the message names the offending
value, so a caller catching one type catches both a truncated file and a
well-formed wrong document. This mirrors `ModManifestJson`
(see [`tnt.md`](tnt.md) § Rejection rules), which exists for the same reason on
the other side of the trust model: a `.TNT` is an untrusted download, an export
manifest is a file a user may have been handed. The two have the same JSON shape
and the same kind of checks for opposite reasons; do not "harmonise" them without
reading both.

| # | Refused | Thrown at |
| --- | --- | --- |
| 1 | not valid JSON for a Gizmo86 export (the parser's own path/line/byte is kept as the inner exception) | `ExportManifestJson.cs:49-54` |
| 2 | a document that is JSON `null` | `ExportManifestJson.cs:56-57` |
| 3 | a `schemaVersion` other than `1` (the message names both numbers) | `ExportManifestJson.cs:63-67` |
| 4 | a null `source` | `ExportManifestJson.cs:69-70` |
| 5 | a null `artifacts` | `ExportManifestJson.cs:72-73` |
| 6 | a null *element* inside `artifacts` — `[null]` says "an artifact that is null", not "no artifacts" | `ExportManifestJson.cs:81-82` |
| 7 | an empty `relativePath` | `ExportManifestJson.cs:97-98` |
| 8 | a **rooted** `relativePath` — a leading `/` or `\`, or any `:` | `ExportManifestJson.cs:99-103` |
| 9 | a `relativePath` with a `..` segment, on either separator | `ExportManifestJson.cs:105-109` |
| 10 | a `sha256` that is not 64 lowercase hex characters, or is null | `ExportManifestJson.cs:111-115` |
| 11 | a `storedCrc` that is not 8 uppercase hex characters, or is null | `ExportManifestJson.cs:117-121` |
| 12 | a negative `size` | `ExportManifestJson.cs:123-124` |

**Rootedness is judged on every platform, not on the one reading the file.**
`Path.IsPathRooted` returns `false` for `"C:/elsewhere"` on Linux, so a
Windows-only check would pass a Windows-rooted path straight through on the other
target platform. `:` is refused outright rather than pattern-matched as a drive
letter because `ArcArchiveLayout.ValidateName` already refuses it in an entry
name, so no path this exporter writes can contain one.

**The gate must not reject what the exporter writes.** Twelve of the thirteen
refusals are pinned by a test in `ExportManifestJsonTests`, and a null JSON
document (row 2) is the one code path with no test — a real gap, not a
deliberate omission. `AcceptsAManifestThisBuildCanInterpret` is the mirror of the
rest: it reads back a document `Serialize` produced, and
`WholeTexturesCategoryExportsRawAndPng` (`LiveExportTests.cs:51`) runs the gate
over a real 3,406-artifact Textures manifest (1,703 raw + 1,703 PNG) written by a
whole-category export, so the per-artifact loop is exercised against a real
document rather than a literal — the same loop a 16,322-artifact whole-game
manifest goes through.

**Known gap, recorded rather than guessed at:** `format` and `conversion` are
still free text on read. The closed vocabulary lives in `ExportConversions`, and
refusing a name this build does not write would break a manifest from a later
exporter that adds one — `schemaVersion` is the gate for that, which is why row 3
is not optional.

Provenance: `src/Gizmo86.Core/Export/ExportManifestJson.cs` and
`src/Gizmo86.Core.Tests/Export/ExportManifestJsonTests.cs` as shipped at
`ed874d2`, plus the gate run over a real 1,703-artifact Textures manifest by
`WholeTexturesCategoryExportsRawAndPng` on 2026-09-29 against
`<local-path> - TLE` (read-only). The `Path.Combine` behaviour is
.NET-documented, not measured here; what the pre-gate build did with an unchecked
`relativePath` was measured on 2026-09-29 by the branch review's
`System.Text.Json` probe, reproducing the shipped record shapes: `{"schemaVersion":99,…}`,
`"source":null`, `"artifacts":null`, a 63-character `sha256`,
`"storedCrc":"not-a-crc"`, `"size":-5` and `"relativePath":"../escape"` were
**all accepted** then, and only truncated JSON was refused. Every one of those
shapes is now refused, by rows 3, 4, 5, 9, 10, 11 and 12 above.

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

- **Row order cannot be verified by comparing bytes, and the only method that
  settles it is looking at the picture.** A reader and a writer that both
  reverse the rows are the identity on each other, so `verify` and a byte-exact
  codec test are silent about it — that is exactly how both halves of the BMP codec were
  wrong while every round trip stayed green. The bitmap question was settled on
  2026-09-30 by running the installed `Splash.arc` through this repository's
  preview pipeline and reading the result: the title screen came out inverted,
  so the file is top-down. `brush.arc` cannot corroborate it, being a flat
  colour. Open question 6 below still needs this same method applied to
  `damp.arc` and `fade.arc`, and the only reason it is still open is that
  nobody has captured an asymmetric still of a game's damp or fade transition.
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
- The layouts of all four were confirmed by arithmetic that closes on the file
  length with nothing left over, re-read 2026-09-30: `14 + 40 + 64·192 = 12,342`
  and `14 + 40 + 512·1536 = 786,486` for the two bitmaps, and
  `18 + 16,384 + 26 = 16,428` for both greyscale files. The 26-byte trailer was
  separated from padding by its own offsets — levels end at 16,402, the signature
  starts at 16,410, and both are 2 past a four-byte boundary, so nothing in that
  region is being aligned to anything.
- The greyscale CRC-32 values were confirmed against an independent `zlib.crc32`
  rather than only against this repository's own implementation, because a value
  in that column is read as an archive's: `606C50FD`, `CEF57ABF`, `55ECD355` and
  `AA4E8564`, with `zlib.crc32("123456789")` reproducing the published
  CRC-32/ISO-HDLC check value `CBF43926` on the same run.
- The whole-game preservation count was measured by the command above and not
  copied from an earlier run: 16,326 files, 16,326 matched, 0 mismatched,
  0 missing, 0 extra, 4 codec round trips, exit 0.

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
6. **Which way up does the game draw the rows of `damp.arc` and `fade.arc`?
   Unresolved, and no amount of round-tripping will answer it.** Both files
   declare `descriptor` `0x08`, whose origin bit (`0x20`) is clear, which is how
   the format declares a bottom-left origin and so a bottom-up first row — that
   is the only evidence there is, and `GreyscaleWriter` follows it. But a decoder
   and a writer agreeing on the *wrong* order reproduce the file exactly, so the
   byte-exact result in
   [the greyscale codec section](#this-repositorys-own-greyscale-codec) and in
   `gizmo86 verify` is evidence about the codec and not about the image. Settling
   it needs something the bytes cannot give: a screenshot of the game's damp or
   fade transition against a known asymmetric frame, on a disposable copy. Until
   then the row order is an inference from one declaration, and a writer that
   changes a greyscale image and gets it upside down would still pass every test
   in this repository.

   The identical question for `brush.arc` and `Splash.arc` is **no longer open**:
   it was settled on 2026-09-30 by previewing the installed splash screen and
   looking at it, which showed the title screen inverted and therefore the files
   stored top-down against a positive `biHeight`. Their codec was corrected and
   `gizmo86 verify` still round-trips both files byte for byte. That is the shape
   of the evidence question 6 needs and does not yet have, and it is why the
   method is recorded rather than just the answer. See
   [§ The rows are stored TOP-DOWN](#the-rows-are-stored-top-down-and-the-positive-biheight-says-otherwise).

Each needs a repeatable in-game check on a disposable copy before any asset is
declared replaceable.


## Stage 1 export safety and verification correction — 2026-09-30

The catalog exporter now rejects nonempty output folders and destinations overlapping the source data folder. It stages output under a generated sibling directory, publishes by directory rename only after completion, and removes staging on cancellation/error. An empty existing destination may be used. This applies to `export` and desktop catalog export, not every individual legacy CLI writer.

The CLI `verify` command now calls `PreservationVerifier` on an **existing** export without exporting first. Earlier descriptions of that command exporting then checking are superseded. The previous implementation could rewrite a damaged file before comparing it, hiding corruption. Export and verify are separate steps; a missing manifest is a failure, not an invitation to generate one.

Evidence: regression cases in `AssetExporterTests` for preserved existing files, cancellation cleanup, missing-entry failure and source overlap; current CLI whole-catalog export/verify matched 16,326 source files. A deliberately changed exported font caused exit 1 and remained changed after verification; the test restored its original bytes afterward. The installed game was opened read-only throughout.
