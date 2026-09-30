using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Gizmo86.Core.Catalog;

namespace Gizmo86.Desktop;

// Inventory is loaded only when requested. Existing decoded previews remain in Game Data.
public sealed class InventoryWindow : Window
{
    private readonly TextBox _search = new() { PlaceholderText = "Search all paths, names, formats and coverage" };
    private readonly ListBox _list = new();
    private readonly TextBox _inspection = new() { IsReadOnly = true, AcceptsReturn = true, FontFamily = "Consolas", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _status = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly Button _export = new() { Content = "Export all original bytes", IsEnabled = false };
    private readonly Button _selected = new() { Content = "Export selected", IsEnabled = false };
    private readonly Button _cancel = new() { Content = "Cancel", IsEnabled = true };
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _operation;
    private CancellationTokenSource? _inspect;
    private InstallInventory? _inventory;
    private bool _busy;

    public InventoryWindow(string root)
    {
        Title = "Gizmo 86 — Complete install inventory"; Width = 1150; Height = 750;
        MinWidth = 700; MinHeight = 450;
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(12) };
        var toolbar = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0,0,0,8) };
        toolbar.Children.Add(_export); toolbar.Children.Add(_selected); toolbar.Children.Add(_cancel);
        Grid.SetRow(toolbar, 0); layout.Children.Add(toolbar);
        _search.Margin = new Thickness(0,0,0,8); Grid.SetRow(_search,1); layout.Children.Add(_search);
        var panes = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*") };
        panes.Children.Add(_list); Grid.SetColumn(_inspection,1); panes.Children.Add(_inspection);
        Grid.SetRow(panes,2); layout.Children.Add(panes); Grid.SetRow(_status,3); layout.Children.Add(_status);
        Content = layout;
        _list.ItemTemplate = new FuncDataTemplate<InventoryItem>((item, _) => new TextBlock {
            Text = item is null ? "" : $"{item.Id}\n{item.Format} · {item.Coverage} · {item.Length:N0} bytes",
            Margin = new Thickness(4), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        _search.TextChanged += (_, _) => Filter();
        _list.SelectionChanged += async (_, _) => await InspectAsync();
        _export.Click += async (_, _) => await ExportAsync(false);
        _selected.Click += async (_, _) => await ExportAsync(true);
        _cancel.Click += (_, _) => _operation?.Cancel();
        Opened += async (_, _) => await LoadAsync(root);
        Closed += (_, _) => { _lifetime.Cancel(); _operation?.Cancel(); _inspect?.Cancel(); };
    }

    private void SetBusy(bool busy)
    {
        _busy = busy; _export.IsEnabled = !busy && _inventory is not null;
        _selected.IsEnabled = !busy && _list.SelectedItem is InventoryItem; _cancel.IsEnabled = busy;
    }
    private async Task LoadAsync(string root)
    {
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _operation = operation; SetBusy(true); _status.Text = "Reading every file and archive entry; source is read-only…";
        try
        {
            int count = 0;
            _inventory = await Task.Run(() => InstallInventoryReader.Read(root, operation.Token, _ => {
                if (++count % 250 == 0) Dispatcher.UIThread.Post(() => _status.Text = $"Read {count:N0} physical files…");
            }), operation.Token);
            Filter();
        }
        catch (OperationCanceledException) { _status.Text = "Inventory cancelled."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { _status.Text = e.Message; }
        finally { _operation = null; SetBusy(false); if (_inventory is not null) Filter(); }
    }
    private void Filter()
    {
        if (_inventory is null) return;
        var items = _inventory.Search(_search.Text ?? "").ToArray();
        _list.ItemsSource = items; _inspection.Text = "";
        if (!_busy) _status.Text = $"{items.Length:N0}/{_inventory.Items.Count:N0} items · {_inventory.Items.Count(x => x.Depth == 0):N0} physical files · identified does not mean previewable. Original bytes remain available.";
    }
    private async Task InspectAsync()
    {
        _inspect?.Cancel(); _inspection.Text = "";
        _selected.IsEnabled = !_busy && _list.SelectedItem is InventoryItem;
        if (_inventory is null || _list.SelectedItem is not InventoryItem item) return;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _inspect = request;
        try
        {
            var result = await Task.Run(() => InstallInventoryReader.Inspect(_inventory, item, request.Token), request.Token);
            if (!request.IsCancellationRequested) _inspection.Text = $"{item.Id}\n{item.Format} · {item.Coverage}\n{item.Detail}\nSHA256: {result.Sha256}\n{item.Note}\n\n{result.Text}\n\n{result.Hex}";
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { if (!request.IsCancellationRequested) _inspection.Text = e.Message; }
        finally { if (ReferenceEquals(_inspect, request)) _inspect = null; }
    }
    private async Task ExportAsync(bool selected)
    {
        if (_busy || _inventory is null || selected && _list.SelectedItem is not InventoryItem) return;
        var snapshot = selected ? new InstallInventory(_inventory.Root, new[] { (InventoryItem)_list.SelectedItem! }) : _inventory;
        SetBusy(true);
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _operation = operation;
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose export parent folder", AllowMultiple = false });
            if (folders.Count == 0) return;
            operation.Token.ThrowIfCancellationRequested();
            string destination = Path.Combine(folders[0].Path.LocalPath, "Gizmo86-raw-" + Guid.NewGuid().ToString("N"));
            int completed = 0;
            await Task.Run(() => InstallRawExporter.Export(snapshot, destination, operation.Token, _ => {
                if (++completed % 100 == 0) Dispatcher.UIThread.Post(() => _status.Text = $"Exported {completed:N0}/{snapshot.Items.Count:N0}…");
            }), operation.Token);
            _status.Text = $"Exported {snapshot.Items.Count:N0} original payloads and inventory.json to {destination}";
        }
        catch (OperationCanceledException) { _status.Text = "Export cancelled; unfinished output removed."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { _status.Text = e.Message; }
        finally { _operation = null; SetBusy(false); }
    }
}
