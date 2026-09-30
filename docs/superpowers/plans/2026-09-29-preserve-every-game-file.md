# Preserve Every Game File Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every file in the game's data directory survives an export byte-for-byte, and the four image files the game keeps behind `.arc` names can be decoded, viewed, and re-encoded in their exact original shape.

**Architecture:** Part 1 fixes a real data-loss bug — `AssetExporter` filters to archives with a non-null category, so the four non-archives are dropped before anything reads them. Parts 2 and 3 add BCL-only decoders and writers for the two image formats the game actually uses, each derived from the installed bytes rather than from a published specification, because both contradict their own headers. Part 4 adds a `verify` command that turns "preserved" into a checked fact.

**Tech Stack:** .NET 10 (`net10.0`, SDK 10.0.401), xUnit v3 4.0.1. No new packages. `StbImageSharp` 2.30.16 is already a Core dependency and gains its first real caller here.

**Spec:** `docs/superpowers/specs/2026-09-29-catalog-browser-texture-previews-design.md`, and the measurements below, which are the authority for the two formats.

## Measured facts these tasks are built on

Every number here was read from the installed game at `D:\Games\Pitfall - TLE\Game\data`. **Do not re-derive them; do not trust a published spec over them.** Both formats contradict their own headers, and the contradictions are the whole reason these are written from the bytes.

### `brush.arc` and `Splash.arc` — 24-bit `BI_RGB` BMP

| field | value |
|---|---|
| file header | 14 bytes, `pixelOffset = 54` |
| info header | 40 bytes (`BITMAPINFOHEADER`) |
| geometry | `brush.arc` 64x64, `Splash.arc` 512x512 |
| planes / bpp / compression | 1 / 24 / 0 (`BI_RGB`, uncompressed) |
| row order | bottom-up |
| row stride | `(width * 3 + 3) & ~3` — **0 padding bytes at both these widths**, since 192 and 1536 are already multiples of 4 |
| size check | `14 + 40 + height * stride` = **12,342** and **786,486** — both exact |
| pixels | B, G, R, no alpha byte |

### `damp.arc` and `fade.arc` — 8-bit greyscale in a Targa 2.0 container

| offset | bytes | meaning |
|---|---|---|
| 0–17 | 18-byte header | `id_length=0`, `colour_map_type=0`, `image_type=3`, `128x128`, `pixel_depth=8`, `descriptor=0x08` |
| 18–16401 | 16,384 | **128x128 greyscale, one byte per pixel**, bottom-up |
| 16402–16427 | 26 | a **Targa 2.0 footer**: `extension_area_offset = 0`, `developer_area_offset = 0`, `developer_directory = "TRUEVISION-XFILE\0"` |

An earlier draft of this plan claimed the last 26 bytes were 8 zero bytes of 4-byte alignment
padding followed by the 18-byte string. **That is wrong** and was corrected by measurement:
the footer starts at 16,402, and `16402 mod 4 = 2`, so it is not aligned to anything. It is the
standard Targa 2.0 footer, and the file is a Targa 2.0 container whose *image* is 8-bit
greyscale — the `image_type=3` claims uncompressed true-colour, which contradicts
`pixel_depth=8`, and that contradiction is the game's error rather than a non-Targa format.

The one trap that remains, and the reason this is written from the bytes: **`image_type=3`
combined with `pixel_depth=8` is self-contradictory**, and a reader that trusts `image_type`
would read 3 bytes per pixel and get garbage. A validator that demands the header agree with
itself would reject both real files. Read `pixel_depth` and believe it.

`damp.arc` and `fade.arc` differ in 15,948 of 16,428 bytes, so the two are distinct images, not copies.

## Global Constraints

- `D:\Games\Pitfall - TLE` is **strictly read-only**. Read it; never write to it. Every artifact goes under `$env:TEMP` and is deleted when done. Never commit game assets.
- No new packages. `Gizmo86.Core` keeps exactly one dependency, `StbImageSharp` 2.30.16, and gains no others. Both writers are BCL-only.
- `Gizmo86.Core` stays free of any Avalonia reference.
- Line endings LF, UTF-8 without BOM. Verify committed blobs with `git cat-file blob`.
- Comment style: state a mechanism or a measurement, never narrate the change. **No comment may assert a field value, a byte count or a format rule that was not read from the installed file or from the code.** This plan has produced several falsified claims already, all caught in review; that is the defect class most likely to recur.
- The game ships an **ImageCube** or similar `.arc` variant on other platforms. Anything derived from the PC install is PC-specific and must be labelled as such.
- Build: `dotnet build Gizmo86.sln -c Release`. Test gate: `dotnet test src/Gizmo86.Core.Tests` (Debug — the Release test wrapper is flaky here). A fresh Release build emits 3 pre-existing warnings (`AssetIndexReader.cs` CA2014 and two xUnit2031); "0 warnings" would be wrong.
- Live tests use the `GameFixture` / `[GameFact]` pattern, which skips cleanly when the install is absent. Follow `GameFixture.cs` and `LiveTxflParityTests.cs` for the shape.
- Do not touch the completed plans under `docs/superpowers/plans/`. They are history.

---
### Task 1: Stop dropping the four non-archives

The data-loss bug. Nothing else in this plan matters until it is fixed.

**Files:**
- Modify: `src/Gizmo86.Core/Export/AssetExporter.cs:34` (the `readable` filter) and the export loop at ~50-72
- Modify: `src/Gizmo86.Core/Archives/AssetCategory.cs` if a category name is needed
- Test: `src/Gizmo86.Core.Tests/Export/AssetExporterTests.cs`

**Interfaces:**
- Consumes: `GameDataCatalog.Discover(dataDirectory)` → `IReadOnlyList<ArchiveDiscovery>`, whose `Category` is `null` for a file that is not an archive.
- Produces: raw artifacts for the four non-archives, in the manifest, under a real category. Tasks 2–4 and the slice 1 browser consume them.

- [ ] **Step 1: Write the failing test**

`AssetExporter` currently does `var readable = discoveries.Where(d => d.Category is not null)`. Add to `AssetExporterTests`:

```csharp
    [Fact]
    public void NonArchiveFilesAreExportedVerbatim()
    {
        // The game keeps four image files behind .arc names - brush.arc and Splash.arc are
        // 24-bit BMPs, damp.arc and fade.arc are 8-bit greyscale. They are not archives, so
        // the exporter filtered them out and they were silently absent from a whole-game
        // export. They are the files most worth preserving, so this pins that they land.
        var data = WriteDataDir(
            ("brush.arc", GameFixtureFiles.BrushArc),
            ("Splash.arc", GameFixtureFiles.SplashArc));

        var artifacts = AssetExporter.Export(data, _out, new ExportOptions(WritePng: false, WriteDds: false));

        var brush = Assert.Single(artifacts, a => a.Archive == "brush.arc");
        Assert.Equal(ExportConversions.FormatRaw, brush.Format);
        Assert.Equal(12_342, brush.Size);
        Assert.Equal(GameFixtureFiles.BrushArc.Length, File.ReadAllBytes(Path.Combine(_out, brush.RelativePath)).Length);
    }
```

That helper shape is a sketch. **Read `AssetExporterTests.cs` first** and use the fixture helpers it already has rather than inventing `WriteDataDir` or `GameFixtureFiles`. If a non-archive file cannot be expressed with the existing helpers, build the smallest one that can and say so.

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: FAIL — `Assert.Single` finds no artifact for `brush.arc`, because the exporter never considered it. That is the bug, demonstrated.

- [ ] **Step 3: Decide and record the category**

A non-archive has `Category: null`, and the exporter's own comment at line 30 explains that a null category is dropped on purpose. The four files are images the game displays, so give them a real category. `AssetCategory` lives at `src/Gizmo86.Core/Archives/AssetCategory.cs` — read it and follow its existing shape. Two defensible choices; pick one and write down which and why:

- one category for all four, since they are all standalone display images; or
- categories per format, so `BMP` and the greyscale format stay distinct as the codecs land.

Prefer the first if the category is meant to describe *where the game uses the file* rather than *what codec reads it*. The format is already recorded per artifact by the detector's future work, and a category per codec would fragment four files into two nearly-empty directories.

- [ ] **Step 4: Export the non-archives verbatim**

`AssetExporter` opens each archive with `ArcArchiveReader` at line 63, which will throw on a BMP. So the non-archives need their own path: for a discovery with a null-or-image category, copy the file's bytes straight through and record a raw artifact with the correct size, SHA-256 and CRC. Do **not** route them through `ArcArchiveReader` and do not try to parse them as archives.

Two details that matter:

- The artifact's `StoredCrc` is the **archive CRC-32**, which does not exist for a non-archive. Read `ExportArtifact` and decide what goes in that column for these four — `null` if the type allows it, otherwise record the file's own CRC-32 and say in a comment that it is the file's CRC, not an archive's. **Do not invent a value that looks like an archive CRC.**
- `Relative(category, target)` should be the file's own name, not `entry.Name + ".png"` and friends.

- [ ] **Step 5: Run the tests**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: green. The new fact passes and the existing `LiveExportTests` / `AssetExporterTests` facts still do — check specifically that no fact asserted the non-archives were *absent*, because that assertion is now wrong by design. If one does, update it and say so in your report; do not delete it silently.

- [ ] **Step 6: Prove it against the real game**

```bash
$out = Join-Path $env:TEMP ("gizmo86-preserve-" + (Get-Date -Format 'HHmmss'))
dotnet run --project src/Gizmo86.Cli -- export 'D:\Games\Pitfall - TLE' --out $out --formats raw
```

Expected: **16,326** raw files, not 16,322 — the four non-archives are now included. Confirm all four exist and that each is **byte-identical** to the install:

```powershell
foreach ($n in 'brush.arc','Splash.arc','damp.arc','fade.arc') {
  $src = "D:\Games\Pitfall - TLE\Game\data\$n"
  $dst = Get-ChildItem $out -Filter $n -Recurse | Select-Object -First 1
  "{0}: {1}" -f $n, ((Get-FileHash $src -Algorithm SHA256).Hash -eq (Get-FileHash $dst.FullName -Algorithm SHA256).Hash)
}
```

All four must print `True`. Then delete `$out`.

- [ ] **Step 7: Commit**

```bash
git add -A src
git commit -m "fix(export): stop dropping the game's non-archive image files"
```

---
### Task 2: BCL BMP decode and encode, built to the game's bytes

**Files:**
- Create: `src/Gizmo86.Core/Images/BmpImage.cs` (decode)
- Create: `src/Gizmo86.Core/Images/BmpWriter.cs` (encode)
- Create: `src/Gizmo86.Core.Tests/Images/BmpCodecTests.cs`
- Create: `src/Gizmo86.Core.Tests/Images/LiveBmpRoundTripTests.cs`

**Interfaces:**
- Consumes: nothing. This is the first BCL codec.
- Produces: `public static class BmpImage` with `public static Rgba32Image Decode(ReadOnlySpan<byte> file)` and `public static byte[] Encode(in Rgba32Image image)`; `public static class BmpWriter` with `public static byte[] Write24(in Rgba32Image image)`. Tasks 3 and 4 consume these.
- Use a small `Rgba32Image` record — `int Width`, `int Height`, `byte[] Rgba` — or the existing `TxflTexture` shape if it fits. **Read `TxflCodec.cs` and `TxflTexture` before inventing a type**, and prefer reusing what is there.

- [ ] **Step 1: Write the failing round-trip test against the real files**

This is the acceptance criterion, and it is a byte-exactness test, not a similarity test:

```csharp
public class LiveBmpRoundTripTests
{
    // The acceptance criterion for this codec: decode a real game BMP and re-encode it to
    // the same bytes. The game writes 14 + 40 + height*stride with 24-bit BI_RGB, bottom-up,
    // BGR byte order, and a stride padded to 4 - so a writer built to the published spec and a
    // writer built to these bytes are indistinguishable here, and a writer that gets the
    // padding or the row order wrong is not. 14 + 40 + 64*192 = 12,342 and
    // 14 + 40 + 512*1536 = 786,486, which is the size of each file on disk.
    [GameTheory]
    [InlineData("brush.arc", 64, 64, 12_342)]
    [InlineData("Splash.arc", 512, 512, 786_486)]
    public void ReEncodingAGameBmpReproducesItExactly(string name, int width, int height, int size)
    {
        var fixture = GameFixture.Discover();
        byte[] original = File.ReadAllBytes(fixture.ArchivePath(name));

        Assert.Equal(size, original.Length);

        var image = BmpImage.Decode(original);
        Assert.Equal(width, image.Width);
        Assert.Equal(height, image.Height);

        Assert.Equal(original, BmpWriter.Write24(image));
    }
}
```

- [ ] **Step 2: Run it to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: compile error — `BmpImage` and `BmpWriter` do not exist.

- [ ] **Step 3: Implement the decoder**

`BmpImage.Decode` must:

- require the `BM` signature, a 40-byte info header, `planes == 1`, and 24 bits per pixel;
- read `width`, `height` (positive; a negative height means top-down rows and must be rejected with a clear message rather than silently mishandled), `compression == 0`;
- compute `stride = (width * 3 + 3) & ~3` and **skip the padding bytes** — at 64 and 512 wide there are none, but a writer that assumes that will corrupt any other width, so implement the general case;
- read rows **bottom-up**, converting BGR to RGBA with alpha 255;
- throw a specific exception type (follow `TxflException`'s shape) carrying the offset and a message naming the actual field value, matching how the rest of Core reports format problems.

Also decode 32-bit `BI_RGB` and `BI_BITFIELDS` if it is cheap — `StbImageSharp` in Core can already read those, so a cheap path keeps the codec useful for our own PNG-adjacent work. Do not build a general BMP parser; 24-bit `BI_RGB` is what the game uses, and the guard clauses above should reject the rest with a legible message.

- [ ] **Step 4: Implement the writer**

`BmpWriter.Write24` must emit exactly: 14-byte file header with `pixelOffset = 54`, 40-byte `BITMAPINFOHEADER` with `width`, `height`, `planes = 1`, `bpp = 24`, `compression = 0`, the correct `imageSize` and the file's own size, then bottom-up rows of BGR with stride padding. Write the `biSizeImage` and file-size fields rather than leaving them zero — `Splash.arc` has `imageSize = 0`, but a writer that copies that is propagating a shortcut in the game's own file. **Say in a comment that the game's file leaves it zero and that we fill it, and that this is a deliberate difference, not a round-trip bug** — and if filling it makes the byte-equality test fail, that is the test telling you the game really does write zero. Resolve it explicitly rather than papering over it.

- [ ] **Step 5: Run the tests**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: green, including the two live round-trip facts. **If the byte-equality test fails, that is the codec being wrong, not the test.** Compare the two byte arrays and report the first differing offset — the answer is in there (padding, row order, or a header field).

Add synthetic tests alongside the live ones for the cases the game does not cover: a width needing padding (e.g. 3 or 5 wide, where `stride > width*3`), a 1x1 image, and a rejection for each malformed field.

- [ ] **Step 6: Commit**

```bash
git add -A src
git commit -m "feat(core): decode and encode the game's 24-bit BMP"
```

---
### Task 3: BCL codec for the game's 8-bit greyscale images

**This is the risky one and deserves the most scepticism.** The header claims Targa 2.0 uncompressed true-colour; the data is 8-bit greyscale with a trailing extension string. A writer built to the published specification would produce a file the game cannot read. Build to the bytes, and let the round-trip test be the specification.

**Files:**
- Create: `src/Gizmo86.Core/Images/GreyscaleImage.cs` (decode)
- Create: `src/Gizmo86.Core/Images/GreyscaleWriter.cs` (encode)
- Create: `src/Gizmo86.Core.Tests/Images/GreyscaleCodecTests.cs`
- Create: `src/Gizmo86.Core.Tests/Images/LiveGreyscaleRoundTripTests.cs`

**Interfaces:**
- Consumes: the `Rgba32Image`-shaped type settled in Task 2.
- Produces: `public static class GreyscaleImage` with `public static (int Width, int Height, byte[] Levels) Decode(ReadOnlySpan<byte> file)` and `public static class GreyscaleWriter` with `public static byte[] Write(int width, int height, ReadOnlySpan<byte> levels, ReadOnlySpan<byte> extension)`.

- [ ] **Step 1: Write the failing round-trip test**

```csharp
public class LiveGreyscaleRoundTripTests
{
    // damp.arc and fade.arc are named .arc, claim Targa 2.0 in their 18-byte header, and are
    // neither an archive nor Targa: image_type=3 says uncompressed true-colour while
    // pixel_depth=8 says one byte per pixel, and the data really is 128x128 greyscale. The
    // file is then 8 zero bytes of 4-byte alignment padding followed by the 18-byte string
    // "TRUEVISION-XFILE.\0". A spec-conformant writer drops that string and misreads the
    // pixel width, and produces a file the game will not read. Reproducing the game bytes
    // exactly is the only acceptable proof that the format was read rather than assumed.
    [GameTheory]
    [InlineData("damp.arc")]
    [InlineData("fade.arc")]
    public void ReEncodingAGameGreyscaleImageReproducesItExactly(string name)
    {
        var fixture = GameFixture.Discover();
        byte[] original = File.ReadAllBytes(fixture.ArchivePath(name));

        Assert.Equal(16_428, original.Length);

        var image = GreyscaleImage.Decode(original);
        Assert.Equal(128, image.Width);
        Assert.Equal(128, image.Height);
        Assert.Equal(128 * 128, image.Levels.Length);

        Assert.Equal(original, GreyscaleWriter.Write(image));
    }
}
```

- [ ] **Step 2: Run it to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: compile error — the two types do not exist.

- [ ] **Step 3: Implement the decoder to the measured layout**

Parse and validate, in this order, each with a legible error naming the offset and the value found:

1. the 18-byte header: `id_length == 0`, `colour_map_type == 0`, `image_type == 3`, width and height, `pixel_depth == 8`, and a descriptor with no top-down bit (0x08 on these files);
2. exactly `width * height` level bytes;
3. skip to the next 4-byte boundary — 8 zero bytes here;
4. read the trailing extension string up to its NUL terminator, and **return it**, because a writer cannot reproduce the file without it.

**Do not validate the header's self-consistency by rejecting it.** The header lies: `image_type=3` with `pixel_depth=8` is exactly what the game ships. A validator that demands they agree would reject both real files. Accept the measured combination, and comment why.

- [ ] **Step 4: Implement the writer**

Emit the same 18 header bytes with the same field values, the levels bottom-up, the 4-byte alignment padding, and the extension string. **The padding and the string are not optional** — omitting either fails the round-trip, which is the point.

- [ ] **Step 5: Run the tests, and believe the failure if there is one**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: green. If the byte-equality test fails, **do not adjust the expectation.** Dump the first differing offset and work out which of the four regions it falls in: header, levels, padding, or the trailing string. Report what you found. This task is the one most likely to need a second round, and a wrong answer here is a codec that silently corrupts the game's images.

Add a synthetic test for a dimension whose level data is not already 4-byte aligned, since both real files happen to be.

- [ ] **Step 6: Commit**

```bash
git add -A src
git commit -m "feat(core): decode and encode the game's 8-bit greyscale images"
```

---
### Task 4: A `verify` command that proves preservation

**Files:**
- Create: `src/Gizmo86.Core/Export/PreservationVerifier.cs`
- Create: `src/Gizmo86.Core.Tests/Export/PreservationVerifierTests.cs`
- Modify: `src/Gizmo86.Cli/Program.cs` (a new `verify` verb)
- Modify: `docs/formats/arc.md`, `docs/formats/txfl.md`, `docs/ROADMAP.md`, `docs/RESEARCH.md`

**Interfaces:**
- Consumes: `AssetExporter.Export`, `BmpImage`, `GreyscaleImage`, `GameInstallScanner`.
- Produces: `public static class PreservationVerifier` with `public static PreservationReport Verify(string dataDirectory, string exportDirectory)`; a `gizmo86 verify <game-dir> --out <dir>` verb; a test class per the brief below.

- [ ] **Step 1: Write the failing test**

`PreservationVerifierTests` should cover, in order of increasing value:

- a synthetic data directory with one archive and one non-archive, exported then verified, reporting every file matched;
- a **tampered** export — one byte flipped in one file — reporting that file as mismatched by name and not stopping at the first failure;
- a missing file reported as missing rather than mismatched;
- `[GameFact]` against the install: every one of the 16,326 files matches, and the four non-archives round-trip through their codecs byte-exactly.

- [ ] **Step 2: Run it to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: compile error — `PreservationVerifier` does not exist.

- [ ] **Step 3: Implement the verifier**

Export into a temporary directory, then walk the game's data directory and compare every file by SHA-256. **Report every difference rather than throwing on the first**, because a verifier that stops early tells you one problem when there are five.

Return a record carrying the counts (total, matched, mismatched, missing) and the list of problems with each file's name, expected hash and actual hash. Use the existing `note` callback style the exporter already uses rather than inventing a reporting channel.

For the four non-archives, additionally decode and re-encode and compare against the original, so the codecs are covered by the same command a user would run.

- [ ] **Step 4: Wire the CLI verb**

`gizmo86 verify <game-dir> --out <dir>`, following the hand-rolled parsing style the other verbs use. A clean run prints a one-line summary and exits 0; any mismatch prints each offending file and exits non-zero. Do not add this to the `export` verb — verification is a distinct question and deserves its own verb.

- [ ] **Step 5: Run it against the real game**

```bash
dotnet run --project src/Gizmo86.Cli -- verify 'D:\Games\Pitfall - TLE' --out "$env:TEMP\gizmo86-verify"
```

Expected: `16,326 files, 16,326 matched, 0 mismatched, 0 missing` and exit 0. If the count is 16,322, Task 1 did not land. Report the actual line.

- [ ] **Step 6: Document it**

`docs/formats/arc.md` gains the four non-archives' real formats — the BMP layout and the greyscale layout, each with the size arithmetic that confirms it — and states plainly that the latter is **not** Targa despite its header, with the byte evidence. `docs/ROADMAP.md` records the preservation guarantee and the `verify` verb. `docs/RESEARCH.md` gets an index row. Add the verb to `README.md`'s command list, which is the only place the CLI's verbs are listed.

- [ ] **Step 7: Commit**

```bash
git add -A src docs README.md
git commit -m "feat(verify): prove every exported file matches the install"
```

---
## Final Gate

- [ ] `dotnet test src/Gizmo86.Core.Tests` — green, no unexplained skips.
- [ ] `dotnet build Gizmo86.sln -c Release` — 0 errors, 3 pre-existing warnings, no more.
- [ ] `dotnet run --project src/Gizmo86.Cli -- verify 'D:\Games\Pitfall - TLE' --out "$env:TEMP\gizmo86-final"` — 16,326 of 16,326, exit 0.
- [ ] `git status` — clean apart from ignored `.superpowers/`.
- [ ] `git grep -n -i "targa" -- src` — every hit describes the **container** accurately. `damp.arc` and `fade.arc` *are* Targa 2.0 files (an 18-byte Targa header plus a 26-byte Targa 2.0 footer); what is wrong with them is one header field, `image_type = 3` claiming uncompressed true-colour against `pixel_depth = 8`. A hit saying otherwise is the failure. Note that five of these hits predate this plan (`Program.cs:793`, `arc.md:183-184`, the 2026-09-26 spec), so sweep all of them rather than only the ones this plan added.

## Out of Scope

Write-back (saving a modified asset in its original format) is the next slice and depends on all four tasks here. So is the `.arc` *rebuild* path for the non-archives: a replaced `brush.arc` is a plain BMP, not an archive, and the archive writer has no opinion about it. Also out of scope: 32-bit BMP variants, RLE Targa, and any platform other than PC.
