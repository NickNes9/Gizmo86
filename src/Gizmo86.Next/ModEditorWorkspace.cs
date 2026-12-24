using Gizmo86.Core.Models;
using System.Text;
using System.Text.Json;
using Gizmo86.Core.Mods;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Textures;

sealed partial class Workspace
{
    Action? refreshModEditor;

    void OpenModEditor()
    {
        LoadModsWorkspaceSettings();
        pageHost.AutoScroll = false;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new(Dips(12)) };
        root.ColumnStyles.Add(new(SizeType.Absolute, Dips(270)));
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.AutoSize));
        pageHost.Controls.Add(root);
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new(0, 0, 0, Dips(8)) };
        root.Controls.Add(toolbar, 0, 0);
        root.SetColumnSpan(toolbar, 2);
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, AutoScroll = true,
            Margin = new(0, 0, Dips(14), 0) };
        root.Controls.Add(left, 0, 1);
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        right.RowStyles.Add(new(SizeType.AutoSize));
        right.RowStyles.Add(new(SizeType.Percent, 100));
        root.Controls.Add(right, 1, 1);
        var rowActions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink };
        right.Controls.Add(rowActions, 0, 0);
        var list = new TreeView { Dock = DockStyle.Fill, HideSelection = false, BackColor = PanelColor,
            ForeColor = Ink, BorderStyle = BorderStyle.None, AccessibleName = "Project file tree", AllowDrop = true };
        var browserSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal,
            SplitterWidth = Dips(6), BorderStyle = BorderStyle.None };
        right.Controls.Add(browserSplit, 0, 1);
        var fileHost = new Panel { Dock = DockStyle.Fill };
        var dropHint = new Label { Text = "Drop files or a project folder here", Dock = DockStyle.Bottom,
            Height = Dips(32), TextAlign = ContentAlignment.MiddleCenter, ForeColor = Muted, AllowDrop = true };
        fileHost.Controls.Add(list); fileHost.Controls.Add(dropHint);
        browserSplit.Panel2.Controls.Add(fileHost);
        browserSplit.SizeChanged += InitialBrowserSplit;
        void InitialBrowserSplit(object? sender, EventArgs e)
        {
            if (browserSplit.Height < Dips(260)) return;
            browserSplit.SizeChanged -= InitialBrowserSplit;
            browserSplit.SplitterDistance = Math.Max(Dips(90), browserSplit.Height * 3 / 5);
        }
        var previewHost = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        previewHost.RowStyles.Add(new(SizeType.AutoSize)); previewHost.RowStyles.Add(new(SizeType.Percent, 100));
        previewHost.RowStyles.Add(new(SizeType.AutoSize));
        browserSplit.Panel1.Controls.Add(previewHost);
        var previewBar = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        var saveText = ButtonFor("Apply JSON", null, Dips(110));
        previewBar.Controls.Add(saveText);
        var previewName = new Label { AutoSize = true, ForeColor = Muted, Margin = new(8,8,0,0) };
        previewBar.Controls.Add(previewName);
        previewHost.Controls.Add(previewBar, 0, 0);
        var previewSurface = new Panel { Dock = DockStyle.Fill, BackColor = Surface };
        var picture = new AssetImagePreview { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Surface };
        var model = new ModelViewport { Dock = DockStyle.Fill, Visible = false };
        var textPreview = new V3TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both, Visible = false };
        previewSurface.Controls.Add(picture); previewSurface.Controls.Add(model); previewSurface.Controls.Add(textPreview);
        previewHost.Controls.Add(previewSurface, 0, 1);
        var status = new Label { Dock = DockStyle.Top, AutoSize = true, ForeColor = Muted, Margin = new(0, Dips(6), 0, 0) };
        var media = new AssetMediaTransport(picture, (label, action) => ButtonFor(label, action, Dips(78)),
            message => status.Text = message);
        media.Controls.Dock = DockStyle.Fill;
        previewHost.Controls.Add(media.Controls, 0, 2);
        root.Controls.Add(status, 0, 2);
        root.SetColumnSpan(status, 2);

        var projectPath = new Label { Text = "New project", AutoSize = false, Height = Dips(42),
            Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Muted, AutoEllipsis = true };
        left.Controls.Add(projectPath);
        V3TextBox Field(string label, string value = "", bool multiline = false)
        {
            left.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Muted,
                Margin = new(0, Dips(10), 0, Dips(3)) });
            var field = new V3TextBox { Dock = DockStyle.Top, AccessibleName = label, Text = value, Multiline = multiline };
            if (multiline) field.Height = Dips(100);
            left.Controls.Add(field);
            return field;
        }
        var name = Field("Mod name", "New mod");
        var author = Field("Author", "Local");
        var version = Field("Version", "1.0");
        var description = Field("Description", "Asset edits", true);
        var summary = new Label { AutoSize = true, ForeColor = Muted, Margin = new(0, Dips(12), 0, 0) };
        left.Controls.Add(summary);

        var target = new V3TextBox { Width = Dips(165), PlaceholderText = "Original ARC entry", AccessibleName = "Target entry for selected file" };
        var map = ButtonFor("Assign asset", () => { }, 110);
        var replace = ButtonFor("Replace file…", () => { }, 125);
        var export = ButtonFor("Export file…", () => { }, 120);
        var remove = ButtonFor("Remove", () => { }, 85);
        rowActions.Controls.AddRange([target, map, replace, export, remove]);
        var create = ButtonFor("New", () => { }, 75);
        var openFolder = ButtonFor("Load directory…", () => { }, 150);
        var openPackage = ButtonFor("Open .croc…", () => { }, 130);
        var addFiles = ButtonFor("Add files…", () => { }, 115);
        var pack = ButtonFor("Save .croc…", () => { }, 135);
        toolbar.Controls.AddRange([create, openFolder, openPackage, addFiles, pack]);
        CrocProject project = new();
        bool busy = false, dirty = false, refreshing = false;
        string? directory = null;

        string? DataDirectory() => install?.IsPlausible == true ? Path.Combine(install.GameDirectory, "data") : null;
        string Destination() => usingDefaultModsDirectory ? DefaultModsDirectory : modsDirectory ?? DefaultModsDirectory;
        bool KnownError(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or
            CrocModPackageException or ArcFormatException or TxflException or ArgumentException or FormatException or
            System.Text.Json.JsonException or OverflowException;

        void RefreshRows()
        {
            if (root.IsDisposed) return;
            string? previous = list.SelectedNode?.Tag is CrocProjectRow old ? old.File : null;
            refreshing = true;
            list.BeginUpdate();
            try
            {
                list.Nodes.Clear();

                if (project.Manifest != null)
                {
                    list.Nodes.Add(new TreeNode("manifest.json") { Tag = "manifest" });
                    list.Nodes.Add(new TreeNode("README.md") { Tag = "readme" });
                }
                TreeNode? restore = null;
                foreach (var file in project.Rows)
                {
                    string[] parts = file.ContributionId != null || file.IsProjectFile
                        ? file.File.Split('/') : ["Unassigned", Path.GetFileName(file.File)];
                    TreeNodeCollection parent = list.Nodes;
                    foreach (string folder in parts.Take(parts.Length - 1))
                    {
                        TreeNode? child = parent.Cast<TreeNode>().FirstOrDefault(n => n.Tag == null && n.Text == folder);
                        if (child == null) { child = new TreeNode(folder); parent.Add(child); }
                        parent = child.Nodes;
                    }
                    var node = new TreeNode(parts[^1]) { Tag = file, ToolTipText = file.Status + (file.Target.Length > 0 ? " · " + file.Target : "") };
                    if (file.ContributionId == null && !file.IsProjectFile) node.ForeColor = Muted;
                    parent.Add(node);
                    if (file.File == previous) restore = node;
                }

                if (restore != null) list.SelectedNode = restore;
                int included = project.Rows.Count(r => r.ContributionId != null || r.IsProjectFile);
                summary.Text = $"{included} included · {project.Rows.Count - included} unassigned";
                projectPath.Text = project.PackagePath ?? directory ?? "New project";
                pack.Enabled = included > 0;
            }
            finally { list.EndUpdate(); refreshing = false; }
        }

        void ReadMetadata()
        {
            refreshing = true;
            var manifest = project.Manifest;
            name.Text = manifest?.Name ?? (directory != null ? Path.GetFileName(directory) : "New mod");
            author.Text = manifest?.Author ?? "Local";
            version.Text = manifest?.Version ?? "1.0";
            description.Text = manifest?.Description ?? "Asset edits";
            refreshing = false;
        }
        foreach (var field in new[] { name, author, version, description })
            field.TextChanged += (_, _) => { if (!refreshing) dirty = true; };

        CrocProjectRow? Selected() => list.SelectedNode?.Tag as CrocProjectRow;
        CrocProjectRow? textRow = null;
        bool textDirty = false, settingText = false, editingReadme = false;
        CancellationTokenSource? previewRequest = null;
        bool CommitText()
        {
            if (!textDirty) return true;
            try
            {
                if (editingReadme) project.UpdateReadme(textPreview.Text);
                else if (textRow == null) return false;
                else if (textRow.IsProjectFile) project.UpdateProjectText(textRow, textPreview.Text);
                else if (textRow.ContributionId is string id) project.UpdateStructured(id, textPreview.Text);
                else return false;
                dirty = true; textDirty = false; status.Text = "JSON applied to project."; return true;
            }
            catch (Exception e) when (KnownError(e)) { status.Text = e.Message; return false; }
        }
        textPreview.TextChanged += (_, _) => { if (!settingText && !textPreview.ReadOnly) textDirty = true; };
        saveText.Text = "Apply text";
        saveText.Click += (_, _) => CommitText();
        list.BeforeSelect += (_, e) => { if (!refreshing && !CommitText()) e.Cancel = true; };
        async Task ShowSelected()
        {
            previewRequest?.Cancel(); previewRequest?.Dispose();
            var request = previewRequest = new CancellationTokenSource();
            media.Reset(); model.SetModel(null);
            var prior = picture.Image; picture.Image = null; prior?.Dispose();
            picture.Visible = model.Visible = textPreview.Visible = false;
            saveText.Visible = false; textRow = null; textDirty = false; editingReadme = false;
            var row = Selected();
            map.Enabled = row is { ContributionId: null, IsProjectFile: false, InputPath: not null };
            target.Visible = map.Visible = map.Enabled;
            replace.Enabled = row?.ContributionId != null && project.Manifest?.Contributions.Any(c => c.Id == row.ContributionId && c.Type is "model-obj" or "texture-png") == true;
            export.Enabled = row?.ContributionId != null || row?.IsProjectFile == true;
            remove.Enabled = row != null;
            previewName.Text = row?.Target ?? "";
            settingText = true;
            try
            {
                if (row == null)
                {
                    if (list.SelectedNode?.Tag as string == "readme")
                    {
                        editingReadme = true; textPreview.ReadOnly = false; textPreview.Text = project.ReadReadme();
                        textPreview.Visible = true; textPreview.BringToFront(); saveText.Visible = true;
                        previewName.Text = "README.md";
                    }
                    else if (list.SelectedNode?.Tag as string == "manifest" && project.Manifest is { } manifest)
                    {
                        textPreview.ReadOnly = true; textPreview.Text = JsonSerializer.Serialize(manifest,
                            new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
                        textPreview.Visible = true; previewName.Text = "manifest.json";
                    }
                    return;
                }
                string ext = Path.GetExtension(row.File).ToLowerInvariant();
                byte[] bytes;
                if (row.ContributionId == null && !row.IsProjectFile)
                {
                    if (row.InputPath == null || ext is not (".png" or ".obj")) { previewName.Text = row.Status; return; }
                    Gizmo86.Core.GameSettings.OwnedDisplayPreparation.EnsureOrdinaryPath(row.InputPath);
                    using var input = File.OpenRead(row.InputPath);
                    if (input.Length is <= 0 or > 32 * 1024 * 1024) throw new InvalidDataException("Preview exceeds 32 MiB.");
                    bytes = new byte[(int)input.Length]; input.ReadExactly(bytes);
                    previewName.Text = "Unassigned · " + row.Status;
                }
                else bytes = row.IsProjectFile ? project.ReadProjectFile(row) : project.ReadContribution(row.ContributionId!, 32 * 1024 * 1024);
                if (ext is ".json" or ".txt" or ".md")
                {
                    if (bytes.Length > 1024 * 1024) { previewName.Text = "Text preview exceeds 1 MiB."; return; }
                    textPreview.ReadOnly = !(row.IsProjectFile || project.Manifest!.Contributions.Any(c =>
                        c.Id == row.ContributionId && c.Type is "placements" or "level-portal" or "treasure-scale"));
                    textPreview.Text = Encoding.UTF8.GetString(bytes); textPreview.Visible = true; textPreview.BringToFront();
                    textRow = row; saveText.Visible = !textPreview.ReadOnly;
                }
                else if (ext == ".png")
                {
                    using var stream = new MemoryStream(bytes);
                    using var decoded = Image.FromStream(stream, false, true);
                    if ((long)decoded.Width * decoded.Height > 32L * 1024 * 1024) throw new InvalidDataException("Image exceeds preview budget.");
                    picture.Image = new Bitmap(decoded); picture.Visible = true; picture.BringToFront();
                }
                else if (ext == ".obj")
                {
                    var surface = await Task.Run(() => ProjectObjPreview.Read(bytes, Path.GetFileName(row.File)), request.Token);
                    if (request.IsCancellationRequested || root.IsDisposed) return;
                    model.SetModel(surface); model.Visible = true; model.BringToFront();
                }
                else if (ext is ".wav" or ".geb")
                {
                    picture.Visible = true; picture.BringToFront();
                    await media.LoadAudioAsync(bytes, request.Token);
                    if (!request.IsCancellationRequested) previewName.Text = media.Info;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (KnownError(e) || e is System.Runtime.InteropServices.ExternalException)
            { if (!request.IsCancellationRequested && !root.IsDisposed) previewName.Text = "Preview unavailable: " + e.Message; }
            finally { settingText = false; }
        }
        list.AfterSelect += async (_, _) => { if (!refreshing) await ShowSelected(); };
        async Task Run(Func<Task> work)
        {
            if (busy) return;
            busy = true;
            toolbar.Enabled = rowActions.Enabled = left.Enabled = list.Enabled = false;
            try { await work(); }
            catch (Exception e) when (KnownError(e)) { if (!root.IsDisposed) status.Text = e.Message; }
            finally
            {
                busy = false;
                if (!root.IsDisposed)
                {
                    toolbar.Enabled = rowActions.Enabled = left.Enabled = list.Enabled = true;
                    RefreshRows();
                }
                else project.Dispose();
            }
        }

        async Task<bool> MayReplaceProject() => !dirty ||
            await ConfirmInlineAsync("Discard the unsaved project changes?", "Discard changes");

        async Task LoadPath(string path)
        {
            if (busy || !await MayReplaceProject()) return;
            string? data = DataDirectory();
            await Run(async () =>
            {
                status.Text = "Loading project…";
                bool isDirectory = Directory.Exists(path);
                var next = await Task.Run(() =>
                {
                    if (!isDirectory || File.Exists(Path.Combine(path, "manifest.json"))) return CrocProject.Open(path, data);
                    if (data == null) throw new InvalidDataException("Select a PC game to validate the directory files.");
                    var staged = new CrocProject();
                    try
                    {
                        var files = Directory.EnumerateFiles(path, "*", new EnumerationOptions
                        { RecurseSubdirectories = true, MaxRecursionDepth = 8, AttributesToSkip = FileAttributes.ReparsePoint })
                            .Take(4097).ToArray();
                        if (files.Length > 4096) throw new InvalidDataException("Directory exceeds 4096 files.");
                        foreach (var file in files)
                        {
                            if (Path.GetExtension(file).ToLowerInvariant() is ".json" or ".txt" or ".md" or ".wav" or ".geb")
                                staged.AddProjectFile(file, Path.GetRelativePath(path, file));
                            else staged.Import(file, data);
                        }
                        return staged;
                    }
                    catch { staged.Dispose(); throw; }
                });
                if (root.IsDisposed) { next.Dispose(); return; }
                project.Dispose();
                project = next;
                directory = isDirectory ? path : null;
                dirty = isDirectory;
                ReadMetadata();
                if (isDirectory && !File.Exists(Path.Combine(path, "manifest.json")))
                {
                    refreshing = true;
                    name.Text = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
                    refreshing = false;
                }
                status.Text = "Project loaded.";
            });
        }

        async Task ImportFiles(string[] files, string? entry = null, CrocProjectRow? selected = null)
        {
            if (DataDirectory() is not string data) { status.Text = "Select a PC game installation."; return; }
            await Run(async () =>
            {
                status.Text = "Validating assets…";
                await Task.Run(() => { foreach (string file in files)
                {
                    if (selected == null && Path.GetExtension(file).ToLowerInvariant() is ".json" or ".txt" or ".md" or ".wav" or ".geb")
                        project.AddProjectFile(file);
                    else project.Import(file, data, entry, selected);
                } });
                dirty = true;
                if (!root.IsDisposed) status.Text = "Validation complete.";
            });
        }

        create.Click += async (_, _) =>
        {
            if (!await MayReplaceProject()) return;
            project.Dispose(); project = new CrocProject(); directory = null; dirty = false;
            ReadMetadata(); RefreshRows(); status.Text = "";
        };
        openFolder.Click += async (_, _) =>
        {
            using var picker = new FolderBrowserDialog { Description = "Load a directory containing mod assets", SelectedPath = directory ?? "" };
            if (picker.ShowDialog(this) == DialogResult.OK) await LoadPath(picker.SelectedPath);
        };
        openPackage.Click += async (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = "Gizmo86 mod project|*.croc" };
            if (picker.ShowDialog(this) == DialogResult.OK) await LoadPath(picker.FileName);
        };
        addFiles.Click += async (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = "Mod and project files|*.obj;*.png;*.json;*.txt;*.md;*.wav;*.geb|All files|*.*", Multiselect = true };
            if (picker.ShowDialog(this) == DialogResult.OK) await ImportFiles(picker.FileNames);
        };
        foreach (var dropControl in new Control[] { list, dropHint })
        {
        dropControl.DragEnter += (_, e) => e.Effect = !busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true
            ? DragDropEffects.Copy : DragDropEffects.None;
        dropControl.DragDrop += async (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is not string[] paths) return;
            if (paths.Length == 1 && (Directory.Exists(paths[0]) || paths[0].EndsWith(".croc", StringComparison.OrdinalIgnoreCase)))
                await LoadPath(paths[0]);
            else await ImportFiles(paths.Where(File.Exists).ToArray());
        };
        }
        map.Click += async (_, _) =>
        {
            if (Selected() is { ContributionId: null, InputPath: string input } row && !string.IsNullOrWhiteSpace(target.Text))
                await ImportFiles([input], target.Text.Trim(), row);
        };
        replace.Click += async (_, _) =>
        {
            if (Selected() is not { ContributionId: not null } row) return;
            using var picker = new OpenFileDialog { Filter = "Mod assets|*.obj;*.png" };
            if (picker.ShowDialog(this) == DialogResult.OK) await ImportFiles([picker.FileName], null, row);
        };
        export.Click += (_, _) =>
        {
            if (Selected() is not { ContributionId: not null } row) return;
            using var picker = new SaveFileDialog { FileName = Path.GetFileName(row.File), OverwritePrompt = false };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try { project.Export(row, picker.FileName); status.Text = "Exported " + picker.FileName; }
            catch (Exception e) when (KnownError(e)) { status.Text = e.Message; }
        };
        remove.Click += (_, _) =>
        {
            if (Selected() is not {} row) return;
            try { project.Remove(row); dirty = true; RefreshRows(); }
            catch (Exception e) when (KnownError(e)) { status.Text = e.Message; }
        };
        pack.Click += async (_, _) =>
        {
            if (DataDirectory() is not string data) { status.Text = "Select a PC game installation."; return; }
            if (!CommitText()) return;
            if (project.Rows.Any(r => r.ContributionId == null && !r.IsProjectFile) &&
                !await ConfirmInlineAsync("Save the valid contributions and exclude the other files?", "Save valid files")) return;
            await Run(async () =>
            {
                string destination = Destination();
                Directory.CreateDirectory(destination);
                using var save = new SaveFileDialog
                {
                    Filter = "Gizmo86 mod project|*.croc", DefaultExt = "croc", AddExtension = true, OverwritePrompt = false,
                    InitialDirectory = project.PackagePath == null ? destination : Path.GetDirectoryName(project.PackagePath),
                    FileName = project.PackagePath == null ? string.Concat(name.Text.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".croc"
                        : Path.GetFileName(project.PackagePath)
                };
                if (save.ShowDialog(this) != DialogResult.OK) return;
                bool exists = File.Exists(save.FileName);
                if (exists && !await ConfirmInlineAsync("Replace this existing mod project?", "Replace mod")) return;
                string modName = name.Text.Trim(), modAuthor = author.Text.Trim(), modDescription = description.Text.Trim(), modVersion = version.Text.Trim();
                status.Text = "Validating and saving project…";
                await Task.Run(() => project.Save(save.FileName, data, modName, modAuthor, modDescription, modVersion, exists));
                dirty = false;
                if (!root.IsDisposed) status.Text = "Saved " + save.FileName;
            });
        };
        root.Disposed += (_, _) =>
        {
            previewRequest?.Cancel(); previewRequest?.Dispose(); media.Dispose();
            picture.Image?.Dispose();
            if (!busy) project.Dispose();
        };
        refreshModEditor = () =>
        {
            if (!busy && !root.IsDisposed && project.Rows.Count == 0 && !dirty &&
                lastCrocSourceFolder is string folder && File.Exists(Path.Combine(folder, "manifest.json")))
            {
                lastCrocSourceFolder = null;
                _ = LoadPath(folder);
            }
        };
        map.Enabled = replace.Enabled = export.Enabled = remove.Enabled = false;
        RefreshRows();
        refreshModEditor();
    }
}
