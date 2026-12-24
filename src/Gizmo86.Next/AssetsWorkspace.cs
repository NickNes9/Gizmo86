using Gizmo86.Core.Audio;
using Gizmo86.Core.Fonts;
using Gizmo86.Core.Media;
using Gizmo86.Desktop.Audio;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Export;
using Gizmo86.Core.Images;
using Gizmo86.Core.Models;
using Gizmo86.Core.Mods;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Scripts;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;
using Gizmo86.Next;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

sealed partial class Workspace
{
    int preferredAssetThumbnailColumns = 4;
    int preferredAssetBrowserWidth;

    sealed record AssetArchive(string Name, string Path, bool IsStandaloneImage = false, string? DisplayName = null)
    {
        public override string ToString() => DisplayName ?? Name;
    }

    sealed record LooseFilesCategory(string Root)
    {
        public override string ToString() => "Loose files & folders";
    }

    sealed record LooseMovieFolder(string Path);

    sealed record AssetPreviewResult(byte[]? Bytes, string Text, byte[]? Media, ModelSurface? Surface = null,
        bool IsTexture = false, bool AudioOnly = false);

    internal static Bitmap BitmapFromRgba(byte[] pixels, int width, int height)
    {
        if (pixels.Length != checked(width * height * 4)) throw new ArgumentException("RGBA data size does not match the preview dimensions.", nameof(pixels));
        for (int index = 0; index < pixels.Length; index += 4)
            (pixels[index], pixels[index + 2]) = (pixels[index + 2], pixels[index]);

        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        try
        {
            BitmapData locked = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int rowBytes = checked(width * 4);
                for (int row = 0; row < height; row++)
                    Marshal.Copy(pixels, row * rowBytes, IntPtr.Add(locked.Scan0, row * locked.Stride), rowBytes);
            }
            finally
            {
                bitmap.UnlockBits(locked);
            }
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    void ClearAssetPageContent()
    {
        foreach (Control child in pageHost.Controls.Cast<Control>().ToArray()) child.Dispose();
        pageHost.Controls.Clear();
    }

    void OpenAssets()
    {
        if (install is { IsPlausible: false } source)
        {
            OpenSourceAssets(source.Root);
            return;
        }
        string? data = install?.IsPlausible == true ? Path.Combine(install.GameDirectory, "data") : null;
        string? looseMoviesPath = data is null ? null : Path.Combine(data, "smo");
        var scriptResourceKeys = new Lazy<ScriptResourceKeyIndex?>(() =>
            data is not null && Directory.Exists(data) ? ScriptResourceKeyIndex.ReadFromDirectory(data) : null);
        pageHost.AutoScroll = false;
        IReadOnlyList<ArcEntry> entries = [];
        IReadOnlyList<ArcEntry> filteredEntries = [];
        ArcEntry? currentEntry = null;
        bool looseBrowsing = false;
        string? looseRoot = null;
        bool browsingMovies = false;
        SourceFile? looseSelection = null;
        CancellationTokenSource? looseTreeScope = null;
        var looseReadSlots = new SemaphoreSlim(2);
        int requestedBrowserWidth = preferredAssetBrowserWidth > 0 ? preferredAssetBrowserWidth : 0;
        int viewportWidth = Math.Max(Dips(300), pageHost.ClientSize.Width);
        int minimumPreviewWidth = Dips(260);
        int maximumBrowserWidth = Math.Max(Dips(150), viewportWidth - minimumPreviewWidth);
        int initialBrowserWidth = Math.Min(requestedBrowserWidth > 0 ? requestedBrowserWidth :
            Math.Max(Dips(340), viewportWidth / 3), maximumBrowserWidth);
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
        body.ColumnStyles.Add(new(SizeType.Absolute, initialBrowserWidth));
        body.ColumnStyles.Add(new(SizeType.Percent, 100));
        body.RowStyles.Add(new(SizeType.AutoSize));
        body.RowStyles.Add(new(SizeType.AutoSize));
        body.RowStyles.Add(new(SizeType.Percent, 100));
        var archive = new V3ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Asset source: archive or loose files" };
        var rows = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true,
            BackColor = PanelColor, ForeColor = Ink, BorderStyle = BorderStyle.None, DisplayMember = nameof(ArcEntry.Name) };
        var filter = new V3TextBox { Dock = DockStyle.Fill, PlaceholderText = "Filter assets", AccessibleName = "Filter assets" };
        var thumbnails = new AssetThumbnailGrid(LoadAssetThumbnail) { Dock = DockStyle.Fill, Visible = false };
        var assetDisplay = new V3ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Asset browser layout",
            AccessibleDescription = "Choose list or thumbnail view for an archive. Loose files always use the folder tree." };
        assetDisplay.Items.AddRange(["List view", "Small thumbnails", "Medium thumbnails", "Large thumbnails"]);
        assetDisplay.SelectedIndex = 2;
        thumbnails.SetThumbnailSize(84);
        var lodPicker = new V3ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Model detail level", DisplayMember = nameof(ArcEntry.Name), Visible = false };
        var lodPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            AutoSize = true, Visible = false, Margin = Padding.Empty };
        var lodLabel = new Label { Text = "Model LOD", AutoSize = true, ForeColor = Muted,
            Font = V3UiTheme.CreateFont(10), Margin = new Padding(0, 4, 0, 2) };
        lodPanel.RowStyles.Add(new(SizeType.AutoSize));
        lodPanel.RowStyles.Add(new(SizeType.AutoSize));
        lodPanel.Controls.Add(lodLabel, 0, 0);
        lodPanel.Controls.Add(lodPicker, 0, 1);
        var lodFamilies = new Dictionary<ArcEntry, ArcEntry[]>();
        var browser = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        browser.RowStyles.Add(new(SizeType.AutoSize));
        browser.RowStyles.Add(new(SizeType.AutoSize));
        browser.RowStyles.Add(new(SizeType.AutoSize));
        browser.RowStyles.Add(new(SizeType.Percent, 100));
        browser.Controls.Add(filter, 0, 0);
        browser.Controls.Add(assetDisplay, 0, 1);
        browser.Controls.Add(lodPanel, 0, 2);
        browser.Controls.Add(rows, 0, 3);
        browser.Controls.Add(thumbnails, 0, 3);
        var looseTree = new TreeView { Dock = DockStyle.Fill, BackColor = PanelColor, ForeColor = Ink,
            HideSelection = false, ShowNodeToolTips = true, Visible = false,
            AccessibleName = "Loose game files and folders" };
        browser.Controls.Add(looseTree, 0, 3);
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true,
            Padding = new Padding(Dips(8), Dips(5), Dips(8), Dips(5)), Margin = Padding.Empty };
        var exportModFile = ButtonFor("Export OBJ", () => { }, 125);
        var addModSource = ButtonFor("Add to mod…", () => { }, 140);
        exportModFile.Visible = addModSource.Visible = false;
        var mode = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(115), AccessibleName = "Asset view" };
        mode.Items.AddRange(["Preview", "Metadata", "Hex", "Text"]);
        mode.SelectedIndex = 0;
        mode.Visible = false;
        var assetViewToolTips = V3UiTheme.CreateToolTip();
        var assetViewButtons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            AccessibleName = "Asset preview mode"
        };
        string[] assetViewNames = ["Preview", "Metadata", "Hex", "Text"];
        var assetViewButtonsByMode = new List<Button>(assetViewNames.Length);
        for (int viewIndex = 0; viewIndex < assetViewNames.Length; viewIndex++)
        {
            int selectedView = viewIndex;
            var button = ButtonFor(assetViewNames[viewIndex], () => mode.SelectedIndex = selectedView, Dips(78));
            button.Height = Dips(34);
            button.Margin = new Padding(Dips(3), Dips(2), Dips(3), Dips(2));
            button.Font = V3UiTheme.CreateFont(9f);
            button.Width = Math.Max(Dips(72), TextRenderer.MeasureText(button.Text, button.Font).Width + Dips(24));
            button.AccessibleName = assetViewNames[viewIndex];
            button.AccessibleDescription = $"Show the selected asset as {assetViewNames[viewIndex]}.";
            button.AccessibleRole = AccessibleRole.RadioButton;
            assetViewToolTips.SetToolTip(button, assetViewNames[viewIndex]);
            assetViewButtonsByMode.Add(button);
            assetViewButtons.Controls.Add(button);
        }
        void UpdateAssetViewButtons()
        {
            for (int index = 0; index < assetViewButtonsByMode.Count; index++)
            {
                bool selected = index == mode.SelectedIndex;
                Button button = assetViewButtonsByMode[index];
                button.ForeColor = selected ? Accent : Ink;
                button.BackColor = selected ? V3UiTheme.Raised : PanelColor;
                button.FlatAppearance.BorderSize = selected ? 1 : 0;
                button.FlatAppearance.BorderColor = selected ? Accent : PanelColor;
                button.AccessibleDescription = selected
                    ? $"Show the selected asset as {assetViewNames[index]}. Selected."
                    : $"Show the selected asset as {assetViewNames[index]}.";
            }
        }
        UpdateAssetViewButtons();
        int modelStyleIndex = 0;
        var modelStyleButtons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = Padding.Empty,
            Padding = Padding.Empty, Visible = false, AccessibleName = "Model preview mode" };
        var modelStyleTips = V3UiTheme.CreateToolTip();
        var modelStyleButtonsByMode = new List<Button>(4);
        Action? applyModelOptionsAction = null;
        string[] modelStyleGlyphs = ["▦", "◕", "◇", "▦+"];
        string[] modelStyleNames = ["Textured", "Shaded", "Wireframe", "Textured + wireframe"];
        for (int styleIndex = 0; styleIndex < modelStyleNames.Length; styleIndex++)
        {
            int selectedStyle = styleIndex;
            var button = ButtonFor(modelStyleGlyphs[styleIndex], () =>
            {
                modelStyleIndex = selectedStyle;
                UpdateModelStyleButtons();
                applyModelOptionsAction?.Invoke();
            }, Dips(36));
            button.Height = Dips(34);
            button.Margin = new Padding(Dips(3), Dips(2), Dips(3), Dips(2));
            button.Font = new Font("Segoe UI Symbol", 12f, FontStyle.Regular);
            button.AccessibleName = modelStyleNames[styleIndex];
            button.AccessibleDescription = $"Show model preview as {modelStyleNames[styleIndex]}.";
            button.AccessibleRole = AccessibleRole.RadioButton;
            modelStyleTips.SetToolTip(button, modelStyleNames[styleIndex]);
            modelStyleButtonsByMode.Add(button);
            modelStyleButtons.Controls.Add(button);
        }
        UpdateModelStyleButtons();
        var textureScale = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(75),
            AccessibleName = "Texture preview scale", Visible = false };
        textureScale.Items.AddRange(["Fit", "1:1"]);
        textureScale.SelectedIndex = 0;
        var textureInterpolation = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(104),
            AccessibleName = "Texture interpolation",
            AccessibleDescription = "Nearest keeps pixel edges sharp; Linear smooths scaled previews.", Visible = false };
        textureInterpolation.Items.AddRange(["Linear", "Nearest"]);
        textureInterpolation.SelectedIndex = 1;
        Color previewBackground = V3UiTheme.Input;
        var previewStage = new Panel { Dock = DockStyle.Fill, BackColor = previewBackground };
        var image = new AssetImagePreview { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = previewBackground,
            AccessibleName = "Asset preview" };
        var modelViewport = new ModelViewport { Dock = DockStyle.Fill, Visible = false };
        var details = new V3TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
            BackColor = previewBackground, ForeColor = Ink, BorderStyle = BorderStyle.None,
            Font = V3UiTheme.CreateFont(10) };
        previewStage.Controls.Add(image);
        previewStage.Controls.Add(modelViewport);
        previewStage.Controls.Add(details);
        details.BringToFront();
        var audioWaveformCenter = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
            BackColor = previewBackground, Margin = Padding.Empty, Padding = Padding.Empty, Visible = false };
        audioWaveformCenter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        audioWaveformCenter.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        audioWaveformCenter.RowStyles.Add(new RowStyle(SizeType.Absolute, Dips(76)));
        audioWaveformCenter.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        var audioWaveformHost = new Panel { Dock = DockStyle.Fill, BackColor = previewBackground };
        audioWaveformCenter.Controls.Add(audioWaveformHost, 0, 1);
        previewStage.Controls.Add(audioWaveformCenter);
        var status = new Label { Dock = DockStyle.Fill, ForeColor = Muted, AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(4, 0, 4, 0) };
        status.TextChanged += (_, _) => SetAssetLoading(IsLoadingMessage(status.Text));
        status.Disposed += (_, _) => SetAssetLoading(false);
        body.Controls.Add(archive, 0, 0);
        var browserPane = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Dips(8)) };
        var browserDivider = new Panel { Dock = DockStyle.Right, Width = Dips(6),
            BackColor = PanelColor, Cursor = Cursors.VSplit, AccessibleName = "Resize asset browser" };
        browserPane.Controls.Add(browser);
        browserPane.Controls.Add(browserDivider);
        var assetBrowserResize = new AssetBrowserResizeController(body, browserPane, thumbnails,
            initialBrowserWidth, Dips(150), Dips(140), minimumPreviewWidth, preferredAssetThumbnailColumns);
        assetBrowserResize.SetMinimumThumbnailColumns(assetDisplay.SelectedIndex == 1 ? 3 : 1);
        assetBrowserResize.LayoutPreferenceChanged += (width, columns) =>
        {
            preferredAssetBrowserWidth = width;
            preferredAssetThumbnailColumns = columns;
        };
        assetBrowserResize.BindDivider(browserDivider, () => thumbnails.Visible,
            () => body.PointToClient(Control.MousePosition).X);
        body.Controls.Add(browserPane, 0, 2);
        body.Controls.Add(toolbar, 1, 0);
        toolbar.Controls.Add(assetViewButtons);
        toolbar.Controls.Add(modelStyleButtons);
        var fit = ButtonFor("Fit", () => { }, Dips(52));
        var flip = ButtonFor("Flip V", () => { }, Dips(90));
        flip.Visible = false;
        bool flipped = false;
        flip.Click += (_, _) =>
        {
            if (image.Image is not Bitmap bitmap) return;
            bitmap.RotateFlip(RotateFlipType.RotateNoneFlipY);
            flipped = !flipped;
            flip.Text = flipped ? "Flip V ✓" : "Flip V";
            image.Invalidate();
        };
        var modelOptions = ButtonFor("Model options", () => { }, Dips(128));
        modelOptions.Visible = false;
        fit.Visible = modelStyleButtons.Visible = false;
        var lighting = new ToolStripMenuItem("Lighting") { Checked = true, CheckOnClick = true };
        var helpers = new ToolStripMenuItem("Helpers") { CheckOnClick = true };
        var bounds = new ToolStripMenuItem("Mesh bounds") { CheckOnClick = true };
        var menu = new ContextMenuStrip();
        var rigTools = ButtonFor("Skeleton and animation", () => { }, Dips(160));
        rigTools.Enabled = false;
        var exportProgress = new V3ProgressBar { Width = Dips(150), Height = Dips(20), Minimum = 0, Maximum = 1000,
            Visible = false, AccessibleName = "Asset export progress" };
        menu.Items.AddRange([lighting, helpers, bounds]);
        V3UiTheme.ApplyToolStrip(menu);
        modelOptions.Click += (_, _) => menu.Show(modelOptions, new Point(0, modelOptions.Height));
        var checkerboard = image.CreateBackdropButton(ButtonFor("Checkerboard", () => { }, Dips(115)), textureInterpolation);
        toolbar.Controls.AddRange([fit, modelStyleButtons, modelOptions, rigTools, flip, textureScale, textureInterpolation, checkerboard, exportProgress]);
        var media = new AssetMediaTransport(image,
            (text, click) => ButtonFor(text, click, Dips(72)), message => status.Text = message);
        media.Controls.Dock = DockStyle.Fill;
        var view = new AssetPreviewLayout(previewStage, status, media.Controls, previewBackground,
            Dips(25), Dips(108));
        body.Controls.Add(view, 1, 2);
        pageHost.Controls.Add(body);
        // Snap the initial browser pane to the preferred card count. The persisted/default
        // width can otherwise leave unused space beside the thumbnails at high DPI.
        if (pageHost.IsHandleCreated)
            pageHost.BeginInvoke((Action)(() =>
            {
                if (body.IsDisposed || !body.Visible || !thumbnails.Visible) return;
                assetBrowserResize.SnapToColumns(preferredAssetThumbnailColumns);
            }));
        CancellationTokenSource? previewWork = null;
        var surfaceCacheGate = new object();
        string? cachedSurfaceKey = null;
        ModelSurface? cachedSurface = null;
        string? cachedSurfaceNote = null;
        var filterDelay = new System.Windows.Forms.Timer { Interval = 180 };
        bool thumbnailMode = true;
        // The loose-file tree uses the same browser pane, but its width is not
        // constrained by the hidden thumbnail grid. Treating it as thumbnail
        // mode lets the hidden grid overwrite the remembered column count (often
        // with one) while the user resizes or switches sources.
        assetBrowserResize.BindToBodyResize(() => true, () => thumbnailMode && !looseBrowsing);
        bool updatingRows = false;
        bool previewNeedsReload = false;
        ModelRigPanel? rigPanel = null;
        ModelSurface? displayedModel = null;
        rows.Visible = !thumbnailMode;
        thumbnails.Visible = thumbnailMode;
        assetDisplay.SelectedIndexChanged += (_, _) =>
        {
            if (thumbnailMode && thumbnails.Visible)
                preferredAssetThumbnailColumns = assetBrowserResize.PreferredColumnCount;
            thumbnailMode = assetDisplay.SelectedIndex != 0;
            rows.Visible = !thumbnailMode;
            thumbnails.Visible = thumbnailMode;
            if (thumbnailMode)
            {
                thumbnails.SetThumbnailSize(assetDisplay.SelectedIndex switch { 1 => 56, 3 => 120, _ => 84 });
                int minimumColumns = assetDisplay.SelectedIndex == 1 ? 3 : 1;
                assetBrowserResize.SetMinimumThumbnailColumns(minimumColumns);
                // Keep the same visible column count when the selected card size changes.
                int columns = Math.Max(minimumColumns, preferredAssetThumbnailColumns);
                assetBrowserResize.SnapToColumns(columns);
                preferredAssetThumbnailColumns = assetBrowserResize.PreferredColumnCount;
            }
            if (thumbnailMode) thumbnails.Focus(); else rows.Focus();
        };
        var assetPage = pageHost;

        void ApplyTexturePreviewScale()
        {
            if (textureScale.SelectedIndex == 1 && image.Image is { } source)
            {
                previewStage.AutoScroll = true;
                image.Dock = DockStyle.None;
                image.SizeMode = PictureBoxSizeMode.Normal;
                image.Location = Point.Empty;
                image.Size = source.Size;
            }
            else
            {
                previewStage.AutoScroll = false;
                image.Dock = DockStyle.Fill;
                image.SizeMode = PictureBoxSizeMode.Zoom;
            }
            image.Invalidate();
        }

        textureScale.SelectedIndexChanged += (_, _) => ApplyTexturePreviewScale();
        textureInterpolation.SelectedIndexChanged += (_, _) =>
        {
            image.PreviewInterpolation = textureInterpolation.SelectedIndex == 1
                ? System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor
                : System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            image.Invalidate();
        };

        async Task ShowAsset()
        {
            bool editable = !looseBrowsing && currentEntry != null &&
                archive.SelectedItem is AssetArchive sourceArchive && CrocAuthoring.CanExport(sourceArchive.Path);
            exportModFile.Visible = addModSource.Visible = editable;
            if (editable)
                exportModFile.Text = "Export " + CrocAuthoring.ExtensionFor(((AssetArchive)archive.SelectedItem!).Path)[1..].ToUpperInvariant() + "…";
            image.SetBackdropAvailable(false);
            CloseRigTools(restoreModel: false);
            displayedModel = null;
            rigTools.Enabled = false;
            rigTools.Visible = false;
            rigTools.Text = "Skeleton and animation";
            fit.Visible = modelStyleButtons.Visible = modelOptions.Visible = false;
            flip.Visible = false;
            textureScale.Visible = textureInterpolation.Visible = false;
            textureScale.SelectedIndex = 0;
            previewStage.AutoScroll = false;
            image.Dock = DockStyle.Fill;
            image.SizeMode = PictureBoxSizeMode.Zoom;
            previewWork?.Cancel();
            previewWork = null;
            media.Reset();
            audioWaveformCenter.Visible = false;
            previewNeedsReload = true;
            if (looseBrowsing && (looseSelection is null || IsLooseArchive(looseSelection)))
            {
                image.Image?.Dispose();
                image.Image = null;
                image.Visible = false;
                modelViewport.SetModel(null);
                modelViewport.Visible = false;
                details.Visible = true;
                if (looseSelection is { } container)
                {
                    string description = container.ContainerDiagnostic ??
                        $"ARC archive · {container.Entry.Size:N0} bytes. Expand the archive to browse its files.";
                    details.Text = $"{container.Entry.Name}\r\n{description}";
                    status.Text = description;
                }
                else if (looseTree.SelectedNode?.Tag is SourceFolder folder)
                {
                    details.Text = $"{folder.Path}\r\nExpand the folder to browse its files.";
                    status.Text = folder.Path;
                }
                else details.Text = "Select a file to preview it.";
                previewNeedsReload = false;
                return;
            }
            AssetArchive? selected = archive.SelectedItem as AssetArchive;
            if (looseBrowsing && looseSelection is { } looseFile)
                selected = new AssetArchive(AssetCategory.ForArchiveFileName(looseFile.Path) ??
                    Path.GetFileNameWithoutExtension(looseFile.Path), looseFile.Path,
                    IsStandaloneImage: AssetCategory.ForStandaloneImageFileName(looseFile.Entry.Name) is not null);
            if (selected is not { } selectedAsset || currentEntry is not { } entry)
            {
                image.Image?.Dispose();
                image.Image = null;
                image.Visible = false;
                modelViewport.Visible = false;
                details.Visible = true;
                details.Text = data is null ? "Choose a game folder in Files → Install." :
                    looseBrowsing ? "Select a file or expand a folder to browse its contents." :
                    archive.SelectedItem is AssetArchive ? "Select an asset." : "Choose an asset source to browse.";
                return;
            }
            var request = new CancellationTokenSource();
            previewWork = request;
            var token = request.Token;
            int choice = mode.SelectedIndex;
            rigTools.Visible = choice == 0 && (selectedAsset.Name is "Models" or "Animations");
            if (selectedAsset.Name == "Animations") rigTools.Text = "Preview clip";
            bool supportsMeshPreview = selectedAsset.Name is "Models" or "Levels";
            fit.Visible = modelStyleButtons.Visible = modelOptions.Visible = choice == 0 && supportsMeshPreview;
            fit.Enabled = modelOptions.Enabled = fit.Visible;
            status.Text = "Loading " + entry.Name;
            try
            {
                var result = await Task.Run<AssetPreviewResult>(() =>
                {
                    static AssetPreviewResult RenderModel(ModelSurface model, string? note = null) => model.TriangleCount == 0
                        ? new(null, "This model entry has no decoded triangles.", null)
                        : new(null, note ?? "", null, model);

                    if (selectedAsset.IsStandaloneImage)
                    {
                        byte[] raw = StandaloneImageDecoder.ReadFileBytes(selectedAsset.Path);
                        StandaloneDecodedImage standalone = StandaloneImageDecoder.Decode(entry.Name, raw);
                        if (choice == 0)
                            return new AssetPreviewResult(PngWriter.Encode(standalone.Width, standalone.Height, standalone.Rgba32),
                                $"{standalone.Format} · {standalone.Width} × {standalone.Height}", null);

                        using var standaloneStream = new MemoryStream(raw, writable: false);
                        var inspected = AssetInspection.Read(standaloneStream, token);
                        return new AssetPreviewResult(null, choice switch
                        {
                            1 => $"Name: {entry.Name}\r\nFormat: {standalone.Format}\r\nSize: {raw.Length:N0} bytes\r\nDimensions: {standalone.Width} × {standalone.Height}\r\nSHA-256: {inspected.Sha256}",
                            2 => inspected.Hex,
                            _ => inspected.Text
                        }, null);
                    }

                    string? modelKey = null;
                    ModelSurface? surface = null;
                    string? cachedNote = null;
                    if (choice == 0 && supportsMeshPreview)
                    {
                        modelKey = $"{selectedAsset.Path}|{entry.StoredCrc:X8}|{entry.Name}";
                        lock (surfaceCacheGate)
                        {
                            surface = cachedSurfaceKey == modelKey ? cachedSurface : null;
                            cachedNote = cachedSurfaceKey == modelKey ? cachedSurfaceNote : null;
                        }
                        if (surface is not null)
                            return RenderModel(surface, cachedNote);
                    }
                    using var file = File.OpenRead(selectedAsset.Path);
                    using var input = new ArcArchiveReader(file).OpenEntry(entry);
                    if (choice == 3 && selectedAsset.Name == "Scripts")
                    {
                        var script = GameScriptDisassembler.Inspect(input, entry.Name, token, scriptResourceKeys.Value);
                        return new AssetPreviewResult(null, script.Text, null);
                    }
                    if (choice != 0)
                    {
                        var inspected = AssetInspection.Read(input, token);
                        return new AssetPreviewResult(null, choice switch
                        {
                            1 => $"Name: {entry.Name}\r\n{(looseBrowsing ? "Source" : "Archive")}: {Path.GetFileName(selectedAsset.Path)}\r\nSize: {entry.Size:N0} bytes\r\nResource ID: {entry.StoredCrc:X8}\r\nSHA-256: {inspected.Sha256}",
                            2 => inspected.Hex,
                            _ => inspected.Text
                        }, null);
                    }
                    var lead = new byte[16];
                    int leadCount = input.ReadAtLeast(lead, (int)Math.Min(lead.Length, entry.Size), throwOnEndOfStream: false);
                    bool isVideo = BinkReader.IsBink(lead.AsSpan(0, leadCount));
                    input.Position = 0;
                    long previewLimit = isVideo ? 128L * 1024 * 1024 :
                        selectedAsset.Name == "Levels" ? PcJbspLevelReader.MaximumPayloadBytes : 32L * 1024 * 1024;
                    if (entry.Size > previewLimit)
                        return new AssetPreviewResult(null, "This entry is too large for the preview. Use Metadata or Export.", null);
                    var bytes = new byte[checked((int)entry.Size)];
                    input.ReadExactly(bytes);
                    token.ThrowIfCancellationRequested();
                    if (isVideo || GebReader.Read(bytes) is not null)
                        return new AssetPreviewResult(null, "Preparing media preview...", bytes);
                    if (looseBrowsing)
                    {
                        AssetFormat looseFormat = AssetFormatDetector.Detect(bytes, entry.Name);
                        if (looseFormat.Kind == AssetKind.Image)
                            return new AssetPreviewResult(bytes, looseFormat.Name, null);
                        if (looseFormat.Kind == AssetKind.Texture)
                        {
                            var texture = TxflCodec.Decode(bytes);
                            return new AssetPreviewResult(PngWriter.Encode(texture.Header.Width, texture.Header.Height, texture.Rgba32),
                                looseFormat.Name, null, IsTexture: true);
                        }
                        if (looseFormat.Kind == AssetKind.Model && data is not null)
                        {
                            ModelSurface looseModel = ModelSurfaceReader.Load(bytes, data, token);
                            return RenderModel(looseModel, $"{looseFormat.Name} · loose-file preview");
                        }
                        return new AssetPreviewResult(null,
                            $"{looseFormat.Name}: no safe preview is available for this loose file. Use Metadata, Hex or Text, or export the original bytes.", null);
                    }
                    if (selectedAsset.Name == "Samples")
                        return new AssetPreviewResult(null, $"Preparing sample {entry.Name}", PcSampleWave.Wrap(bytes), AudioOnly: true);
                    if (selectedAsset.Name == "Sounds")
                    {
                        PcAudioResources resources = PcAudioResources.Find(data!)
                            ?? throw new InvalidDataException("No linked PC audio resources were found beside the game data.");
                        IReadOnlyList<PcAudioResource> clips = resources.CueClips(bytes);
                        if (clips.Count == 0) throw new InvalidDataException("This sound cue has no linked sample clips.");
                        byte[] audio = resources.ReadAudio(clips[0], token);
                        return new AssetPreviewResult(null,
                            $"Preparing {clips[0].Name} · first of {clips.Count} linked clips", audio, AudioOnly: true);
                    }
                    if (selectedAsset.Name == "AudioStreams")
                    {
                        PcAudioResources resources = PcAudioResources.Find(data!)
                            ?? throw new InvalidDataException("No PC audio stream index was found beside the game data.");
                        PcAudioResource stream = resources.Stream(entry.StoredCrc)
                            ?? throw new InvalidDataException("No Dee audio stream is linked to this entry.");
                        byte[] audio = resources.ReadAudio(stream, token);
                        return new AssetPreviewResult(null, $"Preparing audio stream {stream.Name}", audio, AudioOnly: true);
                    }
                    if (selectedAsset.Name == "Fonts" && PcGameFontMetadataReader.TryRead(bytes, out var font, out _) && font is not null)
                    {
                        var atlas = PcGameFontAtlasReader.Read(data!, font, token).Texture;
                        return new AssetPreviewResult(PngWriter.Encode(atlas.Header.Width, atlas.Header.Height, atlas.Rgba32), "", null,
                            IsTexture: true);
                    }
                    if (AssetFormatDetector.Detect(bytes, entry.Name).Kind == AssetKind.Image)
                        return new AssetPreviewResult(bytes, "", null, IsTexture: true);
                    if (selectedAsset.Name == "Textures")
                    {
                        var (header, _) = TxflHeader.Parse(bytes);
                        if ((long)header.Width * header.Height > 4096L * 4096)
                            return new AssetPreviewResult(null, "This texture exceeds the preview size limit.", null);
                        var texture = TxflCodec.Decode(bytes);
                        return new AssetPreviewResult(PngWriter.Encode(texture.Header.Width, texture.Header.Height, texture.Rgba32),
                            "", null, IsTexture: true);
                    }
                    if (selectedAsset.Name == "Models")
                    {
                        byte[] original = RetargetedSkinRigResolver.ResolveOriginalModelPayload(data!, entry.Name, bytes) ?? bytes;
                        surface ??= ModelSurfaceReader.Load(original, data!, token);
                        lock (surfaceCacheGate)
                        {
                            cachedSurfaceKey = modelKey;
                            cachedSurface = surface;
                            cachedSurfaceNote = null;
                        }
                        return RenderModel(surface);
                    }
                    if (selectedAsset.Name == "Levels")
                    {
                        PcHavokWorldPreviewReader.Result? havokPreview =
                            PcHavokWorldPreviewReader.Read(bytes, token);
                        if (havokPreview?.Surface is { } havokSurface)
                        {
                            string havokNote = $"Static Havok world preview · {havokSurface.Parts.Length:N0} placed triangle shapes · {havokPreview.InlineGeometryCount:N0} inline geometries · not the live in-game physics state";
                            if (havokPreview.MissingGeometryCount > 0)
                                havokNote += $" · {havokPreview.MissingGeometryCount:N0} referenced geometry block(s) were not decoded";
                            if (havokPreview.DisabledShapeCount > 0)
                                havokNote += $" · {havokPreview.DisabledShapeCount:N0} collision-disabled shape(s) omitted";
                            if (!havokPreview.Complete && !string.IsNullOrWhiteSpace(havokPreview.IncompleteReason))
                                havokNote += $" · partial static decode: {havokPreview.IncompleteReason}";

                            surface = havokSurface;
                            lock (surfaceCacheGate)
                            {
                                cachedSurfaceKey = modelKey;
                                cachedSurface = surface;
                                cachedSurfaceNote = havokNote;
                            }
                            return RenderModel(surface, havokNote);
                        }

                        CollisionMeshAssetPreviewResult? collisionPreview =
                            CollisionMeshAssetPreview.Read(bytes, entry.Name, data!, token);
                        if (collisionPreview is { ReferencedCount: > 0 })
                        {
                            string note = $"Offline collision-purpose mesh preview · {collisionPreview.LoadedCount:N0} of {collisionPreview.ReferencedCount:N0} placed models · not confirmed as active Havok collision geometry";
                            if (collisionPreview.MissingGeometryCount > 0)
                                note += $" · {collisionPreview.MissingGeometryCount:N0} referenced model(s) have no decoded geometry";
                            if (collisionPreview.MissingArchiveCount > 0)
                                note += $" · {collisionPreview.MissingArchiveCount:N0} model resource(s) were not found";
                            if (collisionPreview.SkippedCount > 0)
                                note += $" · {collisionPreview.SkippedCount:N0} skinned model(s) were skipped";

                            if (collisionPreview.Surface is { } collisionSurface)
                            {
                                surface = collisionSurface;
                                lock (surfaceCacheGate)
                                {
                                    cachedSurfaceKey = modelKey;
                                    cachedSurface = surface;
                                    cachedSurfaceNote = note;
                                }
                                return RenderModel(surface, note);
                            }

                            return new AssetPreviewResult(null, note, null);
                        }

                        try
                        {
                            PcJbspPartitionPreview partition = PcJbspLevelReader.ReadPartitionSurface(bytes, token);
                            surface = partition.Surface;
                            string note = $"JBSP partition structure · {partition.PolygonCount:N0} polygons · not the visible level geometry or collision mesh";
                            lock (surfaceCacheGate)
                            {
                                cachedSurfaceKey = modelKey;
                                cachedSurface = surface;
                                cachedSurfaceNote = note;
                            }
                            return new AssetPreviewResult(null, note, null, surface);
                        }
                        catch (InvalidDataException)
                        {
                            // Preserve the structured/text preview when this level has no measured
                            // partition polygon layout to display.
                        }
                    }
                    string? structured = AssetExporter.PreviewStructuredText(selectedAsset.Name, bytes, entry.Name,
                        entry.StoredCrc, data!, token);
                    return new AssetPreviewResult(null, structured ?? "Use Metadata, Hex or Text for this entry.", null);
                }, token);
                if (token.IsCancellationRequested || view.IsDisposed) return;
                if (result.Surface is { } model)
                {
                    displayedModel = model;
                    // A loose source model is identified from its decoded format,
                    // not from an ARC category name. Reveal mesh-only controls only
                    // after an actual 3D surface was produced.
                    fit.Visible = modelStyleButtons.Visible = modelOptions.Visible = true;
                    fit.Enabled = modelOptions.Enabled = true;
                    rigTools.Enabled = selectedAsset.Name == "Models";
                    modelViewport.SetOptions(SelectedModelStyle(), helpers.Checked, lighting.Checked, bounds.Checked);
                    modelViewport.SetModel(model);
                    modelViewport.Visible = true;
                    modelViewport.BringToFront();
                    image.Visible = false;
                    details.Visible = false;
                }
                else
                {
                    modelViewport.Visible = false;
                    modelViewport.SetModel(null);
                }

                if (result.Bytes is { } png)
                {
                    var nextImage = await Task.Run(() =>
                    {
                        using var stream = new MemoryStream(png, writable: false);
                        using var decoded = Image.FromStream(stream);
                        token.ThrowIfCancellationRequested();
                        return new Bitmap(decoded);
                    }, token);
                    if (token.IsCancellationRequested || view.IsDisposed)
                    {
                        nextImage.Dispose();
                        return;
                    }
                    var previousImage = image.Image;
                    flipped = result.IsTexture;
                    if (flipped) nextImage.RotateFlip(RotateFlipType.RotateNoneFlipY);
                    image.PreviewInterpolation = result.IsTexture && textureInterpolation.SelectedIndex == 1
                        ? System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor
                        : System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    flip.Text = flipped ? "Flip V ✓" : "Flip V";
                    flip.Visible = flipped;
                    image.Image = nextImage;
                    image.SetBackdropAvailable(true);
                    textureScale.Visible = result.IsTexture;
                    textureInterpolation.Visible = result.IsTexture;
                    if (result.IsTexture) ApplyTexturePreviewScale();
                    previousImage?.Dispose();
                    image.Visible = true;
                    modelViewport.Visible = false;
                    details.Visible = false;
                }
                status.Text = result.Text.Length > 0 ? result.Text : entry.Name;
                if (result.Media is { } payload)
                {
                    status.Text = result.Text;
                    if (result.AudioOnly)
                    {
                        await media.LoadAudioAsync(payload, token);
                        if (token.IsCancellationRequested || view.IsDisposed) return;
                        media.CenterWaveformIn(audioWaveformHost);
                        audioWaveformCenter.Visible = true;
                        audioWaveformCenter.BringToFront();
                    }
                    else await media.LoadAsync(payload, token);
                    if (token.IsCancellationRequested || view.IsDisposed) return;
                    if (!result.AudioOnly)
                    {
                        media.CenterWaveformIn(null);
                        audioWaveformCenter.Visible = false;
                    }
                    if (!media.HasVideo)
                    {
                        image.Image?.Dispose();
                        image.Image = null;
                    }
                    image.Visible = media.HasVideo;
                    details.Visible = !media.HasVideo && !result.AudioOnly;
                    if (details.Visible) details.Text = media.Info;
                    status.Text = result.AudioOnly && media.Info.Length > 0
                        ? $"{entry.Name} · {media.Info}" : entry.Name;
                }
                else if (result.Bytes is null && result.Surface is null)
                {
                    image.Image?.Dispose();
                    image.Image = null;
                    image.Visible = false;
                    modelViewport.Visible = false;
                    details.Visible = true;
                    details.Text = result.Text;
                }
                if (selected.Name == "Animations" && choice == 0)
                    rigTools.Enabled = true;
                previewNeedsReload = false;
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                InvalidDataException or NotSupportedException or TxflException or ArcFormatException or OverflowException or TimeoutException or InvalidOperationException)
            {
                if (token.IsCancellationRequested || view.IsDisposed) return;
                image.Image?.Dispose();
                image.Image = null;
                image.Visible = false;
                details.Visible = true;
                details.Text = error.Message;
                status.Text = entry.Name;
            }
            finally
            {
                if (ReferenceEquals(previewWork, request)) previewWork = null;
                request.Dispose();
            }
        }

        modelViewport.BackendChanged += backend =>
        {
            if (modelViewport.Visible && currentEntry is { } entry && backend.Length > 0)
                status.Text = entry.Name + " · " + backend;
        };

        Bitmap? LoadAssetThumbnail(string categoryName, string archivePath, ArcEntry entry, CancellationToken token)
        {
            if (data is null || entry.Size is <= 0 or > 32L * 1024 * 1024) return null;
            if (categoryName == AssetCategory.ImagesCategory && AssetCategory.ForStandaloneImageFileName(entry.Name) is not null)
            {
                StandaloneDecodedImage standalone = StandaloneImageDecoder.ReadFile(archivePath);
                token.ThrowIfCancellationRequested();
                using var source = BitmapFromRgba(standalone.Rgba32, standalone.Width, standalone.Height);
                return FitThumbnail(source);
            }
            using var file = File.OpenRead(archivePath);
            using var input = new ArcArchiveReader(file).OpenEntry(entry);
            var bytes = new byte[checked((int)entry.Size)];
            input.ReadExactly(bytes);
            token.ThrowIfCancellationRequested();

            if (categoryName == "Models" || AssetFormatDetector.Detect(bytes, entry.Name).Kind == AssetKind.Model)
            {
                byte[] original = categoryName == "Models"
                    ? RetargetedSkinRigResolver.ResolveOriginalModelPayload(data, entry.Name, bytes) ?? bytes
                    : bytes;
                var surface = ModelSurfaceReader.Load(original, data, token);
                if (surface.TriangleCount == 0) return null;
                byte[] rgba = ModelSurfaceRasterizer.Render(surface, 84,
                    surface.PreferredPreviewYaw ?? -.25f, surface.PreferredPreviewPitch ?? .12f, token);
                return BitmapFromRgba(rgba, 84, 84);
            }
            if (categoryName == "Textures")
            {
                var texture = TxflCodec.Decode(bytes);
                using var source = BitmapFromRgba(texture.Rgba32, texture.Header.Width, texture.Header.Height);
                source.RotateFlip(RotateFlipType.RotateNoneFlipY);
                return FitThumbnail(source);
            }
            if (AssetFormatDetector.Detect(bytes, entry.Name).Kind == AssetKind.Image)
            {
                using var stream = new MemoryStream(bytes, writable: false);
                using var source = Image.FromStream(stream);
                return FitThumbnail(source);
            }
            return null;
        }

        static Bitmap FitThumbnail(Image source)
        {
            const int edge = 84;
            var target = new Bitmap(edge, edge, PixelFormat.Format32bppArgb);
            using Graphics graphics = Graphics.FromImage(target);
            graphics.Clear(V3UiTheme.Panel);
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            float scale = Math.Min((edge - 4f) / source.Width, (edge - 4f) / source.Height);
            int width = Math.Max(1, (int)MathF.Round(source.Width * scale));
            int height = Math.Max(1, (int)MathF.Round(source.Height * scale));
            graphics.DrawImage(source, new Rectangle((edge - width) / 2, (edge - height) / 2, width, height));
            return target;
        }

        rigTools.Click += async (_, _) =>
        {
            if (rigPanel is not null)
            {
                CloseRigTools(restoreModel: true);
                return;
            }

            if (archive.SelectedItem is AssetArchive selectedAnimation && selectedAnimation.Name == "Animations" &&
                currentEntry is { } animationEntry && data is not null)
            {
                var request = new CancellationTokenSource();
                previewWork?.Cancel();
                previewWork = request;
                CancellationToken token = request.Token;
                rigTools.Enabled = false;
                status.Text = $"Checking clip and skin palettes for {animationEntry.Name}…";
                try
                {
                    AnimationAssetModelSearch search = await Task.Run(() =>
                        AnimationAssetModelResolver.Find(data, selectedAnimation.Path, animationEntry, token), token);
                    if (token.IsCancellationRequested || view.IsDisposed) return;
                    if (search.Match is not { } match)
                    {
                        details.Visible = true;
                        details.Text = string.IsNullOrWhiteSpace(details.Text)
                            ? search.Message : details.Text + Environment.NewLine + Environment.NewLine + search.Message;
                        image.Visible = false;
                        modelViewport.Visible = false;
                        status.Text = search.Message;
                        return;
                    }

                    displayedModel = match.Surface;
                    // Keep the archive selection on the clip; the matched mesh belongs only to the viewport.
                    modelViewport.SetOptions(SelectedModelStyle(), helpers.Checked,
                        lighting.Checked, bounds.Checked);
                    modelViewport.SetModel(match.Surface);
                    modelViewport.Visible = true;
                    modelViewport.BringToFront();
                    image.Visible = false;
                    details.Visible = false;
                    rigPanel = new ModelRigPanel(modelViewport, match.Surface, match.ModelEntry, data,
                        () => CloseRigTools(restoreModel: true), animationEntry.Name);
                    modelViewport.SetRigTools(rigPanel);
                    rigTools.Text = "Close rig tools";
                    rigTools.Enabled = true;
                    status.Text = search.Message;
                }
                catch (OperationCanceledException) { }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                    InvalidDataException or NotSupportedException or ArcFormatException or OverflowException or InvalidOperationException)
                {
                    if (!token.IsCancellationRequested && !view.IsDisposed)
                    {
                        details.Visible = true;
                        details.Text = $"Animation preview could not be prepared: {error.Message}";
                        status.Text = animationEntry.Name;
                    }
                }
                finally
                {
                    if (ReferenceEquals(previewWork, request)) previewWork = null;
                    request.Dispose();
                    if (!view.IsDisposed && rigPanel is null) rigTools.Enabled = true;
                }
                return;
            }

            if (displayedModel is not { } model || currentEntry is not { } entry || data is null) return;
            rigPanel = new ModelRigPanel(modelViewport, model, entry, data,
                () => CloseRigTools(restoreModel: true));
            modelViewport.SetRigTools(rigPanel);
            rigTools.Text = "Close rig tools";
        };

        void CloseRigTools(bool restoreModel)
        {
            if (rigPanel is null) return;
            modelViewport.SetRigTools(null);
            rigPanel.Dispose();
            rigPanel = null;
            modelViewport.SetPose(null, false);
            rigTools.Text = archive.SelectedItem is AssetArchive current && current.Name == "Animations"
                ? "Preview clip" : "Skeleton and animation";
            if (restoreModel) modelViewport.SetModel(displayedModel);
        }

        void Populate()
        {
            if (looseBrowsing) return;
            var query = filter.Text.Trim();
            lodFamilies.Clear();
            var hiddenVariants = new HashSet<ArcEntry>();
            if (archive.SelectedItem is AssetArchive modelArchive &&
                string.Equals(Path.GetFileNameWithoutExtension(modelArchive.Path), "models", StringComparison.OrdinalIgnoreCase))
            {
                var pattern = new System.Text.RegularExpressions.Regex(
                    @"^(?<base>.+?)[ _.-]*lod[ _.-]*(?<level>[0-9]*)$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                var byName = entries.ToLookup(entry => entry.Name, StringComparer.OrdinalIgnoreCase);
                var variants = new Dictionary<ArcEntry, List<(ArcEntry Entry, int Level)>>();
                foreach (ArcEntry entry in entries)
                {
                    var match = pattern.Match(entry.Name);
                    if (!match.Success) continue;
                    var candidates = byName[match.Groups["base"].Value].Take(2).ToArray();
                    if (candidates.Length != 1 || candidates[0].Equals(entry)) continue;
                    if (!variants.TryGetValue(candidates[0], out var family))
                        variants[candidates[0]] = family = new();
                    family.Add((entry, int.TryParse(match.Groups["level"].Value, out int level) ? level : 1));
                    hiddenVariants.Add(entry);
                }
                foreach (var (parent, family) in variants)
                    lodFamilies[parent] = family.OrderBy(item => item.Level).Select(item => item.Entry).Prepend(parent).ToArray();
            }
            filteredEntries = entries.Where(item => !hiddenVariants.Contains(item) &&
                (item.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 lodFamilies.TryGetValue(item, out var family) &&
                 family.Any(variant => variant.Name.Contains(query, StringComparison.OrdinalIgnoreCase)))).ToArray();
            updatingRows = true;
            try
            {
                rows.BeginUpdate();
                try
                {
                    rows.Items.Clear();
                    foreach (var entry in filteredEntries)
                        rows.Items.Add(entry);
                }
                finally { rows.EndUpdate(); }
            }
            finally { updatingRows = false; }
            // Loading an archive should populate the browser without decoding the
            // first model or starting its rig/preview work. Preview only after the
            // user explicitly chooses an entry in either browser layout.
            SelectModelFamily(null);
            if (archive.SelectedItem is AssetArchive selected)
                thumbnails.SetEntries(selected.Name, selected.Path, filteredEntries);
            else
                thumbnails.SetEntries("", "", filteredEntries);
            ResetCamera();
        }

        var exportButton = ButtonFor("Export…", () => { }, Dips(104));
        var exportUi = AssetExportOptionsLayout.Create(ButtonFor, Dips, Ink, Accent, Surface);
        FlowLayoutPanel exportOptions = exportUi.Panel;
        ComboBox exportScope = exportUi.Scope;
        CheckBox[] exportFormats = exportUi.Formats;
        CheckBox exportManifest = exportUi.Manifest;
        Button exportFolderButton = exportUi.Export;
        Button cancelExportOptions = exportUi.Close;
        exportOptions.Visible = false;
        exportFolderButton.Click += async (_, _) => await Export();
        cancelExportOptions.Click += (_, _) =>
        {
            exportOptions.Visible = false;
            exportButton.Text = "Export…";
        };
        body.Controls.Add(exportOptions, 0, 1);
        body.SetColumnSpan(exportOptions, 2);
        exportButton.Click += (_, _) =>
        {
            exportOptions.Visible = !exportOptions.Visible;
            exportButton.Text = exportOptions.Visible ? "Hide export" : "Export…";
            if (exportOptions.Visible) exportScope.Focus();
        };
        toolbar.Controls.Add(exportButton);
        toolbar.Controls.Add(exportModFile);
        toolbar.Controls.Add(addModSource);
        exportModFile.Click += async (_, _) => await ExportModAsset(false);
        addModSource.Click += async (_, _) => await ExportModAsset(true);

        async Task ExportModAsset(bool addToSource)
        {
            if (looseBrowsing || archive.SelectedItem is not AssetArchive selected ||
                currentEntry is not { } entry || !CrocAuthoring.CanExport(selected.Path)) return;
            string extension = CrocAuthoring.ExtensionFor(selected.Path);
            string path;
            if (addToSource)
            {
                using var picker = new FolderBrowserDialog
                {
                    Description = "Choose or create an editable mod source folder outside your Mods folder.",
                    SelectedPath = lastCrocSourceFolder ?? string.Empty,
                    UseDescriptionForTitle = true,
                    ShowNewFolderButton = true
                };
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                path = picker.SelectedPath;
                string modRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(modsDirectory ?? DefaultModsDirectory));
                string sourceRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                if (string.Equals(modRoot, sourceRoot, StringComparison.OrdinalIgnoreCase) ||
                    sourceRoot.StartsWith(modRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    status.Text = "Choose a source folder outside Mods to avoid duplicate packages.";
                    return;
                }
            }
            else
            {
                using var picker = new SaveFileDialog
                {
                    Filter = extension == ".obj" ? "Wavefront OBJ|*.obj" : "PNG image|*.png",
                    DefaultExt = extension[1..],
                    AddExtension = true,
                    FileName = string.Concat(entry.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + extension,
                    OverwritePrompt = false
                };
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                path = picker.FileName;
            }
            exportModFile.Enabled = addModSource.Enabled = false;
            status.Text = "Exporting " + entry.Name + "…";
            try
            {
                string output = await Task.Run(() =>
                {
                    if (addToSource) return CrocAuthoring.AddAsset(selected.Path, entry.Name, path);
                    CrocAuthoring.ExportFile(selected.Path, entry.Name, path);
                    return path;
                });
                if (addToSource) lastCrocSourceFolder = path;
                if (!status.IsDisposed) status.Text = addToSource
                    ? "Mod source saved. Edit " + output + " and use Editor > Mod Editor to create the .croc."
                    : "Exported " + output;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                ArgumentException or ArcFormatException or TxflException or CrocModPackageException or FormatException)
            {
                if (!status.IsDisposed) status.Text = error.Message;
            }
            finally
            {
                if (!exportModFile.IsDisposed) exportModFile.Enabled = addModSource.Enabled = true;
            }
        }
        async Task Export()
        {
            if (data is null) { status.Text = "Choose a PC game folder before exporting."; return; }
            if (looseBrowsing)
            {
                if (looseSelection is not { } sourceFile || currentEntry is not { } looseEntry)
                { status.Text = "Select a loose file before exporting."; return; }
                if (exportScope.SelectedIndex != 0)
                { status.Text = "Loose-file browsing exports the selected file only."; return; }
                if (!exportFormats[0].Checked)
                { status.Text = "Select Original files to export this loose file. No conversion or raw fallback is applied."; return; }
                using var loosePicker = new FolderBrowserDialog { Description = "Choose export folder", UseDescriptionForTitle = true };
                if (loosePicker.ShowDialog(this) != DialogResult.OK) return;
                string name = Path.GetFileName(looseEntry.Name);
                if (string.IsNullOrWhiteSpace(name)) name = "asset.bin";
                foreach (char invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
                string target = Path.GetFullPath(Path.Combine(loosePicker.SelectedPath, name));
                string outputRoot = Path.GetFullPath(loosePicker.SelectedPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!target.StartsWith(outputRoot, StringComparison.OrdinalIgnoreCase))
                { status.Text = "The selected file name is not valid for this output folder."; return; }
                if (File.Exists(target) && !await ConfirmInlineAsync(
                    $"{name} already exists. Replace it? Cancel keeps the existing file unchanged.", "Replace file")) return;
                string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var physical = File.OpenRead(sourceFile.Path))
                    using (var payload = new ArcArchiveReader(physical).OpenEntry(looseEntry))
                    using (var destination = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        await payload.CopyToAsync(destination);
                    File.Move(temporary, target, overwrite: true);
                    status.Text = exportManifest.Checked
                        ? "Original file exported. A manifest is available for archive/catalog exports only."
                        : "Original file exported.";
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                    ArcFormatException or ArgumentException or OverflowException)
                {
                    try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { }
                    status.Text = $"Could not export original file: {error.Message}";
                }
                return;
            }
            AssetArchive? selectedArchive = archive.SelectedItem as AssetArchive;
            ArcEntry? selectedEntry = currentEntry;
            if (exportScope.SelectedIndex < 2 && selectedArchive is null)
            { status.Text = "Choose an asset archive for this export scope."; return; }
            if (exportScope.SelectedIndex == 0 && selectedEntry is null)
            { status.Text = "Select an asset before exporting the selected asset."; return; }
            if (!exportFormats.Any(format => format.Checked))
            { status.Text = "Select at least one output format. Nothing was exported."; return; }
            using var output = new FolderBrowserDialog { Description = "Choose export folder", UseDescriptionForTitle = true };
            if (output.ShowDialog(this) != DialogResult.OK) return;
            var options = AssetPanelExportCommand.CreateOptions(index => exportFormats[index].Checked, exportManifest.Checked);
            var (category, entryName) = AssetPanelExportCommand.ResolveScope(exportScope.SelectedIndex,
                selectedArchive?.Name ?? "", selectedEntry?.Name ?? "");
            string outputPath = output.SelectedPath;
            exportButton.Enabled = false;
            exportFolderButton.Enabled = false;
            exportOptions.Enabled = false;
            exportProgress.Visible = true;
            exportProgress.Value = 0;
            status.Text = "Exporting…";
            bool exportFinished = false;
            try
            {
                var exportNotes = new List<string>();
                IProgress<ExportProgress> progressReporter = new Progress<ExportProgress>(update =>
                {
                    if (exportFinished || exportProgress.IsDisposed || status.IsDisposed) return;
                    int completed = Math.Clamp(update.Completed, 0, Math.Max(1, update.Total));
                    int total = Math.Max(1, update.Total);
                    exportProgress.Value = (int)Math.Round(completed * (double)exportProgress.Maximum / total);
                    exportProgress.AccessibleDescription = $"Exported {update.Completed} of {update.Total}: {update.AssetName}";
                    status.Text = update.Total <= 0 ? "Preparing export…"
                        : $"Exporting {Math.Clamp(update.Completed, 0, update.Total):N0} of {update.Total:N0} · {Path.GetFileName(update.AssetName)}";
                });
                var files = await Task.Run(() => AssetPanelExportCommand.Execute(data, outputPath, options, category, entryName,
                    note: message => { if (exportNotes.Count < 3) exportNotes.Add(message); },
                    decodeAudio: (bytes, token) => BinkAudioDecoder.DecodeAsync(bytes, token).GetAwaiter().GetResult(),
                    confirmOverwrite: existingFiles =>
                    {
                        if (IsDisposed || Disposing) return false;
                        string examples = string.Join(Environment.NewLine,
                            existingFiles.Take(4).Select(path => $"• {path}"));
                        string remainder = existingFiles.Count > 4
                            ? $"{Environment.NewLine}…and {existingFiles.Count - 4:N0} more."
                            : string.Empty;
                        string message = $"{existingFiles.Count:N0} export file(s) already exist. Replace them? Cancel keeps every existing file unchanged." +
                            (examples.Length > 0 ? $"{Environment.NewLine}{examples}{remainder}" : "");
                        Task<bool> decision = InvokeRequired
                            ? (Task<bool>)Invoke(new Func<Task<bool>>(() => ConfirmInlineAsync(message, "Replace files")))
                            : ConfirmInlineAsync(message, "Replace files");
                        return decision.GetAwaiter().GetResult();
                    },
                    cancellationToken: CancellationToken.None,
                    progress: update => progressReporter.Report(update)));
                exportFinished = true;
                exportProgress.Value = exportProgress.Maximum;
                exportProgress.AccessibleDescription = $"Export complete · {files.Count:N0} output files.";
                DismissInlineStatus();
                if (!status.IsDisposed)
                    status.Text = exportNotes.Count == 0
                        ? $"Exported {files.Count:N0} files."
                        : $"Exported {files.Count:N0} files. {string.Join(" ", exportNotes)}";
            }
            catch (OperationCanceledException)
            {
                exportProgress.Visible = false;
                DismissInlineStatus();
                if (!status.IsDisposed) status.Text = "Export cancelled. Existing files were left unchanged.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                InvalidDataException or ArcFormatException)
            {
                DismissInlineStatus();
                if (!status.IsDisposed) status.Text = error.Message;
            }
            finally
            {
                exportFinished = true;
                if (!exportButton.IsDisposed) exportButton.Enabled = true;
                if (!exportFolderButton.IsDisposed) exportFolderButton.Enabled = true;
                if (!exportOptions.IsDisposed) exportOptions.Enabled = true;
            }
        }

        async Task LoadArchiveEntries()
        {
            if (archive.SelectedItem is not AssetArchive selected)
            {
                entries = [];
                Populate();
                status.Text = data is null ? "Choose a game folder first." : "Choose an asset source to browse.";
                return;
            }
            archive.Enabled = rows.Enabled = thumbnails.Enabled = false;
            status.Text = "Loading archive index…";
            try
            {
                var loadedEntries = await Task.Run(() =>
                {
                    if (selected.IsStandaloneImage)
                    {
                        _ = StandaloneImageDecoder.ReadFile(selected.Path);
                        return new[] { new ArcEntry(Path.GetFileName(selected.Path), 0, new FileInfo(selected.Path).Length, 0, 0) };
                    }
                    if (selected.Name == "Movies")
                        return LooseBinkMovieCatalog.ReadMovieArchiveIndex(selected.Path)
                            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToArray();
                    using var input = File.OpenRead(selected.Path);
                    return new ArcArchiveReader(input).Read().Entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToArray();
                });
                if (view.IsDisposed || !ReferenceEquals(archive.SelectedItem, selected)) return;
                if (loadedEntries.Length == 0 && selected.Name == "Movies" &&
                    looseMoviesPath is { } movieFolder && Directory.Exists(movieFolder))
                {
                    ShowLooseBrowser(movieFolder, moviesOnly: true);
                    return;
                }
                entries = loadedEntries;
                Populate();
                status.Text = $"{entries.Count:N0} assets";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArcFormatException or InvalidDataException)
            {
                if (view.IsDisposed || !ReferenceEquals(archive.SelectedItem, selected)) return;
                entries = [];
                Populate();
                status.Text = error.Message;
            }
            finally
            {
                if (!view.IsDisposed) archive.Enabled = rows.Enabled = thumbnails.Enabled = true;
            }
        }
        void SelectModelFamily(ArcEntry? entry)
        {
            lodPicker.Items.Clear();
            if (entry is not null && lodFamilies.TryGetValue(entry, out var family))
                lodPicker.Items.AddRange(family);
            bool hasVariants = lodPicker.Items.Count > 1;
            lodPanel.Visible = hasVariants;
            lodPicker.Visible = hasVariants;
            currentEntry = entry;
            if (hasVariants) lodPicker.SelectedIndex = 0;
        }

        lodPicker.SelectionChangeCommitted += (_, _) =>
        {
            currentEntry = lodPicker.SelectedItem as ArcEntry;
            if (assetPage.Visible) _ = ShowAsset();
            else previewNeedsReload = true;
        };
        rows.SelectedIndexChanged += (_, _) =>
        {
            if (updatingRows) return;
            SelectModelFamily(rows.SelectedItem as ArcEntry);
            ResetCamera();
        };
        thumbnails.SelectedEntryChanged += entry =>
        {
            SelectModelFamily(entry);
            ResetCamera();
        };
        fit.Click += (_, _) => modelViewport.ResetCamera();
        PreviewRenderMode SelectedModelStyle() => modelStyleIndex switch
        {
            1 => PreviewRenderMode.Shaded,
            2 => PreviewRenderMode.Wireframe,
            3 => PreviewRenderMode.TexturedWireframe,
            _ => PreviewRenderMode.Textured
        };
        void UpdateModelStyleButtons()
        {
            for (int index = 0; index < modelStyleButtonsByMode.Count; index++)
            {
                bool selected = index == modelStyleIndex;
                Button button = modelStyleButtonsByMode[index];
                button.ForeColor = selected ? Accent : Ink;
                button.BackColor = selected ? V3UiTheme.Raised : PanelColor;
                button.FlatAppearance.BorderSize = selected ? 1 : 0;
                button.FlatAppearance.BorderColor = selected ? Accent : PanelColor;
                button.AccessibleDescription = selected
                    ? $"Show model preview as {modelStyleNames[index]}. Selected."
                    : $"Show model preview as {modelStyleNames[index]}.";
            }
        }
        void ApplyModelOptions() => modelViewport.SetOptions(SelectedModelStyle(),
            helpers.Checked, lighting.Checked, bounds.Checked);
        applyModelOptionsAction = ApplyModelOptions;
        lighting.CheckedChanged += (_, _) => ApplyModelOptions();
        helpers.CheckedChanged += (_, _) => ApplyModelOptions();
        bounds.CheckedChanged += (_, _) => ApplyModelOptions();
        void ResetCamera()
        {
            modelViewport.ResetCamera();
            if (assetPage.Visible) _ = ShowAsset();
            else previewNeedsReload = true;
        }
        assetPage.VisibleChanged += (_, _) =>
        {
            if (!assetPage.Visible)
            {
                previewWork?.Cancel();
                rigPanel?.Pause();
                media.PauseForNavigation();
            }
            else if (previewNeedsReload)
                _ = ShowAsset();
        };
        filterDelay.Tick += (_, _) =>
        {
            filterDelay.Stop();
            if (looseBrowsing && looseRoot is { } root)
                PopulateLooseTree(root, filter.Text.Trim());
            else Populate();
        };
        filter.TextChanged += (_, _) =>
        {
            filterDelay.Stop();
            filterDelay.Start();
        };
        mode.SelectedIndexChanged += (_, _) =>
        {
            UpdateAssetViewButtons();
            _ = ShowAsset();
        };
        view.Disposed += (_, _) =>
        {
            previewWork?.Cancel();
            CancelLooseTreeWork();
            filterDelay.Dispose();
            media.Dispose();
            image.Image?.Dispose();
            menu.Dispose();
            assetViewToolTips.Dispose();
            modelStyleTips.Dispose();
        };
        archive.Items.Add("Choose an asset source…");
        if (data is not null)
        {
            foreach (var item in AssetCategory.All.OrderBy(item => item.Name))
                if (File.Exists(Path.Combine(data, item.Archive)) ||
                    (item.Name == "Movies" && Directory.Exists(looseMoviesPath)))
                    archive.Items.Add(new AssetArchive(item.Name, Path.Combine(data, item.Archive)));
            foreach (string imageName in AssetCategory.StandaloneImageFileNames.Order(StringComparer.OrdinalIgnoreCase))
            {
                string imagePath = Path.Combine(data, imageName);
                if (File.Exists(imagePath))
                    archive.Items.Add(new AssetArchive(AssetCategory.ImagesCategory, imagePath,
                        IsStandaloneImage: true, DisplayName: $"Images · {imageName}"));
            }
        }
        if (install is { IsPlausible: true } currentInstall && Directory.Exists(currentInstall.GameDirectory))
            archive.Items.Add(new LooseFilesCategory(currentInstall.GameDirectory));

        static bool IsLooseArchive(SourceFile file) =>
            file.Entry.Name.EndsWith(".arc", StringComparison.OrdinalIgnoreCase) &&
            AssetCategory.ForStandaloneImageFileName(file.Entry.Name) is null;
        SourceFile PrepareLooseFile(SourceFile file)
        {
            if (!IsLooseArchive(file)) return file;
            SourceContainerNavigation navigation = file.Navigation ?? SourceContainerNavigation.Root;
            var extent = new SourceContainerExtent(file.Path, file.Entry.Offset, file.Entry.Size);
            return navigation.TryEnter(extent, out SourceContainerNavigation child, out string? diagnostic)
                ? file with { ChildNavigation = child }
                : file with { ContainerDiagnostic = diagnostic };
        }
        TreeNode LooseFileNode(SourceFile source)
        {
            SourceFile file = PrepareLooseFile(source);
            var node = new TreeNode(file.Entry.Name) { Tag = file, ToolTipText = $"{file.Entry.Size:N0} bytes · {file.Path}" };
            if (file.ChildNavigation is not null) node.Nodes.Add("Loading…");
            else if (file.ContainerDiagnostic is not null) node.ToolTipText += $" · {file.ContainerDiagnostic}";
            return node;
        }
        TreeNode[] LooseChildren(object? item, string query, CancellationToken token)
        {
            if (item is LooseMovieFolder movies)
                return LooseBinkMovieCatalog.Find(movies.Path, token)
                    .Where(movie => movie.RelativePath.Contains(query, StringComparison.OrdinalIgnoreCase))
                    .Select(movie => LooseFileNode(new SourceFile(movie.FullPath,
                        new ArcEntry(movie.RelativePath, 0, movie.Size, 0, 0), SourceContainerNavigation.Root)))
                    .ToArray();
            if (item is SourceFolder folder)
            {
                var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
                var children = new List<TreeNode>();
                foreach (string directory in Directory.EnumerateDirectories(folder.Path, "*", options).Order(StringComparer.OrdinalIgnoreCase))
                {
                    token.ThrowIfCancellationRequested();
                    var node = new TreeNode(Path.GetFileName(directory)) { Tag = new SourceFolder(directory), ToolTipText = directory };
                    node.Nodes.Add("Loading…");
                    children.Add(node);
                }
                foreach (string path in Directory.EnumerateFiles(folder.Path, "*", options).Order(StringComparer.OrdinalIgnoreCase))
                {
                    token.ThrowIfCancellationRequested();
                    string name = Path.GetFileName(path);
                    if (query.Length > 0 && !name.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                    long size = new FileInfo(path).Length;
                    children.Add(LooseFileNode(new SourceFile(path,
                        new ArcEntry(name, 0, size, 0, 0), SourceContainerNavigation.Root)));
                }
                return children.ToArray();
            }
            if (item is not SourceFile container) return [];
            if (container.ContainerDiagnostic is { } blocked) throw new InvalidDataException(blocked);
            if (container.ChildNavigation is null) return [];
            using var physical = File.OpenRead(container.Path);
            using var payload = new ArcArchiveReader(physical).OpenEntry(container.Entry);
            ArcArchive nested = new ArcArchiveReader(payload, allowUnsortedEntries: true).Read(container.Entry.Name);
            return nested.Entries.OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .Where(entry => query.Length == 0 || entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Select(entry => LooseFileNode(new SourceFile(container.Path,
                    entry with { Offset = checked(container.Entry.Offset + entry.Offset) }, container.ChildNavigation)))
                .ToArray();
        }
        void PopulateLooseTree(string root, string query)
        {
            CancelLooseTreeWork();
            looseTreeScope = new CancellationTokenSource();
            looseTree.BeginUpdate();
            try
            {
                looseTree.Nodes.Clear();
                var rootNode = new TreeNode(Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))
                { Tag = new SourceFolder(root), ToolTipText = root };
                if (browsingMovies)
                {
                    rootNode.Text = "Movies";
                    rootNode.Tag = new LooseMovieFolder(root);
                }
                else if (string.IsNullOrWhiteSpace(rootNode.Text)) rootNode.Text = root;
                rootNode.Nodes.Add("Loading…");
                looseTree.Nodes.Add(rootNode);
                rootNode.Expand();
            }
            finally { looseTree.EndUpdate(); }
            looseSelection = null;
            currentEntry = null;
            _ = ShowAsset();
            status.Text = browsingMovies ? "Finding loose Bink movies…" :
                query.Length == 0 ? root : $"Files matching “{query}” · {root}";
        }

        void CancelLooseTreeWork()
        {
            var previous = looseTreeScope;
            looseTreeScope = null;
            previous?.Cancel();
            previous?.Dispose();
        }

        looseTree.AfterExpand += async (_, args) =>
        {
            if (looseTreeScope is not { } scope || args.Node is not { } node ||
                node.Nodes.Count != 1 || node.Nodes[0].Text != "Loading…") return;
            node.Nodes[0].Text = "Reading…";
            using var request = CancellationTokenSource.CreateLinkedTokenSource(scope.Token);
            request.CancelAfter(TimeSpan.FromSeconds(20));
            CancellationToken token = request.Token;
            try
            {
                string query = filter.Text.Trim();
                object? source = node.Tag;
                await looseReadSlots.WaitAsync(token);
                TreeNode[] children;
                try { children = await Task.Run(() => LooseChildren(source, query, token), token); }
                finally { looseReadSlots.Release(); }
                token.ThrowIfCancellationRequested();
                if (!IsCurrent()) return;
                node.Nodes.Clear();
                node.Nodes.AddRange(children);
                if (children.Length == 0) node.Nodes.Add("Empty");
                if (source is LooseMovieFolder && looseSelection is null)
                    status.Text = children.Length == 0
                        ? "No supported loose movies match this view."
                        : $"{children.Length:N0} loose {(children.Length == 1 ? "movie" : "movies")}";
            }
            catch (OperationCanceledException)
            {
                if (!IsCurrent()) return;
                node.Nodes[0].Text = "Loading…";
                node.Collapse(ignoreChildren: true);
                if (looseTree.SelectedNode == node || node.Parent is null)
                    status.Text = $"Reading {node.Text} timed out. Expand it again to retry.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                ArcFormatException or ArgumentException or OverflowException or InvalidOperationException or TimeoutException)
            {
                if (IsCurrent())
                {
                    node.Nodes.Clear();
                    node.Nodes.Add(error.Message);
                    if (looseTree.SelectedNode == node || node.Parent is null)
                        status.Text = $"Could not open {node.Text}: {error.Message}";
                }
            }

            bool IsCurrent() => ReferenceEquals(scope, looseTreeScope) && !looseTree.IsDisposed && node.TreeView == looseTree;
        };
        looseTree.AfterSelect += (_, args) =>
        {
            if (!looseBrowsing) return;
            looseSelection = args.Node?.Tag as SourceFile;
            currentEntry = looseSelection?.Entry;
            _ = ShowAsset();
        };

        void ShowLooseBrowser(string root, bool moviesOnly)
        {
            preferredAssetThumbnailColumns = assetBrowserResize.PreferredColumnCount;
            preferredAssetBrowserWidth = assetBrowserResize.BrowserWidth;
            browser.SuspendLayout();
            try
            {
                looseBrowsing = true;
                looseRoot = root;
                browsingMovies = moviesOnly;
                looseTree.Visible = true;
                rows.Visible = thumbnails.Visible = false;
                // The layout selector only applies to archive entries. Keep the
                // Files browser chrome stable while the tree replaces the list,
                // but remove the irrelevant selector instead of showing a disabled
                // control that makes the loose-file view look like a separate page.
                assetDisplay.Visible = false;
                lodPicker.Visible = false;
                lodPanel.Visible = false;
            }
            finally { browser.ResumeLayout(performLayout: true); }
            PopulateLooseTree(root, filter.Text.Trim());
        }

        // Opening Files must not eagerly enumerate the first archive (usually Models).
        // Let the user choose a source before starting its catalog work.
        // Show the prompt in the closed dropdown without selecting or loading an
        // archive. The change handler is attached below, so this stays a no-op.
        archive.SelectedIndex = 0;
        archive.SelectedIndexChanged += async (_, _) =>
        {
            if (archive.SelectedItem is LooseFilesCategory looseFiles)
            {
                ShowLooseBrowser(looseFiles.Root, moviesOnly: false);
                return;
            }
            browser.SuspendLayout();
            try
            {
                looseBrowsing = false;
                looseRoot = null;
                browsingMovies = false;
                CancelLooseTreeWork();
                looseSelection = null;
                looseTree.Visible = false;
                assetDisplay.Enabled = true;
                assetDisplay.Visible = true;
                rows.Visible = !thumbnailMode;
                thumbnails.Visible = thumbnailMode;
            }
            finally { browser.ResumeLayout(performLayout: true); }
            currentEntry = null;
            _ = ShowAsset();
            await LoadArchiveEntries();
            if (thumbnailMode && !looseBrowsing && assetPage.IsHandleCreated && !assetPage.IsDisposed)
                assetPage.BeginInvoke((Action)(() =>
                {
                    if (!assetPage.IsDisposed && assetPage.Visible && !looseBrowsing && thumbnails.Visible)
                        assetBrowserResize.SnapToColumns(preferredAssetThumbnailColumns);
                }));
        };
        bool hasArchives = archive.Items.OfType<AssetArchive>().Any();
        status.Text = data is null ? "Choose a game folder first." : hasArchives
            ? "Choose an asset source to browse."
            : "No asset archives were found in this game folder.";
        _ = ShowAsset();
    }

}
