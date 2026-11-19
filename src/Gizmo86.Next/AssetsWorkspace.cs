using Gizmo86.Core.Audio;
using Gizmo86.Core.Fonts;
using Gizmo86.Core.Media;
using Gizmo86.Desktop.Audio;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Export;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

sealed partial class Workspace
{
    sealed record AssetArchive(string Name, string Path)
    {
        public override string ToString() => Name;
    }

    sealed record AssetPreviewResult(byte[]? Bytes, string Text, byte[]? Media, byte[]? Rgba, int Width, int Height,
        ModelSurface? Surface = null);

    static Bitmap BitmapFromRgba(byte[] pixels, int width, int height)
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

    void OpenAssets()
    {
        string? data = install?.IsPlausible == true ? Path.Combine(install.GameDirectory, "data") : null;
        pageHost.AutoScroll = false;
        IReadOnlyList<ArcEntry> entries = [];
        IReadOnlyList<ArcEntry> filteredEntries = [];
        ArcEntry? currentEntry = null;
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        body.ColumnStyles.Add(new(SizeType.Absolute, Dips(208)));
        body.ColumnStyles.Add(new(SizeType.Percent, 100));
        body.RowStyles.Add(new(SizeType.AutoSize));
        body.RowStyles.Add(new(SizeType.Percent, 100));
        var archive = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        var rows = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true,
            BackColor = PanelColor, ForeColor = Ink, BorderStyle = BorderStyle.None, DisplayMember = nameof(ArcEntry.Name) };
        var filter = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Filter assets", AccessibleName = "Filter assets" };
        var thumbnails = new AssetThumbnailGrid(LoadAssetThumbnail) { Dock = DockStyle.Fill, Visible = false };
        var thumbnailToggle = ButtonFor("Thumbnails", () => { }, Dips(184));
        var browser = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        browser.RowStyles.Add(new(SizeType.AutoSize));
        browser.RowStyles.Add(new(SizeType.AutoSize));
        browser.RowStyles.Add(new(SizeType.Percent, 100));
        browser.Controls.Add(filter, 0, 0);
        browser.Controls.Add(thumbnailToggle, 0, 1);
        browser.Controls.Add(rows, 0, 2);
        browser.Controls.Add(thumbnails, 0, 2);
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
        var mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(115), AccessibleName = "Asset view" };
        mode.Items.AddRange(["Preview", "Metadata", "Hex", "Text"]);
        mode.SelectedIndex = 0;
        var style = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(105), AccessibleName = "Model view" };
        style.Items.AddRange(Enum.GetNames<PreviewRenderMode>());
        style.SelectedIndex = 0;
        var view = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(17, 20, 19) };
        var image = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = view.BackColor,
            AccessibleName = "Asset preview" };
        var gpuPreview = new GpuModelPreviewControl();
        var details = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
            BackColor = view.BackColor, ForeColor = Ink, BorderStyle = BorderStyle.None, Font = new("Consolas", 10) };
        view.Controls.Add(image);
        view.Controls.Add(gpuPreview);
        view.Controls.Add(details);
        details.BringToFront();
        var status = new Label { Dock = DockStyle.Bottom, Height = Dips(25), ForeColor = Muted, AutoEllipsis = true };
        view.Controls.Add(status);
        body.Controls.Add(archive, 0, 0);
        body.Controls.Add(browser, 0, 1);
        body.Controls.Add(toolbar, 1, 0);
        body.Controls.Add(view, 1, 1);
        toolbar.Controls.Add(mode);
        toolbar.Controls.Add(style);
        var fit = ButtonFor("Fit", () => { }, Dips(52));
        var browse = ButtonFor("Hide browser", () => { }, Dips(115));
        var modelOptions = ButtonFor("Model options", () => { }, Dips(128));
        var lighting = new ToolStripMenuItem("Lighting") { Checked = true, CheckOnClick = true };
        var helpers = new ToolStripMenuItem("Helpers") { CheckOnClick = true };
        var bounds = new ToolStripMenuItem("Mesh bounds") { CheckOnClick = true };
        var menu = new ContextMenuStrip();
        var rigTools = new ToolStripMenuItem("Rig and animation...");
        menu.Items.AddRange([lighting, helpers, bounds, rigTools]);
        modelOptions.Click += (_, _) => menu.Show(modelOptions, new Point(0, modelOptions.Height));
        toolbar.Controls.AddRange([fit, browse, modelOptions]);
        var media = new AssetMediaTransport(view, image,
            (text, click) => ButtonFor(text, click, Dips(72)), Dips(175), message => status.Text = message);
        view.Controls.Add(media.Controls);
        pageHost.Controls.Add(body);
        CancellationTokenSource? previewWork = null;
        var surfaceCacheGate = new object();
        string? cachedSurfaceKey = null;
        ModelSurface? cachedSurface = null;
        var filterDelay = new System.Windows.Forms.Timer { Interval = 180 };
        var cameraRenderDelay = new System.Windows.Forms.Timer { Interval = 55 };
        float yaw = .65f, pitch = .2f, zoom = 1, panX = 0, panY = 0;
        bool browserVisible = true;
        bool thumbnailMode = true;
        bool updatingRows = false;
        bool previewNeedsReload = false;
        rows.Visible = !thumbnailMode;
        thumbnails.Visible = thumbnailMode;
        thumbnailToggle.Text = thumbnailMode ? "List view" : "Thumbnails";
        Point anchor = Point.Empty;
        var assetPage = pageHost;

        async Task ShowAsset(bool interactive = false, bool forceCpu = false)
        {
            previewWork?.Cancel();
            previewWork = null;
            media.Reset();
            previewNeedsReload = true;
            if (archive.SelectedItem is not AssetArchive selected || currentEntry is not { } entry)
            {
                image.Image?.Dispose();
                image.Image = null;
                image.Visible = false;
                gpuPreview.Visible = false;
                details.Visible = true;
                details.Text = data is null ? "Choose a game folder in Settings." : "Select an asset.";
                return;
            }
            var request = new CancellationTokenSource();
            previewWork = request;
            var token = request.Token;
            int choice = mode.SelectedIndex;
            PreviewRenderMode renderMode = (PreviewRenderMode)style.SelectedIndex;
            int viewEdge = Math.Min(view.ClientSize.Width, view.ClientSize.Height);
            int edge = interactive ? Math.Clamp(viewEdge / 2, 160, 256) : 512;
            float currentYaw = yaw, currentPitch = pitch, currentZoom = zoom;
            float currentPanX = panX, currentPanY = panY;
            bool currentLighting = lighting.Checked, currentHelpers = helpers.Checked, currentBounds = bounds.Checked;
            bool useGpu = !forceCpu && choice == 0 && selected.Name == "Models" && !currentBounds && gpuPreview.TryInitialize();
            fit.Enabled = style.Enabled = modelOptions.Enabled = choice == 0 && selected.Name == "Models";
            status.Text = "Loading " + entry.Name;
            try
            {
                var result = await Task.Run<AssetPreviewResult>(() =>
                {
                    string? modelKey = null;
                    ModelSurface? surface = null;
                    if (choice == 0 && selected.Name == "Models")
                    {
                        modelKey = $"{selected.Path}|{entry.StoredCrc:X8}|{entry.Name}";
                        lock (surfaceCacheGate)
                            surface = cachedSurfaceKey == modelKey ? cachedSurface : null;
                        if (surface is not null)
                            return new AssetPreviewResult(null, "", null,
                                useGpu ? null : ModelSurfaceRasterizer.Render(surface, edge, currentYaw, currentPitch, currentPanX, currentPanY, currentZoom,
                                    renderMode, currentHelpers, false, false, currentLighting, token, showPartBounds: currentBounds), edge, edge, surface);
                    }
                    using var file = File.OpenRead(selected.Path);
                    using var input = new ArcArchiveReader(file).OpenEntry(entry);
                    if (choice != 0)
                    {
                        var inspected = AssetInspection.Read(input, token);
                        return new AssetPreviewResult(null, choice switch
                        {
                            1 => $"Name: {entry.Name}\r\nArchive: {Path.GetFileName(selected.Path)}\r\nSize: {entry.Size:N0} bytes\r\nResource ID: {entry.StoredCrc:X8}\r\nSHA-256: {inspected.Sha256}",
                            2 => inspected.Hex,
                            _ => inspected.Text
                        }, null, null, 0, 0);
                    }
                    var lead = new byte[16];
                    int leadCount = input.ReadAtLeast(lead, (int)Math.Min(lead.Length, entry.Size), throwOnEndOfStream: false);
                    bool isVideo = BinkReader.IsBink(lead.AsSpan(0, leadCount));
                    input.Position = 0;
                    if (entry.Size > (isVideo ? 128 : 32) * 1024 * 1024)
                        return new AssetPreviewResult(null, "This entry is too large for the preview. Use Metadata or Export.", null, null, 0, 0);
                    var bytes = new byte[checked((int)entry.Size)];
                    input.ReadExactly(bytes);
                    token.ThrowIfCancellationRequested();
                    if (isVideo || GebReader.Read(bytes) is not null)
                        return new AssetPreviewResult(null, "Preparing media preview...", bytes, null, 0, 0);
                    if (selected.Name == "Samples")
                        return new AssetPreviewResult(null, "Preparing sample preview...", PcSampleWave.Wrap(bytes), null, 0, 0);
                    if (selected.Name == "Fonts" && PcGameFontMetadataReader.TryRead(bytes, out var font, out _) && font is not null)
                    {
                        var atlas = PcGameFontAtlasReader.Read(data!, font, token).Texture;
                        return new AssetPreviewResult(PngWriter.Encode(atlas.Header.Width, atlas.Header.Height, atlas.Rgba32), "", null, null, 0, 0);
                    }
                    if (AssetFormatDetector.Detect(bytes, entry.Name).Kind == AssetKind.Image)
                        return new AssetPreviewResult(bytes, "", null, null, 0, 0);
                    if (selected.Name == "Textures")
                    {
                        var (header, _) = TxflHeader.Parse(bytes);
                        if ((long)header.Width * header.Height > 4096L * 4096)
                            return new AssetPreviewResult(null, "This texture exceeds the preview size limit.", null, null, 0, 0);
                        var texture = TxflCodec.Decode(bytes);
                        return new AssetPreviewResult(PngWriter.Encode(texture.Header.Width, texture.Header.Height, texture.Rgba32), "", null, null, 0, 0);
                    }
                    if (selected.Name == "Models")
                    {
                        surface ??= ModelSurfaceReader.Load(bytes, data!, token);
                        lock (surfaceCacheGate)
                        {
                            cachedSurfaceKey = modelKey;
                            cachedSurface = surface;
                        }
                        if (surface.TriangleCount == 0) return new AssetPreviewResult(null, "This model entry has no decoded triangles.", null, null, 0, 0);
                        return new AssetPreviewResult(null, "", null,
                            useGpu ? null : ModelSurfaceRasterizer.Render(surface, edge, currentYaw, currentPitch, currentPanX, currentPanY, currentZoom,
                                renderMode, currentHelpers, false, false, currentLighting, token, showPartBounds: currentBounds), edge, edge, surface);
                    }
                    string? structured = AssetExporter.PreviewStructuredText(selected.Name, bytes, entry.Name,
                        entry.StoredCrc, data!, token);
                    return new AssetPreviewResult(null, structured ?? "Use Metadata, Hex or Text for this entry.", null, null, 0, 0);
                }, token);
                if (token.IsCancellationRequested || view.IsDisposed) return;
                if (result.Surface is null || !useGpu) gpuPreview.Visible = false;
                if (result.Surface is { } modelSurface && useGpu)
                {
                    gpuPreview.SetFrame(modelSurface, currentYaw, currentPitch, currentPanX, currentPanY, currentZoom,
                        renderMode, currentHelpers, currentLighting);
                    gpuPreview.Visible = true;
                    gpuPreview.BringToFront();
                    image.Visible = false;
                    details.Visible = false;
                }
                else if (result.Rgba is { } rgbaPixels)
                {
                    var nextImage = await Task.Run(() => BitmapFromRgba(rgbaPixels, result.Width, result.Height), token);
                    if (token.IsCancellationRequested || view.IsDisposed)
                    {
                        nextImage.Dispose();
                        return;
                    }
                    var previousImage = image.Image;
                    image.Image = nextImage;
                    previousImage?.Dispose();
                    image.Visible = true;
                    gpuPreview.Visible = false;
                    details.Visible = false;
                }
                else if (result.Bytes is { } png)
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
                    image.Image = nextImage;
                    previousImage?.Dispose();
                    image.Visible = true;
                    gpuPreview.Visible = false;
                    details.Visible = false;
                }
                status.Text = entry.Name;
                if (result.Surface is not null)
                    status.Text += useGpu
                        ? $" · GPU · {gpuPreview.RendererName}"
                        : string.IsNullOrWhiteSpace(gpuPreview.FailureReason)
                            ? " · CPU fallback"
                            : $" · CPU fallback · {gpuPreview.FailureReason}";
                if (result.Media is { } payload)
                {
                    status.Text = result.Text;
                    await media.LoadAsync(payload, token);
                    if (token.IsCancellationRequested || view.IsDisposed) return;
                    if (!media.HasVideo)
                    {
                        image.Image?.Dispose();
                        image.Image = null;
                    }
                    image.Visible = media.HasVideo;
                    details.Visible = !media.HasVideo;
                    details.Text = media.Info;
                    status.Text = entry.Name;
                }
                else if (result.Bytes is null && result.Rgba is null && result.Surface is null)
                {
                    image.Image?.Dispose();
                    image.Image = null;
                    image.Visible = false;
                    gpuPreview.Visible = false;
                    details.Visible = true;
                    details.Text = result.Text;
                }
                previewNeedsReload = false;
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                InvalidDataException or TxflException or ArcFormatException or OverflowException or TimeoutException or InvalidOperationException)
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

        gpuPreview.RenderingFailed += () =>
        {
            if (assetPage.Visible && currentEntry is not null && archive.SelectedItem is AssetArchive { Name: "Models" } && mode.SelectedIndex == 0)
                _ = ShowAsset(forceCpu: true);
        };

        Bitmap? LoadAssetThumbnail(string categoryName, string archivePath, ArcEntry entry, CancellationToken token)
        {
            if (data is null || entry.Size is <= 0 or > 32L * 1024 * 1024) return null;
            using var file = File.OpenRead(archivePath);
            using var input = new ArcArchiveReader(file).OpenEntry(entry);
            var bytes = new byte[checked((int)entry.Size)];
            input.ReadExactly(bytes);
            token.ThrowIfCancellationRequested();

            if (categoryName == "Models" || AssetFormatDetector.Detect(bytes, entry.Name).Kind == AssetKind.Model)
            {
                var surface = ModelSurfaceReader.Load(bytes, data, token);
                if (surface.TriangleCount == 0) return null;
                byte[] rgba = ModelSurfaceRasterizer.Render(surface, 84,
                    surface.PreferredPreviewYaw ?? -.25f, surface.PreferredPreviewPitch ?? .12f, token);
                return BitmapFromRgba(rgba, 84, 84);
            }
            if (categoryName == "Textures")
            {
                var texture = TxflCodec.Decode(bytes);
                using var source = BitmapFromRgba(texture.Rgba32, texture.Header.Width, texture.Header.Height);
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
            graphics.Clear(Color.FromArgb(33, 37, 36));
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            float scale = Math.Min((edge - 4f) / source.Width, (edge - 4f) / source.Height);
            int width = Math.Max(1, (int)MathF.Round(source.Width * scale));
            int height = Math.Max(1, (int)MathF.Round(source.Height * scale));
            graphics.DrawImage(source, new Rectangle((edge - width) / 2, (edge - height) / 2, width, height));
            return target;
        }

        rigTools.Click += (_, _) =>
        {
            if (archive.SelectedItem is not AssetArchive { Name: "Models" } chosen ||
                currentEntry is not { } entry || data is null) return;
            using var dialog = new ModelRigDialog(chosen.Path, entry, data);
            dialog.ShowDialog(this);
        };

        void Populate()
        {
            var query = filter.Text.Trim();
            filteredEntries = entries.Where(item => item.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            updatingRows = true;
            try
            {
                rows.BeginUpdate();
                try
                {
                    rows.Items.Clear();
                    foreach (var entry in filteredEntries)
                        rows.Items.Add(entry);
                    if (rows.Items.Count > 0) rows.SelectedIndex = 0;
                }
                finally { rows.EndUpdate(); }
            }
            finally { updatingRows = false; }
            currentEntry = filteredEntries.Count > 0 ? filteredEntries[0] : null;
            if (archive.SelectedItem is AssetArchive selected)
                thumbnails.SetEntries(selected.Name, selected.Path, filteredEntries);
            else
                thumbnails.SetEntries("", "", filteredEntries);
            ResetCamera();
        }

        var exportButton = ButtonFor("Export…", () => { }, Dips(104));
        exportButton.Click += async (_, _) => await Export();
        toolbar.Controls.Add(exportButton);
        async Task Export()
        {
            if (data is null || archive.SelectedItem is not AssetArchive a || currentEntry is not { } selected) return;
            using var dialog = new Form { Text = "Export assets", StartPosition = FormStartPosition.CenterParent,
                ClientSize = new(Dips(370), Dips(270)), FormBorderStyle = FormBorderStyle.FixedDialog,
                BackColor = Surface, ForeColor = Ink, Font = Font, MinimizeBox = false, MaximizeBox = false };
            var content = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new(Dips(12)), FlowDirection = FlowDirection.TopDown,
                WrapContents = false };
            var scope = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(325), AccessibleName = "Export scope" };
            scope.Items.AddRange([$"Selected asset · {selected.Name}", $"Current archive · {entries.Count:N0} entries", "Entire PC catalog"]);
            scope.SelectedIndex = 0;
            var formats = new CheckedListBox { Width = Dips(325), Height = Dips(155), CheckOnClick = true,
                AccessibleName = "Export formats", BackColor = PanelColor, ForeColor = Ink, BorderStyle = BorderStyle.None };
            formats.Items.AddRange(["Original files", "PNG textures", "FBX models", "WAV audio", "JSON metadata", "Structured text", "DDS textures", "OBJ level geometry", "FBX animation companions"]);
            formats.SetItemChecked(0, true);
            var next = ButtonFor("Choose folder…", () => { if (formats.CheckedItems.Count > 0) dialog.DialogResult = DialogResult.OK; });
            content.Controls.Add(scope);
            content.Controls.Add(formats);
            content.Controls.Add(next);
            dialog.Controls.Add(content);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            using var output = new FolderBrowserDialog { Description = "Choose export folder", UseDescriptionForTitle = true };
            if (output.ShowDialog(this) != DialogResult.OK) return;
            var options = new ExportOptions(formats.GetItemChecked(1), formats.GetItemChecked(6),
                WriteRaw: formats.GetItemChecked(0), WriteFbx: formats.GetItemChecked(2) || formats.GetItemChecked(8),
                WriteWav: formats.GetItemChecked(3), WriteJson: formats.GetItemChecked(4),
                WriteText: formats.GetItemChecked(5), WriteJbsp: formats.GetItemChecked(7),
                FbxIncludeAnimations: formats.GetItemChecked(8));
            var category = scope.SelectedIndex == 2 ? null : a.Name;
            var entryName = scope.SelectedIndex == 0 ? selected.Name : null;
            string outputPath = output.SelectedPath;
            exportButton.Enabled = false;
            status.Text = "Exporting…";
            try
            {
                var files = await Task.Run(() => AssetExporter.Export(data, outputPath, options, category, entryName));
                if (!status.IsDisposed) status.Text = $"Exported {files.Count:N0} files.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                InvalidDataException or ArcFormatException)
            {
                if (!status.IsDisposed) status.Text = error.Message;
            }
            finally { if (!exportButton.IsDisposed) exportButton.Enabled = true; }
        }

        async Task LoadArchiveEntries()
        {
            if (archive.SelectedItem is not AssetArchive selected)
            {
                entries = [];
                Populate();
                return;
            }
            archive.Enabled = rows.Enabled = thumbnails.Enabled = false;
            status.Text = "Loading archive index…";
            try
            {
                var loadedEntries = await Task.Run(() =>
                {
                    using var input = File.OpenRead(selected.Path);
                    return new ArcArchiveReader(input).Read().Entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToArray();
                });
                if (view.IsDisposed || !ReferenceEquals(archive.SelectedItem, selected)) return;
                entries = loadedEntries;
                Populate();
                status.Text = $"{entries.Count:N0} assets";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArcFormatException)
            {
                entries = [];
                Populate();
                status.Text = error.Message;
            }
            finally
            {
                if (!view.IsDisposed) archive.Enabled = rows.Enabled = thumbnails.Enabled = true;
            }
        }
        archive.SelectedIndexChanged += async (_, _) => await LoadArchiveEntries();
        rows.SelectedIndexChanged += (_, _) =>
        {
            if (updatingRows) return;
            currentEntry = rows.SelectedItem as ArcEntry;
            ResetCamera();
        };
        thumbnails.SelectedEntryChanged += entry =>
        {
            currentEntry = entry;
            ResetCamera();
        };
        thumbnailToggle.Click += (_, _) =>
        {
            thumbnailMode = !thumbnailMode;
            rows.Visible = !thumbnailMode;
            thumbnails.Visible = thumbnailMode;
            thumbnailToggle.Text = thumbnailMode ? "List view" : "Thumbnails";
            if (thumbnailMode) thumbnails.Focus(); else rows.Focus();
        };
        fit.Click += (_, _) => ResetCamera();
        lighting.CheckedChanged += (_, _) => _ = ShowAsset();
        helpers.CheckedChanged += (_, _) => _ = ShowAsset();
        bounds.CheckedChanged += (_, _) => _ = ShowAsset();
        void ResetCamera()
        {
            yaw = .65f;
            pitch = .2f;
            zoom = 1;
            panX = panY = 0;
            if (assetPage.Visible) _ = ShowAsset();
            else previewNeedsReload = true;
        }
        assetPage.VisibleChanged += (_, _) =>
        {
            if (!assetPage.Visible)
            {
                cameraRenderDelay.Stop();
                previewWork?.Cancel();
                gpuPreview.Visible = false;
                media.PauseForNavigation();
            }
            else if (previewNeedsReload && rows.SelectedItem is ArcEntry)
                _ = ShowAsset();
        };
        browse.Click += (_, _) =>
        {
            browserVisible = !browserVisible;
            browser.Visible = archive.Visible = browserVisible;
            body.ColumnStyles[0].Width = browserVisible ? Dips(208) : 0;
            browse.Text = browserVisible ? "Hide browser" : "Show browser";
            if (archive.SelectedItem is AssetArchive { Name: "Models" } && mode.SelectedIndex == 0) _ = ShowAsset();
        };
        void ZoomModel(MouseEventArgs e)
        {
            if (archive.SelectedItem is not AssetArchive { Name: "Models" } || mode.SelectedIndex != 0) return;
            zoom = Math.Clamp(zoom * (e.Delta > 0 ? 1.15f : 1f / 1.15f), .15f, 6f);
            _ = ShowAsset();
        }
        image.MouseWheel += (_, e) => ZoomModel(e);
        gpuPreview.MouseWheel += (_, e) => ZoomModel(e);
        image.MouseEnter += (_, _) => { if (image.Visible) image.Focus(); };
        gpuPreview.MouseEnter += (_, _) => gpuPreview.Focus();
        filterDelay.Tick += (_, _) =>
        {
            filterDelay.Stop();
            Populate();
        };
        cameraRenderDelay.Tick += (_, _) =>
        {
            cameraRenderDelay.Stop();
            _ = ShowAsset(interactive: true);
        };
        filter.TextChanged += (_, _) =>
        {
            filterDelay.Stop();
            filterDelay.Start();
        };
        mode.SelectedIndexChanged += (_, _) => _ = ShowAsset();
        style.SelectedIndexChanged += (_, _) => _ = ShowAsset();
        void BeginCameraDrag(object? sender, MouseEventArgs e) => anchor = e.Location;
        void MoveCameraDuringDrag(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.None || archive.SelectedItem is not AssetArchive { Name: "Models" }) return;
            MoveCamera(e.Button, e.Location);
            cameraRenderDelay.Stop();
            cameraRenderDelay.Start();
        }
        void EndCameraDrag(object? sender, MouseEventArgs e)
        {
            if (archive.SelectedItem is not AssetArchive { Name: "Models" }) return;
            if (e.Button is not (MouseButtons.Left or MouseButtons.Right or MouseButtons.Middle)) return;
            MoveCamera(e.Button, e.Location);
            cameraRenderDelay.Stop();
            _ = ShowAsset();
        }
        image.MouseDown += BeginCameraDrag;
        image.MouseMove += MoveCameraDuringDrag;
        image.MouseUp += EndCameraDrag;
        gpuPreview.MouseDown += BeginCameraDrag;
        gpuPreview.MouseMove += MoveCameraDuringDrag;
        gpuPreview.MouseUp += EndCameraDrag;
        void MoveCamera(MouseButtons button, Point position)
        {
            if (button == MouseButtons.Left)
            {
                yaw += (position.X - anchor.X) * .01f;
                pitch = Math.Clamp(pitch + (position.Y - anchor.Y) * .01f, -1.5f, 1.5f);
            }
            else if (button is MouseButtons.Right or MouseButtons.Middle)
            {
                int visibleEdge = Math.Max(1, Math.Min(image.ClientSize.Width, image.ClientSize.Height));
                panX += (position.X - anchor.X) / (float)visibleEdge;
                panY += (position.Y - anchor.Y) / (float)visibleEdge;
            }
            anchor = position;
        }
        view.Disposed += (_, _) =>
        {
            previewWork?.Cancel();
            filterDelay.Dispose();
            cameraRenderDelay.Dispose();
            media.Dispose();
            image.Image?.Dispose();
            menu.Dispose();
        };
        if (data is not null)
            foreach (var item in AssetCategory.All.OrderBy(item => item.Name))
                if (File.Exists(Path.Combine(data, item.Archive))) archive.Items.Add(new AssetArchive(item.Name, Path.Combine(data, item.Archive)));
        if (archive.Items.Count == 0) _ = ShowAsset();
        else
        {
            int modelIndex = archive.Items.Cast<AssetArchive>().ToList().FindIndex(a => a.Name == "Models");
            archive.SelectedIndex = Math.Max(0, modelIndex);
        }
    }
}
