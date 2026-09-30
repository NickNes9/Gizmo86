using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gizmo86.Desktop.ViewModels;

namespace Gizmo86.Desktop;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _model = new();

    // The catalog model is a field rather than a property on MainWindowViewModel, so the Files tab's
    // view model is not given a second job. Its root Grid takes it as a DataContext in code-behind
    // rather than through a binding, which is what leaves the existing browser's markup untouched.
    private readonly CatalogViewModel _catalog = new();

    // The card size the grid's WrapPanel is given in MainWindow.axaml. Repeated here because turning a
    // scroll offset back into a range of row indices needs both numbers, and a layout that disagreed
    // with these would ask the model for the wrong rows rather than fail visibly.
    private const double CardWidth = 150;
    private const double CardHeight = 140;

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

        GameDataRoot.DataContext = _catalog;
        CatalogChooseButton.Click += async (_, _) => await ChooseDataFolderAsync();
        CatalogTree.SelectionChanged += (_, _) => _ = OnCatalogNodeSelectedAsync();

        // Both middle panes select entries, and both have to: the details list and the thumbnail grid
        // are the same rows shown two ways, and choosing an entry in either one is what the preview
        // pane is for.
        CatalogDetails.SelectionChanged += (_, _) => _ = OnCatalogEntrySelectedAsync();
        CatalogGrid.SelectionChanged += (_, _) => _ = OnCatalogEntrySelectedAsync();

        // The grid's scroll viewer is looked for once the window is up rather than in the
        // constructor, and the result is null-checked: a control's template - the ScrollViewer the
        // default one contains - is applied by the layout pass, and no layout pass has run while the
        // constructor is still executing.
        Opened += async (_, _) =>
        {
            ScrollViewer? gridScroller = ScrollViewerOf(CatalogGrid);
            if (gridScroller is null)
                return;

            // Only the rows on screen are asked for thumbnails. Avalonia.Controls 12.1.3 has no
            // virtualizing wrap layout, so every card in the list is realised; what is bounded here
            // is the decode, and that is the expensive half by two orders of magnitude - decoding and
            // encoding the whole texture category measured 3,734 ms against 33.4 ms for listing its
            // 1,703 entries (2026-09-30).
            gridScroller.ScrollChanged += async (_, _) => await RequestVisibleThumbnailsAsync(gridScroller);
            await RequestVisibleThumbnailsAsync(gridScroller);
        };

        // Switching into Thumbnails is the one route into the grid that is not a scroll and not a
        // selection, and the request below needs a laid-out grid to work out which rows are on
        // screen. So the mode change asks, the grid asks again the moment its bounds change, and the
        // two hooks rather than one are what makes the first screenful arrive without the user
        // scrolling: an earlier version hooked only ScrollChanged, and the grid came up blank until
        // the wheel was turned.
        _catalog.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(CatalogViewModel.IsThumbnailsMode) && _catalog.IsThumbnailsMode)
                RequestThumbnailsOnceLaidOut();
        };
        CatalogGrid.SizeChanged += (_, _) =>
        {
            if (_catalog.IsThumbnailsMode)
                RequestThumbnailsOnceLaidOut();
        };
    }

    // Asked immediately and again on the grid's next size change, whichever of the two lands on a
    // laid-out grid. The second is the one that matters: the mode change is raised from the toggle's
    // click, before the layout pass that gives the grid a viewport, so a single immediate request can
    // read an empty rect and decode nothing.
    private void RequestThumbnailsOnceLaidOut()
    {
        _ = RequestVisibleThumbnailsAsync(ScrollViewerOf(CatalogGrid));
        Dispatcher.UIThread.Post(() => _ = RequestVisibleThumbnailsAsync(ScrollViewerOf(CatalogGrid)));
    }

    // The ScrollViewer an ItemsControl puts its template around. Found by descending the visual tree
    // rather than by an indexer, because there is no public accessor for it.
    private static ScrollViewer? ScrollViewerOf(Control control) =>
        control.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

    private async Task BrowseAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } storage)
            return;

        // The Click handler is async void, so anything thrown here escapes to the
        // unhandled-exception path and can kill the app. A native picker can fail on any
        // platform backend (no portal, COM/IFileDialog failure, IO, cancellation), so it
        // gets its own catch; LoadFolderAsync keeps the tight file-system filter below.
        IReadOnlyList<IStorageFolder> folders;
        try
        {
            folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false, Title = "Choose a folder to browse" });
        }
        catch (Exception error)
        {
            _model.Status = error.Message;
            return;
        }

        if (folders.Count == 0)
            return;

        try
        {
            await _model.LoadFolderAsync(folders[0].Path.LocalPath);
        }
        // ArgumentException covers a null/empty Path.LocalPath from a non-file-backed picker
        // (Path.GetFullPath throws), matching the CLI's filter set so nothing escapes the
        // async void Click handler into the unhandled-exception path.
        catch (Exception error) when (error is ArgumentException or DirectoryNotFoundException or UnauthorizedAccessException)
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

    private async Task ChooseDataFolderAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } storage)
            return;

        // The same picker and the same own catch as BrowseAsync, for the same reason: this is an
        // async void Click handler and the picker's failures are its own.
        IReadOnlyList<IStorageFolder> folders;
        try
        {
            folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false, Title = "Choose the Pitfall game folder" });
        }
        catch (Exception error)
        {
            _catalog.Status = error.Message;
            return;
        }

        if (folders.Count == 0)
            return;

        try
        {
            // Resolved by GameInstallScanner inside the model, so either the install root or the Game
            // folder leads to the same data directory and the window shows which one it settled on.
            await _catalog.LoadDataDirectoryAsync(folders[0].Path.LocalPath);
        }
        catch (Exception error) when (error is ArgumentException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            _catalog.Status = error.Message;
        }

        await RequestVisibleThumbnailsAsync(ScrollViewerOf(CatalogGrid));
    }

    private async Task OnCatalogNodeSelectedAsync()
    {
        if (CatalogTree.SelectedItem is not CatalogTreeNode node)
            return;

        // The model offloads the per-entry probe and the decode to Task.Run and resumes on this
        // context, so the tree, the list and the pane all update on the UI thread.
        await _catalog.SelectNodeAsync(node);
        await RequestVisibleThumbnailsAsync(ScrollViewerOf(CatalogGrid));
    }

    private async Task OnCatalogEntrySelectedAsync()
    {
        // Both lists hold the same rows, so whichever one the user clicked answers for itself.
        CatalogEntryRow? row = CatalogDetails.SelectedItem as CatalogEntryRow
            ?? CatalogGrid.SelectedItem as CatalogEntryRow;
        if (row is null)
            return;

        await _catalog.SelectEntryAsync(row);
    }

    // Asks for the thumbnails of the rows on screen, and only those. The grid's layout is a wrap panel
    // with a fixed card size, so the visible range is arithmetic on the scroll offset rather than a
    // count of realised containers: columns across, rows down, one spare row for a partial scroll.
    private async Task RequestVisibleThumbnailsAsync(ScrollViewer? viewer)
    {
        if (viewer is null || _catalog.Entries.Count == 0 || !_catalog.ShowsThumbnails)
            return;

        int columns = Math.Max(1, (int)Math.Floor(viewer.Viewport.Width / CardWidth));
        int firstRow = Math.Max(0, (int)Math.Floor(viewer.Offset.Y / CardHeight));
        int rows = Math.Max(1, (int)Math.Ceiling(viewer.Viewport.Height / CardHeight) + 1);

        int first = Math.Min(firstRow * columns, _catalog.Entries.Count - 1);
        int count = Math.Min(rows * columns, _catalog.Entries.Count - first);
        if (count <= 0)
            return;

        // Sequential inside the model, so a fast scroll queues a bounded run rather than one decode
        // per row it flashed past.
        await _catalog.EnsureThumbnailsAsync(_catalog.Entries.Skip(first).Take(count));
    }

    protected override void OnClosed(EventArgs e)
    {
        // Cancels the preview, listing and thumbnail work and releases the decode semaphore. The
        // model holds no open file handle - the entry tables are cached and the handles are not - so
        // this is the whole of what it owns.
        _catalog.Dispose();
        base.OnClosed(e);
    }
}
