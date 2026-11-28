using Gizmo86.Core.Audio;
using Gizmo86.Core.Fonts;
using Gizmo86.Core.Media;
using Gizmo86.Desktop.Audio;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Export;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Scripts;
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

    void OpenAssets()
    {
        if (install is { IsPlausible: false } source)
        {
            OpenSourceAssets(source.Root);
            return;
        }
        string? data = install?.IsPlausible == true ? Path.Combine(install.GameDirectory, "data") : null;
        var scriptResourceKeys = new Lazy<ScriptResourceKeyIndex?>(() =>
            data is not null && Directory.Exists(data) ? ScriptResourceKeyIndex.ReadFromDirectory(data) : null);
        pageHost.AutoScroll = false;
        IReadOnlyList<ArcEntry> entries = [];
        IReadOnlyList<ArcEntry> filteredEntries = [];
        ArcEntry? currentEntry = null;
        int browserWidth = Dips(145);
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        body.ColumnStyles.Add(new(SizeType.Absolute, browserWidth));
        body.ColumnStyles.Add(new(SizeType.Percent, 100));
        body.RowStyles.Add(new(SizeType.AutoSize));
        body.RowStyles.Add(new(SizeType.Percent, 100));
        var archive = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        var rows = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true,
            BackColor = PanelColor, ForeColor = Ink, BorderStyle = BorderStyle.None, DisplayMember = nameof(ArcEntry.Name) };
        var filter = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Filter assets", AccessibleName = "Filter assets" };
        var thumbnails = new AssetThumbnailGrid(LoadAssetThumbnail) { Dock = DockStyle.Fill, Visible = false };
        var assetDisplay = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Asset browser layout" };
        assetDisplay.Items.AddRange(["List view", "Small thumbnails", "Medium thumbnails", "Large thumbnails"]);
        assetDisplay.SelectedIndex = 2;
        thumbnails.SetThumbnailSize(84);
        var lodPicker = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Model detail level", DisplayMember = nameof(ArcEntry.Name), Visible = false };
        var lodFamilies = new Dictionary<ArcEntry, ArcEntry[]>();
        var browser = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        browser.RowStyles.Add(new(SizeType.AutoSize));
        browser.RowStyles.Add(new(SizeType.AutoSize));
        browser.RowStyles.Add(new(SizeType.AutoSize));
        browser.RowStyles.Add(new(SizeType.Percent, 100));
        browser.Controls.Add(filter, 0, 0);
        browser.Controls.Add(assetDisplay, 0, 1);
        browser.Controls.Add(lodPicker, 0, 2);
        browser.Controls.Add(rows, 0, 3);
        browser.Controls.Add(thumbnails, 0, 3);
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
        var modelViewport = new ModelViewport { Dock = DockStyle.Fill, Visible = false };
        var details = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
            BackColor = view.BackColor, ForeColor = Ink, BorderStyle = BorderStyle.None, Font = new("Consolas", 10) };
        view.Controls.Add(image);
        view.Controls.Add(modelViewport);
        view.Controls.Add(details);
        details.BringToFront();
        var status = new Label { Dock = DockStyle.Bottom, Height = Dips(25), ForeColor = Muted, AutoEllipsis = true };
        view.Controls.Add(status);
        body.Controls.Add(archive, 0, 0);
        var browserPane = new Panel { Dock = DockStyle.Fill };
        var browserDivider = new Panel { Dock = DockStyle.Right, Width = Dips(6),
            BackColor = PanelColor, Cursor = Cursors.VSplit, AccessibleName = "Resize asset browser" };
        browserPane.Controls.Add(browser);
        browserPane.Controls.Add(browserDivider);
        browserDivider.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) browserDivider.Capture = true;
        };
        browserDivider.MouseMove += (_, _) =>
        {
            if (!browserDivider.Capture) return;
            int mouseX = body.PointToClient(Control.MousePosition).X;
            int maxWidth = Math.Max(Dips(140), body.ClientSize.Width - Dips(260));
            if (thumbnails.Visible)
            {
                // Snap against the grid's actual viewport width. Reconstructing it
                // from nested panel margins left spare space at some DPI settings.
                int proposedWidth = Math.Clamp(mouseX, Dips(140), maxWidth);
                int proposedClientWidth = Math.Max(0,
                    thumbnails.ClientSize.Width + proposedWidth - browserWidth);
                int columns = thumbnails.ColumnCountForClientWidth(proposedClientWidth);
                int snappedClientWidth = thumbnails.ClientWidthForColumns(columns);
                int minWidth = Math.Max(Dips(140), browserWidth +
                    thumbnails.ClientWidthForColumns(1) - thumbnails.ClientSize.Width);
                browserWidth = Math.Clamp(browserWidth + snappedClientWidth -
                    thumbnails.ClientSize.Width, minWidth, maxWidth);
            }
            else
                browserWidth = Math.Clamp(mouseX, Dips(150), maxWidth);
            body.ColumnStyles[0].Width = browserWidth;
        };
        browserDivider.MouseUp += (_, _) => browserDivider.Capture = false;
        body.Controls.Add(browserPane, 0, 1);
        body.Controls.Add(toolbar, 1, 0);
        body.Controls.Add(view, 1, 1);
        toolbar.Controls.Add(mode);
        toolbar.Controls.Add(style);
        var fit = ButtonFor("Fit", () => { }, Dips(52));
        var browse = ButtonFor("Hide browser", () => { }, Dips(115));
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
        var lighting = new ToolStripMenuItem("Lighting") { Checked = true, CheckOnClick = true };
        var helpers = new ToolStripMenuItem("Helpers") { CheckOnClick = true };
        var bounds = new ToolStripMenuItem("Mesh bounds") { CheckOnClick = true };
        var menu = new ContextMenuStrip();
        var rigTools = ButtonFor("Rig and animation", () => { }, Dips(142));
        rigTools.Enabled = false;
        var exportProgress = new ProgressBar { Width = Dips(150), Height = Dips(20), Minimum = 0, Maximum = 1000,
            Visible = false, AccessibleName = "Asset export progress" };
        menu.Items.AddRange([lighting, helpers, bounds]);
        modelOptions.Click += (_, _) => menu.Show(modelOptions, new Point(0, modelOptions.Height));
        toolbar.Controls.AddRange([fit, browse, modelOptions, rigTools, flip, exportProgress]);
        var media = new AssetMediaTransport(view, image,
            (text, click) => ButtonFor(text, click, Dips(72)), Dips(175), message => status.Text = message);
        view.Controls.Add(media.Controls);
        pageHost.Controls.Add(body);
        CancellationTokenSource? previewWork = null;
        var surfaceCacheGate = new object();
        string? cachedSurfaceKey = null;
        ModelSurface? cachedSurface = null;
        string? cachedSurfaceNote = null;
        var filterDelay = new System.Windows.Forms.Timer { Interval = 180 };
        bool browserVisible = true;
        bool thumbnailMode = true;
        bool updatingRows = false;
        bool previewNeedsReload = false;
        ModelRigPanel? rigPanel = null;
        ModelSurface? displayedModel = null;
        rows.Visible = !thumbnailMode;
        thumbnails.Visible = thumbnailMode;
        assetDisplay.SelectedIndexChanged += (_, _) =>
        {
            int columns = thumbnails.VisibleColumnCount;
            int previousClientWidth = thumbnails.ClientSize.Width;
            thumbnailMode = assetDisplay.SelectedIndex != 0;
            rows.Visible = !thumbnailMode;
            thumbnails.Visible = thumbnailMode;
            if (thumbnailMode)
            {
                thumbnails.SetThumbnailSize(assetDisplay.SelectedIndex switch { 1 => 56, 3 => 120, _ => 84 });
                // Keep the current number of columns when changing card size, using
                // the viewport's measured width so DPI and panel borders are included.
                int targetClientWidth = thumbnails.ClientWidthForColumns(columns);
                browserWidth += targetClientWidth - previousClientWidth;
                int minWidth = Math.Max(Dips(140), browserWidth +
                    thumbnails.ClientWidthForColumns(1) - targetClientWidth);
                int maxWidth = Math.Max(minWidth, body.ClientSize.Width - Dips(260));
                browserWidth = Math.Clamp(browserWidth, minWidth, maxWidth);
                body.ColumnStyles[0].Width = browserWidth;
            }
            if (thumbnailMode) thumbnails.Focus(); else rows.Focus();
        };
        var assetPage = pageHost;

        async Task ShowAsset()
        {
            CloseRigTools(restoreModel: false);
            displayedModel = null;
            rigTools.Enabled = false;
            flip.Visible = false;
            previewWork?.Cancel();
            previewWork = null;
            media.Reset();
            previewNeedsReload = true;
            if (archive.SelectedItem is not AssetArchive selected || currentEntry is not { } entry)
            {
                image.Image?.Dispose();
                image.Image = null;
                image.Visible = false;
                modelViewport.Visible = false;
                details.Visible = true;
                details.Text = data is null ? "Choose Game folder in the top bar." : "Select an asset.";
                return;
            }
            var request = new CancellationTokenSource();
            previewWork = request;
            var token = request.Token;
            int choice = mode.SelectedIndex;
            bool supportsMeshPreview = selected.Name is "Models" or "Levels";
            fit.Enabled = style.Enabled = modelOptions.Enabled = choice == 0 && supportsMeshPreview;
            status.Text = "Loading " + entry.Name;
            try
            {
                var result = await Task.Run<AssetPreviewResult>(() =>
                {
                    static AssetPreviewResult RenderModel(ModelSurface model, string? note = null) => model.TriangleCount == 0
                        ? new(null, "This model entry has no decoded triangles.", null)
                        : new(null, note ?? "", null, model);

                    string? modelKey = null;
                    ModelSurface? surface = null;
                    string? cachedNote = null;
                    if (choice == 0 && supportsMeshPreview)
                    {
                        modelKey = $"{selected.Path}|{entry.StoredCrc:X8}|{entry.Name}";
                        lock (surfaceCacheGate)
                        {
                            surface = cachedSurfaceKey == modelKey ? cachedSurface : null;
                            cachedNote = cachedSurfaceKey == modelKey ? cachedSurfaceNote : null;
                        }
                        if (surface is not null)
                            return RenderModel(surface, cachedNote);
                    }
                    using var file = File.OpenRead(selected.Path);
                    using var input = new ArcArchiveReader(file).OpenEntry(entry);
                    if (choice == 3 && selected.Name == "Scripts")
                    {
                        var script = GameScriptDisassembler.Inspect(input, entry.Name, token, scriptResourceKeys.Value);
                        return new AssetPreviewResult(null, script.Text, null);
                    }
                    if (choice != 0)
                    {
                        var inspected = AssetInspection.Read(input, token);
                        return new AssetPreviewResult(null, choice switch
                        {
                            1 => $"Name: {entry.Name}\r\nArchive: {Path.GetFileName(selected.Path)}\r\nSize: {entry.Size:N0} bytes\r\nResource ID: {entry.StoredCrc:X8}\r\nSHA-256: {inspected.Sha256}",
                            2 => inspected.Hex,
                            _ => inspected.Text
                        }, null);
                    }
                    var lead = new byte[16];
                    int leadCount = input.ReadAtLeast(lead, (int)Math.Min(lead.Length, entry.Size), throwOnEndOfStream: false);
                    bool isVideo = BinkReader.IsBink(lead.AsSpan(0, leadCount));
                    input.Position = 0;
                    long previewLimit = isVideo ? 128L * 1024 * 1024 :
                        selected.Name == "Levels" ? PcJbspLevelReader.MaximumPayloadBytes : 32L * 1024 * 1024;
                    if (entry.Size > previewLimit)
                        return new AssetPreviewResult(null, "This entry is too large for the preview. Use Metadata or Export.", null);
                    var bytes = new byte[checked((int)entry.Size)];
                    input.ReadExactly(bytes);
                    token.ThrowIfCancellationRequested();
                    if (isVideo || GebReader.Read(bytes) is not null)
                        return new AssetPreviewResult(null, "Preparing media preview...", bytes);
                    if (selected.Name == "Samples")
                        return new AssetPreviewResult(null, "Preparing sample preview...", PcSampleWave.Wrap(bytes));
                    if (selected.Name == "Sounds")
                    {
                        PcAudioResources resources = PcAudioResources.Find(data!)
                            ?? throw new InvalidDataException("No linked PC audio resources were found beside the game data.");
                        IReadOnlyList<PcAudioResource> clips = resources.CueClips(bytes);
                        if (clips.Count == 0) throw new InvalidDataException("This sound cue has no linked sample clips.");
                        byte[] audio = resources.ReadAudio(clips[0], token);
                        return new AssetPreviewResult(null,
                            $"Preparing {clips[0].Name} · first of {clips.Count} linked clips", audio, AudioOnly: true);
                    }
                    if (selected.Name == "AudioStreams")
                    {
                        PcAudioResources resources = PcAudioResources.Find(data!)
                            ?? throw new InvalidDataException("No PC audio stream index was found beside the game data.");
                        PcAudioResource stream = resources.Stream(entry.StoredCrc)
                            ?? throw new InvalidDataException("No Dee audio stream is linked to this entry.");
                        byte[] audio = resources.ReadAudio(stream, token);
                        return new AssetPreviewResult(null, $"Preparing audio stream {stream.Name}", audio, AudioOnly: true);
                    }
                    if (selected.Name == "Fonts" && PcGameFontMetadataReader.TryRead(bytes, out var font, out _) && font is not null)
                    {
                        var atlas = PcGameFontAtlasReader.Read(data!, font, token).Texture;
                        return new AssetPreviewResult(PngWriter.Encode(atlas.Header.Width, atlas.Header.Height, atlas.Rgba32), "", null,
                            IsTexture: true);
                    }
                    if (AssetFormatDetector.Detect(bytes, entry.Name).Kind == AssetKind.Image)
                        return new AssetPreviewResult(bytes, "", null, IsTexture: true);
                    if (selected.Name == "Textures")
                    {
                        var (header, _) = TxflHeader.Parse(bytes);
                        if ((long)header.Width * header.Height > 4096L * 4096)
                            return new AssetPreviewResult(null, "This texture exceeds the preview size limit.", null);
                        var texture = TxflCodec.Decode(bytes);
                        return new AssetPreviewResult(PngWriter.Encode(texture.Header.Width, texture.Header.Height, texture.Rgba32),
                            "", null, IsTexture: true);
                    }
                    if (selected.Name == "Models")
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
                    if (selected.Name == "Levels")
                    {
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
                    string? structured = AssetExporter.PreviewStructuredText(selected.Name, bytes, entry.Name,
                        entry.StoredCrc, data!, token);
                    return new AssetPreviewResult(null, structured ?? "Use Metadata, Hex or Text for this entry.", null);
                }, token);
                if (token.IsCancellationRequested || view.IsDisposed) return;
                if (result.Surface is { } model)
                {
                    displayedModel = model;
                    rigTools.Enabled = selected.Name == "Models";
                    modelViewport.SetOptions((PreviewRenderMode)style.SelectedIndex, helpers.Checked, lighting.Checked, bounds.Checked);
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
                    flip.Text = flipped ? "Flip V ✓" : "Flip V";
                    image.Image = nextImage;
                    previousImage?.Dispose();
                    image.Visible = true;
                    flip.Visible = true;
                    modelViewport.Visible = false;
                    details.Visible = false;
                }
                status.Text = result.Text.Length > 0 ? result.Text : entry.Name;
                if (result.Media is { } payload)
                {
                    status.Text = result.Text;
                    if (result.AudioOnly) await media.LoadAudioAsync(payload, token);
                    else await media.LoadAsync(payload, token);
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
                else if (result.Bytes is null && result.Surface is null)
                {
                    image.Image?.Dispose();
                    image.Image = null;
                    image.Visible = false;
                    modelViewport.Visible = false;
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

        modelViewport.BackendChanged += backend =>
        {
            if (modelViewport.Visible && currentEntry is { } entry && backend.Length > 0)
                status.Text = entry.Name + " · " + backend;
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
            if (rigPanel is not null) { CloseRigTools(restoreModel: true); return; }
            if (displayedModel is not { } model || currentEntry is not { } entry || data is null) return;
            rigPanel = new ModelRigPanel(modelViewport, model, entry, data, () => CloseRigTools(restoreModel: true));
            modelViewport.SetRigTools(rigPanel);
        };

        void CloseRigTools(bool restoreModel)
        {
            if (rigPanel is null) return;
            modelViewport.SetRigTools(null);
            rigPanel.Dispose();
            rigPanel = null;
            modelViewport.SetPose(null, false);
            if (restoreModel) modelViewport.SetModel(displayedModel);
        }

        void Populate()
        {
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
        void SelectModelFamily(ArcEntry? entry)
        {
            lodPicker.Items.Clear();
            if (entry is not null && lodFamilies.TryGetValue(entry, out var family))
                lodPicker.Items.AddRange(family);
            lodPicker.Visible = lodPicker.Items.Count > 1;
            currentEntry = entry;
            if (lodPicker.Visible) lodPicker.SelectedIndex = 0;
        }

        lodPicker.SelectionChangeCommitted += (_, _) =>
        {
            currentEntry = lodPicker.SelectedItem as ArcEntry;
            ResetCamera();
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
        void ApplyModelOptions() => modelViewport.SetOptions((PreviewRenderMode)style.SelectedIndex,
            helpers.Checked, lighting.Checked, bounds.Checked);
        lighting.CheckedChanged += (_, _) => ApplyModelOptions();
        helpers.CheckedChanged += (_, _) => ApplyModelOptions();
        bounds.CheckedChanged += (_, _) => ApplyModelOptions();
        style.SelectedIndexChanged += (_, _) => ApplyModelOptions();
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
        browse.Click += (_, _) =>
        {
            browserVisible = !browserVisible;
            browserPane.Visible = archive.Visible = browserVisible;
            body.ColumnStyles[0].Width = browserVisible ? browserWidth : 0;
            browse.Text = browserVisible ? "Hide browser" : "Show browser";
        };
        filterDelay.Tick += (_, _) =>
        {
            filterDelay.Stop();
            Populate();
        };
        filter.TextChanged += (_, _) =>
        {
            filterDelay.Stop();
            filterDelay.Start();
        };
        mode.SelectedIndexChanged += (_, _) => _ = ShowAsset();
        view.Disposed += (_, _) =>
        {
            previewWork?.Cancel();
            filterDelay.Dispose();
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
            status.Text = "Choose an archive to browse its assets.";
            _ = ShowAsset();
        }
    }
}
