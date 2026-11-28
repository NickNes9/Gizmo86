using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Media;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Textures;

sealed partial class Workspace
{
    sealed record SourceFile(string Path, ArcEntry Entry);
    sealed record SourceFolder(string Path);
    sealed record SourceMovies(string Root);
    sealed record SourcePreview(string Format, AssetInspection Inspection, byte[]? Image = null,
        ModelSurface? Model = null, byte[]? Video = null, string? VideoExtension = null, string? Note = null);

    void OpenSourceAssets(string root)
    {
        pageHost.AutoScroll = false;
        var tree = new TreeView { Dock = DockStyle.Fill, BackColor = PanelColor, ForeColor = Ink,
            HideSelection = false, AccessibleName = "Source files, disc images and archives" };
        var details = new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
            ScrollBars = ScrollBars.Both, BackColor = PanelColor, ForeColor = Ink };
        var image = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
        var model = new ModelViewport { Dock = DockStyle.Fill, Visible = false };
        var views = new TabControl { Dock = DockStyle.Fill };
        var preview = new TabPage("Preview") { BackColor = Surface };
        var info = new TabPage("File details") { BackColor = PanelColor };
        preview.Controls.Add(image);
        preview.Controls.Add(model);
        info.Controls.Add(details);
        views.TabPages.AddRange([info, preview]);
        var status = new Label { Dock = DockStyle.Bottom, Height = Dips(29), ForeColor = Muted, AutoEllipsis = true,
            Text = root };
        var media = new AssetMediaTransport(preview, image, (label, action) => ButtonFor(label, action, Dips(78)),
            Dips(180), message => status.Text = message);
        preview.Controls.Add(media.Controls);
        media.Controls.BringToFront();
        var export = ButtonFor("Export original…", null, Dips(155));
        export.Enabled = false;
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        toolbar.Controls.Add(export);
        var split = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = Dips(5) };
        split.Panel1.Controls.Add(tree);
        split.Panel2.Controls.Add(views);
        var host = pageHost;
        host.Controls.Add(split);
        host.Controls.Add(status);
        host.Controls.Add(toolbar);
        var lifetime = new CancellationTokenSource();
        CancellationToken lifetimeToken = lifetime.Token;
        CancellationTokenSource? selection = null;
        var rootNode = new TreeNode(root) { Tag = new SourceFolder(root) };
        rootNode.Nodes.Add("Loading…");
        var movieNode = new TreeNode("Movies") { Tag = new SourceMovies(root) };
        movieNode.Nodes.Add("Loading…");
        tree.Nodes.Add(movieNode);
        tree.Nodes.Add(rootNode);
        bool exporting = false;
        string? selectedVideoExtension = null;

        static bool IsDisc(string name) => Path.GetExtension(name).ToLowerInvariant() is ".bin" or ".iso";
        static bool IsArchive(string name) => name.EndsWith(".arc", StringComparison.OrdinalIgnoreCase);

        static string? VideoExtension(string name, ReadOnlySpan<byte> prefix)
        {
            if (prefix.Length >= 16 && prefix.Slice(12, 4).SequenceEqual("xobX"u8)) return ".xmv";
            if (BinkReader.IsBink(prefix) && BinkReader.Read(prefix) is { Width: > 4, Height: > 4 }) return ".bik";
            if (prefix is [0, 0, 1, 0xBA, ..])
                return Path.GetExtension(name).Equals(".pss", StringComparison.OrdinalIgnoreCase) ? ".pss" : ".mpg";
            return null;
        }

        static TreeNode FileNode(SourceFile file, bool physical)
        {
            var node = new TreeNode(file.Entry.Name) { Tag = file };
            if (IsArchive(file.Entry.Name) || physical && IsDisc(file.Entry.Name)) node.Nodes.Add("Loading…");
            return node;
        }

        static bool IsReadError(Exception error) => error is IOException or UnauthorizedAccessException or
            InvalidDataException or ArcFormatException or ArgumentException or OverflowException or
            TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception or TxflException;

        static TreeNode[] ListChildren(object? item, CancellationToken token)
        {
            if (item is SourceMovies movies) return FindSourceMovies(movies.Root, token);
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
                    children.Add(FileNode(new(path, new(Path.GetFileName(path), 0, new FileInfo(path).Length, 0, 0)), true));
                }
                return children.ToArray();
            }

            if (item is not SourceFile file) return [];
            using var physical = File.OpenRead(file.Path);
            using var payload = new ArcArchiveReader(physical).OpenEntry(file.Entry);
            IReadOnlyList<ArcEntry> entries = IsArchive(file.Entry.Name)
                ? new ArcArchiveReader(payload, allowUnsortedEntries: true).Read(file.Entry.Name).Entries
                : DiscFileCatalog.Read(payload, token);
            return entries.OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .Select(entry => FileNode(new(file.Path, entry with { Offset = checked(file.Entry.Offset + entry.Offset) }), false))
                .ToArray();
        }

        void ShowContainerDetails(SourceFile file, string message)
        {
            string kind = IsArchive(file.Entry.Name) ? "ARC archive" : "Disc image";
            details.Text = $"{file.Entry.Name}\r\n{kind} · {file.Entry.Size:N0} bytes\r\nSource: {file.Path}\r\n\r\n{message}";
            status.Text = message;
            views.SelectedTab = info;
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
                else if (tree.SelectedNode == node && node.Tag is SourceMovies)
                    status.Text = $"{children.Count(child => child.Tag is SourceFile):N0} movies found.";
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
            model.Visible = false;
            model.SetModel(null);
            var oldImage = image.Image;
            image.Image = null;
            oldImage?.Dispose();
            export.Enabled = !exporting && args.Node?.Tag is SourceFile;
            if (args.Node?.Tag is not SourceFile file)
            {
                if (args.Node?.Tag is SourceMovies)
                {
                    views.SelectedTab = info;
                    details.Text = "Select a movie to preview it or export the original video.";
                    args.Node.Expand();
                    return;
                }
                details.Text = "Expand a folder, disc image or ARC archive to browse its files.";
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
            SourceFile? parentArchive = args.Node.Parent?.Tag as SourceFile;
            var neighbors = args.Node.Parent?.Parent?.Nodes.Cast<TreeNode>().Select(node => node.Tag)
                .OfType<SourceFile>().ToArray() ?? [];
            details.Text = $"{file.Entry.Name}\r\n{file.Entry.Size:N0} bytes\r\nSource: {file.Path}";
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
                    bool isModel = format.Kind == AssetKind.Model ||
                        string.Equals(Path.GetFileName(parentArchive?.Entry.Name), "models.arc", StringComparison.OrdinalIgnoreCase);
                    var result = new SourcePreview(format.Name, inspection);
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
                status.Text = result.Note ?? result.Format;
                details.AppendText($"\r\nFormat: {result.Format}\r\n{result.Note}\r\nFirst {Math.Min(file.Entry.Size, AssetInspection.PrefixLimit):N0} bytes\r\n\r\n{result.Inspection.Hex}\r\n{result.Inspection.Text}");
                if (result.Model is { } surface)
                {
                    model.SetModel(surface);
                    model.Visible = true;
                    model.BringToFront();
                    views.SelectedTab = preview;
                }
                else if (result.Video is { } video)
                {
                    status.Text = "Decoding video preview…";
                    await media.LoadAsync(video, work.Token, result.VideoExtension);
                    if (work.IsCancellationRequested || host.IsDisposed) return;
                    views.SelectedTab = preview;
                    status.Text = media.Info;
                }
                else if (result.Image is { } bytes)
                {
                    using var stream = new MemoryStream(bytes, writable: false);
                    using var decoded = Image.FromStream(stream);
                    image.Image = new Bitmap(decoded);
                    views.SelectedTab = preview;
                }
                else views.SelectedTab = info;
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (IsReadError(error))
            {
                if (!host.IsDisposed && !work.IsCancellationRequested)
                {
                    details.AppendText("\r\n" + error.Message);
                    status.Text = error.Message;
                    views.SelectedTab = info;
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
            if (extension is not null && !Path.GetExtension(name).Equals(extension, StringComparison.OrdinalIgnoreCase) &&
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

        views.SelectedIndexChanged += (_, _) =>
        {
            if (views.SelectedTab != preview) media.PauseForNavigation();
        };
        host.VisibleChanged += (_, _) => { if (!host.Visible) media.PauseForNavigation(); };
        host.Disposed += (_, _) =>
        {
            lifetime.Cancel();
            lifetime.Dispose();
            image.Image?.Dispose();
            media.Dispose();
        };
        rootNode.Expand();

        static TreeNode[] FindSourceMovies(string root, CancellationToken token)
        {
            var results = new List<TreeNode>();
            var warnings = new List<TreeNode>();
            var options = new EnumerationOptions { RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            foreach (string path in Directory.EnumerateFiles(root, "*", options))
            {
                token.ThrowIfCancellationRequested();
                string relative = Path.GetRelativePath(root, path);
                try
                {
                    using var physical = File.OpenRead(path);
                    var file = new ArcEntry(Path.GetFileName(path), 0, physical.Length, 0, 0);
                    if (IsDisc(relative) && LooksLikeDisc(physical))
                    {
                        foreach (ArcEntry entry in DiscFileCatalog.Read(physical, token))
                            Inspect(physical, path, entry, $"{relative} / {entry.Name}");
                    }
                    else Inspect(physical, path, file, relative);
                }
                catch (Exception error) when (IsReadError(error))
                {
                    warnings.Add(new TreeNode($"Could not scan {relative}: {error.Message}"));
                }
            }
            if (results.Count == 0) results.Add(new TreeNode("No movies found"));
            return results.OrderBy(node => node.Text, StringComparer.OrdinalIgnoreCase).Concat(warnings).ToArray();

            void Inspect(Stream physical, string path, ArcEntry file, string label)
            {
                token.ThrowIfCancellationRequested();
                using var payload = new ArcArchiveReader(physical).OpenEntry(file);
                AddIfMovie(payload, path, file, label);
                if (!IsArchive(file.Name)) return;
                var archive = new ArcArchiveReader(payload, allowUnsortedEntries: true);
                foreach (ArcEntry entry in archive.Read(file.Name).Entries)
                {
                    token.ThrowIfCancellationRequested();
                    using Stream data = archive.OpenEntry(entry);
                    AddIfMovie(data, path, entry with { Offset = checked(file.Offset + entry.Offset) },
                        $"{label} / {entry.Name}");
                }
            }

            void AddIfMovie(Stream data, string path, ArcEntry file, string label)
            {
                Span<byte> prefix = stackalloc byte[(int)Math.Min(data.Length, 64)];
                data.ReadExactly(prefix);
                if (VideoExtension(file.Name, prefix) is { } extension)
                    results.Add(new TreeNode($"{label}  ({extension[1..].ToUpperInvariant()})")
                    {
                        Tag = new SourceFile(path, file)
                    });
            }

            static bool LooksLikeDisc(Stream source)
            {
                if (source.Length < 33L * 2048) return false;
                Span<byte> signature = stackalloc byte[20];
                source.Position = 32L * 2048;
                source.ReadExactly(signature);
                if (signature.SequenceEqual("MICROSOFT*XBOX*MEDIA"u8)) return true;
                source.Position = 16L * 2048 + 1;
                source.ReadExactly(signature[..5]);
                return signature[..5].SequenceEqual("CD001"u8);
            }
        }
    }
}
