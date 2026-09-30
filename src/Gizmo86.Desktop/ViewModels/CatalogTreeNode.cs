using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Catalog;

namespace Gizmo86.Desktop.ViewModels;

// What one row of the tree is. A category is a grouping the model invents from the catalog's own
// Category field; an Archive is one of the .arc files the catalog returned; a StandaloneImage is one
// of the files the game ships behind an .arc name without being an archive, which the catalog
// returns with an empty entry list and a note rather than as entries.
public enum CatalogNodeKind
{
    Category,
    Archive,
    StandaloneImage,
    LooseFile,
}

// One node of the category/archive tree. The third level of the brief's category -> archive -> entry
// is the entry list in the middle pane rather than a third row here, and deliberately so: the middle
// pane already holds those objects, and holding 1,703 entry objects a second time inside the tree
// would double the graph for no navigation the pane does not already offer.
//
// Deliberately free of Avalonia types for the same reason MainWindowViewModel is: the whole model is
// exercised with no Avalonia application running, and INotifyPropertyChanged is the whole of what
// binding needs from it.
public sealed class CatalogTreeNode : INotifyPropertyChanged
{
    public CatalogTreeNode(
        string name,
        string summary,
        CatalogNodeKind kind,
        ArchiveDiscovery? discovery,
        string? note,
        AssetFormat? format)
    {
        Name = name;
        Summary = summary;
        Kind = kind;
        Discovery = discovery;
        Note = note;
        Format = format;
    }

    public string Name { get; }

    // What the row says after the name: an entry count for an archive, the sniffed format for one of
    // the four files that are not archives, and how many leaves a category holds. Computed by the
    // caller, which is the only place that knows the catalog's own record is the source of it.
    public string Summary { get; }

    public CatalogNodeKind Kind { get; }

    // Null for a category, which is a grouping and owns no discovery of its own.
    public ArchiveDiscovery? Discovery { get; }

    // The catalog's own note, verbatim. It is shown as ordinary grey text rather than as an error:
    // all four of the files that carry one on the installed game preview as images - two bitmaps and
    // two 8-bit greyscale Targa files, which is what the detector names them - and a note saying
    // "does not leave room for a 4-byte entry count" is true of the archive reader and false of what
    // the user did. The names are asserted where they are read, by
    // CatalogViewModelTests.TheInstalledStandaloneImagePreviewsAtThePaneBoundThroughTheCatalog.
    public string? Note { get; }

    // The classification of this node's own leading bytes, for a StandaloneImage. Null otherwise:
    // an archive's entries are probed individually when the archive is listed, and a category has no
    // bytes of its own.
    public AssetFormat? Format { get; }

    public ObservableCollection<CatalogTreeNode> Children { get; } = [];

    // Two-way bound to TreeViewItem.IsExpanded by the window's style, exactly as DirectoryNode's is.
    private bool _isExpanded;
    public bool IsExpanded
    {
        get => _isExpanded;
        set { if (_isExpanded != value) { _isExpanded = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
