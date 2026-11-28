using Gizmo86.Core.Archives;
using Gizmo86.Core.Particles;

sealed partial class Workspace
{
    void OpenParticleEditor()
    {
        pageHost.AutoScroll = false;
        string? archivePath = FindParticleArchivePath();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Surface,
            Margin = new(0)
        };
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.AutoSize));
        pageHost.Controls.Add(root);

        var heading = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new(0, 0, 0, Dips(10))
        };
        heading.Controls.Add(new Label
        {
            Text = "Particle Editor",
            AutoSize = true,
            ForeColor = Ink,
            Font = new("Segoe UI", 20, FontStyle.Bold),
            Margin = new(0, 0, 0, Dips(3))
        }, 0, 0);
        heading.Controls.Add(new Label
        {
            Text = "Browse PC particle definitions, shader references, and links between effects.",
            AutoSize = true,
            ForeColor = Muted,
            Margin = new(0)
        }, 0, 1);
        root.Controls.Add(heading, 0, 0);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            SplitterWidth = Dips(6),
            BackColor = PanelColor,
            FixedPanel = FixedPanel.Panel1,
            AccessibleName = "Particle definitions and selected definition"
        };
        void SetInitialSplit(object? sender, EventArgs e)
        {
            int available = split.ClientSize.Width - split.SplitterWidth;
            if (available < Dips(200)) return;
            split.SizeChanged -= SetInitialSplit;
            split.SplitterDistance = Math.Min(Dips(270), available / 2);
        }
        split.SizeChanged += SetInitialSplit;
        root.Controls.Add(split, 0, 1);

        var search = new TextBox
        {
            Dock = DockStyle.Top,
            PlaceholderText = "Search particle names",
            AccessibleName = "Search particle definitions",
            Margin = new(0, 0, 0, Dips(6))
        };
        var entries = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            HorizontalScrollbar = true,
            BackColor = PanelColor,
            ForeColor = Ink,
            BorderStyle = BorderStyle.None,
            DisplayMember = nameof(ArcEntry.Name),
            AccessibleName = "Particle definitions"
        };
        var count = new Label
        {
            Dock = DockStyle.Bottom,
            Height = Dips(25),
            ForeColor = Muted,
            AutoEllipsis = true
        };
        var browser = new Panel { Dock = DockStyle.Fill, Padding = new(Dips(8)), BackColor = PanelColor };
        browser.Controls.Add(entries);
        browser.Controls.Add(search);
        browser.Controls.Add(count);
        split.Panel1.Controls.Add(browser);

        var detailPane = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new(Dips(8)),
            BackColor = Surface
        };
        detailPane.RowStyles.Add(new(SizeType.AutoSize));
        detailPane.RowStyles.Add(new(SizeType.Percent, 100));
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Margin = new(0, 0, 0, Dips(6))
        };
        var export = ButtonFor("Export raw…", null, Dips(112));
        export.Enabled = false;
        toolbar.Controls.Add(export);
        toolbar.Controls.Add(new Label
        {
            Text = "Raw export preserves the selected entry exactly.",
            AutoSize = true,
            ForeColor = Muted,
            Margin = new(Dips(4), Dips(8), 0, 0)
        });
        var details = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            WordWrap = false,
            BackColor = Color.FromArgb(17, 20, 19),
            ForeColor = Ink,
            BorderStyle = BorderStyle.None,
            Font = new("Consolas", 10),
            AccessibleName = "Particle definition data"
        };
        detailPane.Controls.Add(toolbar, 0, 0);
        detailPane.Controls.Add(details, 0, 1);
        split.Panel2.Controls.Add(detailPane);

        var status = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ForeColor = Muted,
            Margin = new(0, Dips(7), 0, 0),
            AutoEllipsis = true
        };
        root.Controls.Add(status, 0, 2);

        ArcEntry? selectedEntry = null;
        ArcEntry[] allEntries = [];
        IReadOnlyDictionary<uint, string>? shaderNames = null;
        IReadOnlyDictionary<uint, string>? particleNames = null;
        int selectionRequest = 0;

        void Populate()
        {
            selectionRequest++;
            string query = search.Text.Trim();
            ArcEntry[] shown = allEntries.Where(entry =>
                string.IsNullOrEmpty(query) || entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            entries.BeginUpdate();
            entries.Items.Clear();
            entries.Items.AddRange(shown.Cast<object>().ToArray());
            entries.EndUpdate();
            count.Text = allEntries.Length == 0 ? "No particle entries" : $"{shown.Length:N0} of {allEntries.Length:N0} definitions";
            selectedEntry = null;
            export.Enabled = false;
            if (entries.Items.Count > 0) entries.SelectedIndex = 0;
            else details.Clear();
        }

        async Task ShowDefinitionAsync(ArcEntry entry)
        {
            selectedEntry = entry;
            export.Enabled = archivePath is not null;
            details.Text = $"Loading {entry.Name}…";
            status.Text = $"{entry.Name} · {entry.Size:N0} bytes";
            int request = ++selectionRequest;
            string? path = archivePath;
            if (path is null)
            {
                details.Clear();
                status.Text = "Choose a game folder containing data/particle.arc.";
                export.Enabled = false;
                return;
            }

            try
            {
                var shaders = shaderNames;
                var particles = particleNames;
                string description = await Task.Run(() =>
                {
                    using var file = File.OpenRead(path);
                    var reader = new ArcArchiveReader(file);
                    using Stream payload = reader.OpenEntry(entry);
                    if (entry.Size > 1024 * 1024)
                        throw new InvalidDataException("This particle entry is too large to inspect safely.");
                    byte[] bytes = new byte[(int)entry.Size];
                    payload.ReadExactly(bytes);
                    return ParticleDefinitionReader.Describe(bytes, entry.Name, shaders, particles);
                });
                if (details.IsDisposed || request != selectionRequest) return;
                details.Text = description;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArcFormatException)
            {
                if (details.IsDisposed || request != selectionRequest) return;
                details.Text = $"Could not inspect {entry.Name}.\r\n\r\n{error.Message}";
                status.Text = "Particle inspection failed; the archive has not been changed.";
            }
        }

        search.TextChanged += (_, _) => Populate();
        entries.SelectedIndexChanged += (_, _) =>
        {
            if (entries.SelectedItem is ArcEntry entry) _ = ShowDefinitionAsync(entry);
        };
        export.Click += (_, _) =>
        {
            if (selectedEntry is not { } entry || archivePath is null) return;
            using var picker = new SaveFileDialog
            {
                FileName = entry.Name + ".bin",
                Filter = "Raw particle record (*.bin)|*.bin|All files (*.*)|*.*",
                Title = "Export particle record"
            };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                using var file = File.OpenRead(archivePath);
                var reader = new ArcArchiveReader(file);
                using Stream payload = reader.OpenEntry(entry);
                using var output = new FileStream(picker.FileName, FileMode.Create, FileAccess.Write, FileShare.None);
                payload.CopyTo(output);
                status.Text = $"Exported {entry.Name} ({entry.Size:N0} bytes).";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArcFormatException)
            {
                status.Text = $"Export failed: {error.Message}";
            }
        };

        if (archivePath is null)
        {
            count.Text = "No particle archive";
            details.Text = "Choose a game folder, then open Files → Particle Editor.\r\n\r\nExpected file: data/particle.arc (or PITFALL/DATA/PARTICLE.ARC in a disc image).";
            status.Text = "Particle editor is read-only until the record fields are understood.";
            return;
        }

        status.Text = "Reading particle archive index…";
        _ = LoadArchiveAsync();

        async Task LoadArchiveAsync()
        {
            try
            {
                var loaded = await Task.Run(() =>
                {
                    using var file = File.OpenRead(archivePath);
                    var definitions = new ArcArchiveReader(file).Read(Path.GetFileName(archivePath))
                        .Entries.OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase).ToArray();
                    return (Definitions: definitions, Shaders: ReadParticleShaderNames(archivePath));
                });
                if (entries.IsDisposed) return;
                allEntries = loaded.Definitions;
                shaderNames = loaded.Shaders;
                particleNames = UniqueParticleResourceNames(allEntries);
                Populate();
                status.Text = $"Loaded {allEntries.Length:N0} particle definitions from {Path.GetFileName(archivePath)}.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArcFormatException)
            {
                if (entries.IsDisposed) return;
                count.Text = "Could not read particle archive";
                details.Text = error.Message;
                status.Text = "The source archive remains unchanged.";
            }
        }
    }

    static IReadOnlyDictionary<uint, string>? ReadParticleShaderNames(string particleArchivePath)
    {
        string path = Path.Combine(Path.GetDirectoryName(particleArchivePath)!, "shaders.arc");
        try
        {
            using var file = File.OpenRead(path);
            var archive = new ArcArchiveReader(file).Read("shaders.arc");
            return UniqueParticleResourceNames(archive.Entries);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArcFormatException)
        {
            return null;
        }
    }

    static IReadOnlyDictionary<uint, string> UniqueParticleResourceNames(IEnumerable<ArcEntry> entries) =>
        entries.GroupBy(entry => entry.StoredCrc)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Name);

    string? FindParticleArchivePath()
    {
        if (install is null) return null;

        string root = install.Root;
        string game = install.GameDirectory;
        string[] candidates =
        [
            Path.Combine(game, "data", "particle.arc"),
            Path.Combine(root, "data", "particle.arc"),
            Path.Combine(root, "PITFALL", "DATA", "PARTICLE.ARC"),
            Path.Combine(root, "Pitfall", "Data", "particle.arc"),
            Path.Combine(root, "particle.arc")
        ];
        return candidates.FirstOrDefault(File.Exists);
    }
}
