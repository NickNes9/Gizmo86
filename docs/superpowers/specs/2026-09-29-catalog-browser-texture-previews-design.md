# Catalog browser and texture previews — design

**Date:** 2026-09-29
**Status:** Implemented. **Slice 0 and Slice 1 shipped** (2026-09-30), and the desktop application was run against Slice 1 the same day, which found three defects and settled the one question the code could not answer — see § Run 2026-09-30, and what it settled.
**Scope:** ROADMAP ticket 3f, delivered as two slices. **Slice 0** removes the Six Labors ImageSharp dependency. **Slice 1** adds a read-only game-data catalog browser to the desktop app with an in-process texture preview and a thumbnail grid. Deferred to later slices: entry search, the Metadata and Hex detail tabs, and an on-disk thumbnail cache.

## Problem and goals

The report was "i dont see the thumbnails for textures". This is not a bug. `src/Gizmo86.Desktop` contains no image rendering code whatsoever: zero matches for `Bitmap`, `Avalonia.Media`, `WriteableBitmap`, `Txfl`, `ImageExporter`, `AssetExporter`, and zero `<Image>` elements in `MainWindow.axaml`. The entry detail pane renders only `Name`, `FormatText` and `SizeText` as `TextBlock`s.

The app is the folder browser specified in `docs/superpowers/specs/2026-09-28-folder-browser-design.md`, whose own self-review scoped "preview" to sniffing an entry's lead bytes and printing a format line. No picture was ever in scope. ROADMAP ticket 3f lists the Avalonia tree/search/detail UI and a thumbnail cache as V1 work that had not been built.

What the finished v1 read-side release *did* deliver is the capability underneath: `TxflCodec.Decode` and a BCL-only `PngWriter` in `Gizmo86.Core`, plus an exporter verified live against the installed game. Nothing in the app consumes them.

Goals for slice 1:

1. Choose a game data folder and browse its archives as a category/archive tree.
2. List an archive's entries with a thumbnail column, and show a full-size preview of the selected entry.
3. Offer a thumbnail grid as an alternative to the numeric list, because 1,703 rows of names and sizes is not a usable way to recognise a texture.
4. Degrade honestly for every entry that cannot be previewed, decoded, or read.
5. Keep all new logic in `Gizmo86.Core` or Avalonia-free types, and make it unit-testable.

Goal for slice 0: remove every Six Labors reference from the repository.

## Findings

All figures below were measured against the installed PC game, read-only, at `D:\Games\Pitfall - TLE\Game\data` (20 `.arc` files). Entry counts come from a full raw export whose manifest recorded 16,322 artifacts.

### Catalog composition

| Category | Count | Category | Count |
|---|---:|---|---:|
| Scripts | 3,584 | ParticleTypes | 650 |
| Shaders | 2,404 | Characters | 268 |
| Samples | 2,084 | Datasets | 266 |
| Sounds | 1,813 | Levels | 90 |
| Models | 1,797 | QuickDatas | 72 |
| Textures | 1,703 | AudioStreams | 68 |
| Animations | 1,518 | Binaries | 3 |
| | | Fonts | 2 |

15 archives contributed entries. `fonts.arc` holds exactly two files, `systemfont` (10,000 B) and `pitfall_harry` (8,563 B).

### Textures

1,703 entries. Decoded dimensions range from 8x8 to 512x512: 492 are 256x256, 359 are 128x128, 250 are 64x64, 238 are 32x32, 92 are 128x64, 75 are 256x128, 58 are 8x8, 35 are 512x512, 34 are 16x16, 30 are 64x32, 17 are 512x256, 7 are 64x128. Median decoded PNG is 21,124 bytes; largest is 452,997 bytes.

892 of the 1,703 are not **DDS**-eligible — 746 BytePalette, 136 mipmapped DXT, 10 RGBA32 — but every entry *decodes*: the live export wrote 1,703 PNGs, 1,703 BMPs and 1,703 JPEGs with no decode failures. A future format the codec cannot read (or a variant install that fails it) still needs an honest "cannot preview" state rather than a broken pane, so the pane is built to carry one.

A full raw export of all 16,322 entries took 12.5 s. A textures-only export producing 1,703 raw plus 1,703 decoded PNGs took 13.8 s, roughly 8 ms per texture. A single on-demand preview is therefore effectively instant, while an uncached 1,703-item thumbnail sweep is about 14 s of work.

### Four of the twenty `.arc` files are not archives

`GameDataCatalog.Discover` reports five archives with no entries. Four of those fail to parse; the fifth parses cleanly and is genuinely empty.

| File | Size | Leading bytes | Reading |
|---|---:|---|---|
| `Splash.arc` | 786,486 | `42 4D 36 00` | ASCII `BM` — a BMP image |
| `brush.arc` | 12,342 | `42 4D 36 30` | ASCII `BM` — a BMP image |
| `damp.arc` | 16,428 | `00 00 03 00` | not an ARC header |
| `fade.arc` | 16,428 | `00 00 03 00` | not an ARC header, byte-identical size to `damp.arc` |
| `movies.arc` | — | — | parses cleanly, 0 entries |

Two of these are bitmap images being reported as broken archives, which is simply untrue. `AssetFormatDetector` recognises PNG but has no BMP case, so slice 1 adds one and the catalog labels these files by what they are.

**Provenance and scope note.** The empty `movies.arc` is measured: the PC edition's archive parses and reports 0 entries, so the PC data set contains no video. That other platform versions carry movie entries is reported by the user and was not independently verified here. It does not change slice 1, which targets the PC install; it does mean a movies preview provider is a future provider rather than a special case, which is one of the reasons the preview pane is built around a provider interface.

### Install resolution

`GameInstallScanner.Scan` cannot be used: it requires `data\index.ind`, which this install does not contain, so it would throw `FileNotFoundException`. Slice 1 uses the lenient `GameInstallScanner.ResolveDataDirectory`, which accepts either the install root or the `Game` folder and performs no existence checks, and then `GameDataCatalog.Discover`.

### Testability gap

`MainWindowViewModel` carries the comment "Deliberately free of Avalonia types so the browser logic stays testable alongside Core", but it is not tested at all, and `Gizmo86.Core.Tests` does not reference `Gizmo86.Desktop`. Slice 1 must not extend that pattern.

### ImageSharp exposure

At the time of writing, ImageSharp was referenced in exactly two projects and used in exactly two files: `src/Gizmo86.Core/Textures/Encoding/ImageExporter.cs` (providing `EncodePng`, `EncodeBmp`, `EncodeJpeg`, `HasNonOpaqueAlpha`) and `src/Gizmo86.Core.Tests/ImageExporterTests.cs` (as the independent decoder that verifies the first). `Gizmo86.Desktop` did not reference it at all. Slice 0 removed both references; `HasNonOpaqueAlpha` survives because it was already pure BCL.

`Gizmo86.Core` was pinned to `SixLabors.ImageSharp` 3.1.12, which is licensed under the Six Labors Split License v1.0: Apache 2.0 applies when consumed in open-source or source-available software, as a transitive package dependency, by a for-profit party with under 1M USD annual gross revenue, or by a non-profit; otherwise a paid commercial license is required. Slice 0 has since removed that reference — the licence facts above are why, and `DependencyHygieneTests` now fails if `SixLabors` returns to a project file, a source file, or a build output directory. From ImageSharp 4.0.0 onward, projects that directly depend on it require a valid Six Labors license key at build time, so an unattended version bump would have been a build-breaking hazard too.

Those two paragraphs record the state this design was written against. Slice 0 shipped: PNG went through `PngWriter`, and no `SixLabors` reference remains. **BMP and JPEG export were subsequently removed as unwanted** — see § Scope change below. What PNG is verified by is in `docs/formats/txfl.md` § Encoders.

A third finding drove slice 0: `PngWriter.WritePng` was exercised only by tests. `AssetExporter` routed PNG output through the then-current `ImageExporter` façade, so the 1,703 live-verified PNGs came from ImageSharp, not from this repository's own writer. That is no longer true — every exported PNG comes from `PngWriter`, and `LivePngExportParityTests` proves the round trip on real decoded game textures against the independent `TestPngReader`.

## Scope change — BMP and JPEG export removed

> **Partly superseded 2026-09-30.** The BMP/JPEG removal stands. The `StbImageSharp` paragraphs
> below do not: they assume slice 1's preview provider decodes the game's own bitmaps with that
> package, and it does not — `Gizmo86.Core.Images` decodes them. § Slice 1 — built records what
> happened, and **`StbImageSharp` was removed on 2026-09-30**, so what the paragraphs below describe
> is a decision that was taken, overtaken and then unwound. They are kept as the record of it; the
> state of the tree today is that `Gizmo86.Core` references no imaging package at all.

BMP and JPEG export are not wanted. The tool exports **raw, PNG and DDS only**: the archive's own bytes, a PNG written by this repository's `PngWriter`, and a DDS container wrapping the game's verbatim DXT1/DXT3 payload. DDS stays because it performs no pixel conversion — it is the original format under a different header.

This removes the reason `StbImageWriteSharp` was ever added: it only ever encoded BMP and JPEG, so it goes. `ImageExporter` goes with it, since it would otherwise be a façade over a single method — `PngWriter` gains an `Encode` returning `byte[]` and `AssetExporter` calls it directly. `Gizmo86.Core` therefore ends up with **one** imaging package rather than none.

**`StbImageSharp` is kept, and moves from the test project to production.** The distinction is between *writing* a format and *reading* one, and only the writing is unwanted:

- The game ships BMPs: `brush.arc` (64x64) and `Splash.arc` (512x512) are 24-bit `BI_RGB` files wearing an `.arc` extension. A tool for this game should be able to *show* them, and the slice 1 preview pane is expected to.
- Nothing in the tree could decode a BMP once both Stb packages were removed. `AssetFormatDetector` recognises TXFL, VAG, PNG and RIFF, but a BMP falls through to `Unknown`.
- `StbImageSharp` is Public Domain / Unlicense, pure managed, with no dependencies — the same licence position that justified its use in the tests, and the same reason it is acceptable in Core.

So: **`StbImageWriteSharp` is deleted; `StbImageSharp` is promoted to a Core dependency for decoding.** Its first consumer is slice 1's preview provider. It has no caller until then, which is a known and deliberate state, not an oversight.

`AssetFormatDetector` also gains a BMP case in slice 1, so those two files classify as images rather than unknown data. That is detection, not decoding, and it is what makes the folder browser label them honestly.

Consequences recorded here so they are not re-litigated:

- The BMP 32-bit alpha decision, the JPEG quality sweep, the 4:2:0 subsampling cliff, and the `gizmo86-jpeg-1` conversion id are all moot. `docs/formats/arc.md`'s "What the BMP writer emits" section went with them, and the file now documents the game's own 24-bit `brush.arc` and `Splash.arc` instead. Those two BMPs are unaffected — they are the game's data, not our output.
- `ExportArtifact.AlphaDropped` stays in the manifest but is now always `false`: JPEG was the only format that dropped alpha. The field and `schemaVersion: 1` are part of a documented reader contract (`docs/formats/arc.md` § Reading an export manifest is a trust boundary), and removing a field from a versioned schema to carry a constant `false` would break that contract for no benefit.
- Slice 1's preview path is unaffected. It writes previews with `PngWriter.WritePng(Stream, …)` for both the full-size view and the thumbnails, and it shows the game's own BMP files by decoding them with `StbImageSharp` — the format detector labels them, the decoder opens them, and neither encodes one.
- `ExportConversions.Raster` (`gizmo86-image-1`) survives and now means PNG alone; the id is still accurate.


## Decisions

| Decision | Choice | Rationale |
|---|---|---|
| App shell | Catalog as the main tab, existing folder browser kept as a second tab | The folder browser reaches loose files (`Start.exe`, `ReadMe.txt`, two `.url` files) that no catalog covers. Removing it would be a regression. |
| Entry pane | Both a details list and a thumbnail grid, behind a toolbar toggle | 512x512 sheets are unrecognisable at thumbnail size, so a full-size preview pane is required in both modes; the list is still needed for offset and CRC. |
| Preview decode path | In-process through `Gizmo86.Core` | Reuses the decode path already verified live against the game, and keeps Avalonia out of Core. |
| Imaging dependency | **Superseded 2026-09-30.** As written: one decode-only Public Domain package in Core (`StbImageSharp`); PNG written by the BCL `PngWriter`. Now: none — `Gizmo86.Core` references no imaging package, and `PngWriter` plus `Gizmo86.Core.Images` do the work | The choice as written was that `PngWriter` already covers PNG writing, so the package earned its place only by decoding the game's own BMPs. It never got that caller: slice 1 decoded them through `Gizmo86.Core.Images` instead, and the package was removed rather than kept with no caller. `DependencyHygieneTests` now guards the absence in both directions. |
| Exported formats | raw, PNG, DDS — **not** BMP or JPEG | BMP and JPEG were never wanted, and removing them removed the only reason any imaging **writer** package was added. The decode-only `StbImageSharp` was to remain to read the game's own BMPs; it was removed on 2026-09-30 for the same reason its premise failed. DDS stays: it converts no pixels. |
| Architecture | Codecs in Core, Avalonia-free view model in `Gizmo86.Desktop`, tests reference the Desktop project | Fixes the existing testability gap without adding a project. |
| Preview extensibility | Provider interface with one implementation | Audio, 3D models, fonts and movies are all future needs; a hardcoded TXFL path would be rewritten. |
| Mis-named archives | Sniff and label honestly | Two of the four are viewable images. |
| Sequencing | Slice 0 before slice 1 | They share the `PngWriter.WritePng(Stream)` refactor, so doing it first means writing it once. Slice 1 does not strictly depend on slice 0 and can be reordered if slice 0 stalls. |

## Slice 0 — drop ImageSharp (superseded in part)

> **Superseded.** Slice 0 shipped as written, and its BMP and JPEG rows are now void: both
> formats were removed as unwanted (§ Scope change). Only the PNG row and the `SixLabors`
> reasoning below describe the current state. The rest is kept as the record of what was
> decided and why, including the BMP alpha and JPEG quality questions that no longer apply.

`ImageExporter` remains the façade so its public surface and the existing 550 tests survive; only its internals change.

Verified constraints on the replacement, from the upstream headers:

- `StbImageSharp` is a **Public Domain / Unlicense** pure-managed port of `stb_image.h` with **no dependencies**, decoding JPG, PNG, BMP, TGA, PSD, GIF and HDR via `ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha)`. It is a **decoder only** — it has no resize, and `stb_image_resize.h` is a separate header. Slice 1 therefore keeps the BCL box downscale.
- `StbImageWriteSharp` is Public Domain and writes PNG, BMP, TGA, JPEG and HDR via `ImageWriter`.
- Encoder and decoder are separate packages, so verification stays independent. Using one library as both writer and verifier, as the current tests do, does not.
- stb's PNG writer is documented as producing files 20-50% larger than an optimizing encoder. Our `PngWriter` uses adaptive per-row filtering with `ZLibStream(SmallestSize)`, so PNG stays on `PngWriter` and gets smaller.
- stb's JPEG is **baseline only, no progressive**, uses its own quality scale (`q < 50 ? 5000/q : 200 - 2q`), and ignores alpha in the input. The existing alpha-over-black pre-composite already satisfies that last point.

Changes:

| Format | Before | After |
|---|---|---|
| PNG | `ImageExporter.EncodePng` via ImageSharp | `ImageExporter.EncodePng` delegating to `PngWriter` over a `MemoryStream`; same signature |
| BMP | ImageSharp | `StbImageWriteSharp.ImageWriter.WriteBmp` with 4 components |
| JPEG | ImageSharp | `StbImageWriteSharp.ImageWriter.WriteJpg`, keeping the alpha-over-black pre-composite |
| Alpha probe | `ImageExporter.HasNonOpaqueAlpha` | unchanged; already pure BCL |
| Test verification | `Image.Load<Rgba32>` | `ImageResult.FromStream`; PNG continues to be verified by the existing independent `TestPngReader` |

Escape hatches, decided by test evidence rather than assumption. The goal is zero license exposure, not a particular library, but the fallback library is the BCL:

- If stb's BMP writer does not emit a real 32-bit alpha byte, write a small BCL BMP writer instead of shipping silently opaque BMPs.
- There is **no** fallback encoder for JPEG. Whatever stb's baseline output measures is what ships; if the quality is poor the fix is a different `quality` argument, not a different library.
- A test asserts that no `SixLabors` reference remains anywhere in the repository, so it cannot creep back.

## Slice 1 - what is settled, and what is left

Slice 0 is done and so is the work that followed it, and three of this slice's premises are now
settled facts rather than plans:

- **`PngWriter.WritePng(Stream, ...)` exists** and `PngWriter.Encode` returns `byte[]`, so
  both the full-size preview and the thumbnail encode in memory with no temporary file.
- **`Gizmo86.Core.Images` decodes and re-encodes both image formats the game ships** -
  `BmpImage`/`BmpWriter` for the 24-bit BMPs, `GreyscaleImage`/`GreyscaleWriter` for the
  8-bit greyscale inside their Targa 2.0 container - each verified to reproduce the installed
  files byte for byte. The four files behind `.arc` names are first-class export artifacts under
  the `Images` category, and `gizmo86 verify` proves all 16,326 archived assets round-trip.
- **`StbImageSharp` is a Core dependency with a guard test**, and is the right tool for image
  bytes this repository does not itself round-trip. **Falsified as a plan, 2026-09-30:** it never
  got that caller. See § Slice 1 — built.

Still to build, unchanged from the original design: `ThumbnailEncoder`, the
`AssetFormatDetector` BMP case, the Avalonia-free `CatalogViewModel`, the two-tab window, the
`IPreviewProvider` seam, and the test-to-Desktop reference that does not exist yet. **All of
these shipped on 2026-09-30** — § Slice 1 — built below is the record, including the three
places this design turned out to be wrong.

Premises to re-check before implementing:

- `AssetFormatDetector` recognises TXFL, GameCube TXFL, VAG, PNG, RIFF/WAVE and several
  structural shapes, but **not** BMP. `brush.arc` and `Splash.arc` therefore fall through to
  `Unknown` in the folder browser today, while the catalog labels them `Images`. The BMP case
  closes that, and should cover the greyscale files too.
- The greyscale files' **row order is unresolved** - a round trip cannot prove it, and only the
  descriptor's origin bit is evidence. The preview must render them and must not claim the order
  was observed.
- `gizmo86 verify` covers the sixteen archives and the four non-archives. `Game\data` also
  holds 2,137 files in `Geb\`, `Dee\` and `smo\` that no read path touches. The browser
  should say so rather than implying the directory is fully covered.

## Slice 1 — built

**Shipped 2026-09-30, and measured the same day.** What follows is what exists in
`src/Gizmo86.Core/Previews`, `src/Gizmo86.Desktop/ViewModels` and `MainWindow.axaml`, not what
this design asked for. `dotnet test src/Gizmo86.Core.Tests -c Release` on 2026-09-30 reported
780 passed, 0 failed and **0 skipped**, so the `[GameFact]` live tests ran rather than standing
down.

### What is built

- `ThumbnailEncoder` — the BCL box filter of § Core additions, unchanged in shape. An image
  already inside the bound is passed through rather than resampled.
- `IPreviewProvider` with `PreviewRequest` (bytes, entry name, the format the caller was shown)
  and `PreviewResult` (Ready / Undecodable / Unsupported / Failed), plus the one implementation,
  `TexturePreviewProvider`. `CanPreview` keys on `AssetFormat.Kind` and claims `Texture` and
  `Image`; the decode runs off the calling thread with a cancellation token.
- The Avalonia-free `CatalogViewModel`, `CatalogTreeNode`, `CatalogEntryRow`, `PreviewPane` and
  `ThumbnailBand`, and the two-tab `MainWindow` — **Game Data** and the untouched **Files**
  browser.
- The in-memory LRU the design called required rather than optional: **2,048** entries keyed by
  (archive, entry name, offset), at a **128px** bound, with an epoch so a bound change cannot
  serve a previous bound's bytes. The on-disk cache remains deferred, as designed.
- `Gizmo86.Core.Tests` references `Gizmo86.Desktop`, which closes the testability gap this
  design was written against.

### Measured, read-only, against `D:\Games\Pitfall - TLE` on 2026-09-30

By a throwaway console harness over `Gizmo86.Core`, every file opened `FileAccess.Read` /
`FileShare.Read`:

| Figure | Value |
| --- | --- |
| Discovery | 20 `.arc` files, 4 carrying a note, 16 parsing — 15 with entries and `Movies` with none — 16,322 entries in all |
| Entries the provider claims | 1,703 (all of `textures.arc`), leaving 14,619 — 89.6% — with no preview |
| Textures that render | 1,703 of 1,703, at the 128px bound, swept in 4.3 s / 4.6 s / 6.4 s over three sessions |
| The four files behind `.arc` names | all four `Ready`: `brush.arc` 64x64, `Splash.arc` 512x512, `damp.arc` and `fade.arc` 128x128 |
| One 512x512 texture, full size | median 65.8 / 71.0 / 79.9 ms across three sessions of five warm runs; individual samples 43.6–90.7 ms |
| The same texture at 128px | median 5.1 / 6.4 / 6.9 ms on the same three sessions |
| 1,703 encoded thumbnails | 28,966,748 bytes, median 15,391, largest 55,509 — so 2,048 at the median is 31,520,768 bytes, about 30 MiB |

The two rows about one 512x512 texture are **not the only set recorded for that measurement**:
`TexturePreviewProvider` carries a second one — medians 63.9, 38.4 and 37.8 ms full-size and 7.8,
4.7 and 4.6 ms at 128px, written by commit `430428f` after this table. The two cannot both be the
run this table describes and neither was re-run, so neither is "the" figure; they differ by up to
2×, and both agree only on the order of magnitude the thumbnail bound was chosen against.

The per-category entry counts in § Findings reproduced exactly, all sixteen of them.

**This design's own estimate of the cache was low.** § Data flow predicted 3–6 KB of PNG per
entry and about 8 MB for the whole texture category; the median is 15 KB and the category is
27.6 MiB. The bound stayed at 2,048 entries, which is what the grid asks for, but the reason it
was kept is the measurement rather than the estimate.

### Where this design was wrong

1. **`StbImageSharp` never became the preview provider's decoder, and has since been
   removed.** § Scope change, § Decisions
   and the error-handling table all assume the provider opens `brush.arc` and `Splash.arc` with
   it. It does not: `TexturePreviewProvider` decodes "BM" bytes with `BmpImage.Decode` and
   Targa bytes with `GreyscaleImage.Decode`, both from `Gizmo86.Core.Images`, because the
   preservation slice had already written codecs that round-trip those files byte-exactly. The
   package consequently had **no caller at all**, and the `Gizmo86.Core.csproj` comment calling
   it "the preview pane's first caller" was corrected on 2026-09-30. The package and the
   `DependencyHygieneTests` fact that guarded it were then **dropped on 2026-09-30**, so
   `Gizmo86.Core` now references no imaging package at all and two facts guard the absence
   instead. `gizmo86 verify` proves all 16,326 files without it.
2. **The details list carries no CRC column and no thumbnail column.** § UI said "the existing
   Name, Format, Size, Offset and CRC columns plus a 40px thumbnail column"; the shipped list
   is Name, Format, Size and Offset, and thumbnails live in the grid mode only.
3. **Transparency is not shown over a checkerboard.** § UI and § Error handling both promise one;
   the shipped preview sits on a flat `#2E2E2E` backing.
4. **The grid's items are bands of cards, not entries.** § UI said a virtualized grid of cards,
   and it is one — but Avalonia 12.1.3 ships no virtualizing wrap panel, so the list holds one
   item per band of `CardsPerRow` cards and the realised count becomes a function of the
   viewport rather than of the archive.
5. **The four `PreviewResult` states needed a boundary this design did not draw.** § Preview
   provider interface lists ready / undecodable / unsupported / failed without saying which is
   which, and the shipped provider first used *failed* for a payload neither of its two decoders
   recognised. That is wrong in one specific and reachable way: `AssetFormatDetector` returns
   `AssetKind.Image` for a PNG signature, `CanPreview` claims every `Image` — it has to, keying
   on anything finer means keying on a per-entry label — and the codecs read a bitmap and an
   8-bit greyscale Targa. So a PNG-shaped entry was claimed, refused, and reported as *failed*,
   which reaches `PreviewPane`'s default branch and is titled "Could not be read": a verdict on
   the user's file about something that is a statement about what this build ships. The boundary
   is now the one `PreviewResult`'s own comment states — *undecodable* is a claimed format the
   decoder refused, *failed* is claimed work that went wrong — and the unrecognised-bytes case
   moved on 2026-09-30. Zero live impact, and that is proved rather than assumed:
   `NoArchiveEntryIsClaimedAsAnImage` sweeps all 16,322 entries of the installed game and finds
   none claimed as `Image`. `APngClaimedAsAnImageIsUndecodableBecauseThisBuildDoesNotReadThatFamily`
   is the hand-built payload that pins it, and
   `APngShapedEntryIsReportedUndecodableAndThePaneDoesNotCallTheFileUnreadable` carries it
   through the model and the pane.

### Run 2026-09-30, and what it settled

**The application WAS run against this code**, pointed at the installed game by a command-line path
argument added for the purpose, and driven through its own accessibility tree. Everything above it
says was a test result or a measurement of Core; this is a screenshot, and it changed three
answers.

- **The preview pane had never drawn an image.** `HasImage` was a getter that recomputed its value
  without raising the name, so `IsVisible` was read once at bind time — when nothing was selected —
  and the control stayed collapsed for the life of the window. A test now records the names `Show`
  and `Clear` raise and would catch it.
- **The grid went grey on scroll**, which is the failure this section predicted: five bands
  populated, the next four captioned and empty, no error anywhere. `ContainerPrepared` and
  `ContainerIndexChanged` *do* fire for a `ListBox` over a `VirtualizingStackPanel` in Avalonia
  12.1.3 — but they fire **during** realization, so a read of the realised-container list taken
  from inside one misses the band being built. The `ScrollChanged` net never caught it, because the
  scroll in question *did* build. A `LayoutUpdated` net, asked only when the band range has moved,
  is the fix. **This question is settled; do not re-derive it from the code.**
- **`Splash.arc` and `brush.arc` rendered upside down.** Both halves of the BMP codec reversed the
  rows on the format's bottom-up rule for a positive height, and two reversals are the identity — so
  every round trip stayed byte-exact while every preview was inverted. They are stored top-down.
  See [docs/formats/arc.md](../../../formats/arc.md).

After the fixes: 16,322 entries load, `textures.arc` lists 1,703, a 128×128 DXT1 texture draws,
the grid fills its first screenful with no scrolling and stays fully populated across nineteen
scroll notches with working set oscillating 330–365 MB rather than climbing, and the splash renders
right-side up at 512×512.

**Still out of scope and unbuilt, as designed:** entry search, the Metadata and Hex detail tabs, and
the on-disk thumbnail cache. **Still unobserved:** the app on macOS or Linux, and the greyscale
Targa row order, which needs a frame captured from the running game.

## Slice 1 — architecture

### Core additions

- `PngWriter.WritePng(Stream destination, int width, int height, ReadOnlySpan<byte> rgba32)` — new overload. The existing path-based overload becomes a two-line delegate that opens the `FileStream`. Pure refactor; all existing tests must pass untouched.
- `ThumbnailEncoder.Encode(ReadOnlySpan<byte> rgba, int width, int height, int maxEdge) → byte[]` — BCL-only. If the texture already fits inside `maxEdge` it returns the full-size PNG unchanged; otherwise it box-filters (area-average) to the target size and PNG-encodes. Deterministic, no new package. A 64px box filter is adequate at thumbnail scale and keeps the result reproducible.
- `AssetFormatDetector` gains a BMP case, so `Splash.arc` and `brush.arc` are classified as images rather than reported as broken archives.

No orchestrator type is added to Core. The view model composes `TxflCodec.Decode`, `ThumbnailEncoder.Encode` and `PngWriter.WritePng` directly; three calls do not justify a façade, and each piece is independently testable.

### Desktop additions

All Avalonia-free, following the existing `MainWindowViewModel` conventions: `INotifyPropertyChanged`, `Task.Run` for I/O, and a generation counter so a slow archive open cannot overwrite a newer selection.

- `CatalogViewModel` — data-folder loading with progress and cancellation, the category/archive tree, the current entry collection, the details/grid mode, selection, and right-pane state.
- `CatalogTreeNode`, `CatalogEntry`, `PreviewPane` — item models.
- `PreviewImage` — the single control that converts PNG bytes into an Avalonia `Bitmap`, disposing the previous bitmap on every change. Used by both the preview pane and the grid cells. The view model holds bytes and dimensions, never `Bitmap`s, which is what keeps it Avalonia-free; without this control every image swap would leak a `Bitmap`.
- `MainWindow.axaml` becomes a two-tab `TabControl`: **Game Data** and **Files**. The existing folder-browser view and its view model are untouched.

### Preview provider interface

```csharp
public interface IPreviewProvider
{
    bool CanPreview(AssetFormat format);
    Task<PreviewResult> LoadAsync(CatalogEntry entry, CancellationToken cancellationToken);
}
```

`PreviewResult` is a small discriminated state: ready (PNG bytes, width, height), undecodable (the decoder's own message), unsupported (no provider claims this format), or failed. `PreviewPane` asks a registry of providers; an unclaimed format renders "No preview available for *X*" rather than an error. Slice 1 ships exactly one implementation, the texture provider, plus the honest negative cases.

### Test wiring, and a risk to retire first

`Gizmo86.Core.Tests.csproj` gains a `ProjectReference` to `Gizmo86.Desktop`. That references a `WinExe` with Avalonia, which should be harmless because the view model touches no Avalonia type, but "should be" is not good enough here. The first task of the plan is a throwaway proof: add the reference, construct `CatalogViewModel` in one trivial test, run it. If it fails, fall back to a separate `Gizmo86.Desktop.Tests` project or to a browser class library, and find out in minutes rather than after a view model has been built on top of it.

**The cost of that reference, measured and accepted.** `Gizmo86.Core.Tests`'s build output now carries **22 `Avalonia*.dll` totalling 8,280,576 bytes (7.9 MiB)**, plus 5 `Gizmo86.Desktop.*` files (2026-09-30). The proof passed, so the reference stands: the alternative was a separate test project or moving the view models into a class library, which costs more than 7.9 MiB of inert files in an output directory, and the Avalonia-free boundary the reference could have endangered is proved by two facts rather than assumed. The full statement, with the reasoning and the two facts, is in `docs/RESEARCH.md` § Known gaps.

## Data flow

1. **Choose data folder** → `GameInstallScanner.ResolveDataDirectory(folder)`. The window displays the resolved `…\Game\data` path so the pick is never ambiguous.
2. **Discover** → `GameDataCatalog.Discover(dataDir)` on a background thread with progress and a `CancellationToken`, yielding one `ArchiveDiscovery` per archive carrying either entries or a note.
3. **Tree** → category nodes, each holding archive nodes with entry counts. Categories are known up front; materialising 16,322 small entry objects is cheap.
4. **Expand an archive** → probe each entry's first 256 bytes through `AssetFormatDetector.Detect(probe, entryName)` to fill the format column, reporting progress. This mirrors what `OpenArchive` already does in the folder browser.
5. **Select an entry** → open that archive, `OpenEntry`, read fully, `TxflCodec.Decode` to `(width, height, rgba)`, then `PngWriter.WritePng` into a `MemoryStream` for the preview. The generation guard makes the last selection win regardless of completion order.
6. **Thumbnail** → the same decode, then `ThumbnailEncoder.Encode(rgba, width, height, 128)`, memoised in a least-recently-used cache of at most 2,048 entries keyed by `(archive, entryName, offset)`. Grid cells request thumbnails as they are realised, and scrolling past a pending cell cancels its decode.

The 128px figure is chosen to cover the largest thumbnail display, the 96px grid card, without upscaling; at roughly 3-6 KB of PNG per entry the cache holds the entire 1,703-texture category in about 8 MB.

The in-memory LRU is required for slice 1, not optional: without it the 1,703-item grid is a 14-second freeze. Only the on-disk cache is deferred.

## UI

- **Toolbar** — "Choose data folder…", the resolved path, the `Details | Thumbnails` toggle, and a progress/status line.
- **Tree** (left) — category to archive, each with its entry count. Nodes that cannot be read show an inline red note, reusing the existing `ErrorMessage` pattern.
- **Details mode** (centre) — virtualized list with the existing Name, Format, Size, Offset and CRC columns plus a 40px thumbnail column.
- **Thumbnails mode** (centre) — virtualized grid of cards, 96px image above the entry name.
- **Preview pane** (right) — the Preview tab only in slice 1: the full-size image, its dimensions and format, or an honest reason why there is none. Transparency is shown over a checkerboard backing.

Virtualization is not optional: 1,703 rows in the texture category, and 3,584 in Scripts.

## Error handling

| Case | Behaviour |
|---|---|
| A payload a claimed kind's decoders do not read | `Undecodable`, with the provider's own message naming both families it does read. A PNG is this case: the detector calls one `Image` and `CanPreview` claims the kind, so refusing it is this build's limit rather than a fault in the file — and it must not be reported as `Failed`, which reaches the pane's "Could not be read" |
| stb throws on malformed pixel data | Void: there is no stb dependency left. Every decoder in the path is this repository's own, and each refusal carries a field offset and a value |
| stb BMP loses alpha / stb JPEG degrades output | Void: both export formats were removed as unwanted, so there is no stb encode path left and no fallback decision to make (§ Scope change) |
| Four non-ARC `.arc` files | Sniffed and labelled by what they are; not styled as errors |
| `movies.arc`, 0 entries | "Empty archive" state, not an error |
| Archive cannot be read | Inline red note on the tree node |
| A texture the codec cannot read | The decoder's own message in the pane; a neutral placeholder in the grid cell (no such texture exists in the PC install today — all 1,703 decode) |
| Format with no provider | "No preview available for *X*" |
| Cancellation mid-discovery | Status "Cancelled" and the partial tree discarded, never left half-built |
| Stale async decode | Generation guard; last selection wins |
| Transparency | Checkerboard backing so alpha is visible |
| 15 trailing-space entry names | Preserved verbatim in display and in cache keys; never trimmed |
| Degenerate sizes | `maxEdge < 1` throws; 1x1 and 8x8, the smallest real texture, are covered by tests |

## Testing

**Slice 0, as it now stands.** PNG output is verified for exact pixel parity by the existing independent
`TestPngReader`, and `LivePngExportParityTests` proves that round trip over real decoded game textures. A test asserts no `SixLabors` reference remains in the repository, and a second asserts no `SixLabors*.dll` in any build output. There is no second raster **encoder** to verify, so nothing can drift out of step with anything else on the write side. `Gizmo86.Core` also carries **no imaging decoder**: the Public Domain `StbImageSharp` it used to reference was there so slice 1 could decode the game's own `brush.arc` and `Splash.arc`, slice 1 decoded them through `Gizmo86.Core.Images` instead, and the package was removed on 2026-09-30 along with the fact that guarded it. `NoProjectReferencesAnImagingPackage` and `NoSourceFileImportsAnImagingPackage` now guard the absence. See § Slice 1 — built.


**Slice 1, Core.** `ThumbnailEncoder` is a no-op when the texture already fits, exact on 2x and 3x reductions against hand-computed expectations, and correct on 1x1 and 8x8 inputs, with alpha preserved and byte-identical output across repeated runs. `PngWriter.WritePng(Stream)` produces bytes identical to the path overload. BMP sniffing is covered by fixtures carrying the real leading bytes of the four files.

**Slice 1, view model.** Tree shape and counts; probe-on-expand populating the format column; selection producing the right preview state; the stale-generation race, where selecting A then B must leave B shown even if A's decode finishes last; cancellation part-way through discovery; LRU eviction and re-request; and provider routing, where a TXFL entry reaches the texture provider and a script entry reports no preview.

**Slice 1, live.** Against the installed game, read-only: 20 archives, 15 contributing entries, 16,322 entries total, Textures 1,703, `movies.arc` empty, and the four files sniffed as non-archives.

**Manual, because tests cannot prove it.** A human launches the app and confirms that a 512x512 texture is actually visible, that the grid scrolls smoothly through 1,703 cards, and that cancelling mid-discovery leaves no partial tree.

## Out of scope for these slices

Entry search, the Metadata and Hex detail tabs, the on-disk thumbnail cache keyed by source hash, audio playback and the VAG decoder, 3D model and animation decoding, bitmap font decoding, shader rendering, and any write path. The `Files` tab is unchanged.

## Follow-ups to record

1. Audio (1,813 Sounds plus 68 AudioStreams) needs a VAG decoder and a playback library; Avalonia has no audio output of its own.
2. 3D (1,797 Models, 268 Characters, 1,518 Animations) is blocked on writing mesh and skeleton decoders, not on choosing a renderer.
3. Bitmap font decoding for the two `fonts.arc` entries.
4. Scripts (3,584) and Shaders (2,404) are 37% of the catalog and are an editor problem, not a preview problem.
5. Movies, for non-PC platform data sets.
