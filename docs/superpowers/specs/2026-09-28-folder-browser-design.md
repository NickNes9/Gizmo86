# Generic folder and archive browser — design

**Date:** 2026-09-28
**Status:** Approved for implementation planning
**Scope:** Roadmap work package 7 (Minimal UI), first release slice: browse a chosen directory, open `.arc` archives, and list their entries with actual names and sniffed formats. No preview, no export, no game-install requirement.

## Problem and goals

The current desktop window (`src/Gizmo86.Desktop/MainWindow.cs`) holds a single scan box that only accepts a PC game install (it requires the executable, `data\index.ind`, and the data folder). It cannot browse arbitrary folders, cannot show a file tree, and cannot open an archive to list its entries.

This release replaces that shell with a generic two-pane browser:

1. Let the user select **any directory**.
2. Show that directory's contents as a **recursive file tree**.
3. Opening an `.arc` archive lists every entry inside it with its **actual name** (quoted, so trailing spaces are visible), size, and **detected format**.
4. Detection is by content sniffing, so entries without an extension are still classified.

Scope is deliberately read-only and generic. The game install is not required. Format detection lives in `Gizmo86.Core` so it is unit-testable and reused by any future player (CLI, package tooling).

## Architecture

### Core — `AssetFormat` detection (new)

A pure function in `Gizmo86.Core` that classifies the leading bytes of a file or archive entry.

- Namespace `Gizmo86.Core.Assets` (approximately; follow the repo's namespace conventions).
- `AssetFormatDetector.Detect(ReadOnlySpan<byte> leadBytes)` returns an `AssetFormat` record:
  - `Kind` (enum: `Texture`, `Image`, `Unknown`)
  - `Name` (human label, e.g. `"TXFL texture"`, `"PNG image"`, `"data"`)
  - Optional `Detail` string (e.g. TXFL width/height/pixel format, or the TXFL interior name).
- Recognized today:
  - **TXFL texture**: bytes start `"TXFL"` (0x4C465854 LE). Reuse `TxflHeader.Parse` so dimension/format/interior-name detail matches the codec exactly. A TXFL-magic payload that fails `TxflHeader.Parse` still reports `Kind=Texture, Name="TXFL texture"` with the parse error as `Detail`, so a damaged texture is never mislabeled as generic data.
  - **PNG image**: bytes start the 8-byte PNG signature (`89 50 4E 47 0D 0A 1A 0A`).
  - Everything else: `Kind=Unknown, Name="data"`.
- The detector gives a **probe length** of 256 bytes (the TXFL header layout is magic + NUL-terminated name + 20 fixed bytes; 256 covers names up to 231 bytes, comfortably beyond the game's real ~14–19 byte names, while still being a bounded probe). It never reads a whole file; callers pass a bounded lead-buffer they already read.

### Desktop — light MVVM (new structure, no new packages)

Replace `MainWindow.cs` code-behind with hand-rolled MVVM and XAML views. Manual `INotifyPropertyChanged`; no CommunityToolkit.

- `MainWindowViewModel` — the screen state:
  - `SelectedFolderPath` and a label shown in the header.
  - `TreeRoots` — `DirectoryNode` collection (children of the selected folder).
  - `SelectedNode` — whichever tree node is selected.
  - `RightPane` content model — either an entry list (`ArchiveContents`) or a single-file info row.
  - `Status` text (errors and informational messages).
  - Commands: `BrowseFolder` (opens native folder picker), `OpenSelected` (dispatch based on node type).
- `DirectoryNode` — folder or file node:
  - `Name`, `FullPath`, `IsFolder`, lazily loaded `Children`, `IsExpanded`, `IsSelected`.
  - Children load on `IsExpanded == true` (or on-demand expand handler) so huge trees are never enumerated eagerly. Sorted folders-first then files, name-ordered (ordinal, matching the reader's case-sensitive identity).
- `EntryRow` — one archive entry line: `Name`, `Size`, `Offset`, `CrcHex`, `Format`.
- `MainWindow.xaml`:
  - `Grid`, two columns: `TreeView` (left), content panel (right).
  - Header bar with the selected folder path and a "Browse…" button.
  - Right panel hosts either a `ListBox`/`DataGrid` of `EntryRow`s (archive open) or a small info block (single file), and an inline status/error `TextBlock`.
  - Current window scaffolding (title, subtitle "PC archive baseline · mod package format …") is folded into the new layout; the subtitle stays honest ("path format: not yet installable").

### Native folder picker

Avalonia `StorageProvider`: `TopLevel.GetTopLevel(window)?.StorageProvider.OpenFolderPickerAsync(...)` on Windows, macOS, and Linux. Selecting a folder sets `SelectedFolderPath` and rebuilds tree roots.

## Data flow

1. **Browse…** → `OpenFolderPickerAsync` → chosen folder → `TreeRoots` = top-level `DirectoryNode`s (folders and files, one level deep).
2. **Expand folder** → that node's children load (folders first, then files).
3. **Select `.arc` file** → open read stream, `new ArcArchiveReader(stream).Read(name)` (already bounded and malformed-safe), then for each entry read a 32-byte lead probe from `reader.OpenEntry(entry)` and call `AssetFormatDetector.Detect`. Build `EntryRow`s and set `RightPane = ArchiveContents`.
4. **Select non-archive file** → read a probe, `Detect`, set `RightPane` to a single-file info row (name, size, format, TXFL details when applicable).
5. **Errors** → `RightPane` status text shows `error.Message` (e.g. `ArcFormatException`, `UnauthorizedAccessException`); the app never crashes on a bad archive.

All file I/O for tree enumeration and entry probing runs off the UI thread (`Task.Run`), with the result marshalled back onto the Avalonia dispatcher.

## Error handling

- Unparseable archive: catch `ArcFormatException` (and `IOException`/`UnauthorizedAccessException`), show `Message` inline, keep the rest of the UI usable.
- Unreadable folder (permissions): the affected node shows an inline error state rather than failing the whole tree.
- Empty folder: tree root with no children; right pane explains the folder is empty.
- Path length / exotic names: entry names are rendered inside quotes so a trailing space or leading dot is visible (mirrors CLI `Quoted`).

## Testing

Core-first, like the rest of the repo; the desktop project has no test project (Avalonia-free rule is respected — nothing in `Gizmo86.Core` references Avalonia).

- `AssetFormatDetectorTests` (in `Gizmo86.Core.Tests`):
  - TXFL magic classifies as TXFL texture with dimensions/pixel format and interior name in `Detail`.
  - PNG signature classifies as PNG image.
  - Empty lead bytes → Unknown/data.
  - Arbitrary bytes → Unknown/data.
  - TXFL-magic-but-broken payload → still `Kind=Texture` with the parse error as `Detail`.
  - Detector never throws on arbitrarily short input (probe shorter than any format's minimum).
- Archive-listing integration on real data, skipped when absent (mirrors `LiveTxflParityTests` pattern): open the loose-tree `textures.arc`/installed `textures.arc`, assert every entry classifies as either a known TXFL/PNG or data, and that no sniff throws per entry. Uses the installed game path or loose tree where available; skips cleanly otherwise.

## Scope out

- No image preview, decode, or export (M1 preview/export milestone).
- No game-install detection/scan flow in this window (scanner remains as-is in Core and CLI; can surface in a later screen).
- No format detection beyond TXFL/PNG/data (bytes recognition grows milestone by milestone).
- No search, filter, or bulk export.

## Rejected alternatives

- **CommunityToolkit.Mvvm**: unnecessary dependency for one screen; manual INPC suffices and defers the package decision until the app has several screens.
- **Full code-behind continuation**: `MainWindow.cs` would balloon with tree/selection/refresh logic; the roadmap requires the GUI to drive tested core logic, and view logic staying thin and testable argues for a ViewModel layer.

## Files touched

- `src/Gizmo86.Core/Assets/AssetFormatDetector.cs` (new)
- `src/Gizmo86.Core/Assets/AssetFormat.cs` (new, record + kind enum)
- `src/Gizmo86.Core.Tests/AssetFormatDetectorTests.cs` (new)
- `src/Gizmo86.Core.Tests/LiveTxflParityTests.cs` (or a sibling live test) — entry-classification integration test
- `src/Gizmo86.Desktop/MainWindow.cs` (rewrite → thin code-behind + XAML)
- `src/Gizmo86.Desktop/MainWindow.axaml` (new XAML layout)
- `src/Gizmo86.Desktop/MainWindowViewModel.cs` (new)
- `src/Gizmo86.Desktop/DirectoryNode.cs`, `src/Gizmo86.Desktop/EntryRow.cs`, `src/Gizmo86.Desktop/ArchiveContents.cs` (new item models)
- `src/Gizmo86.Desktop/Program.cs` (unchanged structure; possibly minor wiring for the app/theme)

## Risks and mitigations

- **Huge trees stall the UI**: lazy child loading on expand, off-thread enumeration, no eager recursive walk.
- **Name rendering**: quotes around entry/file names everywhere, matching the CLI's visible-name convention.
- **Detection drift** (header changes while codec evolves): detector reuses `TxflHeader.Parse`, the single source of truth for TXFL layout.
- **Avalonia XAML pitfalls** (e.g. `DataGrid` vs `ItemsControl`): prefer `ItemsControl`/`ListBox` with simple templates to avoid extra package dependencies; the entry list is read-only so a heavy grid is unnecessary.