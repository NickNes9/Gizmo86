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
}
