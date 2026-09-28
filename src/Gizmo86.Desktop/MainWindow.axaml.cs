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

        try
        {
            // Inside the try: the Click handler is async void, so a platform picker failure
            // thrown here would otherwise escape to the unhandled-exception path.
            var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false, Title = "Choose a folder to browse" });
            if (folders.Count == 0)
                return;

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
