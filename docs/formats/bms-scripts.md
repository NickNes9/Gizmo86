# `maxis_ind.bms` and `sims2_arc.bms` — what the QuickBMS scripts confirm, and what they do not

Measured 2026-10-05, read-only. Source:
`_PITFALL\Pitfall Hacking Software\quickbms\maxis_ind.bms` (2,134 bytes, 2019-09-25)
and `sims2_arc.bms` (790 bytes, 2019-09-25), alongside `quickbms.exe` 4.0 and four
`reimport*.bat` files dated 2018-09-15.

Neither script was executed. Both were read as text. The claims below were then
tested against the real containers in `D:\Games\Pitfall - TLE\Game\data`,
read-only.

## Why these two files matter more than their size suggests

A QuickBMS script is **authored knowledge of a layout**: it states field widths,
offsets and conditions as text, written by someone who already knew the answer. That
is a different evidence class from a reverse-engineered importer, which only produces
output and annotates its guesses inline — the class `COLLECTION-RESEARCH.md` § "Q
importers" correctly warns is near-circular when several copies of one author's work
agree.

So these two files are the strongest external corroboration the collection holds for
[`arc.md`](../arc.md) and [`index.md`](../index.md), and the comparison is worth
recording whether it confirms or contradicts.

`maxis_ind.bms` states in its own header that it targets *"console-exclusive Maxis
games"* and that `aluigi`'s `over_the_hedge.bms` covers the same `.ind` shape. It is
generic to the **container family**, which is exactly why it applies here: the
`%.08s` truncation it performs is the same rule this repository had to infer from
`Animations` → `animatio.arc`.

## `maxis_ind.bms` — five confirmations

Read the script, then check each claim against the shipped `index.ind` and the
archives. All five hold.

| Script line | Claim | Status |
| --- | --- | --- |
| `math IND_ARCHIVES1 / 2` | the leading dword is **twice** the category count | **confirmed** — `pairTableDwords = 32`, 16 categories |
| `get IND_ARC[NAME_OFF1] long` / `[INFO_OFF1] long` | a pair table of name/section offsets, one pair per category | **confirmed** — matches `index.md` § Layout exactly |
| `get IND_ARC[ARC_NAME1] string`, `p "%.08s.arc"` | category name → archive filename by **8-character truncation** | **confirmed** — this is the mechanism behind `KnownArchiveForCategory` |
| `get FILES1 long`, then a loop of `FNCRC1 long`, then a second loop of `FOFFSET1` / `FSIZE1` | section = `entryCount`, then **all CRCs**, then **all offset/size pairs** — two separate blocks, *not* interleaved | **confirmed** — this is `index.md` § "The two entry blocks are separate", the hardest-won finding in that file, derived from the 568/568/567 arithmetic tell |
| `p "%s\%08x." ARC_NAME1 FNCRC1` | an output name built from the **category and the CRC in hex, with no extension** | **confirmed**, and it explains the loose `PC\WAV` tree |

That last one matters more than it looks. `index.md` records that 2,059 of 2,061
files in `PC\WAV` are *named by* the hex `storedCrc` of a `samples.arc` entry, and
`assets.md` concludes `storedCrc` is an engine-assigned identity rather than a
checksum. The BMS script does the same thing independently and by design: it
extracts through the `.ind`, and the only name it can recover is the CRC. **Three
independent lines of evidence now agree**, from three unrelated directions.

The script also confirms the name is NUL-terminated and read by `goto` from the pair
table rather than by walking, which is why `index.md`'s 4-byte name padding never
affects it. Consistent, not contradictory.

## `sims2_arc.bms` — the record layout is confirmed; the header is contradicted

The script's entry loop reads `CRC`, `OFFSET`, `SIZE`, `NAME` (NUL-terminated
string), `TSTAMP` (8 bytes) — and `tableOffset` as the first dword of the file, with
`entryCount` at that offset.

Tested against `fonts.arc`, the smallest real container (18,636 bytes):

```
header bytes 0..3   = 87 48 00 00        tableOffset = 18567
entryCount          = 2                  (index.md records Fonts = 2 entries)
entry 0 'systemfont'      crc=0x5BD8A6CC  offset=4      size=10000  name len 10 -> record 31 = 21+10
entry 1 'pitfall_harry'   crc=0x87764092  offset=10004  size=8563   name len 13 -> record 34 = 21+13
```

**Every field matches `arc.md` § Layout field for field, in the same order, with the
same widths**, and the measured record sizes are exactly the spec's `21 + name.Length`
prediction. Both CRC values and both offset/size pairs are the values `index.md`
already publishes for this file. So the **record layout is independently confirmed.**

**The header is not.** The script reads a 12-byte header — `tableOffset`, then
`ALIGN`, then a 64-bit `TSTAMP` — and branches on `ALIGN == 0` to choose between two
name encodings. `fonts.arc` has a **4-byte** header. Bytes 4..15 are:

```
73 79 73 74 65 6D 66 6F 6E 74 00 00   =  "systemfont\0\0"
```

That is the **head of the first payload**, not two header fields. Read as the script
reads them, `ALIGN` becomes 1,953,724,787 — non-zero — so the script selects its
Sims-2 "read the name out of the payload" branch and would produce wrong names on
every Pitfall archive.

Confirmation that this is not a `fonts.arc` quirk: the same first-dword test rejects
four of the twenty `.arc` files outright. `brush.arc` reads `tableOffset`
808,865,090 in a 12,342-byte file; `damp.arc` and `fade.arc` both read 196,608 in
16,428 bytes; `Splash.arc` reads 3,558,722 in 786,486 bytes; `movies.arc` is 0 bytes.
Those four are the standalone images that keep `.arc` names, exactly as
`arc.md` § "The four non-archives" records. 15 real containers + 4 named images +
1 empty = the 20 `.arc` files in `Game\data`.

**Conclusion, stated precisely:** these scripts corroborate this repository's record
layout and its index geometry. They do **not** corroborate its header, and one of
them actively misdescribes it. Neither has ever been run against this engine, and
nothing here should be read as "the scripts work on Pitfall".

## The `BINR` / `RNIB` branch does not apply

`sims2_arc.bms`'s version-0 path keys on a 4-byte magic `"RNIB"` (byte-reversed
`"BINR"`) inside the payload. Scanned for `BINR` and `RNIB` across **every file under
`Game\data`, all 2,164 of them**: **zero hits.** The Sims-2 name-from-payload branch
is dead for this engine, which is a second, independent reason the header reading
above cannot be adopted.

## Two claims of mine that this measurement refuted

Recording these because `AGENTS.md` treats a retracted finding as part of the record.

**"Some ARC entry names are space-padded to a fixed width."** Wrong. It looked
true: `characte.arc`, `quickdat.arc` and `models.arc` hold 318 entries whose
`storedTimestamp` is *not* quantised like the rest, and reading those tables showed
names like `'scene10_giant treetop           '` and `'StClair                         '`
— apparently 32-character, space-padded, and apparently the same 318 entries that
had full-precision timestamps. Two independent-looking signals.

Both were artefacts of my own probe scripts. The padding came from PowerShell's
`-f` format operator left-aligning a name into a fixed-width field (`{0,-32}`), and
the "correlation" was a `Where-Object` clause where `$_` was shadowed, so the filter
compared each row against itself. Measured properly:

| Archive | Entries | With trailing spaces | Longest name | Distinct name lengths |
| --- | ---: | ---: | ---: | ---: |
| `characte.arc` | 268 | **0** | 41 | 37 |
| `models.arc` | 1,797 | **1** | 52 | 49 |
| `animatio.arc` | 1,518 | **0** | 41 | 34 |

and across the whole loose `PC\` tree, **zero** filenames in any category carry a
trailing space. So the 318 full-precision timestamps have nothing to do with name
padding; they are simply the first entries written, before the writer's clock
settled into its 1/128 s grid (see `arc.md` § "`storedTimestamp` is a FILETIME").

**What survives is a different and smaller real fact: 1,096 of 16,322 entry names
contain a genuine embedded space** — `a17-animplat-blimp balloon idle`,
`91_HARRY_291 alt NORM`, `scene 66 mx`, `0_jm_rain splasha` — spread across 12 of
the 15 containers (`scripts.arc` 327, `samples.arc` 209, `models.arc` 181,
`shaders.arc` 150, `audiostr.arc` 67, `animatio.arc` 55, `textures.arc` 54,
`sounds.arc` 28, `characte.arc` 13, `particle.arc` 9, `datasets.arc` 2,
`binaries.arc` 1). Asset names are not single tokens, so any search, match or
normalisation path must not assume they are. That is worth knowing, and it is a much
weaker claim than the one I was about to record.

## Also confirmed here: `storedCrc` is still not a checksum

Re-tested on both `fonts.arc` entries with a corrected CRC-32 (an earlier probe of
mine had an `int64`/`uint32` bug in the routine and produced wrong values; the
figures below are from the fixed one):

| Entry | `storedCrc` | CRC-32(name) | CRC-32(name+NUL) | CRC-32(payload) |
| --- | --- | --- | --- | --- |
| `systemfont` | `0x5BD8A6CC` | `0x5047BBF3` | `0xF6E60B90` | `0x0CEAF4D1` |
| `pitfall_harry` | `0x87764092` | `0xA6964741` | `0xD37F08CC` | `0x3683A9CD` |

No match on any axis, re-confirming `arc.md` § Unresolved fields and
`index.md` § "What the CRC field is, and is not". A writer still carries the field
verbatim and must not validate it.

## What is still open

1. Whether `maxis_ind.bms` has ever been run against this game. Its `.bat`
   companions are named `reimport*.bat`, which implies a re-extraction workflow, but
   no output, log or note in the collection says so. The `Pitfall Data\` tree's
   `list.txt` may be its output — see `COLLECTION-LAYOUT.md` § follow-ups.
2. Whether the Maxis-family ancestry the scripts imply (`sims2_arc.bms`) explains
   anything about the engine's own archive handling. The container is shared; the
   header is not, so the resemblance is partial and no lineage claim is made.
3. `ALIGN` and the Sims-2 `VER` branch remain unexplained for this engine. They are
   a Maxis concept with no counterpart measured here.

No script was run, no container was written, and no existing claim in `arc.md` or
`index.md` is changed by this document. It adds one external corroboration, one
contradiction scoped to the header, one refuted hypothesis, and one new measurement.
