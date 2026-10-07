using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;

using Gizmo86.Core.Catalog;

namespace Gizmo86.Desktop;

// Deliberately free of Avalonia types so the browser logic stays testable alongside Core.
// The window's code-behind owns the native folder picker; heavy reads run on Task.Run and
// every await resumes on the UI thread's captured context, so UI properties change on the
// UI thread without explicit marshalling.
public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private string _selectedFolderLabel = "No folder selected";
    private string _status = "Choose a folder to browse. Nothing will be changed.";
    private int _selectionGeneration;
    private DirectoryNode? _selectedNode;

    // Derived from Core so the extension stays a single source of truth; the browser never
    // installs packages, so the honest claim is that the format is reserved but not installable.
    public string Subtitle => "Filesystem browser · archives open in place";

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

    // The filesystem tree selection supplies the search scope. Null means search the loaded root.
    public DirectoryNode? SelectedNode
    {
        get => _selectedNode;
        private set { if (_selectedNode != value) { _selectedNode = value; OnPropertyChanged(); } }
    }

    public void SetSelectedNode(DirectoryNode? node) => SelectedNode = node;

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
        SelectedNode = null;
        // A fresh browse replaces the pane too, so it must invalidate any in-flight archive
        // open that could otherwise land in this folder's pane.
        _selectionGeneration++;
        RightPane = null;
        SelectedFolderLabel = full;
        // Remembered so the next launch opens here rather than on an empty pane. Best effort by
        // design: a preference that cannot be written must not stop the browse the user asked for.
        LastFolderStore.Save(full);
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
        if (node.IsPlaceholder)
            return;
        if (node.HasLoadedChildren)
            return;
        node.HasLoadedChildren = true;
        try
        {
            // Clear any stale error text from a previous failed expand so a successful
            // retry does not keep showing the old message.
            node.ErrorMessage = null;
            IReadOnlyList<DirectoryNode> children = await Task.Run(() => ReadDirectory(node.FullPath));
            // Replace the placeholder child (which only existed so the expand arrow
            // rendered) with the real children now that they have been read.
            node.Children.Clear();
            foreach (DirectoryNode child in children)
                node.Children.Add(child);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
            // Clear the loaded flag first so re-expanding retries: HasLoadedChildren is set
            // before the await, so without this a transient failure would leave the node
            // permanently empty with no way to ask again. The placeholder stays in place so
            // the expand arrow remains to click again.
            node.HasLoadedChildren = false;
            node.ErrorMessage = error.Message;
        }
    }

    public async Task OnNodeSelectedAsync(DirectoryNode node)
    {
        SelectedNode = node;
        // Invalidate any in-flight archive open up front: a folder or non-arc selection
        // (and the LoadFolderAsync path) also replaces the pane/status, so the generation
        // must advance before any of those writes or a stale open would overwrite them.
        int generation = ++_selectionGeneration;

        if (node.IsPlaceholder)
            return;

        if (node.IsFolder)
        {
            RightPane = null;
            // Clicking a folder browses into it: expand it (via the bound IsExpanded, which
            // drives the container and fires Expanded -> OnNodeExpandedAsync) so the user can
            // drill down without hunting for a tiny chevron.
            node.IsExpanded = true;
            Status = $"{node.Name} is a folder — its contents are listed in the tree.";
            return;
        }

        if (!node.Name.EndsWith(".arc", StringComparison.OrdinalIgnoreCase))
        {
            await PreviewFileAsync(node);
            return;
        }

        Status = $"Opening {node.Name}…";
        // A large archive takes seconds to classify, so the user can pick another node while
        // this one is still awaiting. The generation (taken up front) makes the last selection
        // win regardless of which open finishes first; without it the slower, stale open
        // overwrites the pane.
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

        if (generation != _selectionGeneration)
            return;

        RightPane = contents;
        Status = contents.Status;
    }

    private async Task PreviewFileAsync(DirectoryNode node)
    {
        EntryRow preview;
        try
        {
            preview = await Task.Run(() =>
            {
                byte[] probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, node.Size)];
                using (var file = File.OpenRead(node.FullPath))
                    file.ReadExactly(probe);
                AssetFormat format = AssetFormatDetector.Detect(probe, node.Name);
                AssetInspection inspection;
                using (var file = File.OpenRead(node.FullPath))
                    inspection = AssetInspection.Read(file);
                return new EntryRow(node.Name, $"{node.Size:N0} B", "", "",
                    format.Detail is null ? format.Name : $"{format.Name} — {format.Detail}",
                    $"SHA-256  {inspection.Sha256}", inspection.Text, inspection.Hex);
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            preview = new EntryRow(node.Name, $"{node.Size:N0} B", "", "", $"Could not inspect: {error.Message}");
        }

        RightPane = preview;
        Status = "Read-only file inspection. Original file was not changed.";
    }

    private static ArchiveContents OpenArchive(string archivePath, string displayName)
    {
        var contents = new ArchiveContents(displayName, 0);
        try
        {
            using (var file = File.OpenRead(archivePath))
            {
                var reader = new ArcArchiveReader(file);
                // A listing across four platforms' trees has to cope with the GameCube and Wii
                // big-endian tables and the one PlayStation 2 archive with its table in front, so
                // the reader is left to identify the layout rather than being told a platform.
                var archive = reader.Read(displayName);
                contents.CountText = $"{archive.Entries.Count:N0} entry{(archive.Entries.Count == 1 ? "" : "ies")} · {archive.ByteOrder} table";

                foreach (ArcEntry entry in archive.Entries)
                {
                    byte[] probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, entry.Size)];
                    if (probe.Length > 0)
                    {
                        using Stream payload = reader.OpenEntry(entry);
                        payload.ReadExactly(probe);
                    }

                    // The entry's own name is passed in because one family of payloads leads with
                    // it, and that is the only thing that identifies those entries.
                    AssetFormat format = AssetFormatDetector.Detect(probe, entry.Name);
                    contents.Entries.Add(new EntryRow(
                        name: Quote(entry.Name),
                        sizeText: $"{entry.Size:N0} B",
                        offsetText: $"0x{entry.Offset:X}",
                        crcText: $"0x{entry.StoredCrc:X8}",
                        formatText: format.Detail is null ? format.Name : $"{format.Name} — {format.Detail}"));
                }

                contents.Status = contents.Entries.Count == archive.Entries.Count
                    ? "Read-only listing complete."
                    : $"{archive.Entries.Count - contents.Entries.Count:N0} entries could not be listed.";
            }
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
            DirectoryNode node = new(Path.GetFileName(path), Path.GetFullPath(path), isFolder, size);
            // See DirectoryNode.IsPlaceholder: a folder needs at least one child for
            // Avalonia's TreeViewItem to draw the expand arrow, and the placeholder is
            // swapped for the real children the first time the folder is expanded.
            if (isFolder)
                node.Children.Add(new DirectoryNode("Loading…", "", isFolder: false, size: 0, isPlaceholder: true));
            nodes.Add(node);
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
