using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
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

    // The card size MainWindow.axaml gives the band template. Repeated here because two things in the
    // window need both numbers: the model's CardsPerRow, which cuts the entries into bands, and the
    // band range a scroll offset names. They are the same two numbers the XAML comment names, and a
    // layout that disagreed with them would ask the model for the wrong rows rather than fail
    // visibly.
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
        // pane is for. The grid's list is a list of card bands rather than of entries, so a card is
        // pressed rather than selected - its Click bubbles out of the item template to here, and it
        // carries the row it stands for as its CommandParameter.
        CatalogDetails.SelectionChanged += (_, _) => _ = OnCatalogEntrySelectedAsync();
        CatalogGrid.AddHandler(Button.ClickEvent, OnThumbnailCardPressed);

        // The grid's scroll viewer is looked for once the window is up rather than in the
        // constructor, and the result is null-checked: a control's template - the ScrollViewer the
        // default one contains - is applied by the layout pass, and no layout pass has run while the
        // constructor is still executing.
        Opened += async (_, _) =>
        {
            ScrollViewer? gridScroller = ScrollViewerOf(CatalogGrid);
            if (gridScroller is null)
                return;

            // Only the bands on screen are asked for. The grid's layout is a vertical
            // VirtualizingStackPanel of fixed-height bands, so the visible range is arithmetic on
            // the scroll offset rather than a count of realised containers: bands from the top of
            // the viewport, as many as fit, one spare band for a partial scroll.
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
        // The details list holds the rows themselves, so its own selection answers for itself.
        if (CatalogDetails.SelectedItem is not CatalogEntryRow row)
            return;

        await _catalog.SelectEntryAsync(row);
    }

    // A card in the grid. The click arrives from a Button inside the band template, so the row is
    // read from the parameter the template bound rather than from any selection: the band around it
    // holds six of them and selecting it would name all six.
    private void OnThumbnailCardPressed(object? sender, RoutedEventArgs e)
    {
        if (e.Source is Button { CommandParameter: CatalogEntryRow row })
            _ = _catalog.SelectEntryAsync(row);
    }

    // Asks for the thumbnails of the rows in the bands on screen, and only those. Also hands the grid
    // the width it measured, because how many cards fit across it is what decides how the entries are
    // cut into bands - a resize that changed the column count without recutting would leave the last
    // band of each screenful either clipped or short.
    private async Task RequestVisibleThumbnailsAsync(ScrollViewer? viewer)
    {
        if (viewer is null || _catalog.Entries.Count == 0 || !_catalog.ShowsThumbnails)
            return;

        _catalog.CardsPerRow = Math.Max(1, (int)Math.Floor(viewer.Viewport.Width / CardWidth));

        int columns = _catalog.CardsPerRow;
        int firstBand = Math.Max(0, (int)Math.Floor(viewer.Offset.Y / CardHeight));
        int bands = Math.Max(1, (int)Math.Ceiling(viewer.Viewport.Height / CardHeight) + 1);

        int first = Math.Min(firstBand * columns, _catalog.Entries.Count - 1);
        int count = Math.Min(bands * columns, _catalog.Entries.Count - first);
        if (count <= 0)
            return;

        // Sequential inside the model, so a fast scroll queues a bounded run rather than one decode
        // per row it flashed past.
        await _catalog.EnsureThumbnailsAsync(_catalog.Entries.Skip(first).Take(count));
    }

    protected override void OnClosed(EventArgs e)
    {
        // Cancels the preview, listing and thumbnail work. The model holds no open file handle - the
        // entry tables are cached and the handles are not - so this is the whole of what it owns.
        _catalog.Dispose();
        base.OnClosed(e);
    }
}
