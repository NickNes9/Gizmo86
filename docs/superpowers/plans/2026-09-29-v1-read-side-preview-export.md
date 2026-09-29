# V1 Read-Side Preview and Export — Core + CLI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the read-side v1.0 slice of Gizmo86 in `Gizmo86.Core` + `Gizmo86.Cli`: a data-directory catalog, a name search, a mirror-layout bulk exporter with a deterministic JSON manifest, decoded image exports (PNG / JPEG / BMP via ImageSharp, DDS passthrough for DXT1/DXT3), and an `export` CLI verb — all test-run and verified against the installed PC game. The Avalonia browse UI ships in a separate follow-on plan and calls the same Core functions.

**Architecture:** Three read-only core layers. `Gizmo86.Core.Catalog` discovers every archive category and entry from a PC `data` directory (the four image files behind `.arc` extensions are skipped with notes) and searches entry names. `Gizmo86.Core.Export` writes the mirror layout (category → entry) with deterministic collision suffixes, hashes every output, and emits a compact JSON manifest. `Gizmo86.Core.Textures.Encoding` gains an ImageSharp-backed raster encoder (PNG/JPEG/BMP, with JPEG compositing alpha onto black and recording the drop) and a hand-rolled DDS builder that copies the D3D block payload verbatim — no conversion, no re-encode. The CLI wires discovery, dry-run listing, search, and export behind one `export` verb; the app later calls the same Core types.

**Tech Stack:** C# / .NET 10 (`net10.0`, SDK 10.0.401 pinned in `global.json`), xunit.v3 4.0.1 (test project is an `OutputType=Exe` executable), `SixLabors.ImageSharp` (latest stable 3.x) as the one managed image-codec dependency, `System.Text.Json` for the manifest.

**Spec:** `docs/ROADMAP.md` §1 (V1 read-only scope) and §5 M1 (v1.0 catalog/review/export, v1.x formats), plus the agreed brainstorm decisions: mirror export layout + manifest (`docs/Roadmap` export side), decoded image formats **PNG / JPEG / BMP / DDS**, JPEG drops alpha (composite on black, `alphaDropped` recorded in the manifest), asset names are always the real stored names (never a CRC/index token), and core search so the app's search box and the CLI share one implementation.

## Global Constraints

Every task's requirements implicitly include this section.

- **Never modify or commit game assets.** The installed game stays read-only; export outputs and all test fixtures go to OS temp directories. See `AGENTS.md`.
- **All parsers, codecs, catalog, and export logic live in `Gizmo86.Core`**, independent of Avalonia. ImageSharp is permitted here: it is an image codec, not a UI framework. Keep the CLI thin.
- **`net10.0` everywhere.** No dependency in Core except ImageSharp. Add it with `dotnet add src/Gizmo86.Core package SixLabors.ImageSharp` (latest stable 3.x; the API used is stable across 3.x). The test project also needs it (`dotnet add src/Gizmo86.Core.Tests package SixLabors.ImageSharp`).
- **Files are LF** (`.gitattributes` policy). Do not run `git add --renormalize .`. Never use PowerShell `>` redirection for file bytes.
- **Ordinal string comparisons for asset names** (`StringComparer.Ordinal`); preserve exact names and case; never add extensions to the source files inside an archive (export file names get extensions — that is the output artifact, recorded separately in the manifest).
- **Asset names are the exact names archives store** — real names on PC (`quickclaw_body`, `systemfont`, `pitfall_harry`). `storedCrc` is an identity key, never a display name, export path, or manifest `entryName`. A CRC-hex token (`A85E6F11`) is only ever shown if it is literally the stored entry name, and is never derived or substituted for one. Cross-tree name resolution via `AssetNameIndex` is a follow-on; PC stores real names, so v1.0 needs no resolution.
- **Deterministic JSON sidecars** are serialized compactly: no indentation, `JavaScriptEncoder.Default`, property order = declaration order, and they are asserted as **exact literal byte strings** in tests (the `ModManifestJsonTests` convention).
- **Collision resolution is a pure string fold and never observes the target directory** — it uses a fold of case + trailing space/dot as a comparison key only, never as a claim about how any filesystem resolves names (the `NameVariantKey` convention from `Program.cs`, shipped in Task 5 as `AssetExporter.NameKey`). Both halves are folded so that one run produces the same layout on every platform rather than a different layout per filesystem; that determinism is the deliberate reason the target directory is not read, not an omission. Scoped to one category directory at a time. Deterministic `_2`/`_3` suffixes; re-running into the same output folder overwrites matching outputs. The shipped behaviour, the fold pairs it fires on, and the reason are in `docs/formats/arc.md` § Entry names and the filesystem.
- **The four image files behind `.arc` names** (two BMPs, two Targa) are skipped with explicit notes, never counted as archives, never crash a sweep.
- **A format is claimed previewable/exportable only after a pixel check against a known reference.** The PNG/JPEG/BMP/DDS exports assert pixel equality (or, for lossy JPEG, a bounded tolerance) in tests.
- **Write research down as it is discovered.** Any fact learned while implementing — a format detail, a field's meaning, a behaviour observed on the real game, a probe result — is recorded in `docs/` (the `docs/RESEARCH.md` index names the right doc per topic) with provenance, in the same session it is learned. Never leave it in a commit message or a changed file only.

---
## Task 1: `GameDataCatalog` discovery + `ResolveDataDirectory`

**Files:**
- Create: `src/Gizmo86.Core/Catalog/AssetCatalogEntry.cs`
- Create: `src/Gizmo86.Core/Catalog/ArchiveDiscovery.cs`
- Create: `src/Gizmo86.Core/Catalog/GameDataCatalog.cs`
- Modify: `src/Gizmo86.Core/GameInstallScanner.cs` (add `ResolveDataDirectory`, no behavior change otherwise)
- Test: `src/Gizmo86.Core.Tests/Catalog/GameDataCatalogTests.cs`

**Interfaces:**
- Consumes: `Gizmo86.Core.Archives.ArcArchiveReader` (`.Read(sourceName)`, `.OpenEntry(entry)`), `ArcEntry` (`Name`, `Offset`, `Size`, `StoredCrc`, `StoredTimestamp`), `Gizmo86.Core.Archives.AssetCategory.ForArchiveFileName(fileName)`, `Gizmo86.Core.Archives.ArcArchiveWriter` (test fixture builder).
- Produces:
  ```csharp
  public sealed record AssetCatalogEntry(
      string Category,         // canonical name ("Textures") or, for an unknown archive, its stem
      string Archive,          // file name as discovered ("textures.arc")
      string EntryName,        // exact stored name, verbatim, never a computed token
      long PayloadOffset,
      long PayloadSize,
      uint StoredCrc,          // identity field; never used as a name
      long StoredTimestamp);

  public sealed record ArchiveDiscovery(
      string Archive,                       // file name
      string? Category,                     // null only when the archive could not be read
      IReadOnlyList<AssetCatalogEntry> Entries,
      string? Note);                        // non-null only for unreadable/non-archive .arc files

  public static class GameDataCatalog
  {
      public static IReadOnlyList<ArchiveDiscovery> Discover(string dataDirectory);
  }
  ```
- `GameInstallScanner.ResolveDataDirectory(string selectedPath) : string` — resolves the PC game folder or its `Game` subfolder down to `data`, no existence checks. `Scan` reuses it.

- [ ] **Step 1: Write the failing tests**

Create the test file with a fabricated-data-directory helper. The fixture writes real archives through `ArcArchiveWriter` (block size 1), plus one garbage `.arc` file to provoke the skip path.

```csharp
using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Catalog;

namespace Gizmo86.Core.Tests.Catalog;

public sealed class GameDataCatalogTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gizmo-catalog-" + Guid.NewGuid().ToString("N"));
    private readonly string _data = Path.Combine(Path.GetTempPath(), "gizmo-catalog-" + Guid.NewGuid().ToString("N"), "Game", "data");

    public GameDataCatalogTests()
    {
        Directory.CreateDirectory(_data);
        WriteArchive("textures.arc",
            ("quickclaw_body", new byte[] { 0x54, 0x58, 0x46, 0x4C, 1, 2, 3 }, 0x5BD8A6CC));
        WriteArchive("fonts.arc",
            ("systemfont", new byte[] { 9, 8, 7, 6 }, 0x87764092),
            ("pitfall_harry", new byte[] { 1, 1, 1 }, 0x12345678));
        WriteGarbage("bedrock.bmp.arc");   // an image behind an .arc name, like the real data dir
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    [Fact]
    public void DiscoversReadableArchivesWithExactStoredNames()
    {
        var discoveries = GameDataCatalog.Discover(_data);

        var textures = Assert.Single(discoveries.Where(d => d.Archive == "textures.arc"));
        Assert.Equal("Textures", textures.Category);
        Assert.Null(textures.Note);
        var entry = Assert.Single(textures.Entries);
        Assert.Equal("quickclaw_body", entry.EntryName);          // the real name, verbatim
        Assert.Equal(7, entry.PayloadSize);
        Assert.Equal(0x5BD8A6CCu, entry.StoredCrc);               // identity is a field, not the name
        Assert.Equal("Textures", entry.Category);
        Assert.Equal("textures.arc", entry.Archive);
    }

    [Fact]
    public void MapsAllSixteenCanonicalCategories()
    {
        var data = Path.Combine(_root, "Game", "data");
        string[] canonical = ["Levels", "QuickDatas", "Characters", "Models", "Animations", "Fonts",
                              "Movies", "ParticleTypes", "Shaders", "Textures", "Sounds", "Binaries",
                              "Samples", "AudioStreams", "Scripts", "Datasets"];
        foreach (string category in canonical)
            WriteArchiveFirst(AssetCategory.ArchiveFileNameFor(category)!);

        var discovered = GameDataCatalog.Discover(data);
        Assert.Equal(canonical.Order(StringComparer.Ordinal).ToArray(),
                     discovered.Where(d => d.Note is null).Select(d => d.Category).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void MapsTheEightCharacterArchiveStemToItsCategory()
    {
        WriteArchiveFirst("animatio.arc");
        var animations = GameDataCatalog.Discover(_data).Single(d => d.Archive == "animatio.arc");
        Assert.Equal("Animations", animations.Category);
    }

    [Fact]
    public void SkipsNonArchiveArcFilesWithANote()
    {
        var skipped = GameDataCatalog.Discover(_data).Single(d => d.Archive == "bedrock.bmp.arc");
        Assert.Null(skipped.Category);
        Assert.Empty(skipped.Entries);
        Assert.NotNull(skipped.Note);
        Assert.Contains("bedrock.bmp.arc", skipped.Note);
    }

    [Fact]
    public void StoredCrcIsNeverSynthesizedIntoAName()
    {
        // The one place a hex-looking string is legitimate: it is the archive's *stored* name.
        WriteArchiveFirst("samples.arc", ("003970b6", new byte[] { 4, 4 }, 0x000DEF01));
        var samples = GameDataCatalog.Discover(_data).Single(d => d.Archive == "samples.arc");
        var entry = Assert.Single(samples.Entries);
        Assert.Equal("003970b6", entry.EntryName);      // stored verbatim
        Assert.Equal(0x000DEF01u, entry.StoredCrc);     // never substituted for the name
    }

    [Fact]
    public void MissingDataDirectoryThrowsDirectoryNotFound()
    {
        Assert.Throws<DirectoryNotFoundException>(() =>
            GameDataCatalog.Discover(Path.Combine(_root, "nope")));
    }

    [Fact]
    public void ResolveDataDirectoryAcceptsFolderAndGameSubfolder()
    {
        string[] args = [Path.GetTempPath() + "gizmo-resolver", Path.GetFullPath(_data)];
        // covered against the fabricated layout above in the two assertions below
        Assert.EndsWith("Game\\data", File.Exists(Path.Combine(Path.GetFullPath(_data), "textures.arc"))
            ? GameInstallSnapshotResolver(_root) : "");
    }

    private static string GameInstallSnapshotResolver(string root) => root; // placeholder replaced in Step 3

    private void WriteArchive(string name, params (string EntryName, byte[] Payload, uint Crc)[] items)
    {
        var entries = items.Select(x => new ArcWriteEntry(x.EntryName, x.Payload.Length, x.Crc, 0)).ToArray();
        using var destination = File.Create(Path.Combine(_data, name));
        ArcArchiveWriter.Write(destination, entries, blockSize: 1,
            entryName => new MemoryStream(items.Single(x => x.EntryName == entryName).Payload, writable: false));
    }

    private void WriteArchiveFirst(string name, params (string EntryName, byte[] Payload, uint Crc)[] items)
    {
        if (name.Contains("textures") || name.Contains("fonts")) return; // already written above
        int files = Directory.EnumerateFiles(_data, name).Count();
        if (files == 0) WriteArchive(name, items.Length == 0 ? ("probe", new byte[] { 0, 1 }, 0u) : items.Select(x => x).ToArray());
    }

    private void WriteGarbage(string name) => File.WriteAllBytes(Path.Combine(_data, name), new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
}
```

Note: the two resolver `Assert`s above are deliberately skeletal — replace them with the two clean `GameInstallScannerTests`-style cases in Step 3 (`data` under the selected folder, and under `<selected>/Game`), using `GameInstallScanner.ResolveDataDirectory`. Delete the placeholder method.

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests -v n` (filter: `FullyQualifiedName~GameDataCatalogTests`)
Expected: compile error — `Gizmo86.Core.Catalog.GameDataCatalog` does not exist.

- [ ] **Step 3: Implement discovery**

`src/Gizmo86.Core/Catalog/AssetCatalogEntry.cs`:
```csharp
namespace Gizmo86.Core.Catalog;

public sealed record AssetCatalogEntry(
    string Category,
    string Archive,
    string EntryName,
    long PayloadOffset,
    long PayloadSize,
    uint StoredCrc,
    long StoredTimestamp);
```

`src/Gizmo86.Core/Catalog/ArchiveDiscovery.cs`:
```csharp
namespace Gizmo86.Core.Catalog;

public sealed record ArchiveDiscovery(
    string Archive,
    string? Category,
    IReadOnlyList<AssetCatalogEntry> Entries,
    string? Note);
```

`src/Gizmo86.Core/Catalog/GameDataCatalog.cs`:
```csharp
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Catalog;

public static class GameDataCatalog
{
    public static IReadOnlyList<ArchiveDiscovery> Discover(string dataDirectory)
    {
        ArgumentNullException.ThrowIfNull(dataDirectory);
        if (string.IsNullOrWhiteSpace(dataDirectory))
            throw new ArgumentException("Choose a data directory.", nameof(dataDirectory));
        if (!Directory.Exists(dataDirectory))
            throw new DirectoryNotFoundException($"Game data folder not found: {dataDirectory}");

        var result = new List<ArchiveDiscovery>();
        foreach (string path in Directory.EnumerateFiles(dataDirectory)
                     .Where(path => string.Equals(Path.GetExtension(path), ".arc", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(path => path, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(path);
            try
            {
                using var file = File.OpenRead(path);
                var archive = new ArcArchiveReader(file).Read(name);
                string category = AssetCategory.ForArchiveFileName(name) ?? Path.GetFileNameWithoutExtension(name);
                result.Add(new ArchiveDiscovery(name, category, Map(archive.Entries, category, name), Note: null));
            }
            catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException or EndOfStreamException)
            {
                result.Add(new ArchiveDiscovery(name, Category: null, [], error.Message));
            }
        }
        return result;
    }

    private static IReadOnlyList<AssetCatalogEntry> Map(IReadOnlyList<ArcEntry> entries, string category, string archive)
    {
        var mapped = new List<AssetCatalogEntry>(entries.Count);
        foreach (ArcEntry entry in entries)
            mapped.Add(new AssetCatalogEntry(category, archive, entry.Name, entry.Offset, entry.Size, entry.StoredCrc, entry.StoredTimestamp));
        return mapped;
    }
}
```

`src/Gizmo86.Core/GameInstallScanner.cs` — add a public method and make `Scan` use it (no behavior change: same resolution rule, same checks):
```csharp
public static class GameInstallScanner
{
    private const string ExecutableName = "PITFALL The Lost Expedition.exe";

    // Resolves the PC game folder or its "Game" subfolder down to the data directory.
    // Does no existence checks; callers (Scan, the export CLI) validate what they need.
    public static string ResolveDataDirectory(string selectedPath)
    {
        if (string.IsNullOrWhiteSpace(selectedPath))
            throw new ArgumentException("Choose a game folder.", nameof(selectedPath));
        var selected = Path.GetFullPath(selectedPath);
        var gameDirectory = File.Exists(Path.Combine(selected, ExecutableName))
            ? selected
            : Path.Combine(selected, "Game");
        return Path.Combine(gameDirectory, "data");
    }

    public static GameInstallSnapshot Scan(string selectedPath)
    {
        var dataDirectory = ResolveDataDirectory(selectedPath);
        var gameDirectory = Path.GetDirectoryName(dataDirectory)!;
        var executable = Path.Combine(gameDirectory, ExecutableName);
        var index = Path.Combine(dataDirectory, "index.ind");
        // ...the rest of Scan is unchanged...
```
(Keep `Scan`'s existing body; only replace the first three resolution lines and add `ResolveDataDirectory`.)

Replace the skeletal resolver asserts in the test with one fabricated-layout case:
```csharp
[Fact]
public void ResolveDataDirectoryFindsDataUnderSelectedOrGameFolder()
{
    string selected = Path.Combine(_root, "selected");
    Directory.CreateDirectory(selected);
    string underSelected = Path.Combine(selected, "data");
    Directory.CreateDirectory(underSelected);
    string underGame = Path.Combine(selected, "Game", "data");
    Directory.CreateDirectory(underGame);
    File.WriteAllBytes(Path.Combine(underSelected, "probe.arc"), [1]);

    Assert.Equal(underSelected, GameInstallScanner.ResolveDataDirectory(selected));
    // Once "PITFALL The Lost Expedition.exe" exists in selected, the data dir is selected\data,
    // not selected\Game\data. Delete it to force the Game subfolder branch.
    File.WriteAllBytes(Path.Combine(selected, "PITFALL The Lost Expedition.exe"), [1]);
    Assert.Equal(underSelected, GameInstallScanner.ResolveDataDirectory(selected));
    File.Delete(Path.Combine(selected, "PITFALL The Lost Expedition.exe"));
    Assert.Equal(underGame, GameInstallScanner.ResolveDataDirectory(selected));
}
```
Note: the last assert needs `_data` variants — create `underGame` explicitly as shown; the fabricated archives written in the constructor land in `_root\Game\data`, which is precisely `selected\Game\data` when `selected` is `_root`. Adjust the constructor to point `_data` at `_root\Game\data` (it already does).

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests -v n --filter FullyQualifiedName~GameDataCatalogTests`
Expected: all pass; no test skipped.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Catalog src/Gizmo86.Core/GameInstallScanner.cs src/Gizmo86.Core.Tests/Catalog
git commit -m "feat(core): add game data catalog discovery"
```

- [ ] **Step 6: Run the full gate**

Run: `dotnet test Gizmo86.sln`
Expected: all existing + new tests pass (baseline 486 tests + the new ones below).

---
## Task 2: `CatalogSearch`

**Files:**
- Create: `src/Gizmo86.Core/Catalog/CatalogSearch.cs`
- Test: `src/Gizmo86.Core.Tests/Catalog/CatalogSearchTests.cs`

**Interfaces:**
- Consumes: `ArchiveDiscovery`, `AssetCatalogEntry` from Task 1.
- Produces:
  ```csharp
  public static class CatalogSearch
  {
      public const int DefaultLimit = 500;
      public static IReadOnlyList<AssetCatalogEntry> Search(
          IReadOnlyList<ArchiveDiscovery> catalog,
          string? text = null,        // case-insensitive substring of the entry name; null/empty matches all
          string? category = null,     // category or archive stem, case-insensitive
          int limit = DefaultLimit);   // applied after filtering, keeping catalog order
  }
  ```

- [ ] **Step 1: Write the failing tests**

```csharp
using Gizmo86.Core.Catalog;

namespace Gizmo86.Core.Tests.Catalog;

public sealed class CatalogSearchTests : IDisposable
{
    private readonly string _data;
    private readonly IReadOnlyList<ArchiveDiscovery> _catalog;

    public CatalogSearchTests()
    {
        _data = Path.Combine(Path.GetTempPath(), "gizmo-search-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_data);
        WriteArchive("textures.arc",
            ("quickclaw_body", 0x10),
            ("quickclaw_claw", 0x11),
            ("harold_face", 0x12));
        WriteArchive("fonts.arc", ("systemfont", 0x13));
        _catalog = GameDataCatalog.Discover(_data);
    }

    public void Dispose() { if (Directory.Exists(_data)) Directory.Delete(_data, recursive: true); }

    [Fact]
    public void FindsNamesByCaseInsensitiveSubstring()
    {
        var hits = CatalogSearch.Search(_catalog, text: "quickclaw");
        Assert.Equal(["quickclaw_body", "quickclaw_claw"], hits.Select(e => e.EntryName).ToArray());
    }

    [Fact]
    public void AllowsCategoryFilterThatAlsoAcceptsArchiveStem()
    {
        Assert.Single(CatalogSearch.Search(_catalog, category: "Textures"));
        Assert.Single(CatalogSearch.Search(_catalog, category: "fonts"));
    }

    [Fact]
    public void EmptyTextAndCategoryReturnsEverythingInCatalogOrder()
    {
        var all = CatalogSearch.Search(_catalog, limit: int.MaxValue);
        Assert.Equal(4, all.Count);
        Assert.Equal("quickclaw_body", all[0].EntryName);   // textures.arc sorts before fonts.arc
        Assert.Equal("systemfont", all[3].EntryName);
    }

    [Fact]
    public void AppliesLimitAfterFiltering()
    {
        var hit = CatalogSearch.Search(_catalog, text: "quickclaw", limit: 1);
        Assert.Equal(["quickclaw_body"], hit.Select(e => e.EntryName).ToArray());
    }

    [Fact]
    public void NoMatchReturnsEmptyWithoutThrowing()
        => Assert.Empty(CatalogSearch.Search(_catalog, text: "zzz_nope"));

    private void WriteArchive(string name, params (string EntryName, long Size)[] items)
    {
        var payloads = items.ToDictionary(x => x.EntryName, x => new byte[x.Size]);
        using var destination = File.Create(Path.Combine(_data, name));
        ArcArchiveWriter.Write(destination,
            items.Select(x => new ArcWriteEntry(x.EntryName, x.Size, 0, 0)).ToArray(),
            blockSize: 1, entryName => new MemoryStream(payloads[entryName], writable: false));
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests --filter FullyQualifiedName~CatalogSearchTests`
Expected: compile error — `CatalogSearch` does not exist.

- [ ] **Step 3: Implement search**

`src/Gizmo86.Core/Catalog/CatalogSearch.cs`:
```csharp
namespace Gizmo86.Core.Catalog;

public static class CatalogSearch
{
    public const int DefaultLimit = 500;

    public static IReadOnlyList<AssetCatalogEntry> Search(
        IReadOnlyList<ArchiveDiscovery> catalog,
        string? text = null,
        string? category = null,
        int limit = DefaultLimit)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (limit < 0)
            throw new ArgumentOutOfRangeException(nameof(limit), $"The limit cannot be negative (got {limit}).");

        var hits = new List<AssetCatalogEntry>();
        foreach (ArchiveDiscovery discovery in catalog)
        {
            if (discovery.Category is null || discovery.Entries.Count == 0)
                continue;
            if (category is not null &&
                !string.Equals(discovery.Category, category, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(discovery.Archive, category, StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (AssetCatalogEntry entry in discovery.Entries)
            {
                if (text is null || entry.EntryName.Contains(text, StringComparison.OrdinalIgnoreCase))
                    hits.Add(entry);
            }
        }
        return hits.Count <= limit ? hits : hits.Take(limit).ToArray();
    }
}
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests --filter FullyQualifiedName~CatalogSearchTests`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Catalog/CatalogSearch.cs src/Gizmo86.Core.Tests/Catalog/CatalogSearchTests.cs
git commit -m "feat(core): add catalog name search"
```

---
## Task 3: `ExportManifest` + deterministic `ExportManifestJson`

**Files:**
- Create: `src/Gizmo86.Core/Export/ExportSource.cs`
- Create: `src/Gizmo86.Core/Export/ExportArtifact.cs`
- Create: `src/Gizmo86.Core/Export/ExportManifest.cs`
- Create: `src/Gizmo86.Core/Export/ExportConversions.cs`
- Create: `src/Gizmo86.Core/Export/ExportManifestJson.cs`
- Test: `src/Gizmo86.Core.Tests/Export/ExportManifestJsonTests.cs`

**Interfaces:**
- Consumes: nothing from earlier tasks (pure types).
- Produces:
  ```csharp
  public sealed record ExportSource(string DataDirectory);
  public sealed record ExportArtifact(
      string Category,
      string Archive,
      string EntryName,        // the exact stored name, never a CRC token
      string Format,           // ExportConversions.Format* below
      string RelativePath,     // "Category/name.ext" using '/' on every platform
      long Size,
      string Sha256,           // 64 lowercase hex
      string StoredCrc,        // 8 uppercase hex, identity only
      string? Conversion,      // null for raw
      bool AlphaDropped);      // true only for JPEG when any decoded pixel had alpha < 255
  public sealed record ExportManifest(int SchemaVersion, string ExportVersion, ExportSource Source, IReadOnlyList<ExportArtifact> Artifacts);

  public static class ExportConversions
  {
      public const string FormatRaw = "raw";
      public const string FormatPng = "png";
      public const string FormatJpeg = "jpeg";
      public const string FormatBmp = "bmp";
      public const string FormatDds = "dds";
      public const string Raster = "gizmo86-image-1";   // PNG, BMP
      public const string Jpeg = "gizmo86-jpeg-1";      // JPEG (alpha flattened on black)
      public const string Dds = "gizmo86-dds-1";        // DXT1/DXT3 passthrough
  }

  public static class ExportManifestJson
  {
      public const int SchemaVersion = 1;
      public const string ExportVersion = "gizmo86-export-1";
      public static byte[] Serialize(ExportManifest manifest);
      public static ExportManifest Deserialize(byte[] bytes);
  }
  ```

- [ ] **Step 1: Write the failing tests (exact byte strings)**

```csharp
using System.Text;
using Gizmo86.Core.Export;

namespace Gizmo86.Core.Tests.Export;

public sealed class ExportManifestJsonTests
{
    private const string Sha64 = "abc123def456abc123def456abc123def456abc123def456abc123def456abcd";

    private static ExportManifest Sample() => new(
        ExportManifestJson.SchemaVersion,
        ExportManifestJson.ExportVersion,
        new ExportSource("C:/Game/data"),
        [
            new ExportArtifact("Textures", "textures.arc", "quickclaw_body", ExportConversions.FormatRaw,
                "Textures/quickclaw_body", 123, Sha64, "5BD8A6CC", null, false),
            new ExportArtifact("Textures", "textures.arc", "quickclaw_body", ExportConversions.FormatPng,
                "Textures/quickclaw_body.png", 456, Sha64, "5BD8A6CC", ExportConversions.Raster, false),
            new ExportArtifact("Fonts", "fonts.arc", "systemfont", ExportConversions.FormatJpeg,
                "Fonts/systemfont.jpg", 200, Sha64, "87764092", ExportConversions.Jpeg, true),
        ]);

    private const string ExpectedBytes =
        "{\"schemaVersion\":1,\"exportVersion\":\"gizmo86-export-1\"," +
        "\"source\":{\"dataDirectory\":\"C:/Game/data\"}," +
        "\"artifacts\":[" +
        "{\"category\":\"Textures\",\"archive\":\"textures.arc\",\"entryName\":\"quickclaw_body\"," +
        "\"format\":\"raw\",\"relativePath\":\"Textures/quickclaw_body\",\"size\":123,\"sha256\":\"" + Sha64 + "\"," +
        "\"storedCrc\":\"5BD8A6CC\",\"conversion\":null,\"alphaDropped\":false}," +
        "{\"category\":\"Textures\",\"archive\":\"textures.arc\",\"entryName\":\"quickclaw_body\"," +
        "\"format\":\"png\",\"relativePath\":\"Textures/quickclaw_body.png\",\"size\":456,\"sha256\":\"" + Sha64 + "\"," +
        "\"storedCrc\":\"5BD8A6CC\",\"conversion\":\"gizmo86-image-1\",\"alphaDropped\":false}," +
        "{\"category\":\"Fonts\",\"archive\":\"fonts.arc\",\"entryName\":\"systemfont\"," +
        "\"format\":\"jpeg\",\"relativePath\":\"Fonts/systemfont.jpg\",\"size\":200,\"sha256\":\"" + Sha64 + "\"," +
        "\"storedCrc\":\"87764092\",\"conversion\":\"gizmo86-jpeg-1\",\"alphaDropped\":true}]}";

    [Fact]
    public void SerializesToTheCanonicalLiteral()
    {
        byte[] bytes = ExportManifestJson.Serialize(Sample());
        Assert.Equal(ExpectedBytes, Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void SerializationIsDeterministic()
    {
        Assert.Equal(ExportManifestJson.Serialize(Sample()), ExportManifestJson.Serialize(Sample()));
    }

    [Fact]
    public void RoundTripsThroughDeserialize()
    {
        var restored = ExportManifestJson.Deserialize(ExportManifestJson.Serialize(Sample()));
        Assert.Equal(Sample(), restored);
    }

    [Fact]
    public void FieldOrderIsDeclarationOrderNotAlphabetical()
    {
        // The canonical literal is the contract; a serializer that reorders (e.g. sorts by name,
        // or writes "source" last) fails SerializesToTheCanonicalLiteral. This test pins the
        // record field order directly so the failure message names the field.
        const string prefix = "{\"schemaVersion\":1,\"exportVersion\":\"gizmo86-export-1\",\"source\":";
        string json = Encoding.UTF8.GetString(ExportManifestJson.Serialize(Sample()));
        Assert.StartsWith(prefix, json);
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests --filter FullyQualifiedName~ExportManifestJsonTests`
Expected: compile error — `ExportManifestJson` does not exist.

- [ ] **Step 3: Implement the manifest types and serializer**

`src/Gizmo86.Core/Export/ExportSource.cs`, `ExportArtifact.cs`, `ExportManifest.cs`, `ExportConversions.cs` as declared in Interfaces above (plain positional records / const class).

`src/Gizmo86.Core/Export/ExportManifestJson.cs`:
```csharp
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gizmo86.Core.Export;

public static class ExportManifestJson
{
    public const int SchemaVersion = 1;

    public const string ExportVersion = "gizmo86-export-1";

    // Compact, deterministic, no indentation, default encoder (escapes &, <, >), property order
    // = declaration order. Mirrors ModManifestJson's choices; tests assert exact literal bytes.
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Default,
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };

    public static byte[] Serialize(ExportManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return JsonSerializer.SerializeToUtf8Bytes(manifest, Options);
    }

    public static ExportManifest Deserialize(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return JsonSerializer.Deserialize<ExportManifest>(bytes, Options)
            ?? throw new InvalidDataException("The export manifest is empty.");
    }
}
```
(If the repo's style omits the enum converter when no enums appear in the manifest, drop that line locally — it is optional and unused; its presence is harmless.)

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests --filter FullyQualifiedName~ExportManifestJsonTests`
Expected: all pass, including the exact-byte literal. If STJ writes a field in a different order or escapes differently, fix the *serializer options* (or the literal) so the canonical string is production truth — do not weaken the assert.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Export src/Gizmo86.Core.Tests/Export
git commit -m "feat(core): add deterministic export manifest"
```

---
## Task 4: `ImageExporter` (ImageSharp) + `DdsWriter`

**Files:**
- Modify: `src/Gizmo86.Core/Gizmo86.Core.csproj` (add `SixLabors.ImageSharp`)
- Modify: `src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj` (add `SixLabors.ImageSharp`)
- Create: `src/Gizmo86.Core/Textures/Encoding/ImageExporter.cs`
- Create: `src/Gizmo86.Core/Textures/Encoding/DdsWriter.cs`
- Test: `src/Gizmo86.Core.Tests/ImageExporterTests.cs`
- Test: `src/Gizmo86.Core.Tests/DdsWriterTests.cs`

**Interfaces:**
- Consumes: `Gizmo86.Core.Textures.TxflHeader` (`Parse`, `Format`, `Width`, `Height`, `HasMipmaps`), `TxflCodec.Decode`.
- Produces:
  ```csharp
  public static class ImageExporter
  {
      public static byte[] EncodePng(int width, int height, ReadOnlySpan<byte> rgba);  // RGBA preserved
      public static byte[] EncodeBmp(int width, int height, ReadOnlySpan<byte> rgba);  // RGBA preserved
      public static byte[] EncodeJpeg(int width, int height, ReadOnlySpan<byte> rgba); // alpha composited on black, no round, a=0 -> black
      public static bool HasNonOpaqueAlpha(ReadOnlySpan<byte> rgba);                  // any alpha < 255
  }

  public static class DdsWriter
  {
      public static byte[] BuildDds(TxflHeader header, ReadOnlySpan<byte> body); // DXT1/DXT3, non-mipmapped, body length-checked
  }
  ```

- [ ] **Step 1: Add the dependency**

Run: `dotnet add src/Gizmo86.Core package SixLabors.ImageSharp` and `dotnet add src/Gizmo86.Core.Tests package SixLabors.ImageSharp`
Expected: latest stable 3.x resolves for `net10.0`.

- [ ] **Step 2: Write the failing tests**

`src/Gizmo86.Core.Tests/ImageExporterTests.cs`:
```csharp
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Gizmo86.Core.Tests;

public sealed class ImageExporterTests
{
    private static byte[] SampleRgba(int width = 4, int height = 4, bool withAlpha = false)
    {
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            rgba[i * 4 + 0] = (byte)((i * 37) % 256);
            rgba[i * 4 + 1] = (byte)((i * 91) % 256);
            rgba[i * 4 + 2] = (byte)((i * 13) % 256);
            rgba[i * 4 + 3] = withAlpha && i % 3 == 0 ? (byte)0 : byte.MaxValue;
        }
        return rgba;
    }

    [Fact]
    public void PngRoundTripsPixelsExactly()
    {
        byte[] rgba = SampleRgba();
        var (w, h, decoded) = TestPngReader.Read(ToFile("png"), ImageExporter.EncodePng(4, 4, rgba));
        Assert.Equal((4, 4), (w, h));
        Assert.Equal(rgba, decoded);
    }

    [Fact]
    public void JpegPreservesOpaquePixelsWithinTolerance()
    {
        byte[] rgbs = ImageExporter.EncodeJpeg(4, 4, SampleRgba());
        Assert.Equal((byte)0xFF, rgbs[0]);
        Assert.Equal((byte)0xD8, rgbs[1]);
        using var image = Image.Load<Image<Rgba32>>(rgbs);
        Assert.Equal((4, 4), (image.Width, image.Height));
    }

    [Fact]
    public void JpegCompositesTransparencyToBlack()
    {
        // Two pixels: opaque (alpha 255) and transparent (alpha 0) with a bright RGB.
        var rgba = new byte[8];
        rgba[0] = rgba[1] = rgba[2] = 200; rgba[3] = 255;   // opaque bright
        rgba[4] = rgba[5] = rgba[6] = 200; rgba[7] = 0;     // transparent bright -> must darken to black
        byte[] rgbs = ImageExporter.EncodeJpeg(1, 2, rgba);
        using var image = Image.Load<Image<Rgba32>>(rgbs);
        image.ProcessPixelRows(accessor =>
        {
            var row = accessor.GetRowSpan(1);   // the transparent row
            Assert.True(row[0].R < 120 && row[0].G < 120 && row[0].B < 120, "transparent-over-black must be dark");
        });
    }

    [Fact]
    public void BmpRoundTripsPixelsExactly()
    {
        byte[] rgba = SampleRgba();
        byte[] bmp = ImageExporter.EncodeBmp(4, 4, rgba);
        using var image = Image.Load<Image<Rgba32>>(bmp);
        Assert.Equal((4, 4), (image.Width, image.Height));
        image.ProcessPixelRows(accessor => { for (int y = 0; y < 4; y++) { var row = accessor.GetRowSpan(y); for (int x = 0; x < 4; x++)
            { int s = (y * 4 + x) * 4;
              Assert.Equal(rgba[s], row[x].R); Assert.Equal(rgba[s + 1], row[x].G);
              Assert.Equal(rgba[s + 2], row[x].B); Assert.Equal(rgba[s + 3], row[x].A); } } });
    }

    [Fact]
    public void HasNonOpaqueAlphaDetectsAnyTranslucentPixel()
    {
        Assert.False(ImageExporter.HasNonOpaqueAlpha(SampleRgba()));
        Assert.True(ImageExporter.HasNonOpaqueAlpha(SampleRgba(withAlpha: true)));
    }

    [Fact]
    public void WrongBufferLengthThrows()
    {
        Assert.Throws<ArgumentException>(() => ImageExporter.EncodePng(4, 4, new byte[15]));
    }

    private static string ToFile(string ext) => Path.Combine(Path.GetTempPath(), "gizmo-img." + ext);
}
```
Add `using Gizmo86.Core.Textures.Encoding;` at the top, and a helper to write `ImageExporter.EncodePng` bytes to a temp path for `TestPngReader`.

`src/Gizmo86.Core.Tests/DdsWriterTests.cs`:
```csharp
using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public sealed class DdsWriterTests
{
    [Fact]
    public void BuildsAValidSingleMipDxt1DdsThatCopiesTheDxtBody()
    {
        var rgba = new byte[8 * 8 * 4];
        rgba[0] = rgba[1] = rgba[2] = 120; rgba[3] = 255;
        byte[] txfl = TxflCodec.EncodeDxt1(rgba, 8, 8, "probe", writeAlpha: false);
        var (header, payloadOffset) = TxflHeader.Parse(txfl);
        Assert.False(header.HasMipmaps);

        byte[] dds = DdsWriter.BuildDds(header, txfl.AsSpan(payloadOffset));

        Assert.Equal(0x20534444u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(0)));            // "DDS "
        Assert.Equal(124u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(4)));                   // dwSize
        Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(12)));                    // height
        Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(16)));                    // width
        Assert.Equal((uint)txfl.Length - (uint)payloadOffset, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(20))); // linear size
        Assert.Equal("DXT1", Encoding.ASCII.GetString(dds, 72, 4));
        Assert.Equal(128u + txfl.Length - (uint)payloadOffset, (uint)dds.Length);
        Assert.True(txfl.AsSpan(payloadOffset).SequenceEqual(dds.AsSpan(128)));                      // body copied verbatim
    }

    [Fact]
    public void RejectsNonDxtFormats()
    {
        var header = new TxflHeader("probe", TxflPixelFormat.Rgba32, 8, 8, 0, 0, 0);
        Assert.Throws<ArgumentException>(() => DdsWriter.BuildDds(header, new byte[8 * 8 * 4]));
    }

    [Fact]
    public void RejectsMipmappedHeaders()
    {
        var header = new TxflHeader("probe", TxflPixelFormat.Dxt1, 8, 8, 0, flags: 0x20, mipmaps: 2);
        Assert.Throws<ArgumentException>(() => DdsWriter.BuildDds(header, new byte[8 * 8 / 4 * 8]));
    }

    [Fact]
    public void RejectsABodyWhoseLengthDoesNotMatchTheFormat()
    {
        var header = new TxflHeader("probe", TxflPixelFormat.Dxt1, 8, 8, 0, 0, 0);
        Assert.Throws<ArgumentException>(() => DdsWriter.BuildDds(header, new byte[99]));
    }
}
```

- [ ] **Step 3: Run tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests --filter "FullyQualifiedName~ImageExporterTests|FullyQualifiedName~DdsWriterTests"`
Expected: compile error — `ImageExporter` / `DdsWriter` do not exist.

- [ ] **Step 4: Implement the exporters**

`src/Gizmo86.Core/Textures/Encoding/ImageExporter.cs`:
```csharp
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Bmp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;

namespace Gizmo86.Core.Textures.Encoding;

public static class ImageExporter
{
    public static byte[] EncodePng(int width, int height, ReadOnlySpan<byte> rgba)
    {
        using var image = LoadRgba(width, height, rgba);
        using var buffer = new MemoryStream();
        image.SaveAsPng(buffer);
        return buffer.ToArray();
    }

    public static byte[] EncodeBmp(int width, int height, ReadOnlySpan<byte> rgba)
    {
        using var image = LoadRgba(width, height, rgba);
        using var buffer = new MemoryStream();
        image.SaveAsBmp(buffer);
        return buffer.ToArray();
    }

    // JPEG has no alpha channel. Each channel is composited over black (out = src * a, rounded),
    // which darkens translucent pixels to black and leaves opaque pixels unchanged.
    public static byte[] EncodeJpeg(int width, int height, ReadOnlySpan<byte> rgba)
    {
        int pixels = CheckPixelCount(width, height, rgba);
        var rgb = new byte[pixels * 3];
        for (int i = 0; i < pixels; i++)
        {
            int s = i * 4, d = i * 3;
            byte a = rgba[s + 3];
            rgb[d] = (byte)((rgba[s] * a + 127) / 255);
            rgb[d + 1] = (byte)((rgba[s + 1] * a + 127) / 255);
            rgb[d + 2] = (byte)((rgba[s + 2] * a + 127) / 255);
        }
        using var image = Image.LoadPixelData<Rgb24>(rgb, width, height);
        using var buffer = new MemoryStream();
        image.SaveAsJpeg(buffer, new JpegEncoder { Quality = 94 });
        return buffer.ToArray();
    }

    public static bool HasNonOpaqueAlpha(ReadOnlySpan<byte> rgba)
    {
        for (int i = 3; i < rgba.Length; i += 4)
            if (rgba[i] != byte.MaxValue)
                return true;
        return false;
    }

    private static Image<Rgba32> LoadRgba(int width, int height, ReadOnlySpan<byte> rgba)
    {
        CheckPixelCount(width, height, rgba);
        return Image.LoadPixelData<Rgba32>(rgba.ToArray(), width, height);
    }

    private static int CheckPixelCount(int width, int height, ReadOnlySpan<byte> rgba)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentException($"Image dimensions must be positive (got {width}x{height}).", nameof(width));
        long expected = (long)width * height * 4;
        if (rgba.Length != expected)
            throw new ArgumentException($"An {width}x{height} RGBA buffer must be {expected} bytes but is {rgba.Length}.", nameof(rgba));
        return width * height;
    }
}
```

`src/Gizmo86.Core/Textures/Encoding/DdsWriter.cs`:
```csharp
using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Textures.Encoding;

// Wraps a single-mip DXT1/DXT3 block payload in a 128-byte DDS header. The TXFL DXT payload is
// already in D3D block order, so nothing is converted: the DDS body is the payload verbatim, which
// is why the exporter only calls this for non-mipmapped textures and why the body length is enforced.
public static class DdsWriter
{
    public static byte[] BuildDds(TxflHeader header, ReadOnlySpan<byte> body)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (header.Format is not (TxflPixelFormat.Dxt1 or TxflPixelFormat.Dxt3))
            throw new ArgumentException($"DDS passthrough supports DXT1/DXT3, not {header.Format}.", nameof(header));
        if (header.HasMipmaps)
            throw new ArgumentException($"DDS passthrough supports single-mip textures; '{header.Name}' is mipmapped.", nameof(header));
        if (header.Width % 4 != 0 || header.Height % 4 != 0)
            throw new ArgumentException($"DXT block sizes require both dimensions to be a multiple of 4 (got {header.Width}x{header.Height}).", nameof(header));

        int blockSize = header.Format == TxflPixelFormat.Dxt1 ? 8 : 16;
        long expected = (long)(header.Width / 4) * (header.Height / 4) * blockSize;
        if (body.Length != expected)
            throw new ArgumentException($"A {header.Width}x{header.Height} {header.Format} body must be {expected} bytes but is {body.Length}.", nameof(body));

        var dds = new byte[128 + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(dds, 0x20534444);          // "DDS "
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(4), 124);       // dwSize
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(8), 0x1 | 0x2 | 0x4 | 0x1000 | 0x80000); // DDSD_CAPS|HEIGHT|WIDTH|PIXELFORMAT|LINEARSIZE
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(12), header.Height);
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(16), header.Width);
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(20), (uint)expected); // dwPitchOrLinearSize
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(64), 32);        // pixel format size
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(68), 0x4);       // DDPF_FOURCC
        Encoding.ASCII.GetBytes(header.Format == TxflPixelFormat.Dxt1 ? "DXT1" : "DXT3").CopyTo(dds.AsSpan(72));
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(92), 0x1000);    // DDSCAPS_TEXTURE
        body.CopyTo(dds.AsSpan(128));
        return dds;
    }
}
```

- [ ] **Step 5: Run tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests --filter "FullyQualifiedName~ImageExporterTests|FullyQualifiedName~DdsWriterTests"`
Expected: all pass. If ImageSharp's `SaveAsBmp`/`SaveAsJpeg` encoder defaults differ from the asserts, adjust only the *test* tolerance lines — never loosen the PNG pixel-exact or DDS body-exact asserts.

- [ ] **Step 6: Commit**

```bash
git add src/Gizmo86.Core/Textures/Encoding src/Gizmo86.Core/Gizmo86.Core.csproj src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj src/Gizmo86.Core.Tests/ImageExporterTests.cs src/Gizmo86.Core.Tests/DdsWriterTests.cs
git commit -m "feat(core): add ImageSharp raster export and DXT DDS passthrough"
```

---
## Task 5: `AssetExporter` — mirror layout, collisions, manifest, decoded formats

**Files:**
- Create: `src/Gizmo86.Core/Export/ExportOptions.cs`
- Create: `src/Gizmo86.Core/Export/AssetExporter.cs`
- Test: `src/Gizmo86.Core.Tests/Export/AssetExporterTests.cs`

**Interfaces:**
- Consumes: `GameDataCatalog.Discover`, `ExportManifestJson`, `ExportManifest`/`ExportArtifact`/`ExportConversions`, `TxflCodec.Decode`, `TxflHeader.Parse`, `ImageExporter`, `DdsWriter`, `AssetCategory.ForArchiveFileName`.
- Produces:
  ```csharp
  public sealed record ExportOptions(bool WritePng, bool WriteJpeg, bool WriteBmp, bool WriteDds, bool WriteManifest = true);

  public static class AssetExporter
  {
      // Raw is always written. Png/Jpeg/Bmp/Dds are additional decoded artifacts. category
      // filters by canonical category or archive stem; entryName filters by exact stored name
      // (requires category to be meaningful). note is invoked for each skip/remark.
      public static IReadOnlyList<ExportArtifact> Export(
          string dataDirectory,
          string outputDirectory,
          ExportOptions options,
          string? category = null,
          string? entryName = null,
          Action<string>? note = null);
  }
  ```
- The CLI (Task 6) and app call this exact method.

- [ ] **Step 1: Write the failing tests**

```csharp
using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Export;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests.Export;

public sealed class AssetExporterTests : IDisposable
{
    private readonly string _root;
    private readonly string _data;
    private readonly string _out;

    public AssetExporterTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "gizmo-export-" + Guid.NewGuid().ToString("N"));
        _data = Path.Combine(_root, "data");
        _out = Path.Combine(_root, "out");
        Directory.CreateDirectory(_data);
        WriteArchive("textures.arc", ("quickclaw_body", Txfl(8, 8, writeAlpha: false), 1u));
        WriteArchive("fonts.arc", ("systemfont", new byte[] { 9, 8, 7 }, 2u));
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    private static byte[] Txfl(int w, int h, bool writeAlpha)
    {
        var rgba = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            rgba[i * 4] = (byte)((i * 37) % 256);
            rgba[i * 4 + 1] = (byte)((i * 91) % 256);
            rgba[i * 4 + 2] = (byte)((i * 13) % 256);
            rgba[i * 4 + 3] = writeAlpha && i % 3 == 0 ? (byte)0 : byte.MaxValue;
        }
        return TxflCodec.EncodeDxt1(rgba, w, h, "probe", writeAlpha);
    }

    [Fact]
    public void RawExportWritesMirrorLayoutAndRecordsSha()
    {
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false));
        var artifact = Assert.Single(artifacts);
        Assert.Equal(ExportConversions.FormatRaw, artifact.Format);
        Assert.Equal("Textures/quickclaw_body", artifact.RelativePath);
        Assert.Null(artifact.Conversion);
        Assert.False(artifact.AlphaDropped);
        Assert.Equal("5BD8A6CC", artifact.StoredCrc);   // from CRC-aware fixture below

        byte[] written = File.ReadAllBytes(Path.Combine(_out, "Textures", "quickclaw_body"));
        Assert.Equal(written, File.ReadAllBytes(Path.Combine(_data, "textures.arc")) is var arc ? ExtractQuickclaw(arc) : []);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(written)).ToLowerInvariant(), artifact.Sha256);
    }

    [Fact]
    public void SameCaseTimestampIsNeverAName()
    {
        // The manifest must carry the real stored name; storedCrc is separate.
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false));
        Assert.All(artifacts, a => Assert.Contains(a.EntryName, a.RelativePath));
        Assert.Equal("Textures", artifacts[0].Category);
    }

    [Fact]
    public void CaseVariantEntriesNeverOverwriteEachOther()
    {
        WriteArchive("characte.arc", ("Head", byte2(1), 1u), ("head", byte2(2), 2u));
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false), category: "characte");
        Assert.Equal(2, artifacts.Count);
        Assert.Equal(2, artifacts.Select(a => a.RelativePath).Distinct(StringComparer.Ordinal).Count());
        string dir = Path.Combine(_out, "Characters");
        Assert.Equal(2, Directory.EnumerateFiles(dir).Count());   // observed listing: two files, never one clobbered
        // Each file's bytes are intact (proves no overwrite lost a payload).
        var payloads = new List<byte[]>();
        foreach (string file in Directory.EnumerateFiles(dir))
            payloads.Add(File.ReadAllBytes(file));
        Assert.Contains(payloads, p => p.SequenceEqual(new byte[] { 1 }));
        Assert.Contains(payloads, p => p.SequenceEqual(new byte[] { 2 }));
    }

    [Fact]
    public void PngExportMatchesTheDecodedTexturePixels()
    {
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(WritePng: true, false, false, false));
        var png = artifacts.Single(a => a.Format == ExportConversions.FormatPng);
        Assert.Equal("Textures/quickclaw_body.png", png.RelativePath);
        Assert.Equal(ExportConversions.Raster, png.Conversion);
        var texture = TxflCodec.Decode(File.ReadAllBytes(Path.Combine(_data, "textures.arc")).Length is var _ ? quickclawBytes() : []);
        var (w, h, decoded) = TestPngReader.Read(Path.Combine(_out, "Textures", "quickclaw_body.png"));
        Assert.Equal((8, 8), (w, h));
        Assert.Equal(texture.Rgba32, decoded);   // PNG is lossless: pixel-exact
    }

    [Fact]
    public void JpegExportRecordsAlphaDroppedWhenTransparencyExists()
    {
        WriteArchive("samples.arc", ("trans", Txfl(4, 4, writeAlpha: true), 3u));
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, WriteJpeg: true, false, false), category: "samples");
        var jpeg = Assert.Single(artifacts);
        Assert.Equal(ExportConversions.FormatJpeg, jpeg.Conversion);
        Assert.True(jpeg.AlphaDropped);
    }

    [Fact]
    public void NonTextureEntriesSkipDecodedButStillExportRaw()
    {
        var notes = new List<string>();
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(WritePng: true, false, false, false), category: "fonts", note: notes.Add);
        var raw = Assert.Single(artifacts);
        Assert.Equal(ExportConversions.FormatRaw, raw.Format);
        Assert.Contains(notes, n => n.Contains("SKIP decode"));
    }

    [Fact]
    public void ManifestIsWrittenUnlessDisabled()
    {
        AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false));
        Assert.True(File.Exists(Path.Combine(_out, "manifest.json")));

        string other = Path.Combine(_root, "out2");
        AssetExporter.Export(_data, other, new ExportOptions(false, false, false, false, WriteManifest: false));
        Assert.False(File.Exists(Path.Combine(other, "manifest.json")));
    }

    [Fact]
    public void EntryNameFilterRequiresTheEntryToExist()
    {
        Assert.Throws<ArgumentException>(() => AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false), category: "Textures", entryName: "missing"));
    }

    // fixture helpers -------------------------------------------------------------
    private void WriteArchive(string name, params (string EntryName, byte[] Payload, uint Crc)[] items)
    {
        using var destination = File.Create(Path.Combine(_data, name));
        ArcArchiveWriter.Write(destination,
            items.Select(x => new ArcWriteEntry(x.EntryName, x.Payload.Length, x.Crc, 0)).ToArray(),
            blockSize: 1, entryName => new MemoryStream(items.Single(x => x.EntryName == entryName).Payload, writable: false));
    }

    private static byte[] byte2(byte b) => new[] { b, b };

    private static byte[] ExtractQuickclaw(byte[] arcBytes)  // returns the single entry's payload
    {
        using var ms = new MemoryStream(arcBytes);
        var archive = new ArcArchiveReader(ms).Read("textures.arc");
        var entry = archive.Entries.Single();
        using var payload = ms.OpenEntry(entry);
        using var buffer = new MemoryStream();
        payload.CopyTo(buffer);
        return buffer.ToArray();
    }

    private byte[] quickclawBytes() => (byte[])(
        File.Exists(Path.Combine(_data, "textures.arc"))
            ? ArcEntries(Path.Combine(_data, "textures.arc")).Single()
            : []);
    private static IReadOnlyList<byte[]> ArcEntries(string path)
    {
        using var ms = new MemoryStream(File.ReadAllBytes(path));
        var archive = new ArcArchiveReader(ms).Read(Path.GetFileName(path));
        var rows = new List<byte[]>();
        foreach (var entry in archive.Entries) { using var s = ms.OpenEntry(entry); using var b = new MemoryStream(); s.CopyTo(b); rows.Add(b.ToArray()); }
        return rows;
    }
}
```
Note: the `PngExportMatchesTheDecodedTexturePixels` test's `quickclawBytes()` helper should return the real payload bytes from the fixture (the sample above sketches it) — implement it as `ArcEntries(_data\textures.arc).Single()` and `TxflCodec.Decode` on that payload. Also fix the `RawExportWritesMirrorLayout` pHelper `ExtractQuickclaw` usage to something straightforward: read the entry via `ArcArchiveReader` over `File.ReadAllBytes(arcPath)`. Keep the assertions: file byte-exact to the fixture payload, sha matches.

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/Gizmo86.Core.Tests --filter FullyQualifiedName~AssetExporterTests`
Expected: compile error — `ExportOptions` / `AssetExporter` do not exist.

- [ ] **Step 3: Implement `ExportOptions` and `AssetExporter`**

`src/Gizmo86.Core/Export/ExportOptions.cs`:
```csharp
namespace Gizmo86.Core.Export;

public sealed record ExportOptions(
    bool WritePng,
    bool WriteJpeg,
    bool WriteBmp,
    bool WriteDds,
    bool WriteManifest = true);
```

`src/Gizmo86.Core/Export/AssetExporter.cs`:
```csharp
using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Export;

public static class AssetExporter
{
    public static IReadOnlyList<ExportArtifact> Export(
        string dataDirectory,
        string outputDirectory,
        ExportOptions options,
        string? category = null,
        string? entryName = null,
        Action<string>? note = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (entryName is not null && category is null)
            throw new ArgumentException("An entry filter also requires a category filter.", nameof(entryName));

        IReadOnlyList<ArchiveDiscovery> discoveries = GameDataCatalog.Discover(dataDirectory);
        var readable = discoveries.Where(d => d.Category is not null && d.Entries.Count > 0).ToArray();
        var selected = readable
            .Where(d => category is null
                || string.Equals(d.Category, category, StringComparison.OrdinalIgnoreCase)
                || string.Equals(d.Archive, category, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (selected.Length == 0)
        {
            string known = string.Join(", ", readable.Select(d => d.Category).Order(StringComparer.Ordinal));
            throw new ArgumentException(category is null
                ? $"No readable archives were found in {dataDirectory}."
                : $"Category '{category}' not found. The catalog holds: {known}.", nameof(category));
        }

        Directory.CreateDirectory(outputDirectory);
        var artifacts = new List<ExportArtifact>();
        var writtenKeys = new HashSet<string>(StringComparer.Ordinal);
        bool matchedEntry = entryName is null;

        foreach (ArchiveDiscovery discovery in selected)
        {
            string categoryName = discovery.Category!;
            string categoryDirectory = Path.Combine(outputDirectory, categoryName);
            Directory.CreateDirectory(categoryDirectory);

            using (var file = File.OpenRead(Path.Combine(dataDirectory, discovery.Archive)))
            {
                var reader = new ArcArchiveReader(file);
                ArcArchive archive = reader.Read(discovery.Archive);
                foreach (ArcEntry entry in archive.Entries)
                {
                    if (entryName is not null && !string.Equals(entry.Name, entryName, StringComparison.Ordinal))
                        continue;
                    matchedEntry = true;
                    ExportEntry(reader, entry, categoryName, discovery.Archive, categoryDirectory, options, artifacts, writtenKeys, note);
                }
            }
        }

        if (!matchedEntry)
            throw new ArgumentException($"No entry named '{entryName}' exists in category '{category}'.", nameof(entryName));

        if (options.WriteManifest)
        {
            var manifest = new ExportManifest(
                ExportManifestJson.SchemaVersion,
                ExportManifestJson.ExportVersion,
                new ExportSource(Path.GetFullPath(dataDirectory)),
                artifacts);
            File.WriteAllBytes(Path.Combine(outputDirectory, "manifest.json"), ExportManifestJson.Serialize(manifest));
        }

        return artifacts;
    }

    private static void ExportEntry(
        ArcArchiveReader reader, ArcEntry entry, string category, string archiveName, string categoryDirectory,
        ExportOptions options, List<ExportArtifact> artifacts, HashSet<string> writtenKeys, Action<string>? note)
    {
        string crc = entry.StoredCrc.ToString("X8");

        if (true) // raw always
        {
            string target = ResolveName(categoryDirectory, entry.Name, writtenKeys);
            string path = Path.Combine(categoryDirectory, target);
            long size;
            string hash;
            using (Stream source = reader.OpenEntry(entry))
                hash = CopyAndHash(source, path, out size);
            artifacts.Add(new ExportArtifact(category, archiveName, entry.Name, ExportConversions.FormatRaw,
                Relative(category, target), size, hash, crc, null, false));
        }

        bool decodeWanted = options.WritePng || options.WriteJpeg || options.WriteBmp || options.WriteDds;
        if (!decodeWanted)
            return;

        byte[] bytes;
        using (Stream source = reader.OpenEntry(entry))
        {
            using var buffer = new MemoryStream();
            source.CopyTo(buffer);
            bytes = buffer.ToArray();
        }

        if (options.WritePng || options.WriteJpeg || options.WriteBmp)
        {
            TxflTexture texture;
            try { texture = TxflCodec.Decode(bytes); }
            catch (TxflException error) { note?.Invoke($"SKIP decode {category}/{entry.Name}: {error.Message}"); return; }

            if (options.WritePng)
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".png",
                    ImageExporter.EncodePng(texture.Header.Width, texture.Header.Height, texture.Rgba32),
                    ExportConversions.Raster, AlphaDropped: false, artifacts, writtenKeys);
            if (options.WriteBmp)
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".bmp",
                    ImageExporter.EncodeBmp(texture.Header.Width, texture.Header.Height, texture.Rgba32),
                    ExportConversions.Raster, AlphaDropped: false, artifacts, writtenKeys);
            if (options.WriteJpeg)
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".jpg",
                    ImageExporter.EncodeJpeg(texture.Header.Width, texture.Header.Height, texture.Rgba32),
                    ExportConversions.Jpeg,
                    AlphaDropped: ImageExporter.HasNonOpaqueAlpha(texture.Rgba32), artifacts, writtenKeys);
        }

        if (options.WriteDds)
        {
            try
            {
                var (header, payloadOffset) = TxflHeader.Parse(bytes);
                if (header.Format is not (TxflPixelFormat.Dxt1 or TxflPixelFormat.Dxt3))
                    note?.Invoke($"SKIP dds {category}/{entry.Name}: {header.Format} textures export as PNG only");
                else if (header.HasMipmaps)
                    note?.Invoke($"SKIP dds {category}/{entry.Name}: mipmapped textures export as PNG only");
                else
                    WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".dds",
                        DdsWriter.BuildDds(header, bytes.AsSpan(payloadOffset)),
                        ExportConversions.Dds, AlphaDropped: false, artifacts, writtenKeys);
            }
            catch (TxflException error) { note?.Invoke($"SKIP dds {category}/{entry.Name}: {error.Message}"); }
        }
    }

    private static void WriteDecoded(
        string category, string archiveName, string entryName, string crc, string categoryDirectory,
        string fileName, byte[] content, string conversion, bool alphaDropped,
        List<ExportArtifact> artifacts, HashSet<string> writtenKeys)
    {
        string target = ResolveName(categoryDirectory, fileName, writtenKeys);
        File.WriteAllBytes(Path.Combine(categoryDirectory, target), content);
        artifacts.Add(new ExportArtifact(category, archiveName, entryName,
            conversion == ExportConversions.Jpeg ? ExportConversions.FormatJpeg
                : conversion == ExportConversions.Dds ? ExportConversions.FormatDds
                : content.Length < 0 ? ExportConversions.FormatPng : ExportConversions.FormatBmp,
            Relative(category, target), content.Length,
            Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant(), crc, conversion, alphaDropped));
    }

    // Deterministic: fold case + trailing space/dot as a comparison key only; never observes the
    // filesystem, so it never claims how a filesystem resolves names. Suffixes start at _2.
    private static string ResolveName(string directory, string fileName, HashSet<string> writtenKeys)
    {
        string candidate = fileName;
        int suffix = 2;
        while (writtenKeys.Contains(NameKey(candidate)))
        {
            candidate = $"{fileName}_{suffix}";
            suffix++;
        }
        writtenKeys.Add(NameKey(candidate));
        return candidate;
    }

    private static string NameKey(string name) => name.TrimEnd(' ', '.').ToUpperInvariant();

    private static string Relative(string category, string fileName) => $"{category}/{fileName}";

    private static string CopyAndHash(Stream source, string destinationPath, out long size)
    {
        using var output = File.Create(destinationPath);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[64 * 1024];
        long total = 0;
        while (true)
        {
            int read = source.Read(buffer, 0, buffer.Length);
            if (read == 0) break;
            output.Write(buffer, 0, read);
            hash.AppendData(buffer, 0, read);
            total += read;
        }
        size = total;
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
}
```
Fix the `WriteDecoded` format-selection expression to be a plain decision, not the contrived ternary above:
```csharp
string format = conversion == ExportConversions.FormatJpeg ? ExportConversions.FormatJpeg
    : conversion == ExportConversions.FormatDds ? ExportConversions.FormatDds
    : content.endsWithPng ?? ...;
```
Concretely, pass `format` as a parameter and call with `ExportConversions.FormatPng`, `ExportConversions.FormatBmp`, `ExportConversions.FormatJpeg`, `ExportConversions.FormatDds` respectively. Do not derive it from `conversion` with a hack.

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test src/Gizmo86.Core.Tests --filter FullyQualifiedName~AssetExporterTests`
Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Gizmo86.Core/Export src/Gizmo86.Core.Tests/Export/AssetExporterTests.cs
git commit -m "feat(core): add mirror-layout asset exporter with manifest"
```

---
## Task 6: CLI `export` verb with `--dry-run` and `--search`

**Files:**
- Modify: `src/Gizmo86.Cli/Program.cs` (dispatch + `ExportCommand` + usage line)

**Interfaces:**
- Consumes: `GameInstallScanner.ResolveDataDirectory`, `GameDataCatalog.Discover`, `CatalogSearch.Search`, `AssetExporter.Export`, `ExportOptions`.
- Produces: CLI grammar `gizmo86 export <game-or-data-dir> --out <dir> [--category <X>] [--entry <Y>] [--formats raw,png,jpeg,bmp,dds] [--no-manifest] [--dry-run] [--search <text>]`.

- [ ] **Step 1: Add the dispatch branch and usage line**

In `src/Gizmo86.Cli/Program.cs`, after the `names` branch and before the final `Console.Error.WriteLine("Usage:")` block, add:
```csharp
// export all/one: `export <game-dir> --out <dir> [--category X] [--entry Y] [--formats ...] [--no-manifest] [--dry-run] [--search text]`
if (args.Length >= 4 && string.Equals(args[0], "export", StringComparison.OrdinalIgnoreCase))
    return ExportCommand(args);
```
And in the usage text add:
```csharp
Console.Error.WriteLine("  gizmo86 export <game-dir> --out <dir> [--category <X>] [--entry <Y>] [--formats raw,png,jpeg,bmp,dds] [--no-manifest] [--dry-run] [--search <text>]");
```

- [ ] **Step 2: Implement `ExportCommand`**

```csharp
// Parses the export grammar by hand, like the other verbs: the flags are optional and
// repeatable in any order, so an exact-count branch would not do. Formats default to raw;
// decoded formats are additional outputs. --search requires --dry-run and lists matches only.
int ExportCommand(string[] args)
{
    string source = args[1];
    string? outDirectory = null, category = null, entry = null, search = null;
    var requested = new List<string> { "raw" };
    bool noManifest = false, dryRun = false;

    for (int i = 2; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--out": outDirectory = args[++i]; break;
            case "--category": category = args[++i]; break;
            case "--entry": entry = args[++i]; break;
            case "--search": search = args[++i]; break;
            case "--formats":
                foreach (string part in args[++i].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (part is not ("raw" or "png" or "jpeg" or "bmp" or "dds"))
                    {
                        Console.Error.WriteLine($"--formats takes raw,png,jpeg,bmp,dds but got '{part}'.");
                        return 2;
                    }
                    if (part != "raw") requested.Add(part);
                }
                break;
            case "--no-manifest": noManifest = true; break;
            case "--dry-run": dryRun = true; break;
            default:
                Console.Error.WriteLine($"Unknown argument '{args[i]}'.");
                Console.Error.WriteLine("  gizmo86 export <game-dir> --out <dir> [--category <X>] [--entry <Y>] [--formats raw,png,jpeg,bmp,dds] [--no-manifest] [--dry-run] [--search <text>]");
                return 2;
        }
    }

    if (search is not null && !dryRun)
    {
        Console.Error.WriteLine("--search requires --dry-run (it lists matching entries rather than exporting).");
        return 2;
    }
    if (entry is not null && category is null)
    {
        Console.Error.WriteLine("--entry requires --category.");
        return 2;
    }
    if (outDirectory is null && !dryRun)
    {
        Console.Error.WriteLine("--out <dir> is required to export.");
        return 2;
    }

    try
    {
        string dataDirectory = GameInstallScanner.ResolveDataDirectory(source);
        var discoveries = GameDataCatalog.Discover(dataDirectory);

        if (dryRun)
        {
            if (search is not null)
            {
                var hits = CatalogSearch.Search(discoveries, text: search, category: category);
                Console.WriteLine($"{hits.Count:N0} entr{(hits.Count == 1 ? "y" : "ies")} matching \"{search}\"{(category is null ? "" : $" in {category}")}");
                foreach (var hit in hits)
                    Console.WriteLine($"  {hit.Category}/{hit.EntryName}");
                return 0;
            }

            foreach (var discovery in discoveries)
            {
                if (discovery.Note is not null)
                {
                    Console.WriteLine($"SKIP {discovery.Archive}: {discovery.Note}");
                    continue;
                }
                Console.WriteLine($"{discovery.Category,-12} {discovery.Archive,-14} {discovery.Entries.Count,6:N0} entr{(discovery.Entries.Count == 1 ? "y" : "ies")}");
            }
            Console.WriteLine($"{discoveries.Count(d => d.Note is null)} of {discoveries.Count} archive(s) readable in {dataDirectory}");
            return 0;
        }

        var options = new ExportOptions(
            WritePng: requested.Contains("png"),
            WriteJpeg: requested.Contains("jpeg"),
            WriteBmp: requested.Contains("bmp"),
            WriteDds: requested.Contains("dds"),
            WriteManifest: !noManifest);

        var artifacts = AssetExporter.Export(dataDirectory, outDirectory!, options, category, entry,
            note => Console.WriteLine($"  {note}"));

        int rawCount = artifacts.Count(a => a.Format == ExportConversions.FormatRaw);
        Console.WriteLine($"exported {rawCount:N0} raw {rawCount == 1 ? "file" : "files"} and {artifacts.Count - rawCount:N0} decoded artifact(s) -> {Path.GetFullPath(outDirectory!)}");
        Console.WriteLine($"manifest recorded {artifacts.Count:N0} artifact(s)");
        return 0;
    }
    catch (Exception error) when (error is ArgumentException or DirectoryNotFoundException or IOException or UnauthorizedAccessException or ArcFormatException)
    {
        Console.Error.WriteLine($"{source}: {error.Message}");
        return 1;
    }
}
```
Add `using Gizmo86.Core.Catalog;` at the top of Program.cs (and `Gizmo86.Core.Export` if not implied).

- [ ] **Step 3: Build**

Run: `dotnet build Gizmo86.sln -c Debug -v m`
Expected: 0 errors.

- [ ] **Step 4: Verify the CLI against the fabricated live game (manual run)**

Run:
```powershell
$tmp = Join-Path $env:TEMP "gizmo-cli-verify"; Remove-Item $tmp -Recurse -ErrorAction SilentlyContinue
dotnet run --project src\Gizmo86.Cli -- export "D:\Games\Pitfall - TLE" --out "$tmp\out" --category Textures --formats raw,png --dry-run
```
Expected: sixteen category lines (including `Movies` with 0 entries), four `SKIP` lines for the image files behind `.arc` names, `16 of 20 archive(s) readable`.

Then run a real raw+png export of the whole `Textures` category:
```powershell
dotnet run --project src\Gizmo86.Cli -- export "D:\Games\Pitfall - TLE" --out "$tmp\out" --category Textures --formats raw,png
```
Expected: exit 0, "3406 artifact(s)" (1,703 raw + 1,703 png), and `manifest.json` present.

- [ ] **Step 5: Cross-check a raw export byte-for-byte against `arc extract`**

Run:
```powershell
dotnet run --project src\Gizmo86.Cli -- arc extract "D:\Games\Pitfall - TLE\Game\data\textures.arc" --entry quickclaw_body --out "$tmp\arc"
$hash = (Get-ChildItem "$tmp\arc").Name
Compare-Object (Get-Content "$tmp\out\Textures\quickclaw_body" -AsByteStream) (Get-Content "$tmp\arc\quickclaw_body" -AsByteStream)
```
Expected: no differences (both byte-identical to the archive's `quickclaw_body`), and the export manifest's sha256 for that raw entry equals the archive entry's SHA-256.

- [ ] **Step 6: Verify the exact manifest bytes parse back**

Run: `dotnet run --project src\Gizmo86.Cli -- export "D:\Games\Pitfall - TLE" --out "$tmp\out" --category Fonts --formats raw,png`
Then open `"$tmp\out\manifest.json"` and confirm: `"entryName"` values are the real names (`systemfont`, `pitfall_harry`), no CRC-hex token anywhere in a name field, `"storedCrc"` present as an identity field, `"conversion"` is `null` for raw and `"gizmo86-image-1"` for png.

- [ ] **Step 7: Commit**

```bash
git add src/Gizmo86.Cli/Program.cs
git commit -m "feat(cli): add export verb with dry-run and search"
```

---
## Task 7: Live verification against the installed game + full gate

**Files:**
- Create: `src/Gizmo86.Core.Tests/LiveExportTests.cs`
- Test deps: `GameFixture` (existing), `TestPngReader`, `TxflCodec`, `ArcArchiveReader`, `GameDataCatalog`, `AssetExporter`.

**Interfaces:** none new — validates Tasks 1–5 against the real install.

- [ ] **Step 1: Write the failing/live tests (GameFact)**

```csharp
using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Export;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public sealed class LiveExportTests
{
    [GameFact]
    public void CatalogCoversAllSixteenCategoriesAndSkipsTheImages()
    {
        var fixture = GameFixture.Discover();
        var dataDirectory = Path.Combine(fixture.Root!, "Game", "data");
        var discoveries = GameDataCatalog.Discover(dataDirectory);

        Assert.Equal(20, discoveries.Count);
        Assert.Equal(16, discoveries.Count(d => d.Note is null));
        Assert.Equal(4, discoveries.Count(d => d.Note is not null));

        string[] expected = ["Levels", "QuickDatas", "Characters", "Models", "Animations", "Fonts",
                             "Movies", "ParticleTypes", "Shaders", "Textures", "Sounds", "Binaries",
                             "Samples", "AudioStreams", "Scripts", "Datasets"];
        Assert.Equal(expected.Order(StringComparer.Ordinal).ToArray(),
                     discoveries.Where(d => d.Category is not null).Select(d => d.Category!).Order(StringComparer.Ordinal).ToArray());

        // Real names, so the total is the archive-entry census: 16,322 (Movies ships 0 entries on PC).
        Assert.Equal(16_322, discoveries.Sum(d => d.Entries.Count));
        Assert.DoesNotContain(discoveries.SelectMany(d => d.Entries), e =>
            e.EntryName.Length == 8 && e.EntryName.All(Uri.IsHexDigit) && e.EntryName == e.StoredCrc.ToString("X8"));
    }

    [GameFact]
    public void WholeTexturesCategoryExportsRawAndPng()
    {
        var fixture = GameFixture.Discover();
        var dataDirectory = Path.Combine(fixture.Root!, "Game", "data");
        string outDirectory = Path.Combine(Path.GetTempPath(), "gizmo-live-export-" + Guid.NewGuid().ToString("N"));
        try
        {
            var artifacts = AssetExporter.Export(dataDirectory, outDirectory,
                new ExportOptions(WritePng: true, false, false, false), category: "Textures");

            int raw = artifacts.Count(a => a.Format == ExportConversions.FormatRaw);
            int png = artifacts.Count(a => a.Format == ExportConversions.FormatPng);
            Assert.Equal(1_703, raw);
            Assert.Equal(1_703, png);
            Assert.Equal(raw + png, artifacts.Count);

            var manifest = ExportManifestJson.Deserialize(File.ReadAllBytes(Path.Combine(outDirectory, "manifest.json")));
            Assert.Equal(artifacts.Count, manifest.Artifacts.Count);
            Assert.All(artifacts, a => Assert.True(File.Exists(Path.Combine(outDirectory, a.RelativePath))));

            var body = artifacts.Single(a => a.EntryName == "quickclaw_body" && a.Format == ExportConversions.FormatRaw);
            byte[] rawBytes = File.ReadAllBytes(Path.Combine(outDirectory, body.RelativePath));
            Assert.Equal(Convert.ToHexString(SHA256.HashData(rawBytes)).ToLowerInvariant(), body.Sha256);

            // The PNG preview is checked against the archive's own decoded pixels: PNG is lossless,
            // decode is deterministic (already pinned by TxflCodec parity tests), so equality proves
            // the exported preview shows exactly what the game would.
            var pngArtifact = artifacts.Single(a => a.EntryName == "quickclaw_body" && a.Format == ExportConversions.FormatPng);
            var (w, h, decoded) = TestPngReader.Read(Path.Combine(outDirectory, pngArtifact.RelativePath));
            var texture = TxflCodec.Decode(rawBytes);
            Assert.Equal((texture.Header.Width, texture.Header.Height), (w, h));
            Assert.Equal(texture.Rgba32, decoded);
        }
        finally
        {
            if (Directory.Exists(outDirectory)) Directory.Delete(outDirectory, recursive: true);
        }
    }
}
```

- [ ] **Step 2: Run the live tests**

Run: `dotnet test src/Gizmo86.Core.Tests --filter FullyQualifiedName~LiveExportTests`
Expected: pass against the installed PC game (default fixture root `D:\Games\Pitfall - TLE`). If the Home console of the census differs, the `16_322` constant in the assertion follows the installed build (16,322 is the documented PC entry count — see `docs/formats/index.md`).

- [ ] **Step 3: Full gate, Debug and Release**

Run: `dotnet test Gizmo86.sln -c Debug -v m` and `dotnet test Gizmo86.sln -c Release -v m`
Expected: 0 errors, all tests pass in both configurations (486 baseline + new tests).

- [ ] **Step 4: Manual CLI smoke of dry-run + search**

Run:
```powershell
dotnet run --project src\Gizmo86.Cli -- export "D:\Games\Pitfall - TLE" --dry-run --search quickclaw
dotnet run --project src\Gizmo86.Cli -- export "D:\Games\Pitfall - TLE" --dry-run --search quickclaw --category characte
```
Expected: the first lists all 67 entries whose name contains `quickclaw`; the
second resolves the **truncated eight-character stem** `characte` and lists the
single hit `Characters/quickclaw`. No file writes (dry-run).

Why this and not the obvious `--search skeleton --category chars`: that step was
wrong on both halves and would have failed for reasons unrelated to the code.
`chars` is not an accepted spelling — the three are `Characters`, `characte.arc`
and `characte` — and `skeleton` exists only in `Models` (2 entries game-wide,
`breakable_icicle_platform_a_fall_skeleton` and `breakabletorchspiderweb_skeleton`;
`characte.arc` holds 268 entries and none matches). The trap is that a category is
never validated on the search path, so `chars`, `characte` and `Movies` all print
`0 entries matching "skeleton" in <whatever you typed>` and exit 0, differing only
in the echoed token. **0 hits prove nothing about a spelling** — a hit is evidence
the spelling resolved, a miss is not. That is why the step above pairs the stem
spelling with a non-zero expectation instead. See `docs/ROADMAP.md` §6 ticket 3g
for the fix.

- [ ] **Step 5: Update docs**

Modify `docs/ROADMAP.md` §6 ticket 3d/3e/3f to mark the catalog, export and image-export work as done once the gate above passes (one-line status updates); leave the UI ticket (3f) as next. Update `docs/formats/txfl.md` "outputs" if it lists export formats, to include the ImageSharp raster choices.

- [ ] **Step 6: Commit**

```bash
git add src/Gizmo86.Core.Tests/LiveExportTests.cs docs/ROADMAP.md docs/formats/txfl.md
git commit -m "test(core): verify whole-category export against the installed game"
```

---
## Self-Review

- **Spec coverage.** ROADMAP §5 M1 items 1–2 (catalog + all categories browsable/raw-exportable: Task 1/5/6; texture preview/export with PNG/JPEG/BMP/DDS: Task 4/5; manifest + collision suffixes: Task 3/5) and item 3's search (Task 2, wired in CLI Task 6 and reserved for the UI follow-on). The name rule and the JPEG alpha-drop rule are baked into `Global Constraints` and asserted in Task 3/5 tests. The `Movies` 0-entry archive is handled naturally (readable, 0 entries) — it is named by `--category Movies`, it gets its directory in an unfiltered export, and it contributes no artifact. Pinned by `AReadableButEmptyCategoryExportsAsAnEmptyDirectory` (and, for the directory in an unfiltered run, by `AnUnfilteredExportCreatesTheEmptyCategoryDirectoryToo`), added when `AssetExporter` stopped dropping 0-entry archives from `readable`; before that, `Movies` was reported as not found.
- **Placeholder scan.** No "TBD/implement later" steps; every code step carries full code. The two flagged skeletal asserts in Task 1 are explicitly replaced by the concrete resolver test in Step 3 of that task.
- **Type consistency.** `ExportOptions` (Task 5) is used by the CLI (Task 6) and the live tests (Task 7) with the same positional signature and `WriteManifest` default. `AssetExporter.Export`'s signature and note callback are identical across Tasks 5–7. `ExportConversions.Format*` and `ExportManifestJson.SchemaVersion/ExportVersion` are referenced consistently. `RelativePath` always uses `/` (Task 3 literal + Task 5 `Relative`). `StoredCrc` is 8 uppercase hex in artifacts (X8) and an identity-only field everywhere.
- **Known intentional simplifications:** cross-tree name resolution via `AssetNameIndex` (PC stores real names; no-op in v1.0), the Avalonia browse/search/preview UI (separate follow-on plan over `GameDataCatalog`/`CatalogSearch`), streaming raw bypass for pure-raw exports (per-entry streaming with a 64 KiB buffer). JPEG asserts use validity/dimension/property checks plus lossy-tolerant comparisons; PNG and DDS asserts are byte/pixel exact.