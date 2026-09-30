# Catalog Browser and Texture Previews Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the desktop app show what is in a game installation — a browsable catalog of every archive and entry, with live previews for textures and the four standalone images.

**Architecture:** Codecs and a view model live in `Gizmo86.Core` and an Avalonia-free `CatalogViewModel` in `Gizmo86.Desktop`; the window becomes a two-tab `TabControl` (**Game Data** and the existing **Files** browser). Previews go through an `IPreviewProvider` seam so a format with no provider renders an honest "no preview" rather than an error. The view model holds bytes and dimensions, never Avalonia `Bitmap`s, which is what keeps it testable headless.

**Tech Stack:** .NET 10 (`net10.0`, SDK 10.0.401), Avalonia 12.1.3, xUnit v3 4.0.1. **No new packages.**

**Spec:** `docs/superpowers/specs/2026-09-29-catalog-browser-texture-previews-design.md` — § "Slice 1 - what is settled, and what is left" is the authority for this plan.

## What already exists, so you do not rebuild it

- `PngWriter.WritePng(Stream, int, int, ReadOnlySpan<byte>)` and `PngWriter.Encode(int, int, ReadOnlySpan<byte>) → byte[]`. Both preview paths encode in memory; **no temporary file anywhere**.
- `Gizmo86.Core.Images`: `BmpImage.Decode`, `BmpWriter.Write24`, `GreyscaleImage.Decode`, `GreyscaleWriter.Write` — all byte-exact against the installed game.
- `TxflCodec.Decode(ReadOnlySpan<byte>) → TxflTexture` with `.Header.Width/.Height/.Name` and `.Rgba32`, verified over 1,703 real textures.
- `GameDataCatalog.Discover(dataDirectory)` → `IReadOnlyList<ArchiveDiscovery>`; each has `Archive`, `Category` (null for the four non-archives, which Task 1 of the previous plan now exports under the `Images` category), `Entries` and `Note`.
- `AssetExporter` + `gizmo86 verify`, which together prove 16,326 archived assets round-trip.
- `MainWindow.axaml` and `MainWindowViewModel` — the existing read-only folder browser. **Do not break it**; it becomes the second tab.

## Global Constraints

- `D:\Games\Pitfall - TLE` is **strictly read-only**. Read it; never write to it. Artifacts under `$env:TEMP`, deleted when done. Never commit game assets.
- No new packages.
- `Gizmo86.Core` must stay free of any Avalonia reference, and `CatalogViewModel` must stay free of Avalonia types. That is what makes it testable headless, and it is the reason for the one awkward control in Task 5.
- Line endings LF, UTF-8 without BOM.
- Comment style: state a mechanism or a measurement, never narrate the change. **No comment may assert a byte count, dimension, count or format rule you have not measured.** This repository has produced many falsified claims, each caught in review; two were in controller-written briefs that implementers disproved. If a number is in a comment, it came from a run you did.
- Build: `dotnet build Gizmo86.sln -c Release`. Test gate: `dotnet test src/Gizmo86.Core.Tests` (Debug). 641 tests and 3 pre-existing warnings today; both are the baseline, not a target.
- Live tests use `[GameFact]` / `GameFixture`, which skip cleanly when the install is absent.
- Do not touch the completed plans under `docs/superpowers/plans/`.

---
### Task 1: Prove the test project can reference the Desktop project

Do this first and on its own. Everything after it is unbuildable-and-untestable until it works, and "should be fine" is not good enough about a `WinExe` reference.

**Files:**
- Modify: `src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj`
- Create: `src/Gizmo86.Core.Tests/DesktopReferenceTests.cs`

**Interfaces:**
- Consumes: nothing.
- Produces: a `ProjectReference` from the test project to `Gizmo86.Desktop`, which Tasks 3-5 depend on.

- [ ] **Step 1: Write the proof test**

```csharp
using Gizmo86.Desktop;

namespace Gizmo86.Core.Tests;

// The one thing this file exists to establish: the test project can reference the Avalonia
// desktop project and construct its view models headlessly. Everything in the catalog browser
// is tested through Gizmo86.Core.Tests, and that only works if this reference resolves. If it
// does not, the fallback is a separate Gizmo86.Desktop.Tests project or moving the view model
// into a class library - decide then, not after a view model is built on top of it.
public class DesktopReferenceTests
{
    [Fact]
    public void TheDesktopViewModelIsReachableAndAvaloniaFree()
    {
        var model = new MainWindowViewModel();
        Assert.NotNull(model);
        // If CatalogViewModel has landed by the time this runs, construct it too - the point is
        // that neither type needs a running Avalonia application to be built.
    }
}
```

Read `MainWindowViewModel`'s constructor first and pass whatever it requires.

- [ ] **Step 2: Add the reference and run**

Add to `Gizmo86.Core.Tests.csproj`:

```xml
    <ProjectReference Include="../Gizmo86.Desktop/Gizmo86.Desktop.csproj" />
```

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: green, with the new fact passing. **If the reference does not resolve, or constructing a view model requires an Avalonia application, stop and report BLOCKED** with the exact error. Do not work around it by deleting the test.

- [ ] **Step 3: Commit**

```bash
git add src/Gizmo86.Core.Tests
git commit -m "test(core): prove the test project can reach the desktop view models"
```

---
### Task 2: `AssetFormatDetector` recognises BMP and the greyscale images

**Files:**
- Modify: `src/Gizmo86.Core/Assets/AssetFormatDetector.cs`
- Test: `src/Gizmo86.Core.Tests/Assets/AssetFormatDetectorTests.cs`

**Interfaces:**
- Consumes: `BmpImage`, `GreyscaleImage` (read only the header fields you need — do not decode pixels to classify a file).
- Produces: `AssetFormat` results naming both game image formats. Task 4's provider dispatch relies on this.

- [ ] **Step 1: Write the failing tests**

```csharp
    [Fact]
    public void ABmpIsClassifiedAsAnImage()
    {
        // 14-byte file header, 40-byte BITMAPINFOHEADER, 24-bit BI_RGB, 64x64: the shape
        // brush.arc has, which is 14 + 40 + 64*192 = 12,342 bytes on disk.
        var bytes = ABmpHeader(64, 64);

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.Contains("64x64", format.Detail, StringComparison.Ordinal);
        Assert.Contains("24", format.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGamesGreyscaleImagesAreClassifiedFromTheirHeaderAlone()
    {
        // damp.arc and fade.arc are 8-bit greyscale Targa 2.0 files. Image type 3 in the
        // Truevision table is "uncompressed, black-and-white" - greyscale - so it AGREES with
        // pixel_depth 8 and the header is not contradictory. Classify on the depth and the
        // absence of a colour map; a reader that assumed type 3 meant true-colour would ask for
        // 49,152 bytes of triples where the file holds 16,384.
        var bytes = ATargaHeader(128, 128, pixelDepth: 8, imageType: 3);

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.Contains("greyscale", format.Name, StringComparison.OrdinalIgnoreCase);
    }
```

Build the two header helpers by hand, field by field, from the layouts in `docs/formats/arc.md`. Do not use the production codecs to build the fixture — a fixture built by the code under test can only show the code agreeing with itself.

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: FAIL — both fall through to `Unknown`/`data` today.

- [ ] **Step 3: Implement**

Add the cases **before** the existing structural heuristics and before the final `Unknown` return, in a position that does not shadow the PNG signature. A 24-bit `BI_RGB` BMP is `BM` + a 40-byte info header at offset 14; a Targa is `image_type` in 1-3, 9-11, 32-33 with no magic. Validate enough to be sure — a file that merely starts `BM` is not a bitmap — and give each rejection the same "names the field, its offset and the value found" treatment the rest of the detector uses.

**Do not add a colour-name the file does not carry.** The greyscale files are named for what they are.

- [ ] **Step 4: Run to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: green. Add a live `[GameFact]` asserting that the detector classifies the real `brush.arc`, `Splash.arc`, `damp.arc` and `fade.arc` as images — the fixture is hand-built, and the real files are what the browser will meet.

- [ ] **Step 5: Commit**

```bash
git add -A src
git commit -m "feat(core): classify the game's BMP and greyscale images"
```

---
### Task 3: `ThumbnailEncoder` and `IPreviewProvider` in Core

**Files:**
- Create: `src/Gizmo86.Core/Previews/ThumbnailEncoder.cs`
- Create: `src/Gizmo86.Core/Previews/IPreviewProvider.cs`
- Create: `src/Gizmo86.Core/Previews/PreviewResult.cs`
- Test: `src/Gizmo86.Core.Tests/Previews/ThumbnailEncoderTests.cs`

**Interfaces:**
- Consumes: `PngWriter.WritePng(Stream, …)`, `TxflCodec`, `BmpImage`, `GreyscaleImage`.
- Produces:
  - `public static class ThumbnailEncoder` with `public static byte[] Encode(ReadOnlySpan<byte> rgba, int width, int height, int maxEdge)` — BCL-only box filter, no package.
  - `public sealed record PreviewResult` — a small discriminated state: ready (PNG bytes, width, height), undecodable (the decoder's own message), unsupported (no provider claims the format), or failed.
  - `public interface IPreviewProvider` with `bool CanPreview(AssetFormat format)` and `Task<PreviewResult> LoadAsync(PreviewRequest request, CancellationToken cancellationToken)`. Task 4 ships the one implementation.
- Later tasks call `ThumbnailEncoder.Encode` and dispatch through `IPreviewProvider` by exactly these names.

- [ ] **Step 1: Write the failing tests**

```csharp
    [Fact]
    public void AnImageAlreadyWithinTheBoundIsReturnedUnchanged()
    {
        // 64x64 is within a 128px bound, so there is nothing to downscale and the caller gets
        // the full-size PNG rather than a resampled one.
        var rgba = SampleRgba(64, 64);

        byte[] thumbnail = ThumbnailEncoder.Encode(rgba, 64, 64, 128);

        Assert.Equal(PngWriter.Encode(64, 64, rgba), thumbnail);
    }

    [Fact]
    public void ADownscaleIsAnExactBoxAverageOnKnownValues()
    {
        // 2x2 -> 1x1 is the only reduction with a hand-computable answer: the four bytes
        // 0, 100, 200, 300 do not fit a byte, so use 0, 10, 20, 30 and expect 15.
        var rgba = new byte[] { 0, 0, 0, 255, 10, 0, 0, 255, 20, 0, 0, 255, 30, 0, 0, 255 };

        byte[] thumbnail = ThumbnailEncoder.Encode(rgba, 2, 2, 1);

        var (_, _, decoded) = TestPngReader.Read(...); // write to a temp file; TestPngReader takes a path
        Assert.Equal(15, decoded[0]);
    }
```

`TestPngReader.Read` takes a **path**, so the `ADownscaleIsAnExactBoxAverageOnKnownValues` case needs a temp file. Follow the pattern `ImageExporterTests` used before it was deleted: a unique name per run, deleted in a `finally`.

Cover also: a 3x reduction, 1x1 input, 8x8 input (the smallest real game texture), alpha preserved, byte-identical output across repeated runs, and `maxEdge < 1` throwing.

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: compile error — the type does not exist.

- [ ] **Step 3: Implement `ThumbnailEncoder`**

Area-average (box) downscale, BCL only, deterministic: for each destination pixel, average the source pixels that map into it, with **rounding** and no clamping surprises. Then `PngWriter.WritePng` into a `MemoryStream`. If the image already fits inside `maxEdge`, return the full-size PNG unchanged.

A box filter is chosen over anything better deliberately: it is a handful of integer operations, it is deterministic, and a thumbnail is a 128px navigation aid, not something anyone judges on quality. Say that in a comment rather than leaving the choice unexplained.

- [ ] **Step 4: Implement `IPreviewProvider` and `PreviewResult`**

`PreviewResult` as a small record hierarchy or a record with a discriminating enum — whichever matches the codebase's existing style; read `ExportArtifact.cs` for how this repository expresses a sum type. `IPreviewProvider` as the brief specifies, with `PreviewRequest` carrying the bytes, name, and detected format.

- [ ] **Step 5: Run to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: green. Verify the box average by hand on the 2x2 case and confirm the 3x case against a hand-computed value rather than against the implementation.

- [ ] **Step 6: Commit**

```bash
git add -A src
git commit -m "feat(core): add a box-filter thumbnail encoder and the preview provider seam"
```

---
### Task 4: The texture preview provider

**Files:**
- Create: `src/Gizmo86.Core/Previews/TexturePreviewProvider.cs`
- Test: `src/Gizmo86.Core.Tests/Previews/TexturePreviewProviderTests.cs`
- Create: `src/Gizmo86.Core.Tests/Previews/LivePreviewTests.cs`

**Interfaces:**
- Consumes: `TxflCodec`, `BmpImage`, `GreyscaleImage`, `PngWriter`, `ThumbnailEncoder`, `AssetFormatDetector`.
- Produces: the one `IPreviewProvider` implementation, handling **both** TXFL textures and the four standalone images. Task 5 dispatches through it.

- [ ] **Step 1: Write the failing tests**

Two shapes, and both matter:

- **Full size** — a real texture decodes and encodes to a PNG whose pixels equal `texture.Rgba32` exactly, verified with `TestPngReader`.
- **Thumbnail** — the same texture at `maxEdge = 128` produces a PNG of the expected dimensions.

Plus the four negative paths, which are the ones a UI actually gets wrong: an entry whose format nothing claims returns **unsupported**, not an error; a TXFL that fails to decode returns **undecodable** carrying the decoder's own message; a cancelled token returns promptly; and a corrupt payload returns **failed** rather than throwing.

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: compile error.

- [ ] **Step 3: Implement**

`CanPreview` returns true for `AssetKind.Texture` and for the image formats Task 2 added. `LoadAsync` dispatches on the detected format: TXFL through `TxflCodec.Decode`, BMP through `BmpImage.Decode`, greyscale through `GreyscaleImage.Decode` — converting the greyscale levels to RGBA on the way, because the preview pane renders one pixel type. Then `PngWriter.WritePng` to a `MemoryStream`.

**Render the greyscale files as greyscale and say nothing about row order.** The round trip could not establish whether the game's reader treats the first row as the top or the bottom, and the preview must not claim to know.

Run the codec work off the calling thread — `Task.Run` — and honour the cancellation token, because the UI thread must not block on a 512x512 decode.

- [ ] **Step 4: Add the live test**

`[GameFact]`: decode a real texture and the four real images, assert the pixel parity for each, and assert the four non-archives now classify as images. Every 1,703 game textures decode, so a sample of twelve is enough and keeps the test quick.

- [ ] **Step 5: Run to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: green.

- [ ] **Step 6: Commit**

```bash
git add -A src
git commit -m "feat(core): preview game textures and the standalone images"
```

---
### Task 5: `CatalogViewModel` and the two-tab window

The largest task. The view model is where the testability win either happens or does not.

**Files:**
- Create: `src/Gizmo86.Desktop/ViewModels/CatalogViewModel.cs`
- Create: `src/Gizmo86.Desktop/ViewModels/CatalogTreeNode.cs`, `CatalogEntryRow.cs`
- Create: `src/Gizmo86.Desktop/Controls/PreviewImage.cs`
- Modify: `src/Gizmo86.Desktop/MainWindow.axaml`, `MainWindow.axaml.cs`
- Test: `src/Gizmo86.Core.Tests/ViewModels/CatalogViewModelTests.cs`

**Interfaces:**
- Consumes: everything from Tasks 1-4, plus `GameDataCatalog.Discover`, `GameInstallScanner.ResolveDataDirectory`, `ArcArchiveReader`.
- Produces: the tab structure and the view model the window binds to.

- [ ] **Step 1: Write the failing tests, before the view model exists**

In `Gizmo86.Core.Tests`, which can now reference the Desktop project:

- loading a data folder produces one node per archive, with the right entry counts;
- a discovery with a `Note` shows that note rather than an empty list — the four non-archives and the eight archives this install cannot read both take this path;
- selecting an entry sets the preview state, and the state is one of ready / unsupported / undecodable / failed;
- **the stale-decode race**: select A, then B, and let A finish last — B must still be what is shown;
- cancelling mid-discovery leaves no half-built tree;
- the LRU thumbnail cache evicts and re-requests;
- provider routing: a TXFL entry reaches the texture provider, a script entry reports no preview.

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: compile error.

- [ ] **Step 3: Build the view model**

Avalonia-free. `INotifyPropertyChanged`, `Task.Run` for I/O, and a generation counter so a slow decode cannot overwrite a newer selection. **The model holds PNG bytes and dimensions, never `Bitmap`s** — that is the constraint that keeps it testable, and the reason for `PreviewImage` in the next step.

The tree is category → archive → entry, loaded lazily on expand. 16,322 entries materialise cheaply as small records; decoding does not, which is why the entry list is metadata only until something is selected.

**The thumbnail cache is required, not optional.** 1,703 textures at ~8 ms each is a 14-second freeze without it. Bound it — 2,048 entries is roughly the whole texture category at 128px, a few MB — and key it on `(archive, entryName, offset)` so a rename is a different entry. Cache PNG bytes, not decoded bitmaps.

- [ ] **Step 4: Run the view model tests**

Run: `dotnet test src/Gizmo86.Core.Tests`

Expected: green. The stale-generation test is the one to make sure genuinely races: force A's decode to complete after B's, and assert the shown state is B's.

- [ ] **Step 5: Build the window**

`MainWindow.axaml` becomes a `TabControl` with **Game Data** and **Files**. Move the existing browser's markup into the Files tab **unchanged** — it is verified and working, and this task is not a chance to restyle it.

The Game Data tab: a toolbar with "Choose data folder…", the resolved path, a Details/Thumbnails toggle, and a status line; a `TreeView` on the left; a virtualized `ListView` or `ItemsRepeater` in the middle; a preview pane on the right.

**Virtualization is not optional.** The texture category is 1,703 entries and Scripts is 3,584. An unvirtualized list will stutter on selection.

`PreviewImage` is the one control that must exist: a user control that takes PNG bytes and an Avalonia `Bitmap`, and **disposes the previous bitmap on every change**. Without it every image swap leaks a `Bitmap`, and the app will grow unbounded while you scroll. The view model stays Avalonia-free precisely because this control absorbs the boundary.

- [ ] **Step 6: Verify the app runs**

```bash
dotnet run --project src/Gizmo86.Desktop
```

Confirm by hand, because no test can: the Game Data tab loads the install and lists 20 archives; selecting a texture shows it; the thumbnail grid scrolls without stutter; the Files tab still works exactly as before; cancelling discovery mid-load leaves no partial tree; and the process does not grow while scrolling the grid. **Watch the memory while scrolling** — that is the leak the `PreviewImage` disposal exists to prevent, and it is invisible in a unit test.

- [ ] **Step 7: Commit**

```bash
git add -A src
git commit -m "feat(desktop): add the game data catalog with texture previews"
```

---
### Task 6: Document it

**Files:**
- Modify: `README.md`, `docs/ROADMAP.md`, `docs/RESEARCH.md`, and the design spec's Slice 1 section to mark it built.

**Interfaces:**
- Consumes: the shipped behaviour.
- Produces: docs that describe the app as it is.

- [ ] **Step 1: Write it**

`README.md` gains a description of the catalog tab and what it previews, in the same register as the existing CLI section. `ROADMAP.md` marks ticket 3f done, or splits out whatever is still open — be honest about which. `RESEARCH.md` gets an index row.

Record the **measured** numbers only: entry counts per category, the decode timing you observed, the thumbnail cache bound, and the format coverage. Every one from a run you did.

- [ ] **Step 2: State the limits**

Two, and both are already recorded elsewhere — repeat them where a user will read them:

- The catalog covers the sixteen archives and the four standalone images. `Game\data` also holds 2,137 files in `Geb\`, `Dee\` and `smo\` that nothing reads yet.
- Formats with no provider render an honest "no preview available for *X*". Today that is audio, models, scripts and shaders — the majority of the catalog by entry count.

- [ ] **Step 3: Commit**

```bash
git add -A src docs README.md
git commit -m "docs: record the catalog browser and its measured coverage"
```

---
## Final Gate

- [ ] `dotnet test src/Gizmo86.Core.Tests` — green, no unexplained skips.
- [ ] `dotnet build Gizmo86.sln -c Release` — 0 errors, no new warnings.
- [ ] `dotnet run --project src/Gizmo86.Desktop` — the catalog loads, previews render, the grid scrolls, the Files tab is unchanged, and memory is flat while scrolling.
- [ ] `gizmo86 verify 'D:\Games\Pitfall - TLE' --out <tmp>` — still 16,326 of 16,326, exit 0. The browser must not have disturbed it.
- [ ] `git status` — clean apart from ignored `.superpowers/`.

## Out of Scope

Audio playback and the VAG decoder. 3D model, skeleton and animation decoding. Bitmap font decoding. Script and shader rendering — they are 37% of the catalog by entry count and an editor problem, not a preview problem. Writing back a modified asset, which is the next slice after this one and now has codecs to build on. Any platform other than PC.
