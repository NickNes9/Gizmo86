# ARC reader — design

**Date:** 2026-09-26
**Roadmap ticket:** §6 item 2 — "ARC reader fixtures: parse `fonts.arc` and `textures.arc`; verify extracted entry hashes against the known loose tree."
**Roadmap milestone:** M0 (baseline and reproducible format research), items 1–2.
**Status:** format research complete; layout settled and hash-verified. Ready for implementation planning.

## Problem

The app cannot read a single asset until it can read a `.arc` archive. No archive code exists in the repository. Prior research established that a third-party extractor reads the format correctly but its **writer** is broken, so nothing can be replaced yet.

This ticket builds the read side and pins the format down in writing. It deliberately stops short of writing: the writer ticket cannot be specified until the layout is documented, and the layout cannot be documented until a reader parses the real archives.

## Settled format

Verified against 15 real archives and, for two of them, against a byte-exact hash oracle. This section supersedes the earlier byte-archaeology notes; the corrected findings are in **Corrections to earlier assumptions**.

```
+--------------------------------------------------+
| uint32  tableOffset            (little-endian)   |  offset 0
+--------------------------------------------------+
| payload region                                  |  offset 4
|   entry payloads, ascending, zero-padded to a    |
|   per-archive alignment                         |
+--------------------------------------------------+
| uint32  entryCount             (little-endian)   |  offset tableOffset
+--------------------------------------------------+
| entryCount x record:                            |
|   uint32  storedCrc            (unresolved)     |
|   uint32  offset               (absolute)       |
|   uint32  size                 (bytes)          |
|   char[]  name                 (ASCII, NUL-     |
|                                  terminated)     |
|   int64   storedTimestamp      (unresolved)     |
+--------------------------------------------------+  end of file
```

Record wire size is `21 + name.Length` bytes: 12 bytes of three `u32` fields (`storedCrc`, `offset`, `size`), the name plus its NUL, and an 8-byte timestamp. Parsing is therefore a single forward pass: read the 4-byte `tableOffset`, seek there, read the count, then read each record in sequence.

### What the bytes establish

- **`tableOffset` is authoritative and payloads are not contiguous.** Eleven archives are byte-tight, but four insert zero-filled padding to a per-archive alignment: `audiostr.arc` to 2048, `datasets.arc` to 4096, `sounds.arc` to 64, `samples.arc` to 4. In all fifteen, the last payload ends exactly at `tableOffset` and entries appear in ascending offset order.
  - Consequence: offsets are read from the table and never recomputed. The reference extractor's `GetFileOffset()`, which sums sizes from offset 4, is a writer-side assumption that is simply wrong for those four archives — which is a plausible root cause of its broken rebuild.
- **`storedCrc` is not a checksum we can reproduce.** It is not CRC-32 of the name, of the name plus its NUL, or of the payload, under either the reference tool's reflected formulation or standard CRC-32. Across all 16,322 entries the match counts are 15 for the name (1 in `characte.arc`, 2 in `models.arc`, 12 in `shaders.arc`), 0 for name-plus-NUL, and 0 for the payload. The 15 name matches are *not* chance — a 32-bit CRC predicts 16,322 / 2³² ≈ 3.8 × 10⁻⁶ collisions across that many entries, so 15 is about 2²² times the expectation — and 12 of them cluster in `shaders.arc` on short authored names. So the field is not a CRC-32 of the name, but neither is the residual something to write off as coincidence; it remains unknown. The reference tool computes CRC-32 of the ASCII name only for entries *it* writes; the shipped archives were produced by the game's own build tool using something else. The field is carried verbatim and never validated.
  - Consequence: the reference tool's `GetFileIndexByCRC()` is unreliable against retail archives. Nothing in this reader depends on it.
- **`storedTimestamp` is opaque.** Its high dword is nearly constant within an archive (one distinct value in `fonts.arc`, four in `textures.arc`), so it behaves like a build stamp rather than a per-file mtime. The reference tool is internally inconsistent about it — `DateTime.Now.ToFileTime()` when adding, epoch milliseconds when replacing — so it offers no reliable semantics. Carried verbatim.
- **Names are NUL-terminated with no length prefix.** The reference tool's `ReadString()` is an override with exactly that behaviour; the stock .NET length-prefixed encoding is not in use. Names are ASCII in every archive measured.

### Corrections to earlier assumptions

- **`fonts.arc` has 2 entries, not 3.** The 27-byte `PC\fonts\files.list` is the extractor's own manifest, not a game asset — it is absent from the archive. This dissolves the "archive is two bytes short of the three payload sums" discrepancy that earlier notes could not explain: there were never three game entries to be NUL-terminated.
- **`textures.arc` has 1,703 entries, not 1,704.** The 1,704th loose file is the same extractor's manifest. All 1,703 entries SHA-256 match the loose tree exactly.
- **There is no separate directory and no separate trailing region.** The single table at `tableOffset` is both. The earlier two-structure model is withdrawn.

## Evidence available

| Source | Path | Role |
| --- | --- | --- |
| Live install (read-only) | `D:\Games\Pitfall - TLE\Game\data` | 20 `.arc` files, `index.ind`, `Dee`/`Geb`/`smo` directories — ground truth |
| Loose texture tree | `C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures` | 1,703 assets + 1 manifest, 39,464,151 bytes — hash oracle for `textures.arc` |
| Loose font tree | `C:\Users\Nick\Downloads\Sort\PITFALL\PC\fonts` | 2 assets + 1 manifest — hash oracle for `fonts.arc` |
| Prior research | `C:\Users\Nick\Downloads\Sort\PITFALL\Pitfall PC Research\README.md` | Records the known writer defect |
| Reference extractor | `C:\Users\Nick\Downloads\Sort\PITFALL\_PROGRAMS\PitfallARCTool_v1.0\PitfallARCTool\PitfallARCTool.dll` | 26,624 bytes, SHA-256 `40BAC6D3CD055E4B08A5890B12277E29983BB998CFAEFE7FFB446EDBF48BF3CE` — **reference only** |

Measured:

- `textures.arc`: 39,496,516 bytes, 1,703 entries, 39,428,332 bytes of payload, 68,184 bytes of structure. All entries match the loose tree by SHA-256.
- `fonts.arc`: 18,636 bytes, 2 entries (`systemfont` 10,000, `pitfall_harry` 8,563), 73 bytes of structure. Both entries match the loose tree by SHA-256.
- **Four of the twenty `.arc` files are not archives at all.** `brush.arc` and `Splash.arc` are Windows BMPs (64×64 and 512×512, 24-bit, with size fields matching their own lengths). `damp.arc` and `fade.arc` are Targa 2.0 images (128×128, uncompressed colour-mapped 8-bit — image type 3, not true-colour — with a `TRUEVISION-XFILE.` footer). The extension is misleading in all four cases.
- `movies.arc` is 0 bytes and parses as a defined empty archive, not an error.
- `index.ind` is 196,280 bytes and opens with `20 00 00 00` (32) followed by 32 offset/length pairs. Its meaning remains **unresolved**; it is not an ARC container and no reader work depends on it.
- `datasets.arc` is 508,971,491 bytes and `models.arc` is 236,917,119 bytes. Payloads cannot be loaded eagerly.

Toolchain: only the .NET 9.0.310 SDK is installed. The reader therefore targets `net9.0`; the roadmap's .NET 10 LTS move is a release-time concern and does not block this ticket.

## Research method

Decided: **consult the reference extractor, but derive everything from the real bytes.**

1. Dump type and method names from `PitfallARCTool.dll` via `Assembly.LoadFrom` + `GetTypes()`. `ilspycmd` would not install — its NuGet package ships without `DotnetToolSettings.xml` — so `ICSharpCode.Decompiler` 11.1.0.9782 was used directly from a throwaway project outside the repository.
2. Use those names as a **hypothesis generator only**. Every candidate field was then confirmed or refuted against the real archives and the loose-tree hashes. This is what corrected the entry counts and dissolved the trailing-region ambiguity.
3. Any field the bytes do not explain stays uninterpreted. It is preserved verbatim but never assigned a meaning and never validated.

The reference extractor's **writer** logic is not consulted and not ported. It is the known-broken component, and ticket 3 owns that work.

## Scope

Build a read-only ARC reader in `Gizmo86.Core`, verify it against real archives, and document the format.

### In scope

- Parse the header and entry table as **metadata only**; never read payloads during listing.
- Expose ordered entries with exact name, offset, size, and both uninterpreted per-entry fields held verbatim.
- Stream a single entry's bytes on demand through a bounded view.
- Reject malformed offsets and sizes with a typed error rather than clamping or guessing.
- Parse all 20 installed archives and classify each as conforming, empty, or a documented non-archive.
- Write the format specification.
- Add a CLI harness for listing and hash verification.

### Non-goals

- **Archive writing or rebuilding.** Ticket 3. It depends on this ticket's output.
- **Distinguishing "not an ARC" from "corrupt ARC"** in the public API. `Read` throws `ArcFormatException` for both; the exception text carries the observed leading bytes so the CLI and the format doc can explain the four misnamed images. A classification helper is deferred until a consumer needs it, rather than speculating now.
- **`index.ind` interpretation.** Only the observation above is recorded.
- TXFL texture decode/encode — M1.
- `.TNT` packaging, the transactional installer, game launching — later tickets.
- Any UI change. The desktop shell keeps calling the same core operations the CLI and tests call.
- In-game verification — M0 item 4.

## Architecture

New folder `src/Gizmo86.Core/Archives/`. Avalonia-free, no OS-specific APIs, BCL only — consistent with roadmap §3's platform boundary.

| File | Responsibility |
| --- | --- |
| `ArcEntry.cs` | `ArcEntry`, `ArcArchive`, and `ArcHeader` records. Names are never case-folded or normalised; the reader's duplicate check is `StringComparer.Ordinal`. `StoredCrc` and `StoredTimestamp` are documented as uninterpreted. |
| `ArcArchiveReader.cs` | `ArcArchiveReader(Stream source)`, `Read(string? sourceName)`, `OpenEntry(ArcEntry)`. Parses structure eagerly, payloads never. |
| `BoundedReadStream.cs` | Read-only seekable view over `[Offset, Offset + Size)`. |
| `ArcFormatException.cs` | `ArcFormatException`, carrying the offending byte offset and what was wrong, plus `ArcDuplicateEntryException : ArcFormatException` carrying the offending `DuplicateName`. A distinct type is what lets the caller *decide* what a duplicate means instead of the reader collapsing it silently. |

Only four files exist here — the code does not follow one-type-per-file, so look
for a type by name rather than by the filename you expect.

### Three decisions worth stating

**Metadata-only listing.** `Read` seeks to `tableOffset` and reads the table, so listing 1,703 entries or parsing a 509 MB archive costs the same. M2's requirement for lazy loading falls out of this design rather than needing a second code path.

**Offsets are read, never computed.** The four padded archives prove that summing sizes is wrong. `BoundedReadStream` is constructed from the table's own offset and size, and bounds are validated against the stream length at parse time so a bad table cannot produce a view that reads into its neighbour's bytes or past EOF.

**Uninterpreted fields preserved.** Ticket 3 must rebuild archives and cannot do so if this ticket discards `storedCrc` and `storedTimestamp`. Each entry keeps both. This is the only place the design deliberately anticipates the next ticket, and it is why they are named `Stored*` — the name is a promise not to attach meaning.

### Public surface

```csharp
namespace Gizmo86.Core.Archives;

// The whole header. A single field is the honest shape; nothing is reserved
// for fields the bytes have not shown.
public sealed record ArcHeader(uint TableOffset);

public sealed record ArcEntry(
    string Name,
    long Offset,            // absolute, as stored — not recomputed
    long Size,
    uint StoredCrc,         // uninterpreted; NOT a reproducible checksum
    long StoredTimestamp);  // uninterpreted

public sealed record ArcArchive(
    string? SourceName,
    long Length,            // total stream length
    ArcHeader Header,
    IReadOnlyList<ArcEntry> Entries);

// An instance, not a static class: OpenEntry must hand back a view over the
// same stream the metadata came from, so the source has to be held. Making
// the reader own it states that lifetime instead of parking a handle inside a
// data record. One reader serves one stream and may be Read more than once.
public sealed class ArcArchiveReader
{
    public ArcArchiveReader(Stream source);
    public ArcArchive Read(string? sourceName = null);
    public Stream OpenEntry(ArcEntry entry);
}
```

`Length` is exposed so callers can assert the table-ends-at-EOF conformance property that holds for all fifteen real containers, which is how the writer in ticket 3 will be checked.

`OpenEntry` returns a `Stream`. Callers that want bytes on disk copy them out; the library gains no export API it does not yet need. Entry views share the underlying stream position, so two views must not be read concurrently.

## Error handling

`ArcFormatException` carries the byte offset and the reason. The reader rejects, never repairs:

- a stream shorter than 4 bytes that is not an empty archive
- a `tableOffset` outside the file, or one that leaves no room for the count
- a negative or absurd `entryCount`, or a count whose records run past EOF
- an entry offset or extent falling outside `[4, tableOffset]`
- an entry whose offset precedes the end of the previous entry — which rejects both overlapping entries and a table that is merely out of order
- a name with no NUL terminator before the end of the file
- sizes that overflow when added to an offset

A 0-byte file is **not** an error; it is an archive with zero entries, which is how `movies.arc` must parse.

A non-ARC file is an error — `ArcFormatException` naming the first four bytes. This is the honest outcome for `brush.arc`, `Splash.arc`, `damp.arc`, and `fade.arc`: the reader is not broken, the file is not what its extension claims.

Duplicate names raise `ArcDuplicateEntryException` rather than being silently collapsed. The entries stay distinct in the sense that nothing is merged or overwritten, and the caller learns the name so it can decide: a reader that swallowed a duplicate would let a writer in ticket 3 drop a file without saying so. Name validation rejects path separators and `.`/`..` segments — the game does not use them, and the installer that eventually consumes these names must not inherit a traversal vector.

## Safety

Every access to the live install is `new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)`. No test or library path opens the installation for writing. Because `ArcArchiveReader` takes a `Stream` in its constructor and exposes no way to obtain a writable handle, tests supply their own read-only streams and cannot reach a writable one through the API. Nothing game-derived is written into the repository, per AGENTS.md.

## Test strategy

New `src/Gizmo86.Core.Tests/` (xunit v3, `net9.0`), added to `Gizmo86.sln`. The only new dependency.

`GameFixture` resolves a fixture root from `GIZMO86_FIXTURE_ROOT`, falling back to auto-detecting `D:\Games\Pitfall - TLE`, and a loose tree from `GIZMO86_LOOSE_TREE`, falling back to `C:\Users\Nick\Downloads\Sort\PITFALL\PC`. Each is reported independently, as `RootSkipReason` and `LooseTreeSkipReason`, because the two are independent inputs: the loose tree is a machine-local scratch extraction, so a contributor may hold the install and not the extraction, or configure one without the other. A configured path is held to the same existence check as a default one, so a stale `GIZMO86_FIXTURE_ROOT` skips with a clear reason instead of failing deep inside a test.

Four custom attributes evaluate availability at **discovery** time, so unavailable live tests report as skipped with a message naming the relevant environment variable, rather than failing or hanging:

| Attribute | Skips when |
| --- | --- |
| `[GameFact]`, `[GameTheory]` | The fixture root is unavailable. Sufficient for any test that only reads `data\*.arc`. |
| `[LooseTreeFact]`, `[LooseTreeTheory]` | The fixture root **or** the loose tree is unavailable. Required by the two SHA-256 oracle tests, which compare an archive payload against extracted files and need both. |


| Tier | Coverage | Where it runs |
| --- | --- | --- |
| Synthetic | Archives built in-test from the confirmed layout: valid minimal, empty, truncated, table offset past EOF, offset past EOF, overlapping entries, descending disjoint entries, absurd size, unterminated name, negative count, path-separator name | Everywhere, always |
| Live | `fonts.arc` — 2 entries, exact names and case, sizes, per-entry SHA-256 vs `PC\fonts` | Here; skipped elsewhere |
| Live | `textures.arc` — 1,703 entries, every SHA-256 vs `PC\textures` | Here; skipped elsewhere |
| Live | The four misnamed images are rejected, and the table-ends-at-EOF property holds for all 15 real containers | Here; skipped elsewhere |
| Variant scan | All 20 archives classified: 15 conform, 1 empty, 4 rejected as non-archives | Here; skipped elsewhere |
| Unit | `BoundedReadStream` bounds, seek, EOF, no read past range | Everywhere, always |

Payload hashes are computed in memory by streaming from the live archive. Nothing is extracted to disk during verification.

**The variant scan is a test asserting a research result.** The scan already ran: 15 conform, `movies.arc` is empty, 4 are not archives. The tests now assert that outcome, so a future change that breaks the layout surfaces as a named failure rather than a silent guess.

## Deliverable: `docs/formats/arc.md`

The specification ticket 3 will be written against. Per field it records byte offset, width, meaning, and a confidence marker of `confirmed` or `unresolved`. It contains:

- provenance: which archives, which hashes, the read-only source paths, and the date
- the layout above, with the padding and alignment rule
- `storedCrc` and `storedTimestamp` marked `unresolved`, with the evidence that justifies not validating them. Note the two are not equally strong: `storedTimestamp` has no candidate at all, while the `storedCrc` CRC candidates are rejected on an anomalous residual (15 name matches in 16,322 entries, 12 of them clustered in `shaders.arc` on short names — about 2²² times the 3.8 × 10⁻⁶ a 32-bit collision rate would predict). Both are still "do not validate, carry through unchanged".
- the per-archive variant table across all 20, including the four misnamed images
- the `index.ind` observation, marked unresolved
- how each claim was verified against the hash oracle

Marking unknowns is deliberate. It applies the roadmap's readable/exportable/importable discipline to the format itself, and it is what lets ticket 3 tell a known-good round trip from a lucky one.

## CLI harness

Follows ticket 1's `scan` precedent and the roadmap's requirement that a command-line harness exercise the same core functions.

```
gizmo86 arc list <archive>
gizmo86 arc verify <archive> --against <loose-dir>
```

Roughly 40 lines, calling the same core entry points the tests call. Read-only; takes no write path. `list` reports a rejected archive with the reason, which is how the four misnamed images become visible rather than looking like corruption.

## Definition of done

1. `ArcArchiveReader` parses `fonts.arc` → 2 entries, exact names and case, correct sizes, per-entry SHA-256 matching `PC\fonts`.
2. Parses `textures.arc` → 1,703 entries, every SHA-256 matching `PC\textures`.
3. All 20 archives are classified: 15 parse, `movies.arc` parses as an empty archive, and `brush.arc`/`Splash.arc`/`damp.arc`/`fade.arc` are rejected with `ArcFormatException` naming their leading bytes.
4. Malformed synthetic inputs are rejected with `ArcFormatException`; no input is silently clamped or guessed.
5. `docs/formats/arc.md` written with a confidence marker per field.
6. `dotnet build Gizmo86.sln` and `dotnet test` are green; `gizmo86 arc list` runs against `fonts.arc`.
7. README "Current state" updated to include the reader.

## Carried into ticket 3

- **Padding and alignment must be reproduced.** Four archives align payloads to 4, 64, 2048, and 4096 bytes with zero fill. A writer that packs payloads tightly will produce a different byte layout from the game's own, and the reference tool's `GetFileOffset()` already shows that failure mode. Whether the game's loader tolerates a tightly packed rebuild is the first thing ticket 3 should test on a disposable copy.
- **What to write into `storedCrc` and `storedTimestamp`.** They are not reproducible from the name, so a rebuild must either copy the original values for untouched entries or guess. Which the loader accepts is unknown and is only answerable in-game.
- Whether `index.ind` must change when an archive's contents or size change. The M0 gate explicitly says to investigate metadata and index requirements before replacement work if the game rejects a no-change rebuild.
- The reference extractor's writer defect — missing NUL terminators after names, producing an archive two bytes shorter that its own extractor rejects — is a known starting point, not a specification. Given that the tool's CRC and offset logic both diverge from the real archives, its output should not be trusted even as a starting layout.
