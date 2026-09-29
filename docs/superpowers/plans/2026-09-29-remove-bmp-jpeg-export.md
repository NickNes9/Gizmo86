# Remove BMP and JPEG Export Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Remove BMP and JPEG export, so the tool writes raw, PNG and DDS only — and remove the imaging packages that existed solely to encode those two formats.

**Architecture:** `Gizmo86.Core` ends with **one imaging package, decode-only**: `StbImageSharp`, promoted from the test project to production, because the game ships BMPs (`brush.arc`, `Splash.arc`) that slice 1's preview pane will display and nothing else in the tree can decode them. `StbImageWriteSharp` is deleted — it existed only to encode the BMP and JPEG this plan removes. PNG already goes through the BCL-only `PngWriter`; with the other two formats gone, the `ImageExporter` façade would wrap a single method, so it is deleted and `PngWriter` gains an `Encode` returning `byte[]`. `ExportOptions` loses two flags, `ExportConversions` loses two format ids and one conversion id, and the CLI accepts `raw,png,dds`.

**Tech Stack:** .NET 10 (`net10.0`, SDK 10.0.401), xUnit v3 4.0.1 with the Microsoft.Testing.Platform runner. One package removed (`StbImageWriteSharp`), one moved from test to production (`StbImageSharp`, same version). None added.

**Spec:** `docs/superpowers/specs/2026-09-29-catalog-browser-texture-previews-design.md` — § "Scope change — BMP and JPEG export removed" is the authority for this plan. The § "Slice 0 — drop ImageSharp" section is superseded in part and kept only as history.

## Why this is not a small deletion

Slice 0 migrated three formats off ImageSharp. Two of them were never wanted, and the migration is now mostly thrown away. That is fine — but the plan must not leave a half-removed dependency behind, in either direction. `StbImageWriteSharp` is referenced by `ImageExporter` alone and goes with it. `StbImageSharp` is referenced by `StbImages` and two test files alone today, but it is **not** dead: it is the only thing in the tree that can decode a BMP, and the game ships two of them.

## The line this plan draws

**Writing** an image format and **reading** one are separate decisions, and only the writing is unwanted.

| | Status |
|---|---|
| Write PNG | Kept — `PngWriter`, BCL only, no package |
| Write BMP | **Deleted.** Never wanted. `StbImageWriteSharp` goes with it. |
| Write JPEG | **Deleted.** Never wanted. |
| Write DDS | Kept — verbatim DXT payload wrapper, converts no pixels |
| Read BMP | **Kept.** `StbImageSharp` moves to production so slice 1 can show `brush.arc` and `Splash.arc`. |
| Write DDS → read DDS | n/a — the payload is the game's own |

## Global Constraints

- Target `net10.0`; SDK pinned at 10.0.401. Inline `PackageReference`; no central package management.
- `D:\Games\Pitfall - TLE` is read-only. Every live check reads it; every artifact is written under `$env:TEMP` and deleted afterwards.
- Line endings LF, UTF-8 without BOM (`.gitattributes` `* text=auto eol=lf`). A previous task in this series introduced CRLF by accident — check.
- `Gizmo86.Core` must stay free of any Avalonia reference.
- Comment style follows the surrounding code: state a mechanism or a measurement, never narrate the change. **No comment may assert a number or a mechanism that was not measured or read.** Three false comments were written and caught during slice 0; that is the defect class this plan is most likely to repeat.
- Build: `dotnet build Gizmo86.sln -c Release`. Test gate: `dotnet test src/Gizmo86.Core.Tests` (Debug — the Release test wrapper is flaky in this environment).
- Commit style follows the log: lowercase, terse, one area per commit (`refactor(core):`, `feat(cli):`, `test(core):`, `docs:`).
- Do not touch the two completed plans under `docs/superpowers/plans/`. They are the record of what was decided at the time; rewriting them would be falsifying history.

## Do Not Remove

These mention BMP or JPEG and are about **the game's own data**, not our encoders. They must survive untouched:

- `ArcArchiveReaderTests.cs` — a `BM` header used to prove a non-ARC file is rejected.
- `AssetCategoryTests.cs` — `Splash.arc` (512x512 BMP) and `brush.arc` (64x64 BMP) are the game's files.
- `GameDataCatalogTests.cs` — the `bedrock.bmp.arc` fixture name.
- `docs/formats/arc.md`'s existing note about the game's 24-bit `brush.arc` / `Splash.arc` BMPs.
- Slice 1's plan to give `AssetFormatDetector` a BMP case, so those two files classify as images rather than broken archives.

---
### Task 1: `PngWriter.Encode`, and delete `ImageExporter`

**Files:**
- Modify: `src/Gizmo86.Core/Textures/Encoding/PngWriter.cs`
- Modify: `src/Gizmo86.Core/Export/AssetExporter.cs:136-141`
- Delete: `src/Gizmo86.Core/Textures/Encoding/ImageExporter.cs`
- Test: `src/Gizmo86.Core.Tests/PngWriterTests.cs`

**Interfaces:**
- Consumes: `PngWriter.WritePng(Stream, int, int, ReadOnlySpan<byte>)`, which exists.
- Produces: `public static byte[] PngWriter.Encode(int width, int height, ReadOnlySpan<byte> rgba32)` — encodes to a PNG in memory. Tasks 2-5 call this. `ImageExporter` ceases to exist; nothing references it after this task.

- [ ] **Step 1: Write the failing test**

Add to `PngWriterTests`:

```csharp
    [Fact]
    public void EncodeReturnsTheSameBytesAsWritingToAStream()
    {
        int width = 6, height = 4;
        byte[] rgba = new byte[width * height * 4];
        for (int i = 0; i < rgba.Length; i++)
            rgba[i] = (byte)(i * 17);

        using var buffer = new MemoryStream();
        PngWriter.WritePng(buffer, width, height, rgba);

        Assert.Equal(buffer.ToArray(), PngWriter.Encode(width, height, rgba));
    }

    [Fact]
    public void EncodeRejectsBadArguments()
    {
        // The argument contract has to survive the move, and the height case matters
        // separately from the width case: ValidateArguments picks which of the two to name
        // in ParamName, and only the width half is covered elsewhere in this file. The
        // ParamName is asserted, not just the exception type: Assert.Throws<T> matches the
        // type only, so without it a ValidateArguments that always named "width" would pass.
        Assert.Throws<ArgumentOutOfRangeException>("width", () => PngWriter.Encode(0, 4, new byte[16]));
        Assert.Throws<ArgumentOutOfRangeException>("height", () => PngWriter.Encode(4, 0, new byte[16]));
        Assert.Throws<ArgumentException>(() => PngWriter.Encode(4, 4, new byte[15]));
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: a compile error — `PngWriter` has no `Encode`. That is the correct red.

- [ ] **Step 3: Implement `Encode`**

In `PngWriter.cs`, add next to the two `WritePng` overloads:

```csharp
    // The in-memory form, for callers that need bytes rather than a file: the exporter hands
    // artifacts to the manifest as byte arrays, and slice 1's preview pane needs the same.
    public static byte[] Encode(int width, int height, ReadOnlySpan<byte> rgba32)
    {
        using var buffer = new MemoryStream();
        WritePng(buffer, width, height, rgba32);
        return buffer.ToArray();
    }
```

Validation happens inside `WritePng`, so `Encode` inherits it — that is what makes the second test pass without duplicating the checks.

The compression level is an open trade that predates this work and is not settled here: `WritePng` uses `ZLibStream(CompressionLevel.SmallestSize)`, which measured 2.3x slower than `CompressionLevel.Optimal` for 1.07% smaller output over the 1,703 textures this tool exports. Both figures, and the reasoning, are in `docs/formats/txfl.md` § Encoders. If you change the level, every exported PNG byte and every PNG artifact's manifest hash changes; raw and DDS artifacts are byte-for-byte unaffected.

- [ ] **Step 4: Point `AssetExporter` at it and delete `ImageExporter`**

In `AssetExporter.cs`, the PNG branch becomes:

```csharp
            if (options.WritePng)
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".png",
                    ExportConversions.FormatPng,
                    PngWriter.Encode(texture.Header.Width, texture.Header.Height, texture.Rgba32),
                    ExportConversions.Raster, alphaDropped: false, artifacts, writtenKeys);
```

Add `using Gizmo86.Core.Textures.Encoding;` if it is not already present. Then delete `ImageExporter.cs`. Leave the BMP and JPEG branches in place — Task 2 removes them, and the file does not compile without them being reachable until then, so do not delete them in this task.

- [ ] **Step 5: Diagnose the expected compile failures**

Run: `dotnet build Gizmo86.sln -c Release`

Expected: the solution does **not** compile, and it is not a single-task fixable state. `AssetExporter.cs` still has its `WriteBmp` and `WriteJpeg` branches — Task 2 owns them — and those call the type you just deleted, so **`Gizmo86.Core` is red from here on**. Because the Core project fails, the test project is never compiled, so you will not see the `ImageExporterTests` or `LiveImageExporterParityTests` errors at this point either; they surface in Task 4.

Your check is therefore: **every error is `CS0103: The name 'ImageExporter' does not exist`, and every one of them is either in `AssetExporter.cs` or in one of the two test files.** If any error names a different missing symbol, or appears in a file outside those three, you have found a caller this task did not anticipate — stop and report BLOCKED with the file and line.

Expect roughly 18 errors in total: 3 in `AssetExporter.cs` (the BMP and JPEG branches) and 15 in the two test files. **The two test files will not appear in a build at all**, because their project is downstream of the red Core project — so get their count from `git grep -n ImageExporter -- src/Gizmo86.Core.Tests/ | Measure-Object -Line`, and label it as a grep count rather than a build result. Do not present a grep count as a build tally. (That grep also matches the class declaration and comment lines, so subtract them rather than quoting its raw total.)

You cannot run the test suite this task, so you cannot demonstrate the new `PngWriterTests` facts passing in-tree. Prove them another way — a scratch copy of the sources outside the repo is acceptable — and record the evidence in your report. The green gate for the suite is Task 4.

- [ ] **Step 6: Commit**

```bash
git add -A src/Gizmo86.Core
git commit -m "refactor(core): fold the PNG facade into PngWriter.Encode"
```

---
### Task 2: Prune `ExportOptions`, `ExportConversions` and `AssetExporter`

**Files:**
- Modify: `src/Gizmo86.Core/Export/ExportOptions.cs`
- Modify: `src/Gizmo86.Core/Export/ExportConversions.cs`
- Modify: `src/Gizmo86.Core/Export/AssetExporter.cs:110-190`
- Test: `src/Gizmo86.Core.Tests/Export/AssetExporterTests.cs`

**Interfaces:**
- Consumes: `PngWriter.Encode` from Task 1.
- Produces: `public sealed record ExportOptions(bool WritePng, bool WriteDds, bool WriteManifest = true)`. Task 3 constructs it positionally, so the parameter order is load-bearing.
- Produces: `ExportConversions` keeps `FormatRaw`, `FormatPng`, `FormatDds`, `Raster`, `Dds`. `FormatJpeg`, `FormatBmp` and `Jpeg` are gone.

- [ ] **Step 1: Write the failing test**

In `AssetExporterTests`, replace the JPEG test with one that pins the new option shape and the absence of the removed formats:

```csharp
    [Fact]
    public void EveryWrittenFormatIsOneOfRawPngDds()
    {
        // The tool writes raw, PNG and DDS only. A format creeping back in would show up
        // here as a fourth value, which is the point: this is a guard on the shape of the
        // output, not on any particular encoder.
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(WritePng: true, WriteDds: true), category: "Textures");

        var formats = artifacts.Select(a => a.Format).Distinct().OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { ExportConversions.FormatDds, ExportConversions.FormatPng, ExportConversions.FormatRaw }, formats);
    }
```

Adjust the surrounding fixture names to whatever that file actually uses for its data directory and category — read the file first rather than assuming.

The shape assertion above cannot be red by construction, and it has a hole: it only fires when a fourth format is actually *written*, so a re-added `WriteBmp` flag that nothing requests would slip past. Add a second fact that pins the type shape directly, so the flag's return is caught at the type rather than at the output:

```csharp
    [Fact]
    public void TheExporterExposesExactlyPngAndDds()
    {
        // The output-level guard above only sees formats that are written, so a re-added
        // WriteBmp flag would pass it as long as nothing requested BMP. This pins the shape:
        // adding an option or a format id is a deliberate edit, not a byproduct of another one.
        var options = typeof(ExportOptions)
            .GetProperties()
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "WriteDds", "WriteManifest", "WritePng" }, options);

        var ids = typeof(ExportConversions)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .OrderBy(v => v, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "dds", "gizmo86-dds-1", "gizmo86-image-1", "png", "raw" }, ids);
    }
```

Add `using System.Reflection;` if the test file does not already have it.

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: a compile error, because `ExportOptions` still takes five positional arguments and `FormatJpeg`/`FormatBmp` still exist.

- [ ] **Step 3: Prune `ExportOptions`**

```csharp
namespace Gizmo86.Core.Export;

// Which decoded formats to produce alongside the raw copy. Raw is not a choice: every entry
// is always written verbatim, and these flags add artifacts to that rather than replacing it.
// PNG is this repository's own BCL writer; DDS wraps the game's DXT payload without touching
// the pixels. There is no third raster format: BMP and JPEG were removed as unwanted, and the
// one imaging package this project carried, StbImageWriteSharp, existed only to encode them.
// WriteManifest stays last and defaulted so a caller wanting only previews can pass two
// positional flags.
public sealed record ExportOptions(
    bool WritePng,
    bool WriteDds,
    bool WriteManifest = true);
```

- [ ] **Step 4: Prune `ExportConversions`**

Remove `FormatJpeg`, `FormatBmp` and `Jpeg`. Update the `Raster` comment, which currently reads `// PNG, BMP`:

```csharp
    // The written formats, as they appear in ExportArtifact.Format.
    public const string FormatRaw = "raw";
    public const string FormatPng = "png";
    public const string FormatDds = "dds";
    public const string Raster = "gizmo86-image-1";  // PNG, written by PngWriter
    public const string Dds = "gizmo86-dds-1";       // DXT1/DXT3 passthrough
```

Keep the ids themselves unchanged. `gizmo86-image-1` is accurate for PNG and changing it would invalidate every manifest already written; `gizmo86-jpeg-1` is deleted rather than renumbered because nothing valid references it.

Also rewrite the class-level comment above the class, which currently reads:

```csharp
// Two vocabularies, deliberately separate. Format* names the file that was written; the
// conversion ids name how it was produced. An entry can be written as PNG by two different
// converters, and the two facts are recorded independently rather than one enum doing both jobs.
```

Its example has no referent left — there is one PNG writer in the tree now (`PngWriter`, reached from both `AssetExporter` and the CLI), so nothing can be written as PNG by two different converters. Replace it with:

```csharp
// Two vocabularies, deliberately separate. Format* names the file that was written; the
// conversion ids name how it was produced. They are recorded independently rather than one enum
// doing both jobs, so a converter can be re-versioned without the format it happens to emit
// moving underneath it.
```

- [ ] **Step 5: Prune the `AssetExporter` branches**

Three edits:

1. Line ~118, the decode gate: `bool decodeWanted = options.WritePng || options.WriteDds;`
2. Line ~130, the raster gate: `if (options.WritePng)` only — delete the `|| options.WriteJpeg || options.WriteBmp`.
3. Delete the `if (options.WriteBmp)` and `if (options.WriteJpeg)` blocks entirely.

`WriteDecoded` keeps its `alphaDropped` parameter. Every remaining caller passes `false` and no caller computes it any more, so update the parameter's own documentation to say so, and update `ExportArtifact.AlphaDropped` to explain that JPEG was the only format that ever dropped alpha and that the field now carries a constant `false` on every artifact.

**Do not remove the field**, and do not describe it as part of a parser contract. `Deserialize` binds through the positional record, so a manifest that *omitted* `alphaDropped` would still parse — the bool would default to `false`. What is actually frozen is the *written* field set, which `ExportManifestJsonTests` exercises and which every manifest already on disk carries. Say that, rather than claiming a reader would break.

- [ ] **Step 6: Build Core, and diagnose what is still red**

Run: `dotnet build src/Gizmo86.Core/Gizmo86.Core.csproj -c Release`

Expected: **Core compiles clean.** That is this task's green gate, and the first green build since this plan started.

Then run `dotnet build Gizmo86.sln -c Release` and diagnose. The solution is still red, in this order:

1. `Gizmo86.Cli` — constructs the old five-flag `ExportOptions`. Task 3.
2. `Gizmo86.Core.Tests` — the two files Task 4 deletes, plus every `new ExportOptions(...)` call site and every use of a removed `ExportConversions` constant. Task 4. The measured inventory, which exceeds what the plan originally listed, is `AssetExporterTests.cs` (16, stale arity), `ImageExporterTests.cs` (12), `LiveImageExporterParityTests.cs` (3), `ExportManifestJsonTests.cs` (2, `FormatJpeg`/`Jpeg`), and **`LiveExportTests.cs` (1, stale arity — easy to miss because its name does not suggest it)**. Task 4's brief says to grep for every call site rather than trust a list.

Confirm the failures are exactly those. If Core itself does not compile, or an error names a symbol this task did not remove, report BLOCKED with the file and line rather than fixing it — an unanticipated caller means the plan's inventory was wrong.

You cannot run the test suite this task: Core's test project is downstream of the red CLI and the two stale test files. The suite's green gate is Task 4.

- [ ] **Step 7: Commit**

```bash
git add -A src/Gizmo86.Core
git commit -m "refactor(core): drop the BMP and JPEG export paths"
```

---
### Task 3: CLI accepts `raw,png,dds`

**Files:**
- Modify: `src/Gizmo86.Cli/Program.cs` (the `--formats` parser, the two usage strings, and the `ExportOptions` construction at ~line 1245)
- Test: covered by Task 4's build; there is no CLI test project. Verify by hand (step 4).

**Interfaces:**
- Consumes: `ExportOptions(bool WritePng, bool WriteDds, bool WriteManifest = true)` from Task 2.
- Produces: `gizmo86 export <dir> --out <dir> [--category X] [--entry Y] [--formats raw,png,dds] [--no-manifest] [--dry-run] [--search text]`. Passing `jpeg` or `bmp` is now an error, not a silent no-op.

- [ ] **Step 1: Update the accepted format list**

The parser currently reads:

```csharp
                if (part is not ("raw" or "png" or "jpeg" or "bmp" or "dds"))
                {
                    Console.Error.WriteLine($"--formats takes raw,png,jpeg,bmp,dds but got '{part}'.");
```

Change to:

```csharp
                if (part is not ("raw" or "png" or "dds"))
                {
                    Console.Error.WriteLine($"--formats takes raw,png,dds but got '{part}'.");
```

- [ ] **Step 2: Update the two usage strings**

Both the top-level usage block and the `export`-verb help repeat the grammar. Change `--formats raw,png,jpeg,bmp,dds` to `--formats raw,png,dds` in both. Grep for `raw,png,jpeg,bmp` afterwards and confirm nothing in `src/` still names the old list.

- [ ] **Step 3: Update the `ExportOptions` construction**

The current call passes four positional booleans. Rewrite it with named arguments so the remaining flags cannot be silently reordered:

```csharp
    var options = new ExportOptions(
        WritePng: requested.Contains("png"),
        WriteDds: requested.Contains("dds"),
        WriteManifest: !noManifest);
```

Read the surrounding code first — `noManifest` may be computed differently. Match what is actually there rather than inventing a variable.

- [ ] **Step 4: Verify by hand**

```bash
dotnet build Gizmo86.sln -c Release
dotnet run --project src/Gizmo86.Cli -- export 'D:\Games\Pitfall - TLE' --out "$env:TEMP\gizmo86-fmt-check" --category Textures --formats raw,png,dds
```

Expected: the export reports 1,703 raw and 1,703 PNG artifacts. **PNG count must be exactly 1,703** — if it is 3× that, a format is still being written.

Then confirm the removed formats are rejected:

```bash
dotnet run --project src/Gizmo86.Cli -- export 'D:\Games\Pitfall - TLE' --out "$env:TEMP\gizmo86-fmt-check" --category Textures --formats jpeg
```

Expected: the error `--formats takes raw,png,dds but got 'jpeg'.` and a non-zero exit. Then delete `$env:TEMP\gizmo86-fmt-check`.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Cli
git commit -m "feat(cli): export raw, PNG and DDS only"
```

---
### Task 4: Prune the tests and remove both Stb packages

**Files:**
- Delete: `src/Gizmo86.Core.Tests/StbImages.cs`
- Delete: `src/Gizmo86.Core.Tests/ImageExporterTests.cs`
- Modify: `src/Gizmo86.Core.Tests/LiveImageExporterParityTests.cs` (PNG only; rename the file and class)
- Modify: `src/Gizmo86.Core.Tests/Export/AssetExporterTests.cs` (drop the JPEG fact)
- Modify: `src/Gizmo86.Core.Tests/Export/ExportManifestJsonTests.cs` (the fixture's third artifact uses `FormatJpeg` / `gizmo86-jpeg-1`)
- Modify: `src/Gizmo86.Core/Gizmo86.Core.csproj`, `src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`

**Interfaces:**
- Consumes: everything from Tasks 1-3.
- Produces: a suite that compiles, with no Stb **verifier** left in the test project. `StbImageSharp` remains, as a direct reference in `Gizmo86.Core` and a transitive one in the test project.

- [ ] **Step 1: Delete the dead files**

`StbImages.cs` and `ImageExporterTests.cs` have no surviving caller. Both are deleted outright — do not port their PNG facts across, because Task 1 already put the equivalent coverage on `PngWriterTests` (`EncodeReturnsTheSameBytesAsWritingToAStream`).

**Note for the record, not for this task:** deleting `StbImages` also deletes this repo's first and only wrapper around `StbImageSharp`. Slice 1's preview provider will need an equivalent in `Gizmo86.Core` — decoding to RGBA via `ImageResult.FromMemory(bytes, ColorComponents.RedGreenBlueAlpha)`, and noting that `ImageResult` implements no interfaces, so it cannot be used in a `using` statement. Do **not** build that wrapper now: it belongs to the preview provider that will use it, and building it here would be speculative.

- [ ] **Step 2: Reduce the live parity test to PNG and rename it**

`LiveImageExporterParityTests` exists to prove the encoders over real decoded game textures. With one encoder left it is a PNG test, so rename the file and class to `LivePngExportParityTests` / `LivePngExportParityTests`, and delete:

- the `BMP` block and its exact-equality assertion;
- the `JPEG` block, `CompositeOverBlack`, and the two measured constants `JpegWorstPerChannel` / `JpegMeanPerChannel`;
- every use of `StbImages`.

Keep: the archive iteration, `TxflCodec.Decode`, the `checkedTextures > 0` assertion that stops the fact passing vacuously, the exact PNG equality against `TestPngReader`, the temp-file cleanup, and the comments recording **how many textures were checked and what the measurement was** — minus the claims about the removed formats. The fact's name, its `[GameFact]` attribute and its skip behaviour are unchanged.

Update the class comment so it says what it now proves, and drop the sentence about the 892 DDS-ineligible count only if it no longer reads correctly in context; that fact is still true and is worth keeping.

- [ ] **Step 3: Prune the export tests**

`AssetExporterTests.cs` and `LiveExportTests.cs`: delete `JpegExportRecordsAlphaDroppedWhenTransparencyExists`. Every other `new ExportOptions(...)` call in the test tree must be updated to the two-flag shape — grep for `new ExportOptions` and fix **every** hit, not just the ones in the files you were told about; `LiveExportTests.cs` has one and its name gives no hint that it is affected.

`ExportManifestJsonTests.cs`: the third artifact in the expected JSON uses `"format":"jpeg"`, `gizmo86-jpeg-1` and `"alphaDropped":true`. Replace that artifact with a DDS one using `ExportConversions.FormatDds` and `ExportConversions.Dds`, and update the expected JSON string to match. **The point of this fixture is the reader's strictness**, so keep it exercising all three fields including `alphaDropped` — just with a value that is now honest. Verify the expected string byte-for-byte against what the writer produces.

- [ ] **Step 4: Remove `StbImageWriteSharp`; promote `StbImageSharp` to a Core dependency**

The two packages go in opposite directions, because writing an image and reading one are different decisions. Only the writing is unwanted.

`StbImageWriteSharp` **goes.** It existed only to encode BMP and JPEG, and those paths are gone. Delete the `ItemGroup` holding it from `Gizmo86.Core.csproj`; if the file then has an empty `ItemGroup`, delete the group. `Gizmo86.Core` is left with `StbImageSharp` alone.

`StbImageSharp` **stays, and moves from the test project to production.** The game ships BMPs — `brush.arc` (64x64) and `Splash.arc` (512x512) are 24-bit `BI_RGB` files with an `.arc` extension — and a tool for this game should be able to show them. With both packages removed nothing in the tree could decode a BMP at all. It is Public Domain / Unlicense, pure managed, no dependencies, which is the same licence position that justified it in the tests.

In `Gizmo86.Core.csproj`, add:

```xml
  <ItemGroup>
    <!-- Public Domain / Unlicense: a pure-managed port of stb_image.h, no native binaries
         and no dependencies. Decode-only, and it is the reason the project's only imaging
         dependency at all: PNG is written by PngWriter, and nothing writes BMP or JPEG. The
         game ships 24-bit BMPs as brush.arc and Splash.arc, and slice 1's preview pane
         displays them through this. It has no caller until then. -->
    <PackageReference Include="StbImageSharp" Version="2.30.16" />
  </ItemGroup>
```

In `Gizmo86.Core.Tests.csproj`, the existing `StbImageSharp` reference must be **removed**, not left: the test project will get it transitively through `Gizmo86.Core`, and a redundant direct reference is exactly the kind of thing that rots. The comment currently attached to it moves to Core with the reference.

**This is a known, deliberate state, not an oversight:** after this task `StbImageSharp` has no caller in the tree. Its first consumer is slice 1's preview provider. Say so in your report rather than letting a reviewer discover it.

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: green. This is the first green test run since this plan started. Report the total and the skip count. The count should be **lower** than 560 by the number of facts removed — report the arithmetic so the drop is accounted for rather than assumed.

Run: `dotnet build Gizmo86.sln -c Release`

Expected: clean, no new warnings. The three pre-existing warnings (`AssetIndexReader.cs` CA2014 and two xUnit2031) should be unchanged.

- [ ] **Step 6: Verify the dependency state is what was intended**

```bash
git grep -n "StbImageWriteSharp" -- src
dotnet list src/Gizmo86.Core/Gizmo86.Core.csproj package
dotnet list src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj package
```

Expected: the grep returns nothing. `Gizmo86.Core` lists `StbImageSharp` 2.30.16 and nothing else. The test project lists `StbImageSharp` **transitively** (via Core) and no longer as a direct reference. Confirm that distinction explicitly — a direct reference in the test project means step 4 was not followed.

A `StbImageWriteSharp` assembly still in a `bin` is a leftover from an old restore. The `DependencyHygieneTests` output fact only checks for `SixLabors*`, so check by hand and delete any stale `StbImageWriteSharp*.dll` you find under `src`. `StbImageSharp.dll` is expected and must stay.

- [ ] **Step 7: Commit**

```bash
git add -A src
git commit -m "test(core): drop the Stb verifiers and the BMP/JPEG export tests"
```

---
### Task 5: Correct the documentation

**Files:**
- Modify: `docs/formats/txfl.md` (the § Encoders section, the `--formats` grammar, and every `ImageExporter` reference)
- Modify: `docs/formats/arc.md` (delete § "What the BMP writer emits"; fix the `ImageExporter` references)
- Modify: `docs/ROADMAP.md` (ticket 3e)
- Modify: `docs/RESEARCH.md` (the index row for the encoder work, and the row at line 47 that compares our old 32bpp `BI_BITFIELDS` output against the game's 24-bit BMPs — the comparison dies with the encoder, but the *game's* 24-bit BMPs stay, and they are the reason the surviving `StbImageSharp` dependency exists at all)
- Modify: `README.md` if it documents `--formats`

**Interfaces:**
- Consumes: the shipped behaviour from Tasks 1-4.
- Produces: docs that describe the tool as it now is.

- [ ] **Step 1: Inventory before editing**

```bash
git grep -n -i -E "bmp|jpeg|imageexporter|stbimage" -- docs/formats docs/ROADMAP.md docs/RESEARCH.md README.md
```

Read every hit and sort it into: *about the game's own BMP files* (keep), *about our removed encoders* (rewrite or delete), *about the historical plan* (leave — plans are not living docs).

- [ ] **Step 2: `docs/formats/txfl.md`**

The § Encoders section documents all three encoders, the BMP 32-bit alpha finding, the JPEG quality sweep and the 4:2:0 subsampling cliff. Every one of those is now about a format that does not exist. Keep the PNG content and the `SmallestSize` versus `Optimal` trade — that is a live, measured decision about the format we still write. Delete the BMP and JPEG subsections. Replace the `--formats raw,png,jpeg,bmp,dds` grammar with `raw,png,dds`.

Check what remains against the code: if it names `ImageExporter`, it is now `PngWriter.Encode`. If it claims a count, the count must be one you can still reproduce from the live export.

- [ ] **Step 3: `docs/formats/arc.md`**

Delete § "What the BMP writer emits" — it describes a 108-byte V4 `BI_BITFIELDS` header that we no longer write. **Keep** the pre-existing note about the game's own 24-bit `brush.arc` / `Splash.arc` BMPs: that is the game's data and it is unaffected. Fix the remaining `ImageExporter` references.

- [ ] **Step 4: `docs/ROADMAP.md` and `docs/RESEARCH.md`**

Ticket 3e names the encoders and the `StbImageWriteSharp` rationale. Rewrite it to say what is true: PNG via this repository's own BCL `PngWriter`, DDS as a verbatim DXT payload wrapper, raw always, **no imaging *encoder* package in `Gizmo86.Core`** — the decode-only `StbImageSharp` is present and named as the dependency it is — and `DependencyHygieneTests` failing if Six Labors returns. Keep the DDS caveat — no exported `.dds` has been opened in an external viewer, so DDS is still not declared replaceable-in-viewer. That is still true and is not this plan's business to resolve.

Update the `docs/RESEARCH.md` index row so it points at sections that exist after the edits above.

- [ ] **Step 5: Verify the docs are self-consistent**

```bash
git grep -n -i -E "jpeg|ImageExporter|StbImageWriteSharp|StbImageSharp" -- docs/formats docs/ROADMAP.md docs/RESEARCH.md README.md
```

Expected: every remaining hit is either about the game's own BMP files, or inside a `docs/superpowers/plans/` historical plan, which this plan must not rewrite. Any other hit is a missed edit.

- [ ] **Step 6: Commit**

```bash
git add -A docs README.md
git commit -m "docs: record that the tool exports raw, PNG and DDS only"
```

---
## Final Gate

- [ ] `dotnet build Gizmo86.sln -c Release` — clean, 0 errors, no new warnings.
- [ ] `dotnet test src/Gizmo86.Core.Tests` — all pass, no unexplained skips.
- [ ] `git grep -n "StbImageWriteSharp" -- src` — no output. **Not** `git grep "StbImage"`: `StbImageSharp` is deliberately present in `Gizmo86.Core.csproj` as a decode-only dependency, and a gate asserting otherwise would delete slice 1's prerequisite.
- [ ] `dotnet list src/Gizmo86.Core/Gizmo86.Core.csproj package` — exactly one entry, `StbImageSharp` 2.30.16.
- [ ] `git grep -n SixLabors -- src` — only the guard naming itself.
- [ ] `git grep -n -i "ImageExporter" -- src` — no output.
- [ ] `dotnet run --project src/Gizmo86.Cli -- export 'D:\Games\Pitfall - TLE' --out "$env:TEMP\gizmo86-final" --category Textures --formats raw,png,dds` — 1,703 raw and 1,703 PNG, and 811 DDS.
- [ ] `git status` — clean apart from ignored `.superpowers/`.
