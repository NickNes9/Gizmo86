using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Media.Imaging;
using System.Diagnostics;
using Gizmo86.Desktop.ViewModels;
using Gizmo86.Core.Export;

using Gizmo86.Core.Catalog;
using Gizmo86.Core.Control;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Desktop;

internal static class NativeMethods
{
    internal const int SM_CXSCREEN = 0;
    internal const int SM_CYSCREEN = 1;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern int GetSystemMetrics(int index);
}

public partial class MainWindow : Window
{
    private void FitModel_Click(object? sender, RoutedEventArgs e) => ModelPreviewControl.FitCamera();

    private async void TogglePcJbspPreview_Click(object? sender, RoutedEventArgs e)
        => await _catalog.TogglePcJbspPartitionPreviewAsync();

    private void OpenCreditSource(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string target } ||
            !Uri.TryCreate(target, UriKind.Absolute, out Uri? uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            CreditsLinkStatus.Text = "This source link is not a valid HTTPS address.";
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            CreditsLinkStatus.Text = $"Opened {uri.Host}.";
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        {
            CreditsLinkStatus.Text = $"Could not open the source link: {error.Message}";
        }
    }

    private readonly MainWindowViewModel _model = new();

    // The catalog model is a field rather than a property on MainWindowViewModel, so the Files tab's
    // view model is not given a second job. Its root Grid takes it as a DataContext in code-behind
    // rather than through a binding, which is what leaves the existing browser's markup untouched.
    private readonly CatalogViewModel _catalog = new();

    // Same shape as _catalog: a field with its own model, attached to its own Grid as a
    // DataContext in code-behind, so adding this page gave no new job to MainWindowViewModel.
    private readonly GameSettingsViewModel _gameSettings;

    // Process inspection stays under Memory > Memory Watch, beside the executable header flag
    // under Memory > Game memory.
    private readonly MemoryWatchViewModel _memoryWatch;
    private readonly DeveloperToolsViewModel _developerTools;
    private readonly RandomizerPreviewViewModel _randomizerPreview = new();
    private readonly GizmoControlPipeServer _controlPipe;
    private readonly GameMessageOverlayController _gameMessageOverlay = new();
    private CancellationTokenSource _uiTextureLoadCancellation = new();
    private Bitmap? _uiStoneBitmap;
    private Bitmap? _uiCarvingBitmap;

    // Named on the command line, or null. Loaded from Opened rather than from the constructor,
    // because the catalog reads archives off the disk and the constructor runs before there is a
    // window to show the result on. The parameterless constructor above is not a convenience: it is
    // what the XAML compiler looks for when it builds this window's resource, and without it the
    // build warns AVLN3001.
    private readonly string? _startupPath;
    private string? _inventoryRoot;

    public MainWindow()
        : this(null)
    {
    }

    public MainWindow(string? startupPath)
    {
        _memoryWatch = new MemoryWatchViewModel();
        _gameSettings = GameSettingsViewModel.CreateDefault(_memoryWatch.RecordGizmoAction,
            () => TryGetPlatformHandle()?.Handle ?? IntPtr.Zero);
        _gameMessageOverlay.WatchItemChooserPages(() => _gameSettings.GameInstallExecutablePath);
        _developerTools = new DeveloperToolsViewModel(_gameSettings, _memoryWatch);
        _startupPath = startupPath;
        InitializeComponent();
        AudioWaveform.SeekRequested += fraction =>
            _catalog.Audio.SeekAndPlay(_catalog.Audio.DurationSeconds * Math.Clamp(fraction, 0, 1));
        DataContext = _model;
        _catalog.Browser = _model;
        GameRoot.DataContext = _gameSettings;
        RandomizerRoot.DataContext = _randomizerPreview;
        GameSettingsRoot.DataContext = _gameSettings;
        EngineActionsRoot.DataContext = _gameSettings;
        GameMemoryRoot.DataContext = _gameSettings;
        DeveloperToolsRoot.DataContext = _developerTools;
        _gameSettings.PropertyChanged += async (_, args) =>
        {
            if (args.PropertyName == nameof(GameSettingsViewModel.GameDataDirectory))
                await LoadGameTextureAccentAsync(_gameSettings.GameDataDirectory);
        };
        GlobalLaunchButton.DataContext = _gameSettings;
        _controlPipe = new GizmoControlPipeServer(DispatchControlRequestAsync);
        _controlPipe.Start();
        GameInstallChooseButton.Click += async (_, _) => await ChooseGameInstallAsync();
        GameInstallDetectedButton.Click += (_, _) => _gameSettings.UseDetectedGameInstall();
        GameMessageSendButton.Click += (_, _) => SendGameMessage();
        ExportRandomizerPreviewButton.Click += async (_, _) => await ExportRandomizerPreviewAsync();
        CopyRandomizerSeedButton.Click += async (_, _) => await CopyRandomizerSeedAsync();
        LoadRandomizerManifestButton.Click += async (_, _) => await LoadRandomizerManifestAsync();
        MemoryWatchRoot.DataContext = _memoryWatch;
        MemoryWatchClearLogsButton.Click += async (_, _) => await ClearMemoryWatchLogsAsync();
        MemoryWatchRefreshButton.Click += (_, _) => _memoryWatch.RefreshProcesses();
        MemoryWatchStartButton.Click += async (_, _) => await _memoryWatch.StartAsync();
        MemoryWatchPauseButton.Click += async (_, _) => await _memoryWatch.PauseAsync();
        MemoryWatchStopButton.Click += async (_, _) => await _memoryWatch.StopAsync();
        MemoryWatchCaptureSnapshotButton.Click += async (_, _) => await _memoryWatch.CaptureSnapshotAsync();
        MemoryWatchCompareSnapshotsButton.Click += async (_, _) => await _memoryWatch.CompareSnapshotsAsync();
        MemoryWatchMarkButton.Click += (_, _) => _memoryWatch.MarkSelectedAddress();
        MemoryWatchChooseTableButton.Click += async (_, _) => await ChooseMemoryTableAsync();
        ExportSpeedrunCsvButton.Click += async (_, _) => await ExportSpeedrunCsvAsync();
        ImportSpeedrunCsvButton.Click += async (_, _) => await ImportSpeedrunComparisonCsvAsync();
        ClearSpeedrunComparisonButton.Click += (_, _) => _gameSettings.ClearSpeedrunComparison();
        ExportGameplayEventsCsvButton.Click += async (_, _) => await ExportGameplayEventsCsvAsync();
        ReadLevelEntitiesButton.Click += async (_, _) => await _developerTools.ReadLevelEntitiesAsync();
        StartRouteTraceButton.Click += (_, _) => _developerTools.StartRouteRecording();
        StopRouteTraceButton.Click += (_, _) => _developerTools.StopRouteRecording();
        ExportRouteTraceButton.Click += async (_, _) => await ExportPlayerRouteTraceAsync();
        LoadRouteTraceButton.Click += async (_, _) => await LoadPlayerRouteTraceAsync();
        ResolveResourceCrcsButton.Click += async (_, _) => await _developerTools.ResolveResourceCrcsAsync();
        UnloadRouteTraceButton.Click += (_, _) => _developerTools.UnloadRouteTrace();
        PlayRouteReplayButton.Click += (_, _) => _developerTools.PlayRouteReplay();
        PauseRouteReplayButton.Click += (_, _) => _developerTools.PauseRouteReplay();
        Closed += (_, _) =>
        {
            _gameMessageOverlay.Dispose();
            _uiTextureLoadCancellation.Cancel();
            _uiTextureLoadCancellation.Dispose();
            _uiStoneBitmap?.Dispose();
            _uiStoneBitmap = null;
            _uiCarvingBitmap?.Dispose();
            _uiCarvingBitmap = null;
            _catalog.Dispose();
            _developerTools.Dispose();
            _memoryWatch.Dispose();
            _gameSettings.Dispose();
            _ = _controlPipe.DisposeAsync();
        };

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
        InventoryButton.Click += (_, _) =>
        {
            if (_inventoryRoot is null) { _catalog.Status = "Choose a folder first."; return; }
            new InventoryWindow(_inventoryRoot).Show(this);
        };
        CatalogExportButton.Click += async (_, _) => await ExportCurrentCatalogScopeAsync();
        ExtractCinematicsButton.Click += async (_, _) => await ExtractBinkCinematicsAsync();
        CancelExportButton.Click += (_, _) => _catalog.CancelExport();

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
            await LoadGameTextureAccentAsync(_gameSettings.GameDataDirectory);
            // The real display size, so the page can say which window sizes would hang off
            // the screen. Avalonia already makes the process per-monitor DPI aware, so
            // GetSystemMetrics answers in physical pixels here - which is the whole reason
            // the shim asks the adapter instead, since 1829x1143 is the virtualised answer.
            _gameSettings.SetDisplaySize(
                NativeMethods.GetSystemMetrics(NativeMethods.SM_CXSCREEN),
                NativeMethods.GetSystemMetrics(NativeMethods.SM_CYSCREEN));
            // The shared launch button binds its command before the window is attached to the
            // desktop. Requery after opening so its enabled state is correct without waiting for
            // the user to touch a setting first.
            _gameSettings.RefreshLaunchAvailability();
            // A command-line path wins; otherwise reopen whatever was last browsed. A remembered
            // folder that has since been deleted falls back to the empty pane instead of an error,
            // which is the same thing LastFolderStore.Save refuses to write in the first place.
            string? open = _startupPath ?? LastFolderStore.Load();
            if (open is not null && Directory.Exists(open))
                await LoadCatalogPathAsync(open);

            ScrollViewer? gridScroller = ScrollViewerOf(CatalogGrid);
            if (gridScroller is null)
                return;

            gridScroller.ScrollChanged += async (_, _) => await RequestVisibleThumbnailsAsync(gridScroller);
            await RequestVisibleThumbnailsAsync(gridScroller);
        };

        // Which bands are on screen is read from the containers the grid has built, so the events
        // that matter are the generator's: ContainerPrepared for a band that was not there before,
        // and ContainerIndexChanged for one that was reused for a different band, which is what a
        // virtualizing panel does instead of building a second one.
        CatalogGrid.ContainerPrepared += (_, _) => _ = RequestVisibleThumbnailsAsync(ScrollViewerOf(CatalogGrid));
        CatalogGrid.ContainerIndexChanged += (_, _) => _ = RequestVisibleThumbnailsAsync(ScrollViewerOf(CatalogGrid));

        // The net under those two, and the reason the grid is not left with grey bands.
        //
        // Both generator events fire DURING realization, so a read taken from inside one can miss the
        // container being built - the band is laid out and captioned but not yet in the panel's list,
        // and the range comes back without it. Measured on the installed game 2026-09-30: scrolling
        // the thumbnail grid five notches left the first five bands populated and the next four grey,
        // with no error in the status line, because every trigger had asked for a range computed
        // before those four bands existed.
        //
        // LayoutUpdated fires after the pass that registered them, which is the only ordering that
        // can be relied on, and asking only when the range has actually changed is what keeps it
        // from re-decoding what is already on screen - see the gate in RequestVisibleThumbnailsAsync.
        CatalogGrid.LayoutUpdated += (_, _) => RequestThumbnailsOnceLaidOut();

        // Switching into Thumbnails is the one route into the grid that is not a scroll and not a
        // selection, and the request below needs a laid-out grid to work out which rows are on
        // screen. So the mode change asks, the grid asks again the moment its bounds change, and the
        // two hooks rather than one are what makes the first screenful arrive without the user
        // scrolling: an earlier version hooked only ScrollChanged, and the grid came up blank until
        // the wheel was turned.
        _catalog.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName is nameof(CatalogViewModel.ThumbnailCardWidth) or
                nameof(CatalogViewModel.ThumbnailCardHeight) or
                nameof(CatalogViewModel.ThumbnailContentWidth) or
                nameof(CatalogViewModel.ThumbnailImageHeight))
            {
                Resources["ThumbnailCardWidth"] = _catalog.ThumbnailCardWidth;
                Resources["ThumbnailCardHeight"] = _catalog.ThumbnailCardHeight;
                Resources["ThumbnailContentWidth"] = _catalog.ThumbnailContentWidth;
                Resources["ThumbnailImageHeight"] = _catalog.ThumbnailImageHeight;
            }
            if (change.PropertyName == nameof(CatalogViewModel.IsThumbnailsMode) && _catalog.IsThumbnailsMode)
            {
                // Switching modes rebinds nothing - the bands are cut from the same entries and land
                // on the same range - but MaxEdge changes with the mode, and its setter empties the
                // thumbnail cache. Without the null, a range recorded at the other bound would be
                // suppressed and those rows would never be re-decoded at this one.
                _lastThumbnailRequest = null;
                RequestThumbnailsOnceLaidOut();
            }
            else if (change.PropertyName == nameof(CatalogViewModel.ThumbnailCardWidth) && _catalog.IsThumbnailsMode)
            {
                _lastThumbnailRequest = null;
                RequestThumbnailsOnceLaidOut();
            }
        };
        CatalogGrid.SizeChanged += (_, _) =>
        {
            if (_catalog.IsThumbnailsMode)
                RequestThumbnailsOnceLaidOut();
        };
    }

    private async Task LoadGameTextureAccentAsync(string? dataDirectory)
    {
        _uiTextureLoadCancellation.Cancel();
        _uiTextureLoadCancellation.Dispose();
        _uiTextureLoadCancellation = new CancellationTokenSource();
        CancellationToken token = _uiTextureLoadCancellation.Token;
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            ClearGameTextureAccents();
            return;
        }

        string archivePath = Path.Combine(dataDirectory, "textures.arc");
        if (!File.Exists(archivePath))
        {
            ClearGameTextureAccents();
            return;
        }

        (byte[]? Stone, byte[]? Carving) textures;
        try
        {
            textures = await Task.Run(() => ReadUiTextures(archivePath, token), token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            textures = (null, null);
        }

        if (token.IsCancellationRequested || !IsVisible) return;
        ClearGameTextureAccents();
        _uiStoneBitmap = CreateBitmap(textures.Stone);
        _uiCarvingBitmap = CreateBitmap(textures.Carving);
        GameStoneTexture.Source = _uiStoneBitmap;
        GameCarvingTexture.Source = _uiCarvingBitmap;
    }

    private void ClearGameTextureAccents()
    {
        GameStoneTexture.Source = null;
        GameCarvingTexture.Source = null;
        _uiStoneBitmap?.Dispose();
        _uiStoneBitmap = null;
        _uiCarvingBitmap?.Dispose();
        _uiCarvingBitmap = null;
    }

    private static Bitmap? CreateBitmap(byte[]? png)
    {
        if (png is null) return null;
        using var imageStream = new MemoryStream(png, writable: false);
        return new Bitmap(imageStream);
    }

    private static (byte[]? Stone, byte[]? Carving) ReadUiTextures(string archivePath, CancellationToken cancellationToken)
    {
        // These are environmental stone textures, rather than the parchment book-page graphics.
        // Fallbacks keep the interface useful across archive revisions without bundling extracted art.
        string[] stoneChoices = ["kg_gstone", "kg_relief_stone01"];
        string[] carvingChoices = ["kg_relief_stone01", "suntemple_alter_carving_kg"];
        using var source = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(source);
        ArcArchive archive = reader.Read("textures.arc");
        byte[]? DecodeFirst(IReadOnlyList<string> choices)
        {
            foreach (string choice in choices)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ArcEntry? entry = archive.Entries.FirstOrDefault(candidate =>
                    string.Equals(candidate.Name, choice, StringComparison.OrdinalIgnoreCase));
                if (entry is null) continue;
                using Stream payload = reader.OpenEntry(entry);
                using var bytes = new MemoryStream();
                payload.CopyTo(bytes);
                TxflTexture texture = TxflCodec.Decode(bytes.ToArray());
                return PngWriter.Encode(texture.Header.Width, texture.Header.Height, texture.Rgba32);
            }
            return null;
        }

        return (DecodeFirst(stoneChoices), DecodeFirst(carvingChoices));
    }

    // Asked immediately and again on the grid's next size change, whichever of the two lands on a
    // laid-out grid. The second is the one that matters: the mode change is raised from the toggle's
    // click, before the layout pass that gives the grid a viewport, so a single immediate request can
    // read an empty rect and ask for nothing.
    private void RequestThumbnailsOnceLaidOut()
    {
        _ = RequestVisibleThumbnailsAsync(ScrollViewerOf(CatalogGrid));
        Dispatcher.UIThread.Post(() => _ = RequestVisibleThumbnailsAsync(ScrollViewerOf(CatalogGrid)));
    }

    // The ScrollViewer an ItemsControl puts its template around. Found by descending the visual tree
    // rather than by an indexer, because there is no public accessor for it.
    private static ScrollViewer? ScrollViewerOf(Control control) =>
        control.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

    private async Task OnTreeSelectionChangedAsync()
    {
        if (ArchiveTree.SelectedItem is not DirectoryNode node)
        {
            _model.SetSelectedNode(null);
            _catalog.RefreshSearchForCurrentScope();
            return;
        }

        _model.SetSelectedNode(node);

        if (node.IsFolder)
        {
            await _model.OnNodeSelectedAsync(node);
            _catalog.Status = $"{node.FullPath} — select an archive or file to inspect it.";
            _catalog.RefreshSearchForCurrentScope();
            return;
        }

        if (node.Name.EndsWith(".arc", StringComparison.OrdinalIgnoreCase))
            await _catalog.SelectArchivePathAsync(node.FullPath);
        else
            await _catalog.SelectLooseFileAsync(node.FullPath);
        _lastThumbnailRequest = null;
        await RequestVisibleThumbnailsAsync(ScrollViewerOf(CatalogGrid));
        _catalog.RefreshSearchForCurrentScope();
    }

    private void OnResetFovClick(object? sender, RoutedEventArgs e) => _gameSettings.FovScale = 1.0f;

    private async Task ChooseMemoryTableAsync()
    {
        if (StorageProvider is not { } storage)
            return;
        try
        {
            IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = false,
                Title = "Choose a Cheat Engine table (XML only; scripts are not run)",
                FileTypeFilter =
                [
                    new FilePickerFileType("Cheat Engine table") { Patterns = ["*.CT", "*.ct"] },
                    new FilePickerFileType("XML") { Patterns = ["*.xml"] }
                ]
            });
            if (files.Count > 0)
                _memoryWatch.LoadTable(files[0].Path.LocalPath);
        }
        catch (Exception error)
        {
            _memoryWatch.SetStatusMessage($"Could not open the table picker: {error.Message}");
        }
    }

    private async Task ClearMemoryWatchLogsAsync()
    {
        if (!_memoryWatch.CanClearSavedLogs)
            return;

        var message = new StackPanel { Margin = new Thickness(18), Spacing = 14 };
        message.Children.Add(new TextBlock
        {
            Text = "This permanently deletes saved memory snapshots and scan event logs from Gizmo's portable and AppData log folders. Saved labels and game settings are kept.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        });

        var actions = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Spacing = 8
        };
        var cancel = new Button { Content = "Keep logs", MinWidth = 96 };
        var clear = new Button { Content = "Clear logs", MinWidth = 96 };
        actions.Children.Add(cancel);
        actions.Children.Add(clear);
        message.Children.Add(actions);

        var dialog = new Window
        {
            Title = "Clear Memory Watch logs?",
            Width = 460,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = message
        };
        cancel.Click += (_, _) => dialog.Close(false);
        clear.Click += (_, _) => dialog.Close(true);

        if (await dialog.ShowDialog<bool>(this))
            await _memoryWatch.ClearSavedLogsAsync();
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
            folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false, Title = "Choose a folder to browse" });
        }
        catch (Exception error)
        {
            _catalog.Status = error.Message;
            return;
        }

        if (folders.Count == 0)
            return;

        await LoadCatalogPathAsync(folders[0].Path.LocalPath);
    }

    private Task<GizmoControlResponse> DispatchControlRequestAsync(GizmoControlRequest request)
    {
        var completion = new TaskCompletionSource<GizmoControlResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                GizmoControlResponse response = request.Command.Trim().ToLowerInvariant() switch
                {
                    "message" => _gameMessageOverlay.Show(request.MessageText, request.DurationSeconds,
                        _gameSettings.GameInstallExecutablePath),
                    "clear-message" => _gameMessageOverlay.Clear(),
                    "inventory" => await _gameSettings.HandleLiveInventoryControlRequestAsync(request),
                    "health" => await _gameSettings.HandleLiveHealthControlRequestAsync(request),
                    "telemetry" => await _gameSettings.HandleRuntimeTelemetryControlRequestAsync(),
                    "entities" => await _gameSettings.HandleLevelEntitiesControlRequestAsync(),
                    _ => _gameSettings.HandleControlRequest(request)
                };
                completion.TrySetResult(response);
            }
            catch (Exception error) { completion.TrySetResult(new(false, error.Message)); }
        });
        return completion.Task;
    }
    private void SendGameMessage()
    {
        GizmoControlResponse response = _gameMessageOverlay.Show(GameMessageInput.Text, null,
            _gameSettings.GameInstallExecutablePath);
        GameMessageStatus.Text = response.Message;
        if (response.Success)
            GameMessageInput.Text = string.Empty;
    }

    private async Task ChooseGameInstallAsync()
    {
        if (StorageProvider is not { } storage)
            return;

        try
        {
            IReadOnlyList<IStorageFolder> folders = await storage.OpenFolderPickerAsync(
                new FolderPickerOpenOptions { AllowMultiple = false, Title = "Choose the Pitfall install folder" });
            if (folders.Count > 0)
                _gameSettings.SelectGameInstallFolder(folders[0].Path.LocalPath);
        }
        catch (Exception error)
        {
            _gameSettings.SetGameInstallStatus($"Could not open the folder picker: {error.Message}");
        }
    }

    private async Task ExportSpeedrunCsvAsync()
    {
        if (StorageProvider is not { } storage)
        {
            _gameSettings.SetSpeedrunExportStatus("This window cannot open a file save dialog.");
            return;
        }

        try
        {
            IStorageFile? file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export speedrun times",
                SuggestedFileName = $"Gizmo86-speedrun-{DateTime.Now:yyyyMMdd-HHmmss}.csv",
                DefaultExtension = "csv",
                ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType("CSV file") { Patterns = ["*.csv"] }]
            });
            if (file is null) return;

            string csv = _gameSettings.CreateSpeedrunCsv();
            var encoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            await using Stream output = await file.OpenWriteAsync();
            await output.WriteAsync(encoding.GetPreamble());
            await output.WriteAsync(encoding.GetBytes(csv));
            _gameSettings.SetSpeedrunExportStatus($"Speedrun history exported to {file.Name}.");
        }
        catch (Exception error)
        {
            _gameSettings.SetSpeedrunExportStatus($"Speedrun CSV export failed: {error.Message}");
        }
    }

    private async Task ImportSpeedrunComparisonCsvAsync()
    {
        if (StorageProvider is not { } storage)
        {
            _gameSettings.SetSpeedrunComparisonStatus("This window cannot open a file picker.");
            return;
        }

        try
        {
            IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = false,
                Title = "Import a runner's speedrun CSV",
                FileTypeFilter = [new FilePickerFileType("CSV files") { Patterns = ["*.csv"] }]
            });
            if (files.Count == 0) return;

            await using Stream input = await files[0].OpenReadAsync();
            if (input.CanSeek && input.Length > 8 * 1024 * 1024)
                throw new InvalidDataException("Speedrun CSV files must be 8 MB or smaller.");
            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer);
            if (buffer.Length > 8 * 1024 * 1024)
                throw new InvalidDataException("Speedrun CSV files must be 8 MB or smaller.");
            _gameSettings.LoadSpeedrunComparisonCsv(System.Text.Encoding.UTF8.GetString(buffer.ToArray()), files[0].Name);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                      ArgumentException or System.Security.SecurityException)
        {
            _gameSettings.SetSpeedrunComparisonStatus($"Could not import speedrun CSV: {error.Message}");
        }
    }

    private async Task ExportGameplayEventsCsvAsync()
    {
        if (StorageProvider is not { } storage)
        {
            _gameSettings.SetGameplayEventExportStatus("This window cannot open a file save dialog.");
            return;
        }

        try
        {
            IStorageFile? file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export observed gameplay events",
                SuggestedFileName = $"Gizmo86-gameplay-events-{DateTime.Now:yyyyMMdd-HHmmss}.csv",
                DefaultExtension = "csv",
                ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType("CSV file") { Patterns = ["*.csv"] }]
            });
            if (file is null) return;

            string csv = _gameSettings.CreateGameplayEventCsv();
            var encoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            await using Stream output = await file.OpenWriteAsync();
            await output.WriteAsync(encoding.GetPreamble());
            await output.WriteAsync(encoding.GetBytes(csv));
            _gameSettings.SetGameplayEventExportStatus($"Observed event history exported to {file.Name}.");
        }
        catch (Exception error)
        {
            _gameSettings.SetGameplayEventExportStatus($"Gameplay event CSV export failed: {error.Message}");
        }
    }

    private async Task ExportPlayerRouteTraceAsync()
    {
        if (StorageProvider is not { } storage)
        {
            _developerTools.SetRouteTraceExportStatus("This window cannot open a file save dialog.");
            return;
        }

        var document = _developerTools.CreateRouteTraceDocument();
        if (document is null) return;

        try
        {
            IStorageFile? file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export recorded player route",
                SuggestedFileName = $"Gizmo86-route-trace-{DateTime.Now:yyyyMMdd-HHmmss}.json",
                DefaultExtension = "json",
                ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType("JSON file") { Patterns = ["*.json"] }]
            });
            if (file is null) return;

            byte[] json = Gizmo86.Core.Gameplay.PlayerRouteTraceJsonCodec.Serialize(document);
            await using Stream output = await file.OpenWriteAsync();
            await output.WriteAsync(json);
            _developerTools.MarkRouteTraceExported(file.Name);
        }
        catch (Exception error)
        {
            _developerTools.SetRouteTraceExportStatus($"Route JSON export failed: {error.Message}");
        }
    }

    private async Task LoadPlayerRouteTraceAsync()
    {
        if (StorageProvider is not { } storage)
        {
            _developerTools.SetRouteTraceLoadStatus("This window cannot open a file picker.");
            return;
        }

        try
        {
            IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                AllowMultiple = false,
                Title = "Load a saved Gizmo86 player route",
                FileTypeFilter = [new FilePickerFileType("Gizmo86 route JSON") { Patterns = ["*.json"] }]
            });
            if (files.Count == 0) return;

            await using Stream input = await files[0].OpenReadAsync();
            if (input.CanSeek && input.Length > Gizmo86.Core.Gameplay.PlayerRouteTraceJsonCodec.MaximumDocumentBytes)
                throw new InvalidDataException("Route JSON files must be 64 MB or smaller.");

            using var buffer = new MemoryStream();
            byte[] chunk = new byte[64 * 1024];
            while (true)
            {
                int read = await input.ReadAsync(chunk);
                if (read == 0) break;
                if (buffer.Length + read > Gizmo86.Core.Gameplay.PlayerRouteTraceJsonCodec.MaximumDocumentBytes)
                    throw new InvalidDataException("Route JSON files must be 64 MB or smaller.");
                await buffer.WriteAsync(chunk.AsMemory(0, read));
            }

            _developerTools.LoadRouteTrace(buffer.ToArray(), files[0].Name);
        }
        catch (Exception error)
        {
            _developerTools.SetRouteTraceLoadStatus($"Route JSON load failed: {error.Message}");
        }
    }

    private async Task ExportRandomizerPreviewAsync()
    {
        if (StorageProvider is not { } storage || !_randomizerPreview.HasLevels) return;
        try
        {
            IStorageFile? file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save randomizer preview manifest",
                SuggestedFileName = _randomizerPreview.ManifestFileName,
                DefaultExtension = "json",
                ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType("JSON file") { Patterns = ["*.json"] }]
            });
            if (file is null) return;

            byte[] json = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
                .GetBytes(_randomizerPreview.ManifestJson + Environment.NewLine);
            await using Stream output = await file.OpenWriteAsync();
            await output.WriteAsync(json);
            _randomizerPreview.SetStatus($"Preview manifest saved to {file.Name}. It contains no game modifications.");
        }
        catch (Exception error)
        {
            _randomizerPreview.SetStatus($"Manifest export failed: {error.Message}");
        }
    }

    private async Task CopyRandomizerSeedAsync()
    {
        string seed = _randomizerPreview.SeedInput.Trim();
        if (seed.Length == 0)
        {
            _randomizerPreview.SetStatus("Enter or generate a seed before copying it.");
            return;
        }

        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null)
            {
                _randomizerPreview.SetStatus("The system clipboard is unavailable.");
                return;
            }

            await clipboard.SetTextAsync(seed);
            _randomizerPreview.SetStatus($"Seed {seed} copied. Enter it again later to reproduce this preview.");
        }
        catch (Exception error)
        {
            _randomizerPreview.SetStatus($"Could not copy the seed: {error.Message}");
        }
    }

    private async Task LoadRandomizerManifestAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null)
        {
            _randomizerPreview.SetStatus("The file picker is unavailable.");
            return;
        }

        try
        {
            IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Load a Gizmo86 randomizer preview manifest",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Gizmo86 randomizer manifest") { Patterns = ["*.json"] }]
            });
            if (files.Count == 0) return;

            await using Stream input = await files[0].OpenReadAsync();
            if (input.CanSeek && input.Length > 2 * 1024 * 1024)
                throw new InvalidDataException("Randomizer manifests must be 2 MB or smaller.");

            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer);
            if (buffer.Length > 2 * 1024 * 1024)
                throw new InvalidDataException("Randomizer manifests must be 2 MB or smaller.");

            await _randomizerPreview.ImportManifestAsync(buffer.ToArray());
        }
        catch (Exception error)
        {
            _randomizerPreview.SetStatus($"Could not load randomizer manifest: {error.Message}");
        }
    }

    // What the picker and the command line share: resolve the folder, load the catalog from it, and
    // ask for the thumbnails the grid has on screen. The catch is the picker's own - a folder named
    // on a command line can be just as wrong as one chosen wrongly, and either way the message goes
    // to the status line rather than escaping an async void handler into the unhandled-exception
    // path, which would kill the app.
    private async Task LoadCatalogPathAsync(string path)
    {
        try
        {
            await _model.LoadFolderAsync(path);
            await _catalog.LoadDataDirectoryAsync(path);
            _inventoryRoot = Path.GetFullPath(path);
        }
        catch (Exception error) when (error is ArgumentException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            _catalog.Status = error.Message;
        }

        _lastThumbnailRequest = null;
        await RequestVisibleThumbnailsAsync(ScrollViewerOf(CatalogGrid));
    }

    private async Task ExportCatalogAsync(string scope)
    {
        if (StorageProvider is not { } storage || _catalog.IsExporting) return;
        try
        {
            var dialog = new ExportAsWindow(scope switch
            {
                "selected" => "Exporting the selected entry or entries.",
                "archive" => "Exporting the selected archive.",
                _ => "Exporting the whole catalog."
            });
            var options = await dialog.ShowDialog<ExportOptions?>(this);
            if (options is null) return;
            var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
            { AllowMultiple = false, Title = "Choose the export folder" });
            if (folders.Count == 0) return;
            string output = folders[0].Path.LocalPath;
            await _catalog.ExportAsync(output, options, scope);
        }
        catch (Exception error) { _catalog.Status = $"Export failed: {error.Message}"; }
    }

    private Task ExportCurrentCatalogScopeAsync()
    {
        string scope = _catalog.CanExportSelected ? "selected"
            : _catalog.CanExportArchive ? "archive"
            : "all";
        return ExportCatalogAsync(scope);
    }

    private async Task ExtractBinkCinematicsAsync()
    {
        if (StorageProvider is not { } storage || _catalog.IsExporting) return;
        try
        {
            var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
            { AllowMultiple = false, Title = "Choose where to create the cinematic video export" });
            if (folders.Count == 0) return;
            string output = Path.Combine(folders[0].Path.LocalPath,
                $"Pitfall-cinematics-lossless-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}");
            await _catalog.ExportSmoVideosAsync(output);
        }
        catch (Exception error) { _catalog.Status = $"Video export failed: {error.Message}"; }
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

    // Asks for the thumbnails of the entries in the bands on screen, and only those. Also hands the
    // grid the width it measured, because how many cards fit across it is what decides how the
    // entries are cut into bands - a resize that changed the column count without recutting would
    // leave the last band of each screenful either clipped or short.
    private async Task RequestVisibleThumbnailsAsync(ScrollViewer? viewer)
    {
        if (viewer is null || _catalog.Entries.Count == 0 || !_catalog.ShowsThumbnails)
            return;

        // The card's declared width, read from the markup rather than written here: how many fit
        // across the viewport is the viewport's width over the width the layout gives a card.
        // Nothing declared leaves the model where it was - one card per band - rather than dividing
        // by a default that might be the wrong number.
        if (ThumbnailBandLayout.DeclaredWidth(this) is { } cardWidth)
        {
            _catalog.CardsPerRow = Math.Max(1, (int)Math.Floor(viewer.Viewport.Width / cardWidth));
            SnapThumbnailPaneToCards(viewer, cardWidth);
        }

        (int First, int Count) range = VisibleBandRange(viewer);
        if (range.Count <= 0)
            return;

        // Ask only when the range has moved. This is what makes the LayoutUpdated net above safe to
        // run on every layout pass: an unchanged range is work already done and cached, and a
        // changed one is exactly the bands a scroll has just brought on screen. The cache inside the
        // model would absorb the repeats too, but the range read and the cache lookup would not, and
        // LayoutUpdated is hot enough that skipping them is worth the remembered value.
        if (_lastThumbnailRequest == range)
            return;

        // Sequential inside the model, so a fast scroll queues a bounded run rather than one decode
        // per row it flashed past.
        await _catalog.EnsureThumbnailsAsync(_catalog.Entries.Skip(range.First).Take(range.Count));

        // Remembered only once the ask has come back, and that ordering is load-bearing rather than
        // tidiness. Marking the range before the await meant a request that faulted counted as done,
        // so the next layout pass skipped it and those bands stayed grey for the rest of the session
        // with nothing in the status line. A range that was actually delivered is the only one worth
        // suppressing.
        _lastThumbnailRequest = range;
    }

    // Keep the resizable thumbnail pane tight to the number of cards that fit. The splitter still
    // controls how many columns are shown: dragging it across the next card-width threshold grows
    // or shrinks the pane by one card instead of leaving a wide empty strip beside the last tile.
    private void SnapThumbnailPaneToCards(ScrollViewer viewer, double cardWidth)
    {
        if (!_catalog.IsThumbnailsMode || CatalogPanes.ColumnDefinitions.Count < 3 ||
            !double.IsFinite(cardWidth) || cardWidth <= 0)
            return;

        ColumnDefinition column = CatalogPanes.ColumnDefinitions[2];
        double paneChrome = Math.Max(0, CatalogGrid.Bounds.Width - viewer.Viewport.Width);
        double desiredWidth = (_catalog.CardsPerRow * cardWidth) + paneChrome;
        if (!double.IsFinite(desiredWidth) || desiredWidth <= 0 ||
            Math.Abs(column.ActualWidth - desiredWidth) < 1)
            return;

        column.Width = new GridLength(desiredWidth, GridUnitType.Pixel);
    }

    // The last band range asked for, and the reason the LayoutUpdated net is not a busy loop.
    // Nulled at the three places that change the rows or the work behind the range. Archive
    // selection and loading a data directory replace the rows outright, so the same band numbers
    // then name different entries. Entering Thumbnails mode rebinds nothing - the bands are cut from
    // the same entries - but MaxEdge changes, and its setter empties the thumbnail cache, so an
    // unchanged range here would be suppressed on the strength of a cache that has just been
    // cleared. A change in column count needs no null of its own: it moves the range, and a moved
    // range differs.
    private (int First, int Count)? _lastThumbnailRequest;

    // The bands this grid has built, and so the entries on screen. Read from the containers rather
    // than worked out from a height: ItemsControl.GetRealizedContainers and IndexFromContainer are
    // the panel's own account of what it has realised, and a band it has built is asked for whatever
    // height the layout gave it - which is what makes the declared height a fallback rather than a
    // second number that has to agree with anything. It is here rather than in CatalogViewModel
    // because both of those are Avalonia calls, and the model is free of Avalonia types so that all
    // of the above can be tested with no application running; which of the two ranges this is is
    // ThumbnailBandLayout.VisibleRange, and
    // TheBandsThePanelHasBuiltAreTheAnswerAndTheOffsetOnlySpeaksWhenThereAreNone is where that is
    // tested.
    private (int First, int Count) VisibleBandRange(ScrollViewer viewer)
    {
        int? first = null;
        int? last = null;

        foreach (Control container in CatalogGrid.GetRealizedContainers())
        {
            int index = CatalogGrid.IndexFromContainer(container);
            first = first is { } lowest ? Math.Min(lowest, index) : index;
            last = last is { } highest ? Math.Max(highest, index) : index;
        }

        return ThumbnailBandLayout.VisibleRange(
            first,
            last,
            _catalog.CardsPerRow,
            _catalog.Entries.Count,
            viewer.Offset.Y,
            viewer.Viewport.Height,
            ThumbnailBandLayout.DeclaredHeight(this));
    }

    protected override void OnClosed(EventArgs e)
    {
        // Cancels the preview, listing and thumbnail work. The model holds no open file handle - the
        // entry tables are cached and the handles are not - so this is the whole of what it owns.
        _catalog.Dispose();
        base.OnClosed(e);
    }
}
