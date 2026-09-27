# ARC writer — design

**Date:** 2026-09-27
**Roadmap ticket:** M0 item 3 — "ARC writer: rebuild an archive byte-for-byte from its own table."
**Status:** design agreed; ready for implementation planning.

## Problem

Ticket #2 built a read-only `ArcArchiveReader` and documented the format. The reader can prove an
archive is *well-formed*; it cannot prove we can *produce* one. Until a writer exists, no asset in
the game can be replaced, and the project's core premise — a mod editor — has no write path.

This ticket builds that write path at the only scope that is fully provable today: **rebuild an
archive from its own parsed table and reproduce the original file byte-for-byte.** It deliberately
does not add, modify, or delete entries. See [Scope](#scope-and-why-nothing-more) for why.

## Scope and why nothing more

The rebuild gate is a strong test precisely because it is unforgiving: a writer that gets one byte of
the layout wrong fails on all 15 archives immediately. Passing it establishes that the format is
fully understood.

Going further — writing new or changed payloads — is blocked on two unresolved facts, neither of
which this ticket can settle without risking the game's source data:

- **`storedCrc` is unexplained.** Its value matches a CRC computed over the entry *name* for 15 of
  16,322 entries. At a 1-in-4-million chance rate that is a strong signal, but a signal is not a
  specification, and we cannot synthesize a value we cannot derive. Writing modified content
  requires inventing these values, and an invented CRC is indistinguishable from a corrupt one.
- **`index.ind` handling is unverified.** A companion index exists whose update rules are unknown.

AGENTS.md requires encode/decode parity *and* a repeatable in-game check before any asset type is
marked replaceable. This ticket delivers the parity half. The in-game check remains a manual step
and is not claimed here.

## Settled layout

Read directly from `ArcArchiveReader`, which is the authority. All integers are little-endian.

```
+--------------------------------------------------+
| uint32  tableOffset                              |  offset 0
+--------------------------------------------------+
| payload region                                  |  offset 4
|   entry payloads in ascending offset order,      |
|   each starting at roundUp(previousEnd,           |
|   blockSize), zero-filled to that boundary       |
+--------------------------------------------------+
| uint32  entryCount                               |  offset tableOffset
+--------------------------------------------------+
| entryCount x record of 21 + name.Length bytes:   |
|   uint32  storedCrc            (carried)         |
|   uint32  offset               (absolute)        |
|   uint32  size                 (bytes)           |
|   char[]  name                 (ASCII, NUL-      |
|                                  terminated)      |
|   int64   storedTimestamp      (carried)         |
+--------------------------------------------------+  end of file
```

Three details are easy to get wrong, and an implementer who assumes the obvious
will produce an archive the reader rejects:

1. **Field order is crc, offset, size** — not offset, size, crc.
2. **`storedTimestamp` is a trailing `int64`**, read *after* the name and its NUL — not a fourth
   `uint32` before the name.
3. **Record size is therefore `21 + name.Length`**: 12 bytes of three `uint32`, the name plus NUL,
   then 8 bytes of timestamp.

### The block size rule

Payload placement is one rule:

```
offset(first entry) = roundUp(4, blockSize)
offset(i)           = roundUp(offset(i-1) + size(i-1), blockSize)
```

`previousEnd` starts at 4, the end of the header. So the first payload begins at 4 when
`blockSize` is 1 or 4, and at `blockSize` itself when it is 64, 2048, or 4096.

Verified against all 15 populated containers: every entry satisfies it exactly, and in every
archive the table begins at the end of the last payload with no trailing padding.

| blockSize | Archives |
|-----------|----------|
| 1 | `animatio`, `characte`, `levels`, `models`, `particle`, `scripts`, `shaders`, `textures` |
| 4 | `samples` |
| 64 | `sounds` |
| 2048 | `audiostr` |
| 4096 | `datasets` |

`binaries`, `fonts`, and `quickdat` are consistent with 1, 2, and 4. The ambiguity is harmless: all
three candidates produce byte-identical output, so 1 is correct for them.

All 825,102 padding bytes across 4,230 gaps in the four padded archives are zero, so the writer
zero-fills and never needs to read padding.

### blockSize is an input, never inferred

The writer takes `blockSize` as a parameter. It is deliberately **not** derived from the archive
being rebuilt. Inference is unsound here: 11 of the 15 archives are mutually indistinguishable, so
any inference procedure that "works" on them is really just guessing, and a wrong-but-consistent
guess would emit a self-consistent file that silently fails in the game. Making it explicit means
the one number a caller must know is visible, and the parity test can assert the known-good value
per archive.

### Empty archives

`movies.arc` is **0 bytes** — not a header-only file. A writer with no entries has no payload to
anchor `roundUp` to, so the zero-entry case needs an explicit rule.

**Decision: the writer emits 0 bytes for an empty entry list**, matching the observed file. No
reader change is needed: `ArcArchiveReader.Read` already short-circuits a zero-length stream and
returns an archive with no entries, so the empty case round-trips through the existing path.
Parity with reality is the milestone gate, and an 8-byte header-only file would *not* match the
game.

## Components

All in `Gizmo86.Core`, BCL-only, no Avalonia, no OS-specific APIs, no XML doc comments, consistent
with the existing `Archives` namespace.

### `ArcArchiveWriter`

Static, stream-oriented. Takes entries plus a `blockSize` and writes to a caller-supplied `Stream`:

```csharp
ArcArchiveWriter.Write(Stream destination, IReadOnlyList<ArcWriteEntry> entries, int blockSize,
                       Func<string, Stream> openPayload)
```

- `ArcWriteEntry` carries `Name`, `Size`, `StoredCrc`, and `StoredTimestamp`. It is a write model,
  distinct from `ArcEntry` (which is the read model and whose `Offset` the writer computes rather
  than trusts). It deliberately holds no payload bytes.
- Payload bytes arrive through `openPayload`, called once per entry in table order. That is what
  keeps the writer streaming: `datasets.arc` is 509 MB and `models.arc` 237 MB, so entries
  carrying their own content would mean holding a whole archive in memory. The writer does not
  dispose the streams it is handed — the caller owns them — and it copies exactly `Size` bytes,
  refusing a payload that is longer or shorter so a mismatch cannot push every later offset out of
  step with the table.
- Computes every offset itself from `blockSize` and the running `previousEnd`.
- Zero-fills padding to each block boundary. The destination need not be seekable, because the
  table offset is known from the sizes alone and is written first.
- Rejects, with the `ArgumentException` family: `blockSize` < 1, a layout whose table offset would
  exceed `uint32`, duplicate names (`StringComparer.Ordinal`, matching the reader), and names that
  are empty, non-ASCII, or contain a path separator. `ArcFormatException` is deliberately not used:
  it requires a file byte offset, and a writer validating its own input has none. Failing early
  means a caller cannot produce an archive the reader would reject.
- Carries `StoredCrc` and `StoredTimestamp` through verbatim. This is what makes no-change parity
  possible while their semantics stay unknown.
- Writes records in the same forward pass as payloads, with the exact field order above.

Unknown CRCs are written as supplied. A caller that wants a different CRC sets it; the writer never
computes one, which keeps the unresolved question out of this ticket's code.

### `ArcRebuildParity`

The milestone gate, and a real API rather than a test helper:

```csharp
ArcRebuildParity.Verify(Stream original, int blockSize)   // -> ArcRebuildResult { IsIdentical, OriginalLength, RebuiltLength, EntryCount, BlockSize, FirstDifference }
```

Reads an archive with `ArcArchiveReader`, replays every entry through `ArcArchiveWriter` using the
supplied `blockSize`, and compares byte-for-byte. On mismatch it reports the first differing offset
and length, because a bare "not equal" is useless when the difference is one byte at 509 MB. The
shared prefix is compared even when the two sides differ in length, so a wrong `blockSize` reports
offset 0 — the header — rather than a length boundary hundreds of megabytes away from the cause.

Comparison is a streaming walk, not a whole-file buffer: `datasets.arc` is 509 MB and
`models.arc` is 237 MB, so buffering both sides would be a ~750 MB allocation. The rebuild goes to
a temp file that is deleted however the method exits, including on a mismatch.

### CLI: `gizmo86 arc rebuild`

Runs the parity check over a directory of archives and prints a per-file verdict plus a summary
line, so the gate can be run by hand without writing code:

```
gizmo86 arc rebuild <data-directory> [--block-size <n>]
```

`--block-size` overrides the per-archive value for a single run. Without it, the command uses the
defaults in the table above and reports any archive whose actual layout disagrees, which doubles as
a check that those defaults stay true.

### Tests

Synthetic round trips, which carry the regression weight in CI because they need no game install:

- Block sizes 1, 4, 64, 2048, 4096 — including an archive where the block size exceeds the total
  payload, so padding dominates.
- Zero entries (the 0-byte case), one entry, and the boundary where a payload ends exactly on a
  block boundary and so needs no padding.
- Name-length boundaries: 1, 20, 21, 22 characters, to pin the `21 + name.Length` record size.
- A name containing characters that make the record size and the block arithmetic disagree.
- Byte-torture: payloads containing `0x00`, and names that differ only by case, proving the
  comparison is `Ordinal` — `File` and `file` are distinct entries, not a duplicate.
- Writer output re-parsed by `ArcArchiveReader` with no exception, and its entries compared to the
  input's.

Live parity, as a **live** test rather than a fixture, because AGENTS.md forbids committing game
assets:

- All 15 populated containers rebuild byte-for-byte, each with its known-good `blockSize`.
- `movies.arc` rebuilds to 0 bytes.
- The four non-archives (`brush`, `damp`, `fade`, `Splash` — image data behind an `.arc`
  extension) are rejected with the existing "not a container" diagnostic and are not treated as
  archives.
## Rejected alternatives

- **Honor each entry's carried `Offset` and zero-fill the slack.** Passes parity trivially, but
  contains no layout logic, so the gate cannot distinguish a correct writer from a faithful copier.
  It would let a wrong layout rule pass. Rejected in favour of recomputing from `blockSize`.
- **Both modes.** More surface area, and the passthrough mode's tests would add nothing the
  recomputing mode does not already prove.
- **Infer `blockSize` from the archive.** Unsound; see above.
- **Extend to modified or new entries now.** Blocked on `storedCrc` and `index.ind`; would require
  inventing CRC values, which AGENTS.md's parity-and-in-game-check rule cannot accept.

## Deliverables

1. `ArcWriteEntry` and `ArcArchiveWriter` in `Gizmo86.Core/Archives`.
2. `ArcRebuildParity` in `Gizmo86.Core/Archives`.
3. `gizmo86 arc rebuild` CLI verb.
4. Synthetic round-trip tests plus live parity over the 15 containers and `movies.arc`.
5. Update `docs/formats/arc.md` with the corrected `blockSize` rule, the corrected record field
   order, and the 0-byte empty-archive case.

## Open items for a later ticket

- `storedCrc`: confirm the name-based hypothesis and document the exact algorithm and polynomial.
- `index.ind`: determine what it indexes and when the game requires it to be updated.
- Then, and only then, authoring of new or modified entries, with the in-game check that AGENTS.md
  requires before any asset type is marked replaceable.
