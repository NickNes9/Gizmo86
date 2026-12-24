using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Media;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Textures;
using Gizmo86.Next;

sealed partial class Workspace
{
    sealed record SourceFile(string Path, ArcEntry Entry, SourceContainerNavigation? Navigation = null,
        SourceContainerNavigation? ChildNavigation = null, string? DiscFormat = null, string? ContainerDiagnostic = null);
    sealed record SourceFolder(string Path);
    sealed record SourcePreview(string Format, AssetInspection Inspection, byte[]? Image = null,
        ModelSurface? Model = null, byte[]? Video = null, string? VideoExtension = null, string? Note = null,
        bool IsTexture = false);

    void OpenSourceAssets(string root)
    {
        pageHost.AutoScroll = false;
        var tree = new TreeView { Dock = DockStyle.Fill, BackColor = PanelColor, ForeColor = Ink,
            HideSelection = false, ShowNodeToolTips = true,
            AccessibleName = "Game files and folders, including archives" };
        var details = new V3TextBox { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
            ScrollBars = ScrollBars.Both, BackColor = PanelColor, ForeColor = Ink };
        var previewSurface = new Panel { Dock = DockStyle.Fill, BackColor = Surface };
        var image = new AssetImagePreview { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Surface,
            AccessibleName = "Source asset preview" };
        var model = new ModelViewport { Dock = DockStyle.Fill, Visible = false };
        previewSurface.Controls.Add(image);
        previewSurface.Controls.Add(model);
        previewSurface.Controls.Add(details);
        details.BringToFront();
        var status = new Label { Dock = DockStyle.Bottom, Height = Dips(29), ForeColor = Muted, AutoEllipsis = true,
            Text = root };
        var media = new AssetMediaTransport(image, (label, action) => ButtonFor(label, action, Dips(78)),
            message => status.Text = message);
        media.Controls.Dock = DockStyle.Fill;
        var previewLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Surface };
        previewLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var mediaRow = new RowStyle(SizeType.Absolute, media.Controls.Visible ? Dips(108) : 0);
        previewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        previewLayout.RowStyles.Add(mediaRow);
        previewLayout.Controls.Add(previewSurface, 0, 0);
        previewLayout.Controls.Add(media.Controls, 0, 1);
        media.Controls.VisibleChanged += (_, _) =>
        {
            mediaRow.Height = media.Controls.Visible ? Dips(108) : 0;
            previewLayout.PerformLayout();
        };
        var export = ButtonFor("Export original…", null, Dips(155));
        export.Enabled = false;
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true,
            Padding = new Padding(Dips(8), Dips(5), Dips(8), Dips(5)), Margin = Padding.Empty };
        var sourceViewToolTips = V3UiTheme.CreateToolTip();
        string[] sourceViewGlyphs = ["◉", "≡", "0x", "¶"];
        string[] sourceViewNames = ["Preview", "Metadata", "Hex", "Text"];
        var sourceViewButtons = new List<Button>(sourceViewNames.Length);
        var textureScale = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(75),
            AccessibleName = "Texture preview scale", Visible = false };
        textureScale.Items.AddRange(["Fit", "1:1"]);
        textureScale.SelectedIndex = 0;
        var textureInterpolation = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(104),
            AccessibleName = "Texture interpolation",
            AccessibleDescription = "Nearest keeps pixel edges sharp; Linear smooths scaled previews.", Visible = false };
        textureInterpolation.Items.AddRange(["Linear", "Nearest"]);
        textureInterpolation.SelectedIndex = 1;
        int sourceViewMode = 0;
        SourceFile? selectedSourceFile = null;
        SourcePreview? selectedSourcePreview = null;
        string sourceSelectionMessage = "Select a file to preview it.";
        bool textureFlipped = false;
        var flipTexture = ButtonFor("Flip V", null, Dips(90));
        flipTexture.Click += (_, _) =>
        {
            if (selectedSourcePreview?.IsTexture != true || image.Image is not { } current) return;
            current.RotateFlip(RotateFlipType.RotateNoneFlipY);
            textureFlipped = !textureFlipped;
            flipTexture.Text = textureFlipped ? "Flip V ✓" : "Flip V";
            image.Invalidate();
        };
        flipTexture.Visible = false;
        void ApplySourceTextureScale()
        {
            if (textureScale.SelectedIndex == 1 && image.Image is { } source)
            {
                previewSurface.AutoScroll = true;
                image.Dock = DockStyle.None;
                image.SizeMode = PictureBoxSizeMode.Normal;
                image.Location = Point.Empty;
                image.Size = source.Size;
            }
            else
            {
                previewSurface.AutoScroll = false;
                image.Dock = DockStyle.Fill;
                image.SizeMode = PictureBoxSizeMode.Zoom;
            }
            image.Invalidate();
        }
        textureScale.SelectedIndexChanged += (_, _) => ApplySourceTextureScale();
        textureInterpolation.SelectedIndexChanged += (_, _) =>
        {
            image.PreviewInterpolation = textureInterpolation.SelectedIndex == 1
                ? System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor
                : System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            image.Invalidate();
        };
        void UpdateSourceView()
        {
            for (int index = 0; index < sourceViewButtons.Count; index++)
            {
                bool selected = index == sourceViewMode;
                Button button = sourceViewButtons[index];
                button.ForeColor = selected ? Accent : Ink;
                button.BackColor = selected ? V3UiTheme.Raised : PanelColor;
                button.FlatAppearance.BorderSize = selected ? 1 : 0;
                button.FlatAppearance.BorderColor = selected ? Accent : PanelColor;
                button.AccessibleDescription = selected
                    ? $"Show the selected source file as {sourceViewNames[index]}. Selected."
                    : $"Show the selected source file as {sourceViewNames[index]}.";
            }

            bool previewMode = sourceViewMode == 0;
            bool showModel = previewMode && selectedSourcePreview?.Model is not null;
            bool showImage = previewMode && !showModel &&
                (selectedSourcePreview?.Image is not null || selectedSourcePreview?.Video is not null);
            bool showTextureControls = previewMode && selectedSourcePreview?.IsTexture == true;
            image.PreviewInterpolation = selectedSourcePreview?.IsTexture == true && textureInterpolation.SelectedIndex == 1
                ? System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor
                : System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            textureScale.Visible = textureInterpolation.Visible = flipTexture.Visible = showTextureControls;
            model.Visible = showModel;
            image.Visible = showImage;
            details.Visible = !showModel && !showImage;

            if (sourceViewMode == 1)
            {
                details.Text = selectedSourcePreview is { } data && selectedSourceFile is { } file
                    ? $"{file.Entry.Name}\r\nFormat: {data.Format}\r\nSize: {file.Entry.Size:N0} bytes\r\n" +
                        $"Preview-prefix SHA-256 ({Math.Min(file.Entry.Size, AssetInspection.PrefixLimit):N0} bytes): {data.Inspection.Sha256}\r\nSource: {file.Path}" +
                        (string.IsNullOrWhiteSpace(data.Note) ? "" : $"\r\n\r\n{data.Note}")
                    : sourceSelectionMessage;
            }
            else if (sourceViewMode == 2)
                details.Text = selectedSourcePreview is { } data && selectedSourceFile is { } file
                    ? $"First {Math.Min(file.Entry.Size, AssetInspection.PrefixLimit):N0} of {file.Entry.Size:N0} bytes\r\n\r\n{data.Inspection.Hex}"
                    : sourceSelectionMessage;
            else if (sourceViewMode == 3)
                details.Text = selectedSourcePreview is { } data && selectedSourceFile is { } file
                    ? $"Text decoded from the first {Math.Min(file.Entry.Size, AssetInspection.PrefixLimit):N0} of {file.Entry.Size:N0} bytes\r\n\r\n{data.Inspection.Text}"
                    : sourceSelectionMessage;
            else if (!showModel && !showImage)
                details.Text = selectedSourcePreview is { } data
                    ? $"{data.Format}\r\n{data.Note ?? "No preview is available for this file."}"
                    : sourceSelectionMessage;
        }
        for (int index = 0; index < sourceViewNames.Length; index++)
        {
            int selectedMode = index;
            var button = ButtonFor(sourceViewGlyphs[index], () =>
            {
                sourceViewMode = selectedMode;
                if (sourceViewMode != 0) media.PauseForNavigation();
                UpdateSourceView();
            }, Dips(index == 2 ? 42 : 36));
            button.Height = Dips(34);
            button.Margin = new Padding(Dips(3), Dips(2), Dips(3), Dips(2));
            button.Font = new Font("Segoe UI Symbol", 12f, FontStyle.Regular);
            button.AccessibleName = sourceViewNames[index];
            button.AccessibleRole = AccessibleRole.RadioButton;
            sourceViewToolTips.SetToolTip(button, sourceViewNames[index]);
            sourceViewButtons.Add(button);
            toolbar.Controls.Add(button);
        }
        toolbar.Controls.AddRange([textureScale, textureInterpolation, image.CreateBackdropButton(ButtonFor("Checkerboard", () => { }, Dips(115)), textureInterpolation), flipTexture]);
        toolbar.Controls.Add(export);
        var split = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = Dips(6), BorderStyle = BorderStyle.None };
        int sourceTreeMinimum = Dips(160);
        int sourcePreviewMinimum = Dips(260);
        split.Panel1.Controls.Add(tree);
        split.Panel2.Controls.Add(previewLayout);
        var host = pageHost;
        host.Controls.Add(split);
        int preferredSourceTreeWidth = preferredAssetBrowserWidth > 0
            ? preferredAssetBrowserWidth
            : Math.Max(Dips(220), host.ClientSize.Width / 3);
        void FitSourceTreePane()
        {
            if (split.IsDisposed || !split.IsHandleCreated) return;
            int available = split.ClientSize.Width - split.SplitterWidth;
            if (available < sourceTreeMinimum + sourcePreviewMinimum)
            {
                split.Panel1MinSize = 0;
                split.Panel2MinSize = 0;
                return;
            }
            int maximumTreeWidth = available - sourcePreviewMinimum;
            int target = Math.Clamp(preferredSourceTreeWidth, sourceTreeMinimum, maximumTreeWidth);
            if (split.SplitterDistance != target) split.SplitterDistance = target;
            split.Panel1MinSize = sourceTreeMinimum;
            split.Panel2MinSize = sourcePreviewMinimum;
        }
        split.HandleCreated += (_, _) => FitSourceTreePane();
        split.SizeChanged += (_, _) => FitSourceTreePane();
        split.SplitterMoved += (_, _) =>
        {
            if (split.IsDisposed || !split.IsHandleCreated) return;
            preferredSourceTreeWidth = preferredAssetBrowserWidth = split.SplitterDistance;
        };
        host.Controls.Add(status);
        host.Controls.Add(toolbar);
        var lifetime = new CancellationTokenSource();
        CancellationToken lifetimeToken = lifetime.Token;
        CancellationTokenSource? selection = null;
        var rootName = Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(rootName)) rootName = root;
        var rootNode = new TreeNode(rootName) { Tag = new SourceFolder(root), ToolTipText = root };
        rootNode.Nodes.Add("Loading…");
        tree.Nodes.Add(rootNode);
        bool exporting = false;
        string? selectedVideoExtension = null;

        static bool IsDiscCandidate(string name) => SourceDiscImageProbe.IsCandidateName(name);
        static bool IsArchive(string name) => name.EndsWith(".arc", StringComparison.OrdinalIgnoreCase);

        static string? VideoExtension(string name, ReadOnlySpan<byte> prefix)
        {
            if (prefix.Length >= 16 && prefix.Slice(12, 4).SequenceEqual("xobX"u8)) return ".xmv";
            if (BinkReader.IsBink(prefix) && BinkReader.Read(prefix) is { Width: > 4, Height: > 4 }) return ".bik";
            if (prefix is [0, 0, 1, 0xBA, ..])
                return Path.GetExtension(name).Equals(".pss", StringComparison.OrdinalIgnoreCase) ? ".pss" : ".mpg";
            return null;
        }

        SourceFile PrepareContainer(SourceFile file)
        {
            bool archive = IsArchive(file.Entry.Name);
            if (!archive && !IsDiscCandidate(file.Entry.Name)) return file;

            SourceContainerNavigation navigation = file.Navigation ?? SourceContainerNavigation.Root;
            var extent = new SourceContainerExtent(file.Path, file.Entry.Offset, file.Entry.Size);
            if (archive)
            {
                if (!navigation.TryEnter(extent, out SourceContainerNavigation childNavigation, out string? reason))
                    return file with { ContainerDiagnostic = reason };
                return file with { ChildNavigation = childNavigation };
            }

            try
            {
                using var physical = File.OpenRead(file.Path);
                using var payload = new ArcArchiveReader(physical).OpenEntry(file.Entry);
                SourceDiscImageProbeResult probe = SourceDiscImageProbe.Probe(file.Entry.Name, payload);
                if (!probe.IsSupported)
                    return file with { ContainerDiagnostic = probe.Diagnostic };
                if (!navigation.TryEnter(extent, out SourceContainerNavigation childNavigation, out string? reason))
                    return file with { DiscFormat = probe.Format, ContainerDiagnostic = reason };
                return file with { DiscFormat = probe.Format, ChildNavigation = childNavigation };
            }
            catch (Exception error) when (IsReadError(error))
            {
                return file with { ContainerDiagnostic = $"Could not inspect the disc-image candidate: {error.Message}" };
            }
        }

        TreeNode FileNode(SourceFile source)
        {
            SourceFile file = PrepareContainer(source);
            var node = new TreeNode(file.Entry.Name) { Tag = file };
            if (file.ContainerDiagnostic is null && (IsArchive(file.Entry.Name) || file.DiscFormat is not null))
                node.Nodes.Add("Loading…");
            return node;
        }

        static bool IsReadError(Exception error) => error is IOException or UnauthorizedAccessException or
            InvalidDataException or ArcFormatException or ArgumentException or OverflowException or
            TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception or TxflException;

        TreeNode[] ListChildren(object? item, CancellationToken token)
        {
            if (item is SourceFolder folder)
            {
                var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
                var children = new List<TreeNode>();
                foreach (var directory in Directory.EnumerateDirectories(folder.Path, "*", options).Order(StringComparer.OrdinalIgnoreCase))
                {
                    token.ThrowIfCancellationRequested();
                    var node = new TreeNode(Path.GetFileName(directory)) { Tag = new SourceFolder(directory) };
                    node.Nodes.Add("Loading…");
                    children.Add(node);
                }
                foreach (var path in Directory.EnumerateFiles(folder.Path, "*", options).Order(StringComparer.OrdinalIgnoreCase))
                {
                    token.ThrowIfCancellationRequested();
                    children.Add(FileNode(new(path, new(Path.GetFileName(path), 0, new FileInfo(path).Length, 0, 0),
                        SourceContainerNavigation.Root)));
                }
                return children.ToArray();
            }

            if (item is not SourceFile file) return [];
            using var physical = File.OpenRead(file.Path);
            using var payload = new ArcArchiveReader(physical).OpenEntry(file.Entry);
            if (file.ContainerDiagnostic is { } blocked)
                throw new InvalidDataException(blocked);
            IReadOnlyList<ArcEntry> entries = IsArchive(file.Entry.Name)
                ? new ArcArchiveReader(payload, allowUnsortedEntries: true).Read(file.Entry.Name).Entries
                : file.DiscFormat is not null
                    ? DiscFileCatalog.Read(payload, token)
                    : throw new InvalidDataException("This input is not a verified supported disc image or ARC archive.");
            SourceContainerNavigation childNavigation = file.ChildNavigation
                ?? throw new InvalidOperationException("The container navigation guard was not prepared.");
            return entries.OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .Select(entry => FileNode(new(file.Path,
                    entry with { Offset = checked(file.Entry.Offset + entry.Offset) }, childNavigation)))
                .ToArray();
        }

        void ShowContainerDetails(SourceFile file, string message)
        {
            string kind = IsArchive(file.Entry.Name) ? "ARC archive" : file.DiscFormat ?? "Disc-image candidate";
            selectedSourceFile = file;
            selectedSourcePreview = null;
            sourceSelectionMessage = $"{file.Entry.Name}\r\n{kind} · {file.Entry.Size:N0} bytes\r\nSource: {file.Path}\r\n\r\n{message}";
            status.Text = message;
            UpdateSourceView();
        }

        tree.AfterExpand += async (_, args) =>
        {
            if (args.Node is not { } node || node.Nodes.Count != 1 || node.Nodes[0].Text != "Loading…") return;
            node.Nodes[0].Text = "Reading…";
            try
            {
                var children = await Task.Run(() => ListChildren(node.Tag, lifetimeToken), lifetimeToken);
                if (host.IsDisposed) return;
                node.Nodes.Clear();
                node.Nodes.AddRange(children);
                if (children.Length == 0) node.Nodes.Add("Empty");
                if (tree.SelectedNode == node && node.Tag is SourceFile file)
                    ShowContainerDetails(file, children.Length == 0 ? "This container is empty."
                        : $"{children.Length:N0} entries. Select a file under this container to preview it.");
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (IsReadError(error))
            {
                if (!host.IsDisposed)
                {
                    node.Nodes[0].Text = error.Message;
                    if (tree.SelectedNode == node && node.Tag is SourceFile file)
                        ShowContainerDetails(file, $"Could not open the container: {error.Message}");
                }
            }
        };

        tree.AfterSelect += async (_, args) =>
        {
            selection?.Cancel();
            selection = null;
            selectedVideoExtension = null;
            media.Reset();
            selectedSourcePreview = null;
            selectedSourceFile = args.Node?.Tag as SourceFile;
            sourceSelectionMessage = "Select a file to preview it.";
            textureFlipped = false;
            flipTexture.Text = "Flip V";
            previewSurface.AutoScroll = false;
            image.Dock = DockStyle.Fill;
            image.SizeMode = PictureBoxSizeMode.Zoom;
            textureScale.SelectedIndex = 0;
            model.Visible = false;
            model.SetModel(null);
            var oldImage = image.Image;
            image.Image = null;
            oldImage?.Dispose();
            export.Enabled = !exporting && args.Node?.Tag is SourceFile;
            if (args.Node?.Tag is not SourceFile file)
            {
                sourceSelectionMessage = "Expand a folder, disc image or ARC archive to browse its files. Loose video appears under its actual game folder.";
                UpdateSourceView();
                return;
            }
            if (file.ContainerDiagnostic is { } containerDiagnostic)
            {
                ShowContainerDetails(file, containerDiagnostic);
                return;
            }
            if (args.Node.Nodes.Count > 0)
            {
                string message = args.Node.Nodes.Count == 1 && args.Node.Nodes[0].Tag is null
                    ? args.Node.Nodes[0].Text switch
                    {
                        "Loading…" or "Reading…" => "Reading the container index…",
                        "Empty" => "This container is empty.",
                        var error => $"Could not open the container: {error}"
                    }
                    : $"{args.Node.Nodes.Count:N0} entries. Select a file under this container to preview it.";
                ShowContainerDetails(file, message);
                args.Node.Expand();
                return;
            }

            var work = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
            selection = work;
            TreeNode? sourceContainer = args.Node.Parent;
            SourceFile? parentArchive = sourceContainer?.Tag as SourceFile;
            TreeNodeCollection? siblingNodes = parentArchive is null ? sourceContainer?.Nodes : sourceContainer?.Parent?.Nodes;
            var neighbors = siblingNodes?.Cast<TreeNode>().Select(node => node.Tag)
                .OfType<SourceFile>().ToArray() ?? [];
            details.Text = $"{file.Entry.Name}\r\n{file.Entry.Size:N0} bytes\r\nSource: {file.Path}";
            sourceSelectionMessage = details.Text;
            UpdateSourceView();
            status.Text = $"Reading {file.Entry.Name}…";
            try
            {
                var result = await Task.Run(async () =>
                {
                    using var physical = File.OpenRead(file.Path);
                    using var payload = new ArcArchiveReader(physical).OpenEntry(file.Entry);
                    var prefix = new byte[(int)Math.Min(payload.Length, AssetInspection.PrefixLimit)];
                    payload.ReadExactly(prefix);
                    var inspection = AssetInspection.Read(new MemoryStream(prefix, writable: false), work.Token);
                    var format = AssetFormatDetector.Detect(prefix, Path.GetFileName(file.Entry.Name));
                    string suffix = Path.GetExtension(file.Entry.Name).ToLowerInvariant();
                    bool bink = BinkReader.IsBink(prefix);
                    string? videoExtension = VideoExtension(file.Entry.Name, prefix) ?? (bink ? ".bik" : suffix switch
                    {
                        ".pss" or ".xmv" or ".mpg" => suffix,
                        ".mpeg" => ".mpg",
                        _ => null
                    });
                    bool isModel = format.Kind is AssetKind.Model or AssetKind.Geometry ||
                        string.Equals(Path.GetFileName(parentArchive?.Entry.Name), "models.arc", StringComparison.OrdinalIgnoreCase);
                    var result = new SourcePreview(format.Name, inspection,
                        IsTexture: format.Kind == AssetKind.Texture);
                    if (videoExtension is null && !isModel && format.Kind is not (AssetKind.Texture or AssetKind.Image) &&
                        suffix is not (".jpg" or ".jpeg")) return result;
                    long limit = (videoExtension is null ? 32L : 128L) * 1024 * 1024;
                    if (payload.Length > limit) return result with { Note = $"File exceeds the {limit / 1024 / 1024} MiB preview limit." };

                    payload.Position = 0;
                    var bytes = new byte[(int)payload.Length];
                    payload.ReadExactly(bytes);
                    if (videoExtension is not null)
                        return result with { Format = videoExtension.ToUpperInvariant()[1..] + " video",
                            Video = bytes, VideoExtension = videoExtension };
                    if (isModel)
                    {
                        if (format.Name == Ps2IconReader.FormatName)
                            return result with { Model = Ps2IconReader.Read(bytes, work.Token).Surface };
                        var surface = ModelSurfaceReader.Read(bytes, work.Token);
                        if (surface.TriangleCount == 0) return result with { Note = "No model triangles were decoded." };
                        SourceFile? shaders = FindNeighbor("shaders.arc"), textures = FindNeighbor("textures.arc");
                        string? note = null;
                        if (shaders is not null && textures is not null)
                        {
                            try
                            {
                                using var shaderFile = File.OpenRead(shaders.Path);
                                using var textureFile = File.OpenRead(textures.Path);
                                using var shaderData = new ArcArchiveReader(shaderFile).OpenEntry(shaders.Entry);
                                using var textureData = new ArcArchiveReader(textureFile).OpenEntry(textures.Entry);
                                surface = ModelSurfaceReader.LoadMaterials(surface, shaderData, textureData, work.Token);
                            }
                            catch (Exception error) when (IsReadError(error)) { note = $"Materials unavailable: {error.Message}"; }
                        }
                        if (surface.Textures.Count == 0 && note is null) note = "No matching model textures decoded.";
                        return result with { Model = surface, Note = note };
                    }
                    if (suffix is ".jpg" or ".jpeg") return result with { Image = bytes };
                    var decoded = await PreviewProviderRouter.Select(format)
                        .LoadAsync(new(bytes, file.Entry.Name, format), work.Token);
                    return result with { Image = decoded.Png ?? (format.Kind == AssetKind.Image ? bytes : null), Note = decoded.Detail };

                    SourceFile? FindNeighbor(string name) => neighbors.FirstOrDefault(candidate =>
                        string.Equals(Path.GetFileName(candidate.Entry.Name), name, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(Path.GetDirectoryName(candidate.Entry.Name),
                            Path.GetDirectoryName(parentArchive?.Entry.Name), StringComparison.OrdinalIgnoreCase));
                }, work.Token);
                if (work.IsCancellationRequested || host.IsDisposed) return;
                selectedVideoExtension = result.VideoExtension;
                selectedSourcePreview = result;
                sourceSelectionMessage = $"{file.Entry.Name}\r\n{file.Entry.Size:N0} bytes\r\nSource: {file.Path}";
                status.Text = result.Note ?? result.Format;
                if (result.Model is { } surface)
                {
                    model.SetModel(surface);
                    model.BringToFront();
                }
                else if (result.Video is { } video)
                {
                    status.Text = "Decoding video preview…";
                    await media.LoadAsync(video, work.Token, result.VideoExtension);
                    if (work.IsCancellationRequested || host.IsDisposed) return;
                    status.Text = media.Info;
                }
                else if (result.Image is { } bytes)
                {
                    using var stream = new MemoryStream(bytes, writable: false);
                    using var decoded = Image.FromStream(stream);
                    var bitmap = new Bitmap(decoded);
                    if (result.IsTexture)
                    {
                        bitmap.RotateFlip(RotateFlipType.RotateNoneFlipY);
                        textureFlipped = true;
                        flipTexture.Text = "Flip V ✓";
                    }
                    image.Image = bitmap;
                    if (result.IsTexture) ApplySourceTextureScale();
                }
                UpdateSourceView();
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (IsReadError(error))
            {
                if (!host.IsDisposed && !work.IsCancellationRequested)
                {
                    details.AppendText("\r\n" + error.Message);
                    sourceSelectionMessage = details.Text;
                    status.Text = error.Message;
                    UpdateSourceView();
                }
            }
            finally
            {
                if (ReferenceEquals(selection, work)) selection = null;
                work.Dispose();
            }
        };

        export.Click += async (_, _) =>
        {
            if (exporting || tree.SelectedNode?.Tag is not SourceFile file) return;
            string name = Path.GetFileName(file.Entry.Name);
            string? extension = selectedVideoExtension;
            if (extension is null)
            {
                try
                {
                    using var physical = File.OpenRead(file.Path);
                    using var payload = new ArcArchiveReader(physical).OpenEntry(file.Entry);
                    byte[] prefix = new byte[(int)Math.Min(payload.Length, 64)];
                    payload.ReadExactly(prefix);
                    extension = VideoExtension(name, prefix);
                }
                catch (Exception error) when (IsReadError(error))
                {
                    status.Text = error.Message;
                    return;
                }
            }
            bool keepMovieSourceExtension = extension == ".bik" && Path.GetExtension(name).Equals(".smo", StringComparison.OrdinalIgnoreCase);
            if (extension is not null && !keepMovieSourceExtension && !Path.GetExtension(name).Equals(extension, StringComparison.OrdinalIgnoreCase) &&
                !(extension == ".mpg" && Path.GetExtension(name).Equals(".mpeg", StringComparison.OrdinalIgnoreCase)))
                name += extension;
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            using var picker = new SaveFileDialog { FileName = name, AddExtension = false,
                OverwritePrompt = false, Title = "Export original source bytes" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            exporting = true;
            export.Enabled = false;
            string destination = picker.FileName;
            try
            {
                await Task.Run(async () =>
                {
                    using var physical = File.OpenRead(file.Path);
                    using var payload = new ArcArchiveReader(physical).OpenEntry(file.Entry);
                    string stage = Path.Combine(Path.GetDirectoryName(destination)!, $".gizmo-export-{Guid.NewGuid():N}.tmp");
                    try
                    {
                        using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write))
                        {
                            await payload.CopyToAsync(output, lifetimeToken);
                            if (output.Length != file.Entry.Size) throw new IOException("The source was truncated during export.");
                        }
                        lifetimeToken.ThrowIfCancellationRequested();
                        File.Move(stage, destination);
                    }
                    finally { File.Delete(stage); }
                }, lifetimeToken);
                if (!host.IsDisposed) status.Text = $"Exported {file.Entry.Size:N0} bytes to {destination}";
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (IsReadError(error))
            {
                if (!host.IsDisposed) status.Text = error.Message;
            }
            finally
            {
                exporting = false;
                if (!host.IsDisposed) export.Enabled = tree.SelectedNode?.Tag is SourceFile;
            }
        };

        host.VisibleChanged += (_, _) => { if (!host.Visible) media.PauseForNavigation(); };
        split.Disposed += (_, _) =>
        {
            lifetime.Cancel();
            lifetime.Dispose();
            image.Image?.Dispose();
            media.Dispose();
            sourceViewToolTips.Dispose();
            flipTexture.Dispose();
        };
        rootNode.Expand();
    }
}
