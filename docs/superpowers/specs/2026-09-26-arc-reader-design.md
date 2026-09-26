# ARC reader — design

**Date:** 2026-09-26
**Roadmap ticket:** §6 item 2 — "ARC reader fixtures: parse `fonts.arc` and `textures.arc`; verify extracted entry hashes against the known loose tree."
**Roadmap milestone:** M0 (baseline and reproducible format research), items 1–2.
**Status:** approved, ready for implementation planning

## Problem

The app cannot read a single asset until it can read a `.arc` archive. No archive code exists in the repository. Prior research established that a third-party extractor reads the format correctly but its **writer** is broken, so nothing can be replaced yet.

This ticket builds the read side and pins the format down in writing. It deliberately stops short of writing: the writer ticket cannot be specified until the layout is documented, and the layout cannot be documented until a reader parses the real archives.

## Evidence available

| Source | Path | Role |
| --- | --- | --- |
| Live install (read-only) | `D:\Games\Pitfall - TLE\Game\data` | 20 `.arc` files, `index.ind`, `Dee`/`Geb`/`smo` directories — ground truth |
| Loose texture tree | `C:\Users\Nick\Downloads\Sort\PITFALL\PC\textures` | 1,704 files, 39,464,151 bytes — hash oracle for `textures.arc` |
| Loose font tree | `C:\Users\Nick\Downloads\Sort\PITFALL\PC\fonts` | 3 files — hash oracle for `fonts.arc` |
| Prior research | `C:\Users\Nick\Downloads\Sort\PITFALL\Pitfall PC Research\README.md` | Records the known writer defect |
| Reference extractor | `C:\Users\Nick\Downloads\Sort\PITFALL\_PROGRAMS\PitfallARCTool_v1.0\PitfallARCTool\PitfallARCTool.dll` | 26,624 bytes, SHA-256 `40BAC6D3CD055E4B08A5890B12277E29983BB998CFAEFE7FFB446EDBF48BF3CE` — **reference only** |

Measured during design:

- `textures.arc` is 39,496,516 bytes against 39,464,151 bytes of payload — 32,365 bytes of overhead across 1,704 entries, roughly 19 bytes per entry, consistent with names stored inline plus a small trailing table.
- `fonts.arc` is 18,636 bytes. Its three payloads (`systemfont` 10,000, `pitfall_harry` 8,563, `files.list` 27) sum to 18,590, leaving 46 bytes of structure.
- `PC\fonts\files.list` is 27 bytes of CRLF text naming exactly `systemfont` and `pitfall_harry`.
- The final bytes of `fonts.arc` contain records carrying those same two names, plus `u32` values equal to 10,000 and 8,563 — the two payload sizes. Reading those two trailing records under the naive `[u32 size][name+NUL][u32][u32]` shape yields 23 and 26 bytes, totalling 49, against the 46 bytes of total structural overhead. The record shape is therefore **not yet settled**; it is the primary open question this ticket must resolve. This is exactly the ambiguity that makes blind byte archaeology slow.
- The first four bytes of `fonts.arc` are `87 48 00 00` (0x4887 = 18,567), which is plausibly an offset into the trailing region.
- `index.ind` is 196,280 bytes and opens with `20 00 00 00` (32) followed by 32 offset/length pairs. Nothing in the archive payload space obviously has 32 slots, so its meaning is **unresolved**.
- `movies.arc` is 0 bytes and must parse as a defined empty archive, not an error.
- `datasets.arc` is 508,971,491 bytes and `models.arc` is 236,917,119 bytes. Payloads cannot be loaded eagerly.

Toolchain: only the .NET 9.0.310 SDK is installed. The reader therefore targets `net9.0`; the roadmap's .NET 10 LTS move is a release-time concern and does not block this ticket.

## Research method

Decided: **consult the reference extractor, but derive everything from the real bytes.**

1. Dump type and method names from `PitfallARCTool.dll` via `Assembly.LoadFrom` + `GetTypes()`. This costs nothing and identifies which routine governs the trailing region. If method bodies turn out to be necessary, install `ilspycmd` as a local dotnet tool from nuget.org.
2. Use those names as a **hypothesis generator only**. Every candidate field is then confirmed or refuted against the 20 real archives and the loose-tree hashes.
3. Any field the bytes do not confirm stays uninterpreted. It is preserved verbatim but never assigned a meaning.

The reference extractor's **writer** logic is not consulted and not ported. It is the known-broken component, and ticket 3 owns that work.

## Scope

Build a read-only ARC reader in `Gizmo86.Core`, verify it against real archives, and document the format.

### In scope

- Parse header, directory, and trailing region as **metadata only**; never read payloads during listing.
- Expose ordered entries with exact name, offset, size, and the format's per-entry `u32` metadata fields held verbatim.
- Stream a single entry's bytes on demand through a bounded view.
- Reject malformed offsets and sizes with a typed error rather than clamping or guessing.
- Parse all 20 installed archives and classify each as conforming or a documented variant.
- Write the format specification.
- Add a CLI harness for listing and hash verification.

### Non-goals

- **Archive writing or rebuilding.** Ticket 3. It depends on this ticket's output.
- **`index.ind` interpretation.** Only the observation above is recorded.
- TXFL texture decode/encode — M1.
- `.TNT` packaging, the transactional installer, game launching — later tickets.
- Any UI change. The desktop shell keeps calling the same core operations the CLI and tests call.
- In-game verification — M0 item 4.

## Architecture

New folder `src/Gizmo86.Core/Archives/`. Avalonia-free, no OS-specific APIs, BCL only — consistent with roadmap §3's platform boundary.

| File | Responsibility |
| --- | --- |
| `ArcEntry.cs` | `ArcEntry` record: `Name`, `Offset`, `Size`, and per-entry metadata fields. Names are never case-folded or normalised. |
| `ArcArchive.cs` | `ArcArchive` record: source identity, header fields, ordered `Entries`, and trailing-region records as a **separate list** — the trailing region is a distinct structure, not a repeat of the directory. |
| `ArcArchiveReader.cs` | `ArcArchive Read(Stream source, string? name)`. Parses structure eagerly, payloads never. |
| `BoundedReadStream.cs` | Read-only seekable view over `[Offset, Offset + Size)`. |
| `ArcFormatException.cs` | Typed failure carrying the offending byte offset and what was wrong. |

### Two decisions worth stating

**Metadata-only listing.** `Read` performs no payload reads, so listing 1,704 entries or a 509 MB archive costs the same. M2's requirement for lazy loading then falls out of this design rather than needing a second code path.

**Uninterpreted metadata preserved.** Ticket 3 must rebuild archives and cannot do so if this ticket discards the per-entry `u32` fields. Each entry therefore keeps them, named once their existence is confirmed, with meaning left open. This is the only place the design deliberately anticipates the next ticket.

### Public surface

```csharp
namespace Gizmo86.Core.Archives;

// Per-entry u32 fields, kept verbatim. Members are named only once the bytes
// confirm the field exists; no member carries an assumed meaning.
public sealed record ArcEntryMetadata(uint Field0, uint Field1);

// Header fields as read. Leading u32 is a candidate trailing-region offset.
public sealed record ArcHeader(uint Leading, IReadOnlyList<uint> Values);

// One record from the trailing region, which is a structure distinct from the
// directory. Kept separate because the two are not interchangeable.
public sealed record ArcIndexRecord(long Offset, string Name, uint Value0, uint Value1);

public sealed record ArcEntry(string Name, long Offset, long Size, ArcEntryMetadata Metadata);

public sealed record ArcArchive(
    string? SourceName,
    ArcHeader Header,
    IReadOnlyList<ArcEntry> Entries,
    IReadOnlyList<ArcIndexRecord> IndexRecords);

public static class ArcArchiveReader
{
    public static ArcArchive Read(Stream source, string? sourceName = null);
    public static Stream OpenEntry(ArcArchive archive, ArcEntry entry);
}
```

The concrete member lists of `ArcHeader` and `ArcIndexRecord` are settled by the format research, not chosen up front. They are written here as the shape the code must converge on; a member is added only when a real archive shows it, and a field that stays unconfirmed is simply never named. `Field0`/`Field1` are placeholders for that process, not assertions that exactly two fields exist.

`OpenEntry` returns a `Stream`. Callers that want bytes on disk copy them out; the library gains no export API it does not yet need.

## Error handling

`ArcFormatException` carries the byte offset and the reason. The reader rejects, never repairs:

- an entry offset or extent falling outside the file
- a declared entry count disagreeing with the records actually present
- a name with no NUL terminator before the record boundary
- sizes that cannot be represented or that overflow when added to an offset
- a trailing-region offset that does not fall inside the file

A 0-byte file is **not** an error; it is an archive with zero entries, which is how `movies.arc` must parse.

Duplicate names are reported rather than silently collapsed, so the caller decides. Name validation rejects path separators and `.`/`..` segments — the game does not use them, and the installer that eventually consumes these names must not inherit a traversal vector.

## Safety

Every access to the live install is `new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)`. No test or library path opens the installation for writing. Because `Read` takes a `Stream`, tests supply their own read-only handles and cannot obtain a writable one from the API. Nothing game-derived is written into the repository, per AGENTS.md.

## Test strategy

New `src/Gizmo86.Core.Tests/` (xunit v3, `net9.0`), added to `Gizmo86.sln`. The only new dependency.

`GameFixture` resolves a fixture root from `GIZMO86_FIXTURE_ROOT`, falling back to auto-detecting `D:\Games\Pitfall - TLE`, and a loose tree from `GIZMO86_LOOSE_TREE`, falling back to `C:\Users\Nick\Downloads\Sort\PITFALL\PC`. Custom `[GameFact]` and `[GameTheory]` attributes evaluate availability at **discovery** time, so on a machine without the game these tests report as skipped with a message naming the environment variable, rather than failing or hanging.

| Tier | Coverage | Where it runs |
| --- | --- | --- |
| Synthetic | Archives built in-test from the confirmed layout: valid minimal, empty, truncated, offset past EOF, absurd size, unterminated name, duplicate names, count mismatch | Everywhere, always |
| Live | `fonts.arc` — 3 entries, exact names and case, sizes, per-entry SHA-256 vs `PC\fonts` | Here; skipped elsewhere |
| Live | `textures.arc` — 1,704 entries, every SHA-256 vs `PC\textures` | Here; skipped elsewhere |
| Variant scan | All 20 archives classified as conforming or documented variant | Here; skipped elsewhere |
| Unit | `BoundedReadStream` bounds, seek, EOF, no read past range | Everywhere, always |

Payload hashes are computed in memory by streaming from the live archive. Nothing is extracted to disk during verification.

**The variant scan is a research step first, then a test.** During implementation the scan runs across all 20 archives, the findings are written into the format spec, and the test then asserts all 20 conform to that documented layout. A surprise therefore surfaces as a named failure rather than a silent guess.

## Deliverable: `docs/formats/arc.md`

The specification ticket 3 will be written against. Per field it records byte offset, width, meaning, and a confidence marker of `confirmed` or `unresolved`. It contains:

- provenance: which archives, which hashes, the read-only source paths, and the date
- the layout: header, directory, payload region, trailing region
- the per-archive variant table across all 20
- the relationship between the text `files.list` and the binary trailing records
- the `index.ind` observation, marked unresolved
- how each claim was verified against the hash oracle

Marking unknowns is deliberate. It applies the roadmap's readable/exportable/importable discipline to the format itself, and it is what lets ticket 3 tell a known-good round trip from a lucky one.

## CLI harness

Follows ticket 1's `scan` precedent and the roadmap's requirement that a command-line harness exercise the same core functions.

```
gizmo86 arc list <archive>
gizmo86 arc verify <archive> --against <loose-dir>
```

Roughly 40 lines, calling the same core entry points the tests call. Read-only; takes no write path.

## Definition of done

1. `ArcArchiveReader` parses `fonts.arc` → 3 entries, exact names and case, correct sizes, per-entry SHA-256 matching `PC\fonts`.
2. Parses `textures.arc` → 1,704 entries, every SHA-256 matching `PC\textures`.
3. All 20 archives parse; each either conforms to the documented layout or is listed as a documented variant. `movies.arc` parses as an empty archive.
4. Malformed synthetic inputs are rejected with `ArcFormatException`; no input is silently clamped or guessed.
5. `docs/formats/arc.md` written with a confidence marker per field.
6. `dotnet build Gizmo86.sln` and `dotnet test` are green; `gizmo86 arc list` runs against `fonts.arc`.
7. README "Current state" updated to include the reader.

## Carried into ticket 3

- Which per-entry `u32` fields the game's loader actually validates, and which are cosmetic. This decides whether a rebuild must reproduce them bit-exactly.
- Whether the trailing region must be rewritten, and whether `index.ind` must change when an archive's contents or size change. The M0 gate explicitly says to investigate metadata and index requirements before replacement work if the game rejects a no-change rebuild.
- The reference extractor's writer defect — missing NUL terminators after names, producing an archive two bytes shorter that its own extractor rejects — is a known starting point, not a specification.
