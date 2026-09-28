# TNT mod package format

Specification of the `.TNT` container that Gizmo 86 writes and reads: an
app-defined ZIP holding one `manifest.json` and one content-addressed payload
per distinct replacement asset.

**Status:** the container, its manifest, the deterministic writer and the
strict reader are implemented and tested (design spec:
[the mod package design](../superpowers/specs/2026-09-28-mod-package-design.md)).
**Nothing installs a package.** There is no installer, no archive rebuild, no
filesystem transaction and no game launch; building a `.TNT` produces a file and
that is all it does. **The game is not known to read `.TNT` at all.** No asset
type is replaceable: a mod has never been applied to a game, and the repeatable
in-game check on a disposable copy that `arc.md` and `txfl.md` both require has
not run.

Every field below is marked `implemented` (the shipped code reads or writes it
and a committed test pins the behaviour) or `reserved` (present in the format,
carried through, with no meaning assigned to it yet). The `reserved` fields are
`dependencies`, `conflicts` and `runtimeSettings`.

Where a constant in this document disagrees with the shipped code, the code is
the authority and this document is the bug.

## Provenance

- This is an **app-defined format, not a reverse-engineered one.** The game is
  not known to read `.TNT` at all, so unlike the two sibling documents there are
  no real-world files to take measurements from and no decompiled tool to
  consult. Every statement below comes from this repository's own code and tests,
  and the numbers are the format's own constants rather than observations.
- Source of truth: `ModPackage`, `ModManifest`, `ModManifestJson`,
  `ModBuildRecipe`, `ModPackageWriter`, `ModPackageReader`, `ModPackageContents`
  and `GameArchiveLookup`, all in `src/Gizmo86.Core/Packages/`.
- The design that fixed the decisions is
  [the mod package design](../superpowers/specs/2026-09-28-mod-package-design.md).
  It is a design document, not this one, and where the two disagree about the
  code this document wins only because every statement in it was re-checked
  against the source.
- `System.IO.Compression.ZipArchive` is the BCL, so a `.TNT` needs no
  third-party library. `.gitignore` lists `*.TNT` and `*.tnt`, so built packages
  are already ignored.
- `Gizmo86.Core` targets .NET 10, and the `Packages` namespace references only
  the BCL and one sibling namespace: `GameArchiveLookup` uses `ArcArchiveReader`,
  because resolving an asset's **original** hash means opening the game's
  archive. It does not reference `Textures`, and it does not reference
  `GameInstallSnapshot` either — turning a scan result into a
  `ModGameFingerprint` is the CLI handler's job
  (`Program.cs`, `PackageBuild`), not this namespace's. The design spec originally
  said that dependency was `GameInstallSnapshot`; it was wrong, and now reads
  `Archives`, which is what the code does.
- The code uses only ordinary BCL file APIs against paths the caller supplies,
  which is the platform boundary the roadmap asks for: game discovery, backups
  and atomic replacement are supposed to live behind platform adapters and none
  of them is written yet.
- No game asset is stored in this repository. A live test
  (`LiveModPackageTests.APackageCarriesATextureThatStillDecodes`) reads the
  loose texture tree and skips when it is absent; `GIZMO86_FIXTURE_ROOT` and
  `GIZMO86_LOOSE_TREE` point it elsewhere.

## Package layout

```
manifest.json                 one per package, at the ZIP root
payloads/<64 lowercase hex>   one per distinct replacement payload
end of file
```

Nothing else may appear in a package. Every entry path is either exactly
`manifest.json` or exactly `payloads/` followed by 64 lowercase hex characters.

**Payload paths are content-addressed, not named.** The entry name *is* the
SHA-256 of the bytes it holds, so a payload cannot be renamed, cannot collide
with an asset name, and two assets whose replacement bytes are identical share
one entry. That dedup is a consequence of addressing by content, not a special
case in the writer. The exact game name stays in the manifest and never becomes
a filename, which matters because the real names are hostile as paths — the
texture tree holds `b_kg_dirt overlay`, `objects, dirigible, balloon`,
`harryface&pack` and `a_aj_trench_edge.no_alpha`. Path traversal is therefore
impossible by construction rather than by filtering.

## Manifest schema

One `manifest.json` at the ZIP root, schema version 1, written as compact JSON
with no newlines. The exact bytes are part of the format and are asserted as a
literal by `ModManifestJsonTests.SerializedBytesHaveTheExactCanonicalShape`,
so the property order below is the order on the wire:

```json
{"schemaVersion":1,"title":"...","author":"...","version":"...",
 "supportedGame":{"executableSha256":"<64 hex>","indexSha256":"<64 hex>","archives":[]},
 "assets":[],"dependencies":[],"conflicts":[],"runtimeSettings":null}
```

Shown here wrapped for readability; the writer emits it on one line.

| Field | Type | Rules | Status |
| --- | --- | --- | --- |
| `schemaVersion` | int | must equal `1` | implemented |
| `title`, `author`, `version` | string | non-blank | implemented |
| `supportedGame` | object | required; `null` is rejected by the hash guard | implemented |
| `supportedGame.executableSha256` | string | 64 lowercase hex | implemented |
| `supportedGame.indexSha256` | string | 64 lowercase hex | implemented |
| `supportedGame.archives[]` | array | may be empty | implemented |
| `supportedGame.archives[].name` | string | non-blank | implemented |
| `supportedGame.archives[].length` | int | must not be negative | implemented |
| `supportedGame.archives[].sha256` | string | 64 lowercase hex | implemented |
| `assets` | array | may be empty; a `null` element is rejected | implemented |
| `assets[].category` | string | non-blank | implemented |
| `assets[].name` | string | non-blank; the exact game name | implemented |
| `assets[].originalSha256` | string | 64 lowercase hex | implemented |
| `assets[].replacementSha256` | string | 64 lowercase hex | implemented |
| `assets[].payload` | string | must equal `payloads/<replacementSha256>` | implemented |
| `dependencies` | array of string | non-blank entries | **reserved** |
| `conflicts` | array of string | non-blank entries | **reserved** |
| `runtimeSettings` | string or null | opaque; the writer stores whatever a caller passes and the reader hands it back unchanged, but nothing interprets it | **reserved** |

Three rules carry the weight:

- **Hashes are lowercase hex only.** Uppercase is rejected rather than folded,
  so a hash field and its derived payload path cannot disagree in case while
  still comparing equal. A 63-character, 65-character or non-hex value is
  rejected too.
- **`payload` is checked against `replacementSha256`, not trusted.** A manifest
  that points one asset at another asset's payload passes every shape check and
  is refused here.
- **`(category, name)` pairs are unique** within `assets`.

**Unknown properties are ignored.** A producer may add a field for a later
Gizmo86 without this reader refusing the package; `schemaVersion` is the gate
that says whether the reader understands it. An unknown `schemaVersion` is
rejected.

**Property names in a manifest are case-sensitive.** `ModManifestJson` sets no
`PropertyNameCaseInsensitive`, so `Title` is not `title` and is silently
dropped, which then fails the blank-`title` guard. This is the opposite of the
build recipe, below, and the difference is deliberate rather than an oversight.

**Nothing enforces a size limit - not on a string, an entry, or the entry
count, and the reader buffers every entry whole.** This is the one place a
hostile file leaves the documented contract, so it is worth being exact about
what it means. The reader copies the manifest and each payload into a
`MemoryStream` and then holds every payload in memory for the life of the
result. The writer never emits a *deflated* entry, and the reader does not
refuse one: a 9 KB hostile package carrying a single deflated entry was measured
allocating about 23 MiB, so a 1 MB file is on the order of gigabytes. `OutOfMemoryException`
is in neither CLI catch filter, so `package inspect` on such a file can print a
stack trace and exit with a code other than 1. Measured, not hypothesised.

**Accepted for this ticket, deliberately.** Nothing installs a package, the
user chooses the file, and nothing is written - so the blast radius is the
inspecting process, not an installation. Refusing non-stored entries costs one
comparison and removes the only route to amplification, and it belongs in the
commit that makes packages a security boundary (ticket 6), where the entry
counts and sizes get bounded too. What would not be acceptable is leaving this
undocumented, which is why it is here.

## Determinism

Two builds of the same logical package are byte-identical, on any host. That
promise rests on **five** choices applied inside `ModPackageWriter`, plus one
serialisation policy applied in `ModManifestJson`.

| # | Control | Value | Where |
| --- | --- | --- | --- |
| 1 | Compression | stored — `CompressionLevel.NoCompression` | `ModPackageWriter.cs:96` |
| 2 | Entry order | `manifest.json` first, then payloads sorted ordinal by path | `ModPackageWriter.cs:82-85` |
| 3 | Manifest array order | `assets` by `category` then `name` ordinal; `archives` by `name` ordinal; `dependencies` and `conflicts` ordinal | `ModPackageWriter.cs:49-71` |
| 4 | Timestamps | `1980-01-01T00:00:00+00:00` on every entry — the ZIP epoch, and the earliest value `ZipArchiveEntry.LastWriteTime` accepts | `ModPackageWriter.cs:13,97` |
| 5 | Platform byte | the "version made by" host byte in every central-directory entry rewritten to `0` after the archive is closed | `ModPackageWriter.cs:89,119-138` |
| — | Manifest bytes | compact (`WriteIndented = false`), `camelCase`, property order from record declaration order, no floating-point value anywhere in the model | `ModManifestJson.cs:21-27` |

Three of these need justifying.

**Stored, never deflated.** Deflate output is only stable for a given runtime,
so a runtime upgrade could change the bytes. BC1 payloads and `.arc` containers
are already dense and compress poorly, so nothing is lost.

**Control 5 is the cross-platform half.** `ZipArchive` writes the *host's*
value into the high byte of each entry's "version made by" field — `0` on
Windows, `3` on Unix — and the public API gives no way to override it. Left
alone, one byte per entry would make a package built on Windows differ from the
same package built on Linux or macOS. The writer walks the central directory
after closing the archive and rewrites that byte to `0` in every entry, so a
Windows build's bytes are unchanged and only a Unix build's are corrected. No
other byte in the file is touched. The test injects the Unix value and calls the
repair directly, because on a Windows host the byte is already `0` and an
assertion over a freshly built file would pass whether or not the repair exists.

**The sorts are applied by the writer, not by the caller.** A caller cannot
accidentally break determinism by handing over assets in a different order.
Two assets with identical replacement bytes produce one payload entry.

**The design spec's count was wrong and has been corrected.** It said "determinism
rests on four choices" over a five-row table that both omitted the platform byte and
listed a serialiser policy as though the writer applied it. It now reads six choices
with the platform byte present. The count that matches the code is **five writer-side
controls plus one serialisation policy** - and the `JavaScriptEncoder.Default` in that
sixth control deserves singling out, because it decides whether a real asset name like
`harryface&pack` serialises with its ampersand escaped or literal, and therefore
whether two builds of the same package agree.

## Reading and validating

`ModPackageReader.Read` opens the package and, in order:

1. Requires `manifest.json` at the root, exactly once. A second entry of that
   name is rejected.
2. Validates every entry path is `manifest.json` or `payloads/<64-hex>`, and
   rejects a repeated entry name. Content addressing makes traversal impossible
   by construction, but a hand-built hostile ZIP is a real input and the check
   costs one comparison. **Entry names are checked before the manifest is
   parsed**, so a traversal attempt is reported as a traversal attempt rather
   than as whatever the manifest happens to say.
3. Parses the manifest; malformed JSON is rejected.
4. Validates every field, including `schemaVersion`, hash shape, the
   `payload`/`replacementSha256` agreement and duplicate `(category, name)`
   pairs.
5. For each asset, requires its payload to be present, reads it, and compares
   the computed SHA-256 against `replacementSha256`. Several assets may name
   one payload: that is the dedup above, not a conflict.
6. Rejects an **unreferenced** payload as strictly as a missing one — either
   means the manifest and the archive disagree.

Payload verification happens as each payload is read, before the unreferenced
sweep, so a package damaged in two ways at once reports the first fault found.

Everything between opening the archive and finishing the sweep runs inside a
guard that converts a framework failure into `ModPackageException`. A damaged
entry throws from inside the read loop rather than from the `ZipArchive`
constructor, so wrapping only the constructor would leak `InvalidDataException`
and `EndOfStreamException` to the user as a stack trace on a file they were
handed.

**One deliberate asymmetry.** A package read from a `Stream` wraps an
`IOException` as an inner exception, because a read that faults or truncates
partway through *is* a damaged package. A package read from a *path* does not:
the file is opened outside the reader's guard, so a missing or unreadable file
surfaces as `FileNotFoundException` or `IOException` and keeps its own identity.

## Rejection rules

Every fault below throws `ModPackageException` with a message naming what went
wrong. The table below lists the **27 rejections on the read and validate path** - the reader,
the JSON deserialiser and the manifest validator - and no case is reported as a generic
failure.

Those 27 are not the whole picture and should not be added to: the namespace holds **36**
`ModPackageException` throw sites, and the difference is a different kind of thing. The build
path contributes 12 more in the recipe loader, 3 in the archive lookup and 1 in the writer. Those
are refusals of a *recipe* or a *game install*, not of a package, and they are what a
`package build` user actually meets. The two sets do not sum into one number of "package
rejections", which is why they are stated separately.

"payload hash mismatch" and "unreferenced payload" are different problems with
different fixes, so they get different messages.

| # | Rejected | Thrown by |
| --- | --- | --- |
| 1 | not a readable ZIP | `ModPackageReader.cs:21-24` |
| 2 | ZIP structure damaged while reading entry data | `ModPackageReader.cs:41-44` |
| 3 | no `manifest.json` at the root | `ModPackageReader.cs:54-55` |
| 4 | more than one `manifest.json` | `ModPackageReader.cs:56-57` |
| 5 | an entry path that is neither `manifest.json` nor `payloads/<64-hex>` | `ModPackageReader.cs:71-72` |
| 6 | a repeated entry name | `ModPackageReader.cs:73-74` |
| 7 | manifest that is not valid JSON | `ModManifestJson.cs:39-42` |
| 8 | manifest that is JSON `null` | `ModManifestJson.cs:44-45` |
| 9 | unsupported `schemaVersion` | `ModManifestJson.cs:50-54` and `ModManifest.cs:49-53` |
| 10 | `assets` array containing a null entry | `ModManifestJson.cs:80-81` |
| 11 | `supportedGame.archives` array containing a null entry | `ModManifestJson.cs:82-83` |
| 12 | blank or whitespace-only `title`, `author` or `version` | `ModManifest.cs:55-57` |
| 13 | malformed `supportedGame.executableSha256` | `ModManifest.cs:59` |
| 14 | malformed `supportedGame.indexSha256` | `ModManifest.cs:60` |
| 15 | blank `supportedGame.archives[].name` | `ModManifest.cs:63` |
| 16 | negative `supportedGame.archives[].length` | `ModManifest.cs:65` |
| 17 | malformed `supportedGame.archives[].sha256` | `ModManifest.cs:66` |
| 18 | blank `assets[].category` | `ModManifest.cs:71` |
| 19 | blank `assets[].name` | `ModManifest.cs:72` |
| 20 | malformed `assets[].originalSha256` | `ModManifest.cs:73` |
| 21 | malformed `assets[].replacementSha256` | `ModManifest.cs:74` |
| 22 | `assets[].payload` disagreeing with its own `replacementSha256` | `ModManifest.cs:79-84` |
| 23 | duplicate `(category, name)` pair | `ModManifest.cs:87-93` |
| 24 | blank `dependencies[]` or `conflicts[]` entry | `ModManifest.cs:95-98` |
| 25 | a payload an asset references but the package does not hold | `ModPackageReader.cs:101-102` |
| 26 | payload bytes whose SHA-256 is not `replacementSha256` | `ModPackageReader.cs:110-114` |
| 27 | a payload no asset references | `ModPackageReader.cs:125-131` |

Case 2 covers four framework exception types — `InvalidDataException`,
`EndOfStreamException`, `NotSupportedException` and `IOException` — as one
reported fault, because they are one diagnosis. Case 9 is one rule checked in
two places: the read boundary checks it before any field is believed, and the
validator checks it again for callers that build a manifest in memory.

`"assets": null` and `"supportedGame": null` are **not** separate rejections.
They are repaired at the deserialisation boundary — to an empty array and an
empty fingerprint respectively — and then rejected by the ordinary guards above,
naming the offending field. A null *element* inside an array is a different
statement from a null array and is refused at the boundary, naming the array.

**All 27 are asserted on the message**, not merely on the exception type, so each
one proves the right guard produced the failure rather than a neighbour that
happened to throw the same type. That was not true when this file was first
written: eight of them - the JSON `null` manifest, both `supportedGame` hash
shapes, a blank archive name, a negative archive length, a malformed archive
hash, a malformed `replacementSha256` and a blank `dependencies[]` entry - fired
correctly on real input but had no fact isolating them, so deleting any one left
the suite green. They now each have one, mutation-proven.

The distinction that made this worth closing is worth keeping in mind. "The
validator checks it" and "a test proves which message comes out" are different
claims, and for these eight only the first was true. A guard exercised
incidentally, by a neighbouring field check catching the same fixture first, is
covered in the sense that matters least.

## Command line

```
gizmo86 package build <out.TNT> --game <dir> --recipe <path>
gizmo86 package inspect <file.TNT>
```

Arity and position are the whole check. `build` requires exactly **7**
arguments in exactly that order; `inspect` requires exactly **3**. Any other
arity or order falls through to the usage block and exits `2`. Every comparison
is case-insensitive, so `--GAME` is `--game`. Note what that means in practice:
because the flags are matched *by position*, reordering them cannot silently
build the wrong package - the dispatch condition fails and you get the usage
message. The thing that can go wrong quietly is swapping the two flag *values*
while leaving the flags where they are, which builds a package for a different
recipe than the one you named.

| Exit | Meaning |
| --- | --- |
| `0` | success |
| `1` | handled error, one-line message, no stack trace |
| `2` | usage error — wrong verb, wrong arity, or wrong argument order |

Both package handlers return only `0` and `1`; `2` comes from the usage
fall-through, not from inside either handler. They catch `ModPackageException`,
`ArcFormatException`, `IOException`, `UnauthorizedAccessException` and
`ArgumentException`. `ArcFormatException` is on the list because
`GameArchiveLookup` is the only thing on the build path that can throw it.

**`build` takes a recipe file, not per-asset flags:**

```json
{
  "title": "A mod",
  "author": "Someone",
  "version": "1.0.0",
  "assets": [
    { "category": "textures", "name": "quickclaw_body", "replacement": "C:/mods/quickclaw_body.txfl" }
  ]
}
```

A file rather than repeatable `--asset` flags because the real asset names
defeat any flag grammar: they contain spaces, dots, commas and `&`, and an `=`
separator would be ambiguous against both a name and a filesystem path. A
structured file is also reviewable and reproducible.

**The recipe is the opposite of the manifest, and the difference is
deliberate.** A recipe rejects unknown properties outright, because a recipe is
a local file with no version field that never leaves the machine, so an unknown
member cannot be forward compatibility — it can only be a typo such as
`replacements` for `replacement`, which would otherwise produce a package
silently missing an asset. Recipe property names *are* matched
case-insensitively, so `Title` for `title` is accepted. A manifest is a
versioned distributed format gated by `schemaVersion`, so it ignores unknown
properties and is case-sensitive about names. Same JSON shape, opposite trust
models, opposite answers on both axes. Do not "make these consistent" without
reading both.

`package build` derives the game fingerprint from `--game` with the existing
`GameInstallScanner` and resolves each asset's **original** SHA-256 from the
installed game, so neither can be mistyped. Three consequences follow:

- **The category is the archive.** `GameArchiveLookup` appends `.arc` unless the
  category already ends with it, and matches case-insensitively, so `textures`,
  `TEXTURES` and `textures.arc` all resolve. The game truncates archive names
  to eight characters, so the category is often the truncated stem: `characte`
  for `characte.arc`, `animatio` for `animatio.arc`. An unmatched category is
  refused with a message listing the archives the install actually has.
- **A build opens every archive in `data`.** The scanner enumerates by `.arc`
  extension without validating the file, so the fingerprint includes all 20
  files, including the four that are not archives at all (`brush.arc`, `damp.arc`,
  `fade.arc`, `Splash.arc` — see [arc.md](arc.md)). Each is parsed at most once
  per build, because `datasets.arc` is 508,971,491 bytes.
- **`Splash.arc` is capitalised**, and it is the one place the scanner's order
  and the writer's order disagree: the scanner sorts with `OrdinalIgnoreCase`
  and the writer with `Ordinal`, so `Splash.arc` sorts first in the manifest.
  The reference here is the package the writer produces, on any host.

**`package build` cannot populate the reserved fields.** It calls the
six-argument form of `ModPackageWriter.Build`, so every package it writes has
`"dependencies":[]`, `"conflicts":[]` and `"runtimeSettings":null`. The writer
accepts all three; the CLI never supplies them.

`package inspect` prints the manifest summary and each asset, and verifies
every payload, so it exits `1` on a damaged package.

## What a package does not do

- **There is no installer.** Building a package does not apply it. Nothing in
  this repository reads a `.TNT` and writes to a game directory; there is no
  staging area, no backup, no atomic replace and no rollback. The
  transactional installer is `docs/ROADMAP.md` section 6, ticket 6.
- **The game does not read `.TNT`.** The format is app-managed. Dropping a
  package next to the game, or anywhere else, does nothing to it.
- **No asset type is replaceable.** The end-to-end loop this format is a step
  towards — build, apply, see the change in game, disable, restore — has not
  been run. Per `AGENTS.md`, a type is replaceable only after encode/decode
  parity *and* a repeatable in-game check on a disposable copy. Encode/decode
  parity exists for DXT1 textures only; the in-game check has not run.
- **A packaged texture is the same file, not the same pixels.** A live test
  builds a package from a re-encoded `quickclaw_body`, reads it back, and
  asserts two separate things. The container claim is **exact**: the bytes read
  back are the bytes written, byte for byte. The codec claim is
  **lossy-but-close**: re-encoding a game-authored file is not a bijective
  inverse of decoding, because the game chose its own equally valid BC1
  endpoints and ours differ by a hair. Worst per-channel delta **28**, mean
  **0.2921** over 196,608 RGB samples, against budgets of 32 and 0.5 in
  `ReencodeBudget` — figures recorded in `ReencodeBudget.cs` and in
  [txfl.md](txfl.md), not re-measured for this document. The endpoints
  themselves round-trip exactly. The live test asserts only that the delta is
  within budget, so 28 and 0.2921 are not currently machine-checked.
- **`dependencies` and `conflicts` are recorded, not resolved.** Ordering,
  conflict detection and multi-mod resolution are ticket 6 and M6.
- **`runtimeSettings` is a reserved string.** Nothing reads it.

## How these claims were verified

- **The manifest's exact bytes** are asserted as a literal string by
  `ModManifestJsonTests.SerializedBytesHaveTheExactCanonicalShape`, including
  the property order, the compact single-line form and the trailing
  `"runtimeSettings":null`. That literal is what the schema table above was
  transcribed from, so the table cannot drift from the wire format without a
  test failing.
- **Determinism** is pinned by six separate committed facts, not one:
  `BuildingTwiceProducesIdenticalBytes`,
  `InputOrderDoesNotAffectTheOutput` and
  `ContainsOnlyTheManifestAndSortedPayloadEntriesAllStored`. The last asserts
  `entry.Length == entry.CompressedLength` per entry (stored, not deflated), the
  fixed timestamp, `manifest.json` at index 0, and payload entries in sorted
  order — and then asserts that its own two orders actually differ, so the
  ordering assertion cannot pass vacuously if the fixture bytes ever change.
  `SortsTheArchiveFingerprintByName` pins the `Ordinal` comparer by including
  `Splash.arc`; `ManifestArraysAreSortedByIdentity` and
  `SortsDependenciesAndConflicts` cover the other three arrays, each of which
  would otherwise be deletable with the suite still green.
- **The platform-byte repair** is
  `NormalisesThePlatformByteInEveryCentralDirectoryEntry`, which injects the
  Unix value `3` into every central-directory entry, asserts the hostile bytes
  are present, calls the repair, and asserts `0` afterwards.
- **Round trip** is `ModPackageReaderTests.ReadsBackWhatWasBuilt`, which
  compares the manifest as *serialised bytes* rather than as records — a record
  holding `IReadOnlyList` members does not compare equal across instances, so
  record equality would fail for a reason unrelated to the reader.
- **Every rejection is asserted on the *message***, not merely on the exception
  type, so the right guard produced the failure; see *Rejection rules* for what
  each one says. Five entry paths are
  tested as a `[Theory]` — `../evil.txt`, `payloads/nothex`, `payloads/`,
  `manifest.json.bak` and `other/thing.bin`. The damaged-ZIP case is built by
  inflating one entry's claimed compressed size in the central directory, so the
  archive still opens, the entry list is still correct, and the damage surfaces
  only at `Open()` — the shape a constructor-only guard cannot catch. Its
  inner exception is pinned to `InvalidDataException` deliberately: the fixture
  is deterministic, and a fact that stayed vague about which exception arrived
  would keep passing after the framework moved underneath it.
- **Deduplicated packages** get their own read test
  (`ReadsBackAPackageWhoseAssetsShareOnePayload`) because a reader that treats a
  repeated payload *reference* as an error would reject the writer's own output.
- **The live check** is
  `LiveModPackageTests.APackageCarriesATextureThatStillDecodes`, a
  `LooseTreeFact` that skips when the fixture or loose tree is absent.
- **Exit codes and arities** were read from the two dispatch blocks and the
  two handlers in `src/Gizmo86.Cli/Program.cs` directly. The CLI has no
  committed test — `Gizmo86.Core.Tests` is the only test project in the
  solution — so nothing about the command line is machine-checked. The arity
  literals quoted above (`7` for `build`, `3` for `inspect`) and the `return 2`
  they fall through to are the literals in that file.
- **The 20 `.arc` files in `data`**, the 508,971,491 bytes of `datasets.arc`, and
  the four that are not archives were checked on disk on this machine; the four
  names also come from [arc.md](arc.md)'s inventory.

## Open questions

1. **Does anything install a package?** Nothing does. Ticket 6 must stage
   outputs, verify them independently, back up, apply atomically where
   possible, record state, and restore on failure — and none of that is started.
2. **What does `supportedGame` mean at install time?** The fingerprint is
   recorded and validated for shape, but nothing yet compares it against an
   install, so a package built for a different game build is not refused. The
   roadmap's M1 gate requires package validation to reject a wrong game build.
3. **Where do payload bytes go?** The manifest names a category and an exact
   name; deciding which archive entry a blob replaces, and rebuilding that
   archive, is ticket 6. `arc.md` records the open `index.ind` question that a
   replacement would also run into.
4. **Can a `.TNT` reference an asset that does not exist in the target install?**
   The build path cannot produce one, because it resolves the original hash
   from the real archive. A hand-written recipe cannot either. A package from
   another producer could, and no guard refuses it.
5. **Are `dependencies` and `conflicts` the right shape?** Both are reserved
   string lists with no semantics assigned. M6 needs ordered conflict resolution
   at asset identity level, which is a stronger requirement than a list of
   strings.
6. **Does a package round-trip across machines?** The platform byte is
   normalised and every sort is fixed, so the bytes are. The M1 and M6 gates
   still require building the same package on Windows, macOS and Linux and
   comparing hashes, and that has not been run.
7. ~~**Eight rejection guards have no committed test.**~~ **Closed.** All eight
   now have a fact asserting which message each one produces, and each was
   mutation-proven: removing its guard turns that fact red and leaves the other new
   the suite green. With them, all 27 rejections in the table above are
   message-asserted. Listed here rather than deleted, because the shape of the
   gap is worth remembering: all eight guards threw correct messages the whole
   time, and the suite was still able to lose any of them silently.

Each of the first four needs a repeatable in-game check on a disposable copy
before any asset type is declared replaceable.
