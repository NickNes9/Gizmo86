# Generic Folder and Archive Browser Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the desktop shell's scan-only window with a generic two-pane browser: pick any directory, browse a recursive file tree, open a `.arc`, and see every entry with its actual name, size, and sniffed format.

**Architecture:** A pure `AssetFormatDetector` in `Gizmo86.Core` classifies lead bytes (TXFL/PNG/data) with the existing `TxflHeader.Parse` as the TXFL truth source. The desktop project gets light hand-rolled MVVM (no packages): a `MainWindowViewModel` + `DirectoryNode`/`EntryRow` models, a `MainWindow.axaml` layout with a `TreeView` left and a content panel right, and the existing `ArcArchiveReader` to open archives. Tree children load lazily on expand; all I/O runs off the UI thread.

**Tech Stack:** .NET 10 (net10.0, SDK 10.0.401), Avalonia 12.1.3 (already referenced), xUnit v3 (test project already configured, Microsoft.Testing.Platform runner). No new packages.

**Spec:** `docs/superpowers/specs/2026-09-28-folder-browser-design.md`

## Global Constraints

- Target `net10.0`; SDK pinned at 10.0.401 in `global.json`. Do not upgrade or add packages unless a task says so — deliberately none are added.
- `Gizmo86.Core` must stay free of any Avalonia reference (testable headless).
- File reads that must be byte-exact use `[System.IO.File]::ReadAllBytes` or .NET APIs; never PowerShell `>` redirection (mangles bytes, LF→CRLF).
- Line endings LF, enforced by `.gitattributes` (`* text=auto eol=lf`).
- Never commit game assets or modified game archives. Tests use synthetic fixtures or `GameFixture` (skips cleanly when the game install is absent).
- Repo commit style follows the log: `feat(core): …`, `test(core): …`, `docs: …` — scope per area, lowercase, terse.
- The desktop project currently builds with `dotnet build Gizmo86.sln -c Release`; tests run with `dotnet test src/Gizmo86.Core.Tests` (Debug default) or `dotnet run --project src/Gizmo86.Core.Tests`. The `-c Release` test wrapper is flaky in this environment — prefer the Debug test run for the test gate.
- README.md documents the CLI verbs; add no new CLI verbs in this plan (detection is exercised from Core tests and the GUI only).

---
### Task 1: `AssetFormat` record and `AssetFormatDetector` in Core

**Files:**
- Create: `src/Gizmo86.Core/Assets/AssetFormat.cs`
- Create: `src/Gizmo86.Core/Assets/AssetFormatDetector.cs`
- Test: `src/Gizmo86.Core.Tests/AssetFormatDetectorTests.cs`

**Interfaces:**
- Consumes: `Gizmo86.Core.Textures.TxflHeader` (`Parse(ReadOnlySpan<byte>)` → `(TxflHeader Header, int PayloadOffset)`), `Gizmo86.Core.Textures.TxflException`.
- Produces:
  - `public enum AssetKind { Texture, Image, Unknown }`
  - `public sealed record AssetFormat(AssetKind Kind, string Name, string? Detail);`
  - `public static class AssetFormatDetector` with:
    - `public const int ProbeLength = 256;`
    - `public static AssetFormat Detect(ReadOnlySpan<byte> leadBytes)`
  - Later tasks (and the GUI) consume `ProbeLength` and `Detect` exactly as specified here.

- [ ] **Step 1: Write the failing tests**

```csharp
using Gizmo86.Core.Assets;
using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Tests;

public class AssetFormatDetectorTests
{
    [Fact]
    public void AValidTxflHeaderClassifiesAsATextureWithDetails()
    {
        var bytes = new byte[AssetFormatDetector.ProbeLength];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 0x4C465854); // "TXFL"
        byte[] name = Encoding.ASCII.GetBytes("splash_wall");
        name.CopyTo(bytes, 4);
        bytes[4 + name.Length] = 0;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4 + name.Length + 1), 0x048E); // Dxt1
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4 + name.Length + 3), 256);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4 + name.Length + 5), 256);

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Texture, format.Kind);
        Assert.Equal("TXFL texture", format.Name);
        Assert.Contains("256x256", format.Detail, StringComparison.Ordinal);
        Assert.Contains("Dxt1", format.Detail, StringComparison.Ordinal);
        Assert.Contains("splash_wall", format.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void APngSignatureClassifiesAsAnImage()
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        var bytes = signature.ToArray();

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.Equal("PNG image", format.Name);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(64)]
    public void ArbitraryBytesClassifyAsUnknownData(int length)
    {
        var bytes = new byte[length];
        for (int index = 0; index < length; index++)
            bytes[index] = (byte)(index * 31 + 7);

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Unknown, format.Kind);
        Assert.Equal("data", format.Name);
    }

    [Fact]
    public void TxflMagicWithBrokenHeaderStillClassifiesAsATexture()
    {
        // Magic present but the name is never NUL-terminated, so TxflHeader.Parse rejects
        // the header: it is still a texture payload, never mislabeled as generic data.
        var bytes = new byte[AssetFormatDetector.ProbeLength];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 0x4C465854);
        Array.Fill(bytes, (byte)0x61, 4, bytes.Length - 4);

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Texture, format.Kind);
        Assert.Equal("TXFL texture", format.Name);
        Assert.NotNull(format.Detail);
        Assert.Contains("name", format.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DetectNeverThrowsOnShortOrEmptyInput()
    {
        // Any slice length below every format's minimum must yield a value, never an
        // exception: the GUI probes thousands of entries and one throw kills the list.
        for (int length = 0; length <= AssetFormatDetector.ProbeLength; length++)
        {
            var bytes = new byte[length];
            new Random(length).NextBytes(bytes);
            AssetFormat format = AssetFormatDetector.Detect(bytes);
            Assert.NotNull(format.Name);
        }
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests --filter "FullyQualifiedName~AssetFormatDetectorTests"`
Expected: FAIL — `Gizmo86.Core.Assets` and `AssetFormatDetector` do not exist yet.

- [ ] **Step 3: Write the implementation**

Create `src/Gizmo86.Core/Assets/AssetFormat.cs`:

```csharp
namespace Gizmo86.Core.Assets;

public enum AssetKind
{
    Unknown,
    Texture,
    Image,
}

// The outcome of a cheap content probe of a file's or archive entry's leading bytes.
// Name is a short human label; Detail carries what the probe could cheaply learn
// (e.g. TXFL dimensions, pixel format, and interior name).
public sealed record AssetFormat(AssetKind Kind, string Name, string? Detail);
```

Create `src/Gizmo86.Core/Assets/AssetFormatDetector.cs`:

```csharp
using System.Buffers.Binary;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Assets;

// Classifies a file or archive entry from its leading bytes alone, so names without an
// extension are still recognized inside an arc listing. Kept deliberately small: every
// recognizer added here must stay strictly cheaper than decoding the whole asset and must
// never throw on arbitrary input - callers probe thousands of entries at once.
public static class AssetFormatDetector
{
    // The TXFL header is 4 magic + NUL-terminated name + 20 fixed bytes. 256 covers names
    // up to 231 bytes (real game names run ~14-19) while still being a bounded probe.
    public const int ProbeLength = 256;

    private const uint TxflMagic = 0x4C465854;
    private const uint GameCubeTxflMagic = 0x5458464C; // "LFXT"

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static AssetFormat Detect(ReadOnlySpan<byte> leadBytes)
    {
        if (leadBytes.Length >= sizeof(uint))
        {
            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(leadBytes);

            if (magic == TxflMagic)
                return InspectTxfl(leadBytes);

            if (magic == GameCubeTxflMagic)
                return new AssetFormat(AssetKind.Texture, "GameCube TXFL texture",
                    "This starts \"LFXT\", the GameCube magic; the PC edition uses \"TXFL\".");
        }

        if (leadBytes.Length >= PngSignature.Length && leadBytes[..PngSignature.Length].SequenceEqual(PngSignature))
            return new AssetFormat(AssetKind.Image, "PNG image", null);

        return new AssetFormat(AssetKind.Unknown, "data", null);
    }

    private static AssetFormat InspectTxfl(ReadOnlySpan<byte> leadBytes)
    {
        try
        {
            // TxflHeader.Parse reads fully within the span and throws TxflException on a
            // malformed or truncated header, so a damaged or short probe never escapes.
            var (header, _) = TxflHeader.Parse(leadBytes);
            return new AssetFormat(AssetKind.Texture, "TXFL texture",
                $"{header.Name} · {header.Width}x{header.Height} · {header.Format}");
        }
        catch (TxflException error)
        {
            return new AssetFormat(AssetKind.Texture, "TXFL texture", error.Message);
        }
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test src/Gizmo86.Core.Tests --filter "FullyQualifiedName~AssetFormatDetectorTests"`
Expected: PASS, all cases.

- [ ] **Step 5: Build the full solution**

Run: `dotnet build Gizmo86.sln -c Release --nologo -v q`
Expected: `0 Warning(s), 0 Error(s)`.

- [ ] **Step 6: Commit**

```bash
git add src/Gizmo86.Core/Assets/AssetFormat.cs src/Gizmo86.Core/Assets/AssetFormatDetector.cs src/Gizmo86.Core.Tests/AssetFormatDetectorTests.cs
git commit -m "feat(core): sniff asset formats from leading bytes"
```

---
### Task 2: Live classification of every `textures.arc` entry

**Files:**
- Create: `src/Gizmo86.Core.Tests/LiveAssetFormatClassificationTests.cs`

**Interfaces:**
- Consumes: `GameFixture.Discover()`, `GameFixture.OpenArchiveReadOnly(string)`, `AssetFormatDetector.Detect`, `ArcArchiveReader.Read`, `ArcArchiveReader.OpenEntry(ArcEntry)` — all defined in earlier tasks / existing code.
- Produces: evidence (no fresh public API) that every entry in the real archive probes cleanly and most classify as TXFL.

- [ ] **Step 1: Write the failing tests**

```csharp
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Tests;

public class LiveAssetFormatClassificationTests
{
    [GameFact]
    public void EveryTextureArchiveEntryProbesToASaneFormat()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("textures.arc");
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read("textures.arc");

        Assert.NotEmpty(archive.Entries);

        int textures = 0, named = 0;
        foreach (ArcEntry entry in archive.Entries)
        {
            byte[] probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, entry.Size)];
            using Stream payload = reader.OpenEntry(entry);
            payload.ReadExactly(probe);

            AssetFormat format = AssetFormatDetector.Detect(probe);
            Assert.NotNull(format.Name);
            if (format.Kind is AssetKind.Texture)
                textures++;
            if (!string.IsNullOrEmpty(format.Detail))
                named++;
        }

        Assert.True(textures > archive.Entries.Count / 2,
            $"Expected most textures.arc entries to probe as textures but {textures} of {archive.Entries.Count} were.");
        Assert.True(named > 0, "Expected at least one entry to carry recognizable TXFL detail.");
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/Gizmo86.Core.Tests --filter "FullyQualifiedName~LiveAssetFormatClassificationTests"`
Expected: FAIL or SKIP at this point — `AssetFormatDetector` namespace/types are being named before they exist (test compiles, but if Task 1 isn't merged first, the referenced types are absent). If the game install isn't present, the `GameFact` skips with its reason — that is a valid outcome on another machine.

- [ ] **Step 3: Confirm it passes against real data**

Run: `dotnet test src/Gizmo86.Core.Tests --filter "FullyQualifiedName~LiveAssetFormatClassificationTests"` after Task 1's detector is in place.
Expected: PASS — 1,703 `textures.arc` entries probe, most classify as TXFL with detail.

- [ ] **Step 4: Commit**

```bash
git add src/Gizmo86.Core.Tests/LiveAssetFormatClassificationTests.cs
git commit -m "test(core): probe every textures.arc entry through the format sniffer"
```

---
### Task 3: Desktop MVVM — view-model and item models

**Files:**
- Create: `src/Gizmo86.Desktop/DirectoryNode.cs`
- Create: `src/Gizmo86.Desktop/EntryRow.cs`
- Create: `src/Gizmo86.Desktop/ArchiveContents.cs`
- Create: `src/Gizmo86.Desktop/MainWindowViewModel.cs`

**Interfaces:**
- Consumes: `AssetFormatDetector.Detect`, `AssetFormat`, `ArcArchiveReader` (existing), nothing from Task 2.
- Produces (consumed by Task 4's `MainWindow.axaml`/code-behind):
  - `public sealed class DirectoryNode : INotifyPropertyChanged` with `Name`, `FullPath`, `IsFolder`, `Size` (long, files; 0 for folders), `SizeText` (formatted for the tree, empty for folders), `ObservableCollection<DirectoryNode> Children`, `IsExpanded`, `IsSelected`, `ErrorMessage`, `HasLoadedChildren`.
  - `public sealed class EntryRow` with `Name`, `SizeText`, `OffsetText`, `CrcText`, `FormatText`.
  - `public sealed class ArchiveContents : INotifyPropertyChanged` with `ArchiveName`, `CountText`, `ObservableCollection<EntryRow> Entries`, `Status`.
  - `public sealed class MainWindowViewModel : INotifyPropertyChanged` with:
    - `string SelectedFolderLabel`
    - `string Status`
    - `ObservableCollection<DirectoryNode> TreeRoots`
    - `object? RightPane` (ArchiveContents or a file-info `EntryRow` block)
    - `Task LoadFolderAsync(string path)`
    - `Task OnNodeExpandedAsync(DirectoryNode node)`
    - `Task OnNodeSelectedAsync(DirectoryNode node)`
  - The VM does **not** reference Avalonia at all; Tasks 1–2 already are Avalonia-free, and this task must keep the boundary. The window's code-behind supplies the native folder picker and drives all entry points on the UI thread.

- [ ] **Step 1: Write the models**

Create `src/Gizmo86.Desktop/DirectoryNode.cs`:

```csharp
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Gizmo86.Desktop;

public sealed class DirectoryNode : INotifyPropertyChanged
{
    public DirectoryNode(string name, string fullPath, bool isFolder, long size)
    {
        Name = name;
        FullPath = fullPath;
        IsFolder = isFolder;
        Size = size;
    }

    public string Name { get; }
    public string FullPath { get; }
    public bool IsFolder { get; }
    public long Size { get; }

    public string SizeText => IsFolder ? "" : $"{Size:N0} B";

    public ObservableCollection<DirectoryNode> Children { get; } = [];

    private bool _isExpanded;
    public bool IsExpanded
    {
        get => _isExpanded;
        set { if (_isExpanded != value) { _isExpanded = value; OnPropertyChanged(); } }
    }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    private bool _hasLoadedChildren;
    public bool HasLoadedChildren
    {
        get => _hasLoadedChildren;
        set { if (_hasLoadedChildren != value) { _hasLoadedChildren = value; OnPropertyChanged(); } }
    }

    private string? _errorMessage;
    public string? ErrorMessage
    {
        get => _errorMessage;
        set { if (_errorMessage != value) { _errorMessage = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
```

Create `src/Gizmo86.Desktop/EntryRow.cs`:

```csharp
namespace Gizmo86.Desktop;

public sealed class EntryRow
{
    public EntryRow(string name, string sizeText, string offsetText, string crcText, string formatText)
    {
        Name = name;
        SizeText = sizeText;
        OffsetText = offsetText;
        CrcText = crcText;
        FormatText = formatText;
    }

    public string Name { get; }
    public string SizeText { get; }
    public string OffsetText { get; }
    public string CrcText { get; }
    public string FormatText { get; }
}
```

Create `src/Gizmo86.Desktop/ArchiveContents.cs`:

```csharp
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Gizmo86.Desktop;

public sealed class ArchiveContents : INotifyPropertyChanged
{
    private string _status = string.Empty;

    public ArchiveContents(string archiveName, int entryCount)
    {
        ArchiveName = archiveName;
        CountText = $"{entryCount:N0} entry{(entryCount == 1 ? "" : "ies")}";
    }

    public string ArchiveName { get; }
    public string CountText { get; set; }
    public ObservableCollection<EntryRow> Entries { get; } = [];

    public string Status
    {
        get => _status;
        set { if (_status != value) { _status = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
```

Create `src/Gizmo86.Desktop/MainWindowViewModel.cs`:

```csharp
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;

namespace Gizmo86.Desktop;

// Deliberately free of Avalonia types so the browser logic stays testable alongside Core.
// The window's code-behind owns the native folder picker; heavy reads run on Task.Run and
// every await resumes on the UI thread's captured context, so UI properties change on the
// UI thread without explicit marshalling.
public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private string _selectedFolderLabel = "No folder selected";
    private string _status = "Choose a folder to browse. Nothing will be changed.";

    public string SelectedFolderLabel
    {
        get => _selectedFolderLabel;
        private set { if (_selectedFolderLabel != value) { _selectedFolderLabel = value; OnPropertyChanged(); } }
    }

    public string Status
    {
        get => _status;
        set { if (_status != value) { _status = value; OnPropertyChanged(); } }
    }

    public ObservableCollection<DirectoryNode> TreeRoots { get; } = [];

    private object? _rightPane;
    public object? RightPane
    {
        get => _rightPane;
        private set { if (_rightPane != value) { _rightPane = value; OnPropertyChanged(); } }
    }

    public async Task LoadFolderAsync(string path)
    {
        string full = Path.GetFullPath(path);
        if (!Directory.Exists(full))
            throw new DirectoryNotFoundException($"The folder does not exist: {full}");

        TreeRoots.Clear();
        RightPane = null;
        SelectedFolderLabel = full;
        Status = "Loading…";

        try
        {
            // Top-level children only: deeper levels load lazily on expand.
            foreach (DirectoryNode child in await Task.Run(() => ReadDirectory(full)))
                TreeRoots.Add(child);
            Status = $"{TreeRoots.Count:N0} item(s) in {full}. Read-only.";
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
            Status = error.Message;
        }
    }

    public async Task OnNodeExpandedAsync(DirectoryNode node)
    {
        if (node.HasLoadedChildren)
            return;
        node.HasLoadedChildren = true;
        try
        {
            foreach (DirectoryNode child in await Task.Run(() => ReadDirectory(node.FullPath)))
                node.Children.Add(child);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
            node.ErrorMessage = error.Message;
        }
    }

    public async Task OnNodeSelectedAsync(DirectoryNode node)
    {
        if (node.IsFolder)
        {
            RightPane = null;
            Status = $"{node.Name} is a folder — expand it to browse.";
            return;
        }

        if (!node.Name.EndsWith(".arc", StringComparison.OrdinalIgnoreCase))
        {
            await PreviewFileAsync(node);
            return;
        }

        Status = $"Opening {node.Name}…";
        ArchiveContents contents;
        try
        {
            // Read and classify off the UI thread; the continuation below resumes on the
            // caller's SynchronizationContext (the code-behind drives this from the UI),
            // so RightPane is assigned on the UI thread.
            contents = await Task.Run(() => OpenArchive(node.FullPath, node.Name));
        }
        catch (Exception error) when (error is ArcFormatException or IOException or UnauthorizedAccessException)
        {
            contents = new ArchiveContents(node.Name, 0) { Status = $"{node.Name}: {error.Message}" };
        }

        RightPane = contents;
        Status = contents.Status;
    }

    private async Task PreviewFileAsync(DirectoryNode node)
    {
        int probeSize = (int)Math.Min(AssetFormatDetector.ProbeLength, node.Size);
        AssetFormat format;
        try
        {
            byte[] probe = new byte[probeSize];
            // A single small read on the dispatcher's awaited continuation is fine; the
            // probe never exceeds 256 bytes.
            using (var file = File.OpenRead(node.FullPath))
                file.ReadExactly(probe);
            format = AssetFormatDetector.Detect(probe);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            format = new AssetFormat(AssetKind.Unknown, "data", null);
        }

        RightPane = new EntryRow(
            Name: Quote(node.Name),
            SizeText: $"{node.Size:N0} B",
            OffsetText: "",
            CrcText: "",
            FormatText: format.Detail is null ? format.Name : $"{format.Name} — {format.Detail}");
        Status = "Read-only preview. No archive opened.";
    }

    private static ArchiveContents OpenArchive(string archivePath, string displayName)
    {
        var contents = new ArchiveContents(displayName, 0);
        try
        {
            using var file = File.OpenRead(archivePath);
            var reader = new ArcArchiveReader(file);
            var archive = reader.Read(displayName);
            contents.CountText = $"{archive.Entries.Count:N0} entry{(archive.Entries.Count == 1 ? "" : "ies")}";

            foreach (ArcEntry entry in archive.Entries)
            {
                byte[] probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, entry.Size)];
                if (probe.Length > 0)
                {
                    using Stream payload = reader.OpenEntry(entry);
                    payload.ReadExactly(probe);
                }
                AssetFormat format = AssetFormatDetector.Detect(probe);
                contents.Entries.Add(new EntryRow(
                    Name: Quote(entry.Name),
                    SizeText: $"{entry.Size:N0} B",
                    OffsetText: $"0x{entry.Offset:X}",
                    CrcText: $"0x{entry.StoredCrc:X8}",
                    FormatText: format.Detail is null ? format.Name : $"{format.Name} — {format.Detail}"));
            }
            contents.Status = contents.Entries.Count == archive.Entries.Count
                ? "Read-only listing complete."
                : $"{archive.Entries.Count - contents.Entries.Count:N0} entries could not be listed.";
        }
        catch (Exception error) when (error is ArcFormatException or IOException or UnauthorizedAccessException)
        {
            contents.Status = $"{displayName}: {error.Message}";
        }

        return contents;
    }

    private static IReadOnlyList<DirectoryNode> ReadDirectory(string directory)
    {
        var nodes = new List<DirectoryNode>();
        foreach (string path in Directory.EnumerateFileSystemEntries(directory))
        {
            bool isFolder = Directory.Exists(path);
            long size = isFolder ? 0 : new FileInfo(path).Length;
            nodes.Add(new DirectoryNode(Path.GetFileName(path), Path.GetFullPath(path), isFolder, size));
        }
        // Folders first, then files, each name-ordered (ordinal, matching archive identity).
        return nodes
            .OrderByDescending(node => node.IsFolder)
            .ThenBy(node => node.Name, StringComparer.Ordinal)
            .ToArray();
    }

    private static string Quote(string name) =>
        $"\"{name.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
```

Notes:
- `ArchiveContents.CountText` is a plain settable string so `OpenArchive` can fill it once the entry count is known (the value is only displayed after `RightPane` is assigned, so INotifyPropertyChanged is not required on it — it is populated before the pane is shown).
- `MainWindowViewModel.Status` is a public setter so the window's code-behind can surface browse/selection errors; `SelectedFolderLabel` and `RightPane` stay private-set.
- `GameInstallScanner` is not used by the browser — browsing is generic.

- [ ] **Step 2: Compile the desktop project**

Run: `dotnet build src/Gizmo86.Desktop -c Release --nologo`
Expected: builds cleanly. Then fix any name/member mismatches found by the compiler against the models above (the code sample above is authoritative for member names; adjust only where the compiler catches a real mismatch such as the `CountText` setter note).

- [ ] **Step 3: Commit**

```bash
git add src/Gizmo86.Desktop/DirectoryNode.cs src/Gizmo86.Desktop/EntryRow.cs src/Gizmo86.Desktop/ArchiveContents.cs src/Gizmo86.Desktop/MainWindowViewModel.cs
git commit -m "feat(desktop): browser view model with archive listing"
```

---
### Task 4: Browser window layout and wiring

**Files:**
- Create: `src/Gizmo86.Desktop/MainWindow.axaml`
- Create: `src/Gizmo86.Desktop/MainWindow.axaml.cs`
- Modify: `src/Gizmo86.Desktop/Gizmo86.Desktop.csproj` (ensure XAML compilation is enabled — Avalonia's build targets need it; the file may already work as-is, only add `<AvaloniaUseCompiledBindingsByDefault>` if bindings start failing)
- Modify: `src/Gizmo86.Desktop/MainWindow.cs` → **delete** and replace by the two files above (the current code-behind window is replaced entirely).
- Modify: `src/Gizmo86.Desktop/Program.cs` (only if the window type name changes — it stays `MainWindow`, so likely untouched).

**Interfaces:**
- Consumes: `MainWindowViewModel`, `DirectoryNode`, `ArchiveContents`, `EntryRow` — all from Task 3. Avalonia `TreeView`, `Button`, `TextBlock`, `Grid`, `DataTemplate`, `ContentControl`. Avalonia `TreeViewItem.ExpandedEvent` (routed, handled at the `TreeView` with `args.Source`), and `TopLevel.GetTopLevel(this)?.StorageProvider` → `OpenFolderPickerAsync` for the native folder picker. No explicit dispatcher marshalling: `SelectionChanged`/click handlers fire on the UI thread and every await inside the VM resumes on that captured context.

- [ ] **Step 1: Write the XAML layout**

Create `src/Gizmo86.Desktop/MainWindow.axaml`:

```xml
<Window xmlns="https://github.com/avaloniaui"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:vm="using:Gizmo86.Desktop"
        x:Class="Gizmo86.Desktop.MainWindow"
        Width="1100" Height="700" MinWidth="700" MinHeight="450"
        Title="Gizmo 86">
  <Window.DataTemplates>
    <DataTemplate DataType="{x:Type vm:ArchiveContents}">
      <Grid RowDefinitions="Auto,Auto,*,Auto">
        <StackPanel Orientation="Horizontal" Grid.Row="0">
          <TextBlock Text="{Binding ArchiveName}" FontWeight="SemiBold" FontSize="16" />
          <TextBlock Text="{Binding CountText}" Margin="8,0,0,0" VerticalAlignment="Center" />
        </StackPanel>
        <TextBlock Text="{Binding Status}" Grid.Row="1" Foreground="Gray" Margin="0,4,0,4" TextWrapping="Wrap" />
        <ListBox Grid.Row="2" ItemsSource="{Binding Entries}">
          <ListBox.ItemTemplate>
            <DataTemplate>
              <Grid ColumnDefinitions="Auto,*,Auto,Auto,Auto" Margin="2">
                <TextBlock Grid.Column="0" Text="{Binding Name}" MinWidth="220" />
                <TextBlock Grid.Column="1" Text="{Binding FormatText}" Margin="12,0,0,0" Foreground="Gray" />
                <TextBlock Grid.Column="2" Text="{Binding SizeText}" Margin="12,0,0,0" />
                <TextBlock Grid.Column="3" Text="{Binding OffsetText}" Margin="12,0,0,0" Foreground="DimGray" />
                <TextBlock Grid.Column="4" Text="{Binding CrcText}" Margin="12,0,0,0" Foreground="DimGray" />
              </Grid>
            </DataTemplate>
          </ListBox.ItemTemplate>
        </ListBox>
      </Grid>
    </DataTemplate>
    <DataTemplate DataType="{x:Type vm:EntryRow}">
      <StackPanel Margin="4">
        <TextBlock Text="{Binding Name}" FontWeight="SemiBold" />
        <TextBlock Text="{Binding FormatText}" Margin="0,4,0,0" Foreground="Gray" TextWrapping="Wrap" />
        <TextBlock Text="{Binding SizeText}" Margin="0,4,0,0" />
      </StackPanel>
    </DataTemplate>
  </Window.DataTemplates>

  <Grid RowDefinitions="Auto,*,Auto" Margin="8">
    <DockPanel Grid.Row="0" Margin="0,0,0,8">
      <Button Content="Browse…" DockPanel.Dock="Right" x:Name="BrowseButton" />
      <TextBlock Text="{Binding SelectedFolderLabel}" VerticalAlignment="Center" TextTrimming="CharacterEllipsis" />
    </DockPanel>

    <Grid Grid.Row="1" ColumnDefinitions="*,340">
      <TreeView Grid.Column="0"
                x:Name="ArchiveTree"
                ItemsSource="{Binding TreeRoots}">
        <TreeView.Styles>
          <Style Selector="TreeViewItem">
            <Setter Property="IsExpanded" Value="{Binding IsExpanded, Mode=TwoWay}" />
          </Style>
        </TreeView.Styles>
        <TreeView.ItemTemplate>
          <TreeDataTemplate ItemsSource="{Binding Children}" DataType="{x:Type vm:DirectoryNode}">
            <StackPanel Orientation="Horizontal" Spacing="4">
              <TextBlock Text="{Binding Name}" />
              <TextBlock Text="{Binding SizeText}" Foreground="Gray" />
            </StackPanel>
          </TreeDataTemplate>
        </TreeView.ItemTemplate>
      </TreeView>
      <Border Grid.Column="1" BorderBrush="Gray" BorderThickness="1,1,0,0" Margin="8,0,0,0" Padding="8">
        <ContentControl Content="{Binding RightPane}" />
      </Border>
    </Grid>

    <TextBlock Grid.Row="2" Text="{Binding Status}" Margin="0,8,0,0" TextWrapping="Wrap" />
  </Grid>
</Window>
```

Create `src/Gizmo86.Desktop/MainWindow.axaml.cs`:

```csharp
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Gizmo86.Desktop;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _model = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _model;
        BrowseButton.Click += async (_, _) => await BrowseAsync();

        // TreeViewItem.ExpandedEvent bubbles up to the TreeView; the container's
        // DataContext is the DirectoryNode we want to lazy-load.
        ArchiveTree.AddHandler(TreeViewItem.ExpandedEvent, (_, args) =>
        {
            if (args.Source is TreeViewItem container && container.DataContext is DirectoryNode node)
                _ = _model.OnNodeExpandedAsync(node);
        });
        ArchiveTree.SelectionChanged += (_, _) => _ = OnTreeSelectionChangedAsync();
    }

    private async Task BrowseAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } storage)
            return;

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false, Title = "Choose a folder to browse" });
        if (folders.Count == 0)
            return;

        try
        {
            await _model.LoadFolderAsync(folders[0].Path.LocalPath);
        }
        catch (Exception error) when (error is DirectoryNotFoundException or UnauthorizedAccessException)
        {
            _model.Status = error.Message;
        }
    }

    private async Task OnTreeSelectionChangedAsync()
    {
        if (ArchiveTree.SelectedItem is not DirectoryNode node)
            return;

        // Runs on the UI thread (SelectionChanged); the VM offloads archive I/O to
        // Task.Run internally and resumes on this context, so RightPane updates land
        // on the UI thread without explicit marshalling.
        await _model.OnNodeSelectedAsync(node);
    }
}
```

Note the wiring conventions in the code above vs. the plain sketch: `BrowseButton`, `ArchiveTree` need `x:Name` matching (they are named in XAML), lazy-load on expand uses `ArchiveTree.AddHandler(TreeViewItem.ExpandedEvent, …)` with `args.Source is TreeViewItem container && container.DataContext is DirectoryNode node` (Avalonia has no `TreeView.TreeViewItemExpanded` event — treat any member named that during build as a compile error), selection handlers are async and every `await` in the VM resumes on the UI thread, and the window reports errors through the VM's public `Status` setter (`SelectedFolderLabel`, `RightPane` stay private-set).

- [ ] **Step 2: Build the desktop project**

Run: `dotnet build src/Gizmo86.Desktop -c Release --nologo`
Expected: compiles. Iterate on XAML/paths until clean (compiled bindings off by default; the sample uses classic reflection bindings, so `x:DataType` is not required).

- [ ] **Step 3: Run the app once to confirm it opens and browses**

Run: `dotnet run --project src/Gizmo86.Desktop` — then, in the window, "Browse…" → pick `D:\Games\Pitfall - TLE\Game` → confirm a tree with `data`, `Dee`, `Geb`, `smo` appears → expand `data` → click `textures.arc` → confirm ~1,703 entries render each with name in quotes, a gray format text like `TXFL texture — quickclaw_body · 256x256 · Dxt1`, size, offset, and CRC.
Close the app. (This is a manual visual gate — no automated GUI test exists, matching the repo's convention of headless Core tests plus manual UI verification.)

- [ ] **Step 4: Build the full solution**

Run: `dotnet build Gizmo86.sln -c Release --nologo -v q`
Expected: `0 Warning(s), 0 Error(s)`.

- [ ] **Step 5: Run the full Core test suite**

Run: `dotnet test src/Gizmo86.Core.Tests`
Expected: all tests pass (existing ~340 plus the new detector + live classification tests). Exit code 0. (Prefer the Debug default run; the `-c Release` wrapper is flaky in this environment.)

- [ ] **Step 6: Commit**

```bash
git add src/Gizmo86.Desktop/MainWindow.axaml src/Gizmo86.Desktop/MainWindow.axaml.cs src/Gizmo86.Desktop/MainWindow.cs
git commit -m "feat(desktop): two-pane folder and archive browser"
```

(If `MainWindow.cs` was deleted and the two new files added, `git add` them and `git rm` the old file in the same commit: `git rm src/Gizmo86.Desktop/MainWindow.cs`.)

---
### Task 5: Update README to describe the browser

**Files:**
- Modify: `README.md`

- [ ] **Step 1: Update the desktop paragraph**

Find the sentence in `README.md` that currently reads (approximately):

> A CLI and Avalonia desktop shell use the same core library.

Rewrite it to:

> A CLI and an Avalonia desktop browser use the same core library: pick any folder, browse a recursive file tree, and open an `.arc` to list every entry with its actual name, size, offset, CRC, and a content-sniffed format (TXFL, PNG, or data). The browser is read-only; the game install is not required to browse.

Also confirm the earlier "desktop shell" phrasing elsewhere in the README still reads correctly (update to "desktop browser" if the phrase appears, keeping the existing honest not-yet-installable language intact).

- [ ] **Step 2: Verify no stale claims**

Run: `rg -n "desktop shell|scan box|MainWindow" README.md`
Expected: no mention of the old single-purpose scan window remains that is now false.

- [ ] **Step 3: Commit**

```bash
git add README.md
git commit -m "docs: describe the folder browser in the README"
```

## Self-Review

**Spec coverage:**
- Probe length 256 ✓ (Task 1 instruction `ProbeLength`, spec corrected in planning).
- TXFL reuse of `TxflHeader.Parse`, broken-TXFL stays Texture with parse error as Detail ✓ (Task 1 `InspectTxfl` catch).
- PNG signature → Image ✓ (Task 1). Unknown → `data` ✓ (Task 1).
- Detector never throws on arbitrary short input ✓ (Task 1 `DetectNeverThrowsOnShortOrEmptyInput`).
- Desktop light MVVM, no packages ✓ (Task 3). Manual INPC ✓ (all models).
- Two-pane: TreeView left, content right ✓ (Task 4 XAML). Native picker via StorageProvider ✓ (Task 4 code-behind).
- Select `.arc` → entry list with Name, Size, Offset, CRC, Format ✓ (Task 3 `OpenArchive`; Task 4 list template). Non-arc file select sniffs its lead bytes and shows an `EntryRow` preview ✓ (Task 3 `PreviewFileAsync`; Task 4 `EntryRow` template). Errors inline, never crash ✓ (`catch` in both VM and code-behind).
- Generic folder not gated on game install ✓ (Task 3 `LoadFolderAsync` — uses `Directory.Exists` only, never `GameInstallScanner`).
- Quoted names so trailing spaces visible ✓ (Task 3 `Quote`; Task 4 renders `Name`).
- Lazy children on expand ✓ (Task 3 `OnNodeExpandedAsync` + `HasLoadedChildren`).

**Placeholder scan:** no TBD/TODO/`…` in code steps; only prose guidance in the manual UI step, which is the repo's convention (headless Core tests + manual GUI check).

**Type consistency:** `Detect(ReadOnlySpan<byte>) → AssetFormat` everywhere; `(bool Int32)` no — all constructor/property names (`Name`, `FullPath`, `IsFolder`, `Size`, `SizeText`, `Children`, `IsExpanded`, `IsSelected`, `HasLoadedChildren`, `ErrorMessage`; `EntryRow(Name, SizeText, OffsetText, CrcText, FormatText)`; `ArchiveContents(ArchiveName, CountText, Entries, Status)`; VM methods `LoadFolderAsync(string)`, `OnNodeExpandedAsync(DirectoryNode)`, `OnNodeSelectedAsync(DirectoryNode)`; `ProbeLength`; `AssetKind` members `Texture/Image/Unknown`) are consistent across Tasks 1, 3, and 4.

**API-surface verification (completed during planning, not deferred to build time):**
- `TreeView.TreeViewItemExpanded` does **not** exist in Avalonia 12.1.3 (confirmed by scanning the shipped `Avalonia.Controls.dll` — the only present events are `Expanded`/`Collapsed` routed to `TreeViewItem`). The code-behind uses `ArchiveTree.AddHandler(TreeViewItem.ExpandedEvent, …)` resolving the node via `args.Source is TreeViewItem container && container.DataContext is DirectoryNode`, matching Avalonia's documented lazy-load pattern.
- `IStorageProvider.OpenFolderPickerAsync`, `FolderPickerOpenOptions`, `IStorageFolder`, and `IStorageItem.Path` (a `Uri`) are confirmed present in `Avalonia.Base.dll` under `Avalonia.Platform.Storage`, so `folders[0].Path.LocalPath` compiles.
- `StorageProvider` on `TopLevel` is available from `TopLevel.GetTopLevel(this)`; the `Avalonia.Platform.Storage` using is in the code-behind sample.
- No explicit dispatcher marshalling: `SelectionChanged`/`Click` fire on the UI thread and each `await` in the VM resumes on the captured context, so `RightPane` updates land on the UI thread.