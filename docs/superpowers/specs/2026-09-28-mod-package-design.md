# Mod package format and deterministic build - design

Date: 2026-09-28
Status: draft for review
Ticket: `docs/ROADMAP.md` section 6, ticket 5 - "Mod package schema: manifest validation and
deterministic ZIP build; no installation yet"

## Purpose

Gizmo 86 needs a way to carry a set of replacement assets plus enough metadata to prove they belong
to a specific build of the game. This ticket defines the `.TNT` container and the code that writes
and validates it. It does **not** install anything: no filesystem transaction, no archive rebuild,
no game launch. Those are ticket 6.

The format is app-managed. The game is not known to read `.TNT`.

## Decisions taken during design

| Decision | Choice | Rationale |
|---|---|---|
| Determinism | Byte-identical output anywhere: entries **stored**, never deflated | M6 requires deterministic build output. Deflate is only stable for a given runtime, so two machines or a runtime upgrade could differ. BC1 and ARC payloads are already dense and compress poorly, so compression buys little. |
| Payload addressing | Content-addressed: `payloads/<sha256>` | The game's asset names are hostile as filenames - the real tree contains `b_kg_dirt overlay`, `a_aj_trench_edge.no_alpha`, `objects, dirigible, balloon`, `harrybody&pack`, and a 43-byte name. Keeping the exact name in the manifest only, and making the payload path its own hash, makes traversal structurally impossible and order-independence automatic. |
| Payload verification | Always verify SHA-256 on read, no skip | A mod package is third-party input by definition. A corrupt or tampered payload must never be applied silently. |
| Game fingerprint | Full set: exe, index, and all archive hashes | About 1.3 KB larger, but a mismatch can report exactly which archive diverged instead of only "wrong game". |
| CLI surface | Core plus a minimal `package build` / `package inspect` | Matches the repo pattern that each capability is hand-verifiable, and makes determinism observable: build twice, compare hashes. |

## Architecture

New namespace `Gizmo86.Core.Packages`, following the existing `Archives/` and `Textures/` folder
convention.

| Component | Responsibility |
| --- | --- |
| `ModPackage` | Entry point. The existing `.TNT` `Extension` and `SchemaVersion` constants move here from the `Gizmo86.Core` root; nothing else in `Gizmo86.Core` references them. `MainWindow.cs` in the desktop shell interpolates `ModPackage.Extension`, so that file needed its using updated - which is the only reason the move touched anything outside Core.. |
| `ModManifest` | The manifest record plus all field validation. No I/O. |
| `ModPackageWriter` | Builds a `.TNT` deterministically. |
| `ModPackageReader` | Opens a `.TNT`, validates, verifies every payload hash, exposes entries. |
| `ModPackageException` | Format-error exception, mirroring `TxflException` and `ArcFormatException`. |

**Dependency rule.** `Packages` depends only on the BCL and on `Gizmo86.Core.Archives`, and only for
`GameArchiveLookup` - the read side, to resolve a recipe's `(category, name)` to original bytes. It
does not reference `Textures`. A package carries opaque replacement blobs; deciding which archive
entry a blob replaces, and rebuilding that archive, belongs to ticket 6. This boundary is what lets a
package carry a texture today and an audio sample later without touching this code.

`System.IO.Compression.ZipArchive` is BCL, so no new `PackageReference` is introduced.
`.gitignore` already lists `*.TNT` and `*.tnt`, so built packages are ignored.

## Package layout

```
manifest.json                 one per package, at the ZIP root
payloads/<64 lowercase hex>   one per distinct replacement payload
```

Nothing else may appear in a package. Every entry path must be exactly `manifest.json` or
`payloads/<64-hex>`.

## Manifest schema

One `manifest.json`, canonical JSON, schema version 1:

```json
{
  "schemaVersion": 1,
  "title": "...",
  "author": "...",
  "version": "...",
  "supportedGame": {
    "executableSha256": "<64 hex>",
    "indexSha256": "<64 hex>",
    "archives": [ { "name": "textures.arc", "length": 0, "sha256": "<64 hex>" } ]
  },
  "assets": [
    {
      "category": "textures",
      "name": "quickclaw_body",
      "originalSha256": "<64 hex>",
      "replacementSha256": "<64 hex>",
      "payload": "payloads/<64 hex>"
    }
  ],
  "dependencies": [],
  "conflicts": [],
  "runtimeSettings": null
}
```

Field rules:

- `schemaVersion` - must equal 1. A different value is rejected with a message naming the version
  this build requires.
- `title`, `author`, `version` - non-empty strings.
- `supportedGame` - required. `archives` may be empty but the two hashes are required.
- `assets` - may be empty, but each entry requires all five fields.
- `category` and `name` - non-empty. `name` is the exact game name and may contain any character,
  including spaces, dots, commas and `&`.
- All hashes - exactly 64 lowercase hex characters. Uppercase, short, or non-hex is rejected, so the
  payload path and the hash field cannot disagree in a way that comparison would silently accept.
- `(category, name)` pairs must be unique within `assets`.
- `payload` must equal `payloads/` followed by the asset's own `replacementSha256`. This is checked,
  not assumed.
- Unknown **properties** are ignored, so a producer can add fields without a reader rejecting the
  package. An unknown **schemaVersion** is rejected.

**The build recipe is the opposite, and the difference is deliberate.** A recipe rejects unknown
properties outright. A manifest is a versioned format gated by `schemaVersion`, so an unknown member
means a producer built for a different reader and refusing it would break a package the user cannot
rebuild. A recipe is a local file with no version field that never leaves the machine, so an unknown
member cannot be forward compatibility - it can only be a typo such as `replacements` for
`replacement`, which would otherwise produce a package silently missing an asset. Same JSON shape,
opposite trust model, opposite answer. The recipe loader matches property names case-insensitively; the manifest loader does not, and treats an unrecognised name as an unknown property to ignore rather than as a misspelling.

## Build

`ModPackageWriter.Build` takes the manifest identity, the game fingerprint, and a list of
`(category, name, originalBytes, replacementBytes)`.

1. Hash each replacement and derive its payload path `payloads/<sha256>`.
2. Validate the manifest in memory using the field rules above.
3. Serialise the manifest to canonical JSON.
4. Create the archive. Write `manifest.json` first, then payload entries **sorted ordinal by path**.
   Each entry is created with `CompressionLevel.NoCompression` and a fixed timestamp.

Determinism rests on six choices, all confined to the writer or the serialiser it calls:

| Control | Value |
| --- | --- |
| Compression | stored (`CompressionLevel.NoCompression`) |
| Entry order | `manifest.json`, then payloads sorted ordinal by path |
| Manifest array order | `assets` sorted by `category` then `name` ordinal; `archives` sorted by `name` ordinal; `dependencies` and `conflicts` sorted ordinal |
| Timestamps | `1980-01-01T00:00:00+00:00` on every entry - the ZIP epoch, and the earliest value `ZipArchiveEntry.LastWriteTime` accepts |
| Manifest bytes | compact JSON (`WriteIndented = false`), property order fixed by record declaration order, no floating-point values |
| Platform byte | the ZIP "version made by" high byte rewritten to `0` in every central directory record, so a package built on Linux is byte-identical to one built on Windows |

The platform byte row is the one that makes the whole ticket's central claim true across machines
rather than within one: without it the ZIP records the *host* OS, so the same logical package built
on two platforms would differ in bytes. It was added in Task 3, after this table was first written
as "four choices" over a five-row list that had omitted it. The manifest-bytes row is the sixth: it
is `ModManifestJson`'s policy rather than the writer's, and its `JavaScriptEncoder.Default` decides
whether a name like `harryface&pack` serialises with the ampersand escaped or literal - so it is as
much a determinism control as the other five.

Because payload paths are content-addressed and every manifest array is sorted, the output does not
depend on the order the caller supplied assets, archives, dependencies or conflicts in. Two builds of
the same logical package are byte-identical regardless of input order. Sorting is applied by the
writer, not by the caller, so a caller cannot accidentally break determinism.

`ZipArchive.CreateFromDirectory` is **not** used: it would carry filesystem timestamps and
directory entries into the output.

Two assets with identical replacement bytes share one payload entry. That falls out of
content-addressing and is not a special case.

## Read

`ModPackageReader.Read` opens the package and, in order:

1. Require `manifest.json` at the root, exactly once. A second entry of that name is rejected.
2. Validate every entry path is `manifest.json` or `payloads/<64-hex>`, and reject a repeated entry
   name. Content addressing makes traversal structurally impossible, but the reader still checks
   rather than assumes, because a hand-built hostile ZIP is a real input and the check costs one
   comparison. Entry names are checked before the manifest is parsed so that a traversal attempt is
   reported as a traversal attempt rather than as whatever the manifest happens to say.
3. Parse the manifest. Malformed JSON is rejected.
4. Validate every field against the rules above, including unknown `schemaVersion`, hash shape, and
   duplicate `(category, name)` pairs.
5. For each asset, require its payload to be present, read it, and compare its computed SHA-256
   against `replacementSha256`. Several assets may name one payload: the writer stores identical
   replacement bytes once, so a shared payload is ordinary dedup and is not a conflict.
6. Then reject an **unreferenced** payload as strictly as a missing one - either means the manifest
   and the archive disagree. Verifying each payload as it is read, before the unreferenced sweep, is
   the order the code uses; for a package damaged in two ways at once, it means the first fault found
   is the one reported.

Everything between opening the archive and finishing the sweep runs inside a guard that converts a
framework failure into a `ModPackageException`. A damaged entry throws from inside the read loop
rather than from the `ZipArchive` constructor, so wrapping only the constructor would leak
`InvalidDataException` and `EndOfStreamException` to the user as a stack trace on a file they were
handed.

## Rejection rules

Every failure throws `ModPackageException` with a message naming what went wrong. The cases:

not a ZIP; missing `manifest.json`; duplicate `manifest.json`; unexpected entry path; repeated entry
name; malformed JSON; unsupported `schemaVersion`; empty required string; malformed hash; duplicate
asset identity; `payload` field not matching its own `replacementSha256`; missing payload; unreferenced
payload; payload hash mismatch; ZIP structure damaged while reading entry data.

This list was written before the code and is **not exhaustive** - it omits the JSON `null` manifest,
both null-element shapes and the negative-archive-length case, among others. `docs/formats/tnt.md` is
the accurate and complete list of 27, tabulated with the site that raises each. Treat the two as
deliberately different in scope: this is the design's intent, that one is the shipped behaviour.

No case is reported as a generic failure. "payload hash mismatch" and "unreferenced payload" are
different problems with different fixes, so they get different messages.

## Error handling and exit codes

The CLI follows the contract the `texture` verbs already established: `0` success, `1` handled
error with a one-line message and no stack trace, `2` usage error. Package errors are `1`.

## CLI

```
gizmo86 package build <out.TNT> --game <dir> --recipe <recipe.json>
gizmo86 package inspect <file.TNT>
```

`build` takes the game's directory and a **recipe file**, not per-asset flags:

```json
{
  "title": "...",
  "author": "...",
  "version": "...",
  "assets": [ { "category": "textures", "name": "quickclaw_body", "replacement": "C:/mods/quickclaw_body.txfl" } ]
}
```

A recipe file rather than repeatable `--asset` flags, because the real asset names defeat any
flag grammar: they contain spaces, dots, commas and `&`, and an `=` separator would be ambiguous
against both a name and a filesystem path. A structured file has no parsing edge cases, and it is
itself reviewable and reproducible.

`build` derives the fingerprint from the game directory with the existing `GameInstallScanner`, and
resolves each asset's **original** SHA-256 from the installed game by looking up
`category`/`name` in the real archive. The user supplies only the replacement path, so the recorded
original hash cannot be a typo.

`inspect` prints the manifest summary and each asset, and verifies every payload, so it exits `1`
if the package is damaged.

## Testing

Determinism:
- Building the same package twice yields byte-identical files.
- Building the same logical package with assets supplied in different orders yields byte-identical
  files. This is the test that proves content-addressing earned its keep.
- Two assets with identical replacement bytes produce one payload entry.

Round trip and fidelity:
- Build then read returns an identical manifest and identical payload bytes.
- Names containing a space, a dot, a comma and an `&` - taken from the real texture tree, not
  invented - round-trip exactly.

Rejection, one fact per case, each asserting on the message so the right guard produced it:
- not a ZIP
- missing `manifest.json`
- duplicate `manifest.json` entries
- an entry path that is neither `manifest.json` nor `payloads/<64-hex>`, including a traversal
  attempt and a `payloads/nothex` path
- malformed JSON
- unsupported `schemaVersion`
- malformed hash shapes: short, uppercase, non-hex
- duplicate `(category, name)` pairs
- a `payload` field that disagrees with its own `replacementSha256`
- a missing payload
- an unreferenced payload
- a payload whose bytes were altered after the manifest recorded the hash

Structural:
- The output opens as a valid ZIP in a standard reader and contains exactly `manifest.json` plus
  the expected payload entries.
- Every entry carries the fixed timestamp.

Live, where the fixtures allow:
- A package built from a real texture still decodes through `TxflCodec`, so a package demonstrably
  carries a usable asset rather than arbitrary bytes. **Not "the same RGBA"** - that is measurably
  false. Re-encoding a game-authored file is lossy-but-close, because a BC1 encoder is not a
  bijective inverse of a decoder for blocks a different compressor authored. On `quickclaw_body` the
  measured worst per-channel delta is 28 and the mean is 0.2921 over 196,608 RGB samples. The
  container's own claim is separate and *exact*: the bytes read back are the bytes written.

## Out of scope

- Installing, applying, disabling, rollback, and archive rebuild (ticket 6).
- Multiple-mod resolution, ordering, and conflict detection beyond recording `conflicts` in the
  manifest. Those are ticket 6 and M6.
- Runtime settings beyond reserving the field.
- Reading a loose-file override strategy, which remains an open research question in the ROADMAP.
- Marking any asset type replaceable. That requires the repeatable in-game check, which has not run.
