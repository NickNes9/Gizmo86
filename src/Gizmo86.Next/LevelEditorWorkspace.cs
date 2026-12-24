using System.Numerics;
using System.Text.Json;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;

sealed partial class Workspace
{
    sealed record EditorProject(string Format, int SchemaVersion, string? GameDataDirectory,
        string? Category, string? Archive, string? Asset, EditorTransform Transform, bool GridVisible,
        EditorGridPlane GridPlane, float GridRotateX = 0, float GridRotateY = 0, float GridRotateZ = 0);
    enum EditorGridPlane { XY, XZ, YZ }
    sealed record EditorTransform(float MoveX, float MoveY, float MoveZ,
        float RotateX, float RotateY, float RotateZ, float ScaleX, float ScaleY, float ScaleZ);

    void OpenLegacyLevelModelPreview()
    {
        pageHost.AutoScroll = false;
        pageHost.Padding = Padding.Empty;
        string? dataDirectory = install?.IsPlausible == true
            ? Path.Combine(install.GameDirectory, "data") : null;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Surface, Margin = Padding.Empty, Padding = Padding.Empty };
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        var split = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = Dips(6), BackColor = Surface,
            BorderStyle = BorderStyle.None, Margin = Padding.Empty,
            FixedPanel = FixedPanel.Panel1 };
        void SetInitialSplit(object? sender, EventArgs e)
        {
            int available = split.ClientSize.Width - split.SplitterWidth;
            if (available < Dips(200)) return;
            split.SizeChanged -= SetInitialSplit;
            split.SplitterDistance = Math.Min(Dips(300), available / 2);
        }
        split.SizeChanged += SetInitialSplit;
        root.Controls.Add(split, 0, 1);
        var browser = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new(Dips(8)) };
        browser.RowStyles.Add(new(SizeType.AutoSize));
        browser.RowStyles.Add(new(SizeType.Percent, 100));
        var browserTitle = new Label { Text = "Asset library", AutoSize = true, ForeColor = Accent,
            Font = V3UiTheme.CreateFont(11, FontStyle.Bold), Margin = new(0, 0, 0, Dips(6)) };
        var tree = new TreeView { Dock = DockStyle.Fill, BackColor = PanelColor, ForeColor = Ink,
            BorderStyle = BorderStyle.None, HideSelection = false, AccessibleName = "Grouped game asset library" };
        browser.Controls.Add(browserTitle, 0, 0);
        browser.Controls.Add(tree, 0, 1);
        split.Panel1.Controls.Add(browser);

        var editor = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
            Padding = Padding.Empty, Margin = Padding.Empty, BackColor = Surface };
        editor.RowStyles.Add(new(SizeType.AutoSize));
        editor.RowStyles.Add(new(SizeType.Percent, 100));
        editor.RowStyles.Add(new(SizeType.AutoSize));
        split.Panel2.Controls.Add(editor);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new(0, 0, 0, Dips(6)) };
        var gridToggle = new V3CheckBox { Text = "Show grid", Checked = true, AutoSize = true,
            ForeColor = Ink, Margin = new(Dips(4), Dips(7), Dips(12), Dips(4)) };
        var gridPlane = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(142),
            AccessibleName = "3D grid plane" };
        gridPlane.Items.AddRange(["XY · floor", "XZ · wall", "YZ · wall"]);
        gridPlane.SelectedIndex = 0;
        var gridRotation = new Dictionary<string, NumericUpDown>(StringComparer.Ordinal);
        var gridTilt = new FlowLayoutPanel { AutoSize = true, WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight, Margin = new(0, Dips(2), Dips(4), 0) };
        gridTilt.Controls.Add(new Label { Text = "Grid tilt", AutoSize = true, ForeColor = Muted,
            Margin = new(Dips(2), Dips(7), Dips(3), 0) });
        foreach (string axis in new[] { "X", "Y", "Z" })
        {
            gridTilt.Controls.Add(new Label { Text = axis, AutoSize = true, ForeColor = Muted,
                Margin = new(Dips(2), Dips(7), 0, 0) });
            var angle = new NumericUpDown { Minimum = -360, Maximum = 360, Increment = 5,
                Width = Dips(58), AccessibleName = $"Grid tilt {axis} degrees", Margin = new(0, Dips(2), 0, 0) };
            gridRotation[axis] = angle;
            gridTilt.Controls.Add(angle);
        }
        var cameraHelp = new Label { Text = "Orbit: drag · Pan: right/middle drag · Zoom: wheel",
            AutoSize = true, ForeColor = Muted, Margin = new(Dips(4), Dips(8), Dips(8), 0) };
        var save = ButtonFor("Save project…", null, Dips(132));
        var fit = ButtonFor("Fit model", null, Dips(100));
        actions.Controls.AddRange([gridToggle, gridPlane, gridTilt, cameraHelp, fit, save]);
        actions.Dock = DockStyle.None;
        actions.Anchor = AnchorStyles.None;
        editor.SizeChanged += (_, _) => actions.MaximumSize = new Size(Math.Max(1, editor.ClientSize.Width), 0);
        editor.Controls.Add(actions, 0, 0);

        var viewport = new ModelViewport { Dock = DockStyle.Fill, Visible = true,
            AccessibleName = "Level editor 3D grid and asset preview" };
        editor.Controls.Add(viewport, 0, 1);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new(Dips(4)) };
        bottom.RowStyles.Add(new(SizeType.AutoSize));
        bottom.RowStyles.Add(new(SizeType.AutoSize));
        var status = new Label { Text = dataDirectory is null ? "Choose a PC game folder to browse its assets." : "Expand a category to browse assets.",
            AutoSize = true, ForeColor = Muted, Margin = new(0, 0, 0, Dips(5)), AutoEllipsis = true };
        var transforms = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true,
            Margin = new(0), Padding = new(0) };
        bottom.Controls.Add(status, 0, 0);
        bottom.Controls.Add(transforms, 0, 1);
        editor.Controls.Add(bottom, 0, 2);

        var fields = new Dictionary<string, NumericUpDown>(StringComparer.Ordinal);
        AddTransformGroup("Move", ["X", "Y", "Z"], fields);
        AddTransformGroup("Rotate", ["X", "Y", "Z"], fields);
        AddTransformGroup("Scale", ["X", "Y", "Z"], fields, initial: 1m);
        var apply = ButtonFor("Apply preview transform", null, Dips(172));
        transforms.Controls.Add(apply);

        AssetArchive? activeArchive = null;
        ArcEntry? selectedEntry = null;
        ModelSurface? sourceModel = null;
        string? activeCategory = null;
        var originalStates = new Dictionary<NumericUpDown, decimal>();
        foreach (var field in fields.Values) originalStates[field] = field.Value;

        void ResetTransform()
        {
            foreach (var field in fields.Values) field.Value = originalStates[field];
        }

        ModelSurface WithEditorPreview(ModelSurface source)
        {
            var transform = ReadTransform();
            Matrix4x4 matrix = Matrix4x4.CreateScale(transform.ScaleX, transform.ScaleY, transform.ScaleZ)
                * Matrix4x4.CreateRotationX(Degrees(transform.RotateX))
                * Matrix4x4.CreateRotationY(Degrees(transform.RotateY))
                * Matrix4x4.CreateRotationZ(Degrees(transform.RotateZ))
                * Matrix4x4.CreateTranslation(transform.MoveX, transform.MoveY, transform.MoveZ);
            var parts = source.Parts.Select(part => part with
            {
                Positions = part.Positions.Select(point => Vector3.Transform(point, matrix)).ToArray(),
                Normals = part.Normals?.Select(normal => Vector3.Normalize(Vector3.TransformNormal(normal,
                    Matrix4x4.CreateRotationX(Degrees(transform.RotateX)) * Matrix4x4.CreateRotationY(Degrees(transform.RotateY)) *
                    Matrix4x4.CreateRotationZ(Degrees(transform.RotateZ))))).ToArray()
            }).ToList();
            if (gridToggle.Checked)
                parts.Add(RotateEditorGridPart(CreateEditorGrid(source, (EditorGridPlane)gridPlane.SelectedIndex),
                    ReadGridRotation()));
            return source with { Parts = parts.ToArray(), Name = source.Name + " · editor preview" };
        }

        void ShowPreview()
        {
            if (sourceModel is null)
            {
                ModelSurface? emptyGrid = gridToggle.Checked
                    ? RotateEditorGrid(CreateEmptyEditorGrid((EditorGridPlane)gridPlane.SelectedIndex), ReadGridRotation())
                    : null;
                viewport.SetModel(emptyGrid);
                return;
            }
            viewport.SetModel(WithEditorPreview(sourceModel));
        }

        async Task LoadCategory(TreeNode node)
        {
            if (node.Tag is not AssetArchive archive) return;
            if (node.Nodes.Count == 1 && node.Nodes[0].Text == "Loading…")
            {
                node.Nodes.Clear();
                try
                {
                    status.Text = $"Reading {archive.Name} index…";
                    ArcEntry[] assets = await Task.Run(() =>
                    {
                        using var stream = File.OpenRead(archive.Path);
                        return new ArcArchiveReader(stream).Read().Entries.OrderBy(entry => entry.Name,
                            StringComparer.OrdinalIgnoreCase).ToArray();
                    });
                    if (tree.IsDisposed || node.TreeView is null) return;
                    foreach (ArcEntry asset in assets)
                    {
                        var child = new TreeNode(asset.Name) { Tag = (archive, asset) };
                        node.Nodes.Add(child);
                    }
                    status.Text = $"{archive.Name}: {assets.Length:N0} assets. Select a model to preview it; other formats are listed for future placement support.";
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArcFormatException)
                {
                    node.Nodes.Clear();
                    status.Text = $"Could not read {archive.Name}: {error.Message}";
                }
            }
        }

        tree.BeforeExpand += async (_, e) =>
        {
            if (e.Node is { } node) await LoadCategory(node);
        };
        tree.AfterSelect += async (_, e) =>
        {
            if (e.Node?.Tag is not ValueTuple<AssetArchive, ArcEntry> selected) return;
            activeArchive = selected.Item1;
            selectedEntry = selected.Item2;
            activeCategory = selected.Item1.Name;
            sourceModel = null;
            ShowPreview();
            ResetTransform();
            if (!string.Equals(selected.Item1.Name, "Models", StringComparison.OrdinalIgnoreCase) || dataDirectory is null)
            {
                status.Text = $"{selected.Item2.Name} · {selected.Item2.Size:N0} bytes. Preview placement currently supports decoded models.";
                return;
            }
            status.Text = $"Loading model {selected.Item2.Name}…";
            try
            {
                ModelSurface loaded = await Task.Run(() =>
                {
                    using var stream = File.OpenRead(selected.Item1.Path);
                    using var entryStream = new ArcArchiveReader(stream).OpenEntry(selected.Item2);
                    using var memory = new MemoryStream();
                    entryStream.CopyTo(memory);
                    return ModelSurfaceReader.Load(memory.ToArray(), dataDirectory, CancellationToken.None);
                });
                if (viewport.IsDisposed || !ReferenceEquals(selectedEntry, selected.Item2)) return;
                sourceModel = loaded;
                ShowPreview();
                status.Text = $"{selected.Item2.Name} · {loaded.TriangleCount:N0} triangles · preview only";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                ArcFormatException or ArgumentException or InvalidOperationException or OverflowException)
            {
                if (viewport.IsDisposed || !ReferenceEquals(selectedEntry, selected.Item2)) return;
                status.Text = $"Could not preview {selected.Item2.Name}: {error.Message}";
            }
        };

        gridToggle.CheckedChanged += (_, _) => ShowPreview();
        gridPlane.SelectedIndexChanged += (_, _) => ShowPreview();
        foreach (NumericUpDown angle in gridRotation.Values) angle.ValueChanged += (_, _) => ShowPreview();
        ShowPreview();
        apply.Click += (_, _) => ShowPreview();
        fit.Click += (_, _) => viewport.ResetCamera();
        save.Click += (_, _) =>
        {
            using var dialog = new SaveFileDialog { Filter = "Gizmo level editor project (*.gizmo-level.json)|*.gizmo-level.json|JSON file (*.json)|*.json",
                DefaultExt = "gizmo-level.json", AddExtension = true, FileName = "untitled-level.gizmo-level.json" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            var project = new EditorProject("gizmo86-level-editor-project", 1, dataDirectory,
                activeCategory, activeArchive?.Path, selectedEntry?.Name, ReadTransform(), gridToggle.Checked,
                (EditorGridPlane)gridPlane.SelectedIndex, (float)gridRotation["X"].Value,
                (float)gridRotation["Y"].Value, (float)gridRotation["Z"].Value);
            try
            {
                File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(project,
                    new JsonSerializerOptions { WriteIndented = true }));
                status.Text = "Project saved separately from the game files.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                status.Text = "Could not save project: " + error.Message;
            }
        };

        if (dataDirectory is not null)
        {
            foreach (var category in AssetCategory.All.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
            {
                string path = Path.Combine(dataDirectory, category.Archive);
                if (!File.Exists(path)) continue;
                var node = new TreeNode(category.Name) { Tag = new AssetArchive(category.Name, path) };
                node.Nodes.Add("Loading…");
                tree.Nodes.Add(node);
            }
        }
        if (tree.Nodes.Count == 0 && dataDirectory is not null)
            status.Text = "No supported PC ARC archives were found in this game's data folder.";
        pageHost.Controls.Add(root);

        void AddTransformGroup(string name, string[] axes, IDictionary<string, NumericUpDown> target, decimal initial = 0m)
        {
            var group = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight,
                Margin = new(Dips(2), Dips(1), Dips(8), Dips(2)), Padding = new(Dips(3)) };
            var caption = new Label { Text = name, AutoSize = true, ForeColor = Accent, Margin = new(Dips(2), Dips(7), Dips(4), 0) };
            group.Controls.Add(caption);
            foreach (string axis in axes)
            {
                string key = name + axis;
                group.Controls.Add(new Label { Text = axis, AutoSize = true, ForeColor = Muted, Margin = new(Dips(2), Dips(7), 0, 0) });
                var number = new NumericUpDown { DecimalPlaces = 2, Increment = 0.25m, Minimum = -100000,
                    Maximum = 100000, Value = initial, Width = Dips(74), Margin = new(0, Dips(2), Dips(3), 0),
                    AccessibleName = $"{name} {axis}" };
                if (name == "Rotate")
                {
                    number.Minimum = -36000;
                    number.Maximum = 36000;
                    number.Increment = 5;
                }
                target[key] = number;
                group.Controls.Add(number);
            }
            transforms.Controls.Add(group);
        }

        EditorTransform ReadTransform() => new((float)fields["MoveX"].Value, (float)fields["MoveY"].Value,
            (float)fields["MoveZ"].Value, (float)fields["RotateX"].Value, (float)fields["RotateY"].Value,
            (float)fields["RotateZ"].Value, (float)fields["ScaleX"].Value, (float)fields["ScaleY"].Value,
            (float)fields["ScaleZ"].Value);

        Vector3 ReadGridRotation() => new((float)gridRotation["X"].Value,
            (float)gridRotation["Y"].Value, (float)gridRotation["Z"].Value);

        static float Degrees(float value) => value * (MathF.PI / 180f);

        static ModelSurface RotateEditorGrid(ModelSurface model, Vector3 degrees) =>
            model with { Parts = model.Parts.Select(part => RotateEditorGridPart(part, degrees)).ToArray() };

        static SurfacePart RotateEditorGridPart(SurfacePart part, Vector3 degrees)
        {
            if (part.Positions.Length == 0 || degrees == Vector3.Zero) return part;
            Matrix4x4 rotation = Matrix4x4.CreateRotationX(Degrees(degrees.X)) *
                Matrix4x4.CreateRotationY(Degrees(degrees.Y)) * Matrix4x4.CreateRotationZ(Degrees(degrees.Z));
            Vector3 pivot = part.Positions.Aggregate(Vector3.Zero, (sum, point) => sum + point) / part.Positions.Length;
            Matrix4x4 aroundCenter = Matrix4x4.CreateTranslation(-pivot) * rotation * Matrix4x4.CreateTranslation(pivot);
            return part with
            {
                Positions = part.Positions.Select(point => Vector3.Transform(point, aroundCenter)).ToArray(),
                Normals = part.Normals?.Select(normal => Vector3.Normalize(Vector3.TransformNormal(normal, rotation))).ToArray()
            };
        }

        static SurfacePart CreateEditorGrid(ModelSurface model, EditorGridPlane plane)
        {
            var points = model.Parts.SelectMany(part => part.Positions)
                .Where(point => float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z)).ToArray();
            if (points.Length == 0) return new SurfacePart(0, [], [], []);
            Vector3 min = new(points.Min(p => p.X), points.Min(p => p.Y), points.Min(p => p.Z));
            Vector3 max = new(points.Max(p => p.X), points.Max(p => p.Y), points.Max(p => p.Z));
            (float uMin, float uMax, float vMin, float vMax, float constant) = plane switch
            {
                EditorGridPlane.XZ => (min.X, max.X, min.Z, max.Z, (min.Y + max.Y) * .5f),
                EditorGridPlane.YZ => (min.Y, max.Y, min.Z, max.Z, (min.X + max.X) * .5f),
                _ => (min.X, max.X, min.Y, max.Y, min.Z - MathF.Max(.005f, MathF.Max(max.X - min.X, max.Y - min.Y) * .002f))
            };
            float span = Math.Clamp(MathF.Max(uMax - uMin, vMax - vMin) * .8f, 1f, 80f);
            float step = span / 10f, half = span / 2f, thickness = step * .025f;
            float centerU = (uMin + uMax) * .5f, centerV = (vMin + vMax) * .5f;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var colors = new List<Vector4>();
            for (int line = 0; line <= 10; line++)
            {
                float offsetU = centerU - half + line * step;
                float offsetV = centerV - half + line * step;
                Vector4 uTint = line == 5 ? new(.42f, .31f, .28f, 1f) : new(.30f, .38f, .35f, 1f);
                Vector4 vTint = line == 5 ? new(.25f, .36f, .47f, 1f) : new(.30f, .38f, .35f, 1f);
                AddQuad(centerU - half, offsetV - thickness, centerU + half, offsetV + thickness, uTint);
                AddQuad(offsetU - thickness, centerV - half, offsetU + thickness, centerV + half, vTint);
            }
            return new SurfacePart(0, vertices.ToArray(), [], triangles.ToArray())
            {
                Normals = Enumerable.Repeat(plane switch
                {
                    EditorGridPlane.XZ => -Vector3.UnitY,
                    EditorGridPlane.YZ => Vector3.UnitX,
                    _ => Vector3.UnitZ
                }, vertices.Count).ToArray(),
                VertexColors = colors.ToArray()
            };

            void AddQuad(float u0, float v0, float u1, float v1, Vector4 tint)
            {
                int first = vertices.Count;
                vertices.AddRange([Point(u0, v0), Point(u1, v0), Point(u1, v1), Point(u0, v1)]);
                triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
                colors.AddRange([tint, tint, tint, tint]);
            }

            Vector3 Point(float u, float v) => plane switch
            {
                EditorGridPlane.XZ => new(u, constant, v),
                EditorGridPlane.YZ => new(constant, u, v),
                _ => new(u, v, constant)
            };
        }

        static ModelSurface CreateEmptyEditorGrid(EditorGridPlane plane)
        {
            // The viewport rasterizes the editor grid as a small mesh. At the old
            // 0.036-unit line width most lines projected to less than one pixel,
            // so the empty starting scene looked like a blank preview. Keep the
            // spacing modest, but give the lines enough width and contrast to
            // remain visible at the default camera distance.
            const float half = 20f, step = 2f, thickness = .06f;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var colors = new List<Vector4>();
            for (int line = 0; line <= 20; line++)
            {
                float offset = -half + line * step;
                Vector4 uTint = line == 10 ? new(.95f, .52f, .28f, 1f) : new(.47f, .52f, .59f, 1f);
                Vector4 vTint = line == 10 ? new(.30f, .68f, .96f, 1f) : new(.47f, .52f, .59f, 1f);
                AddQuad(-half, offset - thickness, half, offset + thickness, uTint);
                AddQuad(offset - thickness, -half, offset + thickness, half, vTint);
            }

            var grid = new SurfacePart(0, vertices.ToArray(), [], triangles.ToArray())
            {
                Normals = Enumerable.Repeat(plane switch
                {
                    EditorGridPlane.XZ => -Vector3.UnitY,
                    EditorGridPlane.YZ => Vector3.UnitX,
                    _ => Vector3.UnitZ
                }, vertices.Count).ToArray(),
                VertexColors = colors.ToArray()
            };
            return new ModelSurface("Level editor grid", [grid], new Dictionary<uint, SurfaceTexture>());

            void AddQuad(float x0, float y0, float x1, float y1, Vector4 tint)
            {
                int first = vertices.Count;
                vertices.AddRange([Point(x0, y0), Point(x1, y0), Point(x1, y1), Point(x0, y1)]);
                triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
                colors.AddRange([tint, tint, tint, tint]);
            }

            Vector3 Point(float u, float v) => plane switch
            {
                EditorGridPlane.XZ => new(u, 0, v),
                EditorGridPlane.YZ => new(0, u, v),
                _ => new(u, v, 0)
            };
        }
    }
}
