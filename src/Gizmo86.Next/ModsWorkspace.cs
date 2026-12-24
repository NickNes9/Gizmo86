using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Gizmo86.Core.Mods;

sealed partial class Workspace
{
    sealed record ModsWorkspaceSettings(
        string? Directory,
        string[]? EnabledKeys = null,
        string[]? OrderKeys = null,
        string[]? EnabledPaths = null,
        string[]? OrderPaths = null);

    static string ModsWorkspaceSettingsPath => GizmoUserDataPaths.NextFile("mods.json");

    string DefaultModsDirectory => install?.IsPlausible == true
        ? Path.Combine(install.GameDirectory, "Mods")
        : GizmoUserDataPaths.NextFile("Mods");

    string? modsDirectory;
    bool usingDefaultModsDirectory = true;
    string? lastCrocSourceFolder;
    HashSet<string> enabledModKeys = new(StringComparer.OrdinalIgnoreCase);
    List<string> modOrderKeys = [];
    ListView? modsList;
    IReadOnlyList<CrocModCatalogEntry> displayedMods = [];
    Button? modsOpenFolderButton;
    Label? modsFolderLabel;
    Label? modsDetails;
    Label? modsConflictSummary;
    Label? modsEmptyState;
    LinkLabel? modsHomepageLink;
    Uri? modsHomepageUri;
    bool updatingModsList;
    FileSystemWatcher? modsWatcher;
    string? watchedModsDirectory;
    System.Windows.Forms.Timer? modsRefreshTimer;

    void OpenMods()
    {
        pageHost.AutoScroll = false;
        LoadModsWorkspaceSettings();
        if (usingDefaultModsDirectory) modsDirectory = DefaultModsDirectory;
        modsDirectory ??= DefaultModsDirectory;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Surface,
            Margin = new(0),
            Padding = new(0)
        };
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.AutoSize));
        pageHost.Controls.Add(root);

        // Keep the folder path and actions together like the Files install header.
        // The path has a bounded width so the buttons can wrap cleanly at compact widths.
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight, Margin = new(0, 0, 0, Dips(8)), Padding = Padding.Empty };
        toolbar.Controls.Add(new Label { Text = "Mod folder", AutoSize = true, ForeColor = Muted,
            Margin = new(0, Dips(12), Dips(4), 0) });
        modsFolderLabel = new Label { AutoSize = false, Width = Dips(360), Height = Dips(42),
            ForeColor = Ink, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft,
            Margin = new(0, 0, Dips(6), 0), AccessibleName = "Selected mods folder" };
        toolbar.Controls.Add(modsFolderLabel);
        Button choose = ButtonFor("Choose folder…", ChooseModsFolder, 140);
        Button open = ButtonFor("Open folder", OpenModsFolder, 120);
        modsOpenFolderButton = open;
        Button create = ButtonFor("Mod Editor", () => SelectWorkflow("Editor"), 145);
        Button reset = ButtonFor("Use default", () =>
        {
            usingDefaultModsDirectory = true;
            modsDirectory = DefaultModsDirectory;
            SaveModsWorkspaceSettings();
            RefreshModsCatalog();
        }, 120);
        toolbar.Controls.AddRange([choose, open, reset, create]);
        root.Controls.Add(toolbar, 0, 1);

        modsList = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            CheckBoxes = true,
            HideSelection = false,
            MultiSelect = false,
            GridLines = false,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = PanelColor,
            ForeColor = Ink,
            Font = V3UiTheme.CreateFont(10),
            AccessibleName = "Pitfall community mod packages",
            AllowDrop = true, ShowItemToolTips = true
        };
        modsList.Columns.Add("#", Dips(76));
        modsList.Columns.Add("Name", Dips(230));
        modsList.Columns.Add("Version", Dips(92));
        modsList.Columns.Add("Author", Dips(150));
        modsList.Columns.Add("Package size", Dips(105), HorizontalAlignment.Right);
        modsList.Resize += (_, _) => ResizeModColumns();
        modsList.ItemCheck += (_, e) =>
        {
            if (!updatingModsList && (e.Index < 0 || e.Index >= displayedMods.Count || !displayedMods[e.Index].IsValid))
                e.NewValue = e.CurrentValue;
        };
        modsList.ItemChecked += (_, e) =>
        {
            if (updatingModsList || e.Item?.Tag is not CrocModCatalogEntry entry || !entry.IsValid) return;
            string key = ModPreferenceKey(entry);
            if (e.Item.Checked) enabledModKeys.Add(key);
            else enabledModKeys.Remove(key);
            modsList.Invalidate();
            SaveModsWorkspaceSettings();
            UpdateModsSummaries();
            ShowSelectedModDetails();
        };
        modsList.SelectedIndexChanged += (_, _) => ShowSelectedModDetails();
        modsList.ItemDrag += (_, e) =>
        {
            if (e.Item is ListViewItem item && item.Tag is CrocModCatalogEntry)
                modsList.DoDragDrop(item, DragDropEffects.Move);
        };
        modsList.DragEnter += (_, e) => e.Effect = e.Data?.GetData(typeof(ListViewItem)) is ListViewItem
            ? DragDropEffects.Move : DragDropEffects.None;
        modsList.DragOver += (_, e) =>
        {
            if (e.Data?.GetData(typeof(ListViewItem)) is not ListViewItem) { e.Effect = DragDropEffects.None; return; }
            Point point = modsList.PointToClient(new Point(e.X, e.Y));
            ListViewItem? target = modsList.GetItemAt(point.X, point.Y);
            modsList.InsertionMark.Index = target is null ? -1 : target.Index;
            modsList.InsertionMark.AppearsAfterItem = target is not null && point.Y > target.Bounds.Top + target.Bounds.Height / 2;
            e.Effect = DragDropEffects.Move;
        };
        modsList.DragLeave += (_, _) => modsList.InsertionMark.Index = -1;
        modsList.DragDrop += (_, e) =>
        {
            bool insertAfter = modsList.InsertionMark.AppearsAfterItem;
            modsList.InsertionMark.Index = -1;
            if (e.Data?.GetData(typeof(ListViewItem)) is ListViewItem dragged)
                ReorderMod(dragged, e.X, e.Y, insertAfter);
        };
        root.Controls.Add(modsList, 0, 2);

        modsEmptyState = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Muted, Visible = false, Text = "No .croc packages found." };
        root.Controls.Add(modsEmptyState, 0, 2);
        modsRefreshTimer = new System.Windows.Forms.Timer { Interval = 250 };
        modsRefreshTimer.Tick += (_, _) =>
        {
            modsRefreshTimer.Stop();
            if (!IsDisposed && route == "Mods") RefreshModsCatalog();
        };

        var footer = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 4,
            BackColor = PanelColor, Padding = new(Dips(10)), Margin = new(0, Dips(8), 0, 0) };
        footer.Controls.Add(new Label { Text = "Model, texture, placement and portal mods apply at launch. Top rows win overlaps.",
            AutoSize = true, ForeColor = Accent, Margin = new(0, 0, 0, Dips(6)) }, 0, 0);
        modsConflictSummary = new Label { AutoSize = true, ForeColor = Muted, Margin = new(0, 0, 0, Dips(5)) };
        modsConflictSummary.Visible = false;
        footer.Controls.Add(modsConflictSummary, 0, 1);
        modsDetails = new Label { AutoSize = true, ForeColor = Ink, MaximumSize = new(1400, 0), Margin = new(0), Visible = false };
        footer.Controls.Add(modsDetails, 0, 2);
        modsHomepageLink = new LinkLabel { AutoSize = true, Text = "Open mod page", LinkColor = Accent,
            ActiveLinkColor = Accent, VisitedLinkColor = Accent, Visible = false, Margin = new(0, Dips(6), 0, 0) };
        modsHomepageLink.LinkClicked += (_, _) => OpenSelectedModHomepage();
        footer.Controls.Add(modsHomepageLink, 0, 3);
        root.Controls.Add(footer, 0, 3);

        RefreshModsCatalog();
    }

    static bool CanLaunchMod(CrocModCatalogEntry entry) =>
        entry.IsValid && File.Exists(entry.SourcePath) && (ArcModSession.Targets(entry.Manifest!).Any() || ArcModSession.HasTreasureScales(entry.Manifest) || PortalModPackage.IsPortal(entry.Manifest));

    CrocModCatalogEntry[] SelectedLaunchMods()
    {
        LoadModsWorkspaceSettings();
        if (enabledModKeys.Count == 0) return [];
        var folder = modsDirectory ?? DefaultModsDirectory;
        if (!Directory.Exists(folder)) return [];
        return OrderMods(CrocModCatalog.Scan(folder))
            .Where(entry => CanLaunchMod(entry) && enabledModKeys.Contains(ModPreferenceKey(entry)))
            .ToArray();
    }

    void RecoverArcMods(string executable)
    {
        try
        {
            using var gate = Gizmo86.Core.GameProfiles.ProfileNativeSettingsTransaction.TryAcquireLaunchGate(
                Path.Combine(profileStore.RootDirectory, "launch-gate.lock"), out _);
            if (gate != null && !InspectGameProcess(executable).MayBeRunning && !IsProfileGameProcessRunning())
                ArcModSession.Recover(Path.Combine(Path.GetDirectoryName(executable)!, "data"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        { LogPitfallEvent("Mod recovery pending · " + e.Message); }
    }

    void LoadModsWorkspaceSettings()
    {
        try
        {
            if (!File.Exists(ModsWorkspaceSettingsPath)) return;
            ModsWorkspaceSettings? saved = JsonSerializer.Deserialize<ModsWorkspaceSettings>(
                File.ReadAllText(ModsWorkspaceSettingsPath));
            if (saved is null) return;
            usingDefaultModsDirectory = string.IsNullOrWhiteSpace(saved.Directory) ||
                (install?.IsPlausible == true && string.Equals(saved.Directory,
                    Path.Combine(install.GameDirectory, "data", "mods"), StringComparison.OrdinalIgnoreCase));
            modsDirectory = usingDefaultModsDirectory ? DefaultModsDirectory : saved.Directory;
            string[] enabledKeys = saved.EnabledKeys ?? saved.EnabledPaths ?? [];
            string[] orderKeys = saved.OrderKeys ?? saved.OrderPaths ?? [];
            enabledModKeys = new HashSet<string>(enabledKeys.Select(NormalizeStoredModKey), StringComparer.OrdinalIgnoreCase);
            modOrderKeys = orderKeys.Select(NormalizeStoredModKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            enabledModKeys = new(StringComparer.OrdinalIgnoreCase);
            modOrderKeys = [];
        }
    }

    static string PathPreferenceKey(string path) =>
        "path:" + Path.GetFullPath(path);

    static string IdPreferenceKey(string id) =>
        "id:" + id.Trim().ToUpperInvariant();

    static string ModPreferenceKey(CrocModCatalogEntry entry) =>
        entry.IsValid && entry.Manifest is not null
            ? IdPreferenceKey(entry.Manifest.Id)
            : PathPreferenceKey(entry.SourcePath);

    static string NormalizeStoredModKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return "";
        if (key.StartsWith("id:", StringComparison.OrdinalIgnoreCase))
            return IdPreferenceKey(key[3..]);
        if (key.StartsWith("path:", StringComparison.OrdinalIgnoreCase))
            return PathPreferenceKey(key[5..]);

        // Older settings stored bare absolute paths.
        return PathPreferenceKey(key);
    }

    void MigratePathPreferencesToIds(IReadOnlyList<CrocModCatalogEntry> catalog)
    {
        bool changed = false;
        foreach (CrocModCatalogEntry entry in catalog)
        {
            if (!entry.IsValid || entry.Manifest is null) continue;
            string pathKey = PathPreferenceKey(entry.SourcePath);
            string idKey = IdPreferenceKey(entry.Manifest.Id);
            if (enabledModKeys.Remove(pathKey))
            {
                enabledModKeys.Add(idKey);
                changed = true;
            }
            for (int index = 0; index < modOrderKeys.Count; index++)
            {
                if (!string.Equals(modOrderKeys[index], pathKey, StringComparison.OrdinalIgnoreCase)) continue;
                modOrderKeys[index] = idKey;
                changed = true;
            }
        }
        if (changed)
            modOrderKeys = modOrderKeys.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    void SaveModsWorkspaceSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ModsWorkspaceSettingsPath)!);
            var saved = new ModsWorkspaceSettings(usingDefaultModsDirectory ? null : modsDirectory,
                enabledModKeys.OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToArray(),
                modOrderKeys.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
            File.WriteAllText(ModsWorkspaceSettingsPath, JsonSerializer.Serialize(saved, new JsonSerializerOptions
            {
                WriteIndented = true,
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
            }));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
    }

    void ChooseModsFolder()
    {
        string initialDirectory = modsDirectory is not null && Directory.Exists(modsDirectory)
            ? modsDirectory
            : Directory.Exists(Path.GetDirectoryName(DefaultModsDirectory))
                ? Path.GetDirectoryName(DefaultModsDirectory)!
        : install?.GameDirectory ?? GizmoUserDataPaths.Root;
        using var picker = new FolderBrowserDialog
        {
            Description = "Choose the folder where Gizmo should look for .croc Pitfall mods.",
            SelectedPath = initialDirectory,
            ShowNewFolderButton = false
        };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        usingDefaultModsDirectory = false;
        modsDirectory = picker.SelectedPath;
        SaveModsWorkspaceSettings();
        RefreshModsCatalog();
    }

    void OpenModsFolder()
    {
        if (string.IsNullOrWhiteSpace(modsDirectory)) return;
        if (!Directory.Exists(modsDirectory))
        {
            if (modsDetails is not null)
            {
                modsDetails.Text = "Mods folder not present.";
                modsDetails.Visible = true;
            }
            return;
        }
        try { Process.Start(new ProcessStartInfo { FileName = modsDirectory, UseShellExecute = true }); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            if (modsDetails is not null)
            {
                modsDetails.Text = $"Could not open folder · {error.Message}";
                modsDetails.Visible = true;
            }
        }
    }

    void RefreshModsCatalog()
    {
        if (modsFolderLabel is null || modsList is null) return;
        if (usingDefaultModsDirectory) modsDirectory = DefaultModsDirectory;
        modsDirectory ??= DefaultModsDirectory;
        modsFolderLabel.Text = modsDirectory;
        if (modsOpenFolderButton is not null)
            modsOpenFolderButton.Enabled = Directory.Exists(modsDirectory);
        ConfigureModsWatcher();
        updatingModsList = true;
        int entryCount = 0;
        modsList.BeginUpdate();
        try
        {
            displayedMods = [];
            modsList.Items.Clear();
            if (usingDefaultModsDirectory && install?.IsPlausible == true) Directory.CreateDirectory(modsDirectory!);
            if (Directory.Exists(modsDirectory))
            {
                IReadOnlyList<CrocModCatalogEntry> catalog = CrocModCatalog.Scan(modsDirectory);
                MigratePathPreferencesToIds(catalog);
                displayedMods = OrderMods(catalog).ToArray();
                foreach (CrocModCatalogEntry entry in displayedMods)
                {
                    CrocModManifest? manifest = entry.Manifest;
                    var item = new ListViewItem((modsList.Items.Count + 1).ToString(CultureInfo.InvariantCulture))
                        { Tag = entry, Checked = entry.IsValid && enabledModKeys.Contains(ModPreferenceKey(entry)) };
                    item.SubItems.Add(manifest?.Name ?? Path.GetFileName(entry.SourcePath));
                    item.SubItems.Add(manifest?.Priority.ToString(CultureInfo.InvariantCulture) ?? "—");
                    item.SubItems.Add(manifest?.Version ?? "—");
                    item.SubItems.Add(manifest?.Author ?? "—");
                    item.SubItems.Add(Directory.Exists(entry.SourcePath) ? "Unpacked folder" : FormatModSize(entry.SizeBytes));
                    if (!entry.IsValid) item.ForeColor = Muted;
                    item.ToolTipText = entry.Error ?? (CanLaunchMod(entry) ? "Applies on next launch" : "Contribution not supported by this build.");
                    modsList.Items.Add(item);
                }
                entryCount = catalog.Count;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            displayedMods = [];
            modsList.Items.Clear();
            var failed = new ListViewItem("") { ForeColor = Accent };
            failed.SubItems.Add("Could not scan mod folder"); failed.SubItems.Add(""); failed.SubItems.Add(""); failed.SubItems.Add("");
            failed.ToolTipText = error.Message;
            modsList.Items.Add(failed);
            entryCount = 1;
        }
        finally
        {
            modsList.EndUpdate();
            updatingModsList = false;
            if (modsEmptyState is not null)
            {
                modsEmptyState.Text = Directory.Exists(modsDirectory)
                    ? "No mods found."
                    : "Mods folder not present.";
                modsEmptyState.Visible = entryCount == 0;
                if (entryCount == 0) modsEmptyState.BringToFront();
                else modsList.BringToFront();
            }
        }
        SaveModsWorkspaceSettings();
        UpdateModsSummaries();
        ShowSelectedModDetails();
        ResizeModColumns();
    }

    IEnumerable<CrocModCatalogEntry> OrderMods(IReadOnlyList<CrocModCatalogEntry> catalog)
    {
        var positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < modOrderKeys.Count; index++)
            positions.TryAdd(modOrderKeys[index], index);
        return catalog.OrderBy(entry => positions.GetValueOrDefault(ModPreferenceKey(entry), int.MaxValue))
            .ThenByDescending(entry => entry.Manifest?.Priority ?? int.MinValue)
            .ThenBy(entry => entry.Manifest?.Name ?? Path.GetFileName(entry.SourcePath), StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => Path.GetFullPath(entry.SourcePath), StringComparer.OrdinalIgnoreCase);
    }

    void ReorderMod(ListViewItem dragged, int screenX, int screenY, bool insertAfter)
    {
        if (modsList is null || dragged.Tag is not CrocModCatalogEntry source) return;
        Point point = modsList.PointToClient(new Point(screenX, screenY));
        ListViewItem? targetItem = modsList.GetItemAt(point.X, point.Y);
        if (targetItem?.Tag is not CrocModCatalogEntry target) return;
        string sourceKey = ModPreferenceKey(source);
        string targetKey = ModPreferenceKey(target);
        List<string> current = modsList.Items.Cast<ListViewItem>()
            .Select(item => item.Tag as CrocModCatalogEntry)
            .Where(entry => entry is not null)
            .Select(entry => ModPreferenceKey(entry!)).ToList();
        int sourceIndex = current.FindIndex(key => string.Equals(key, sourceKey, StringComparison.OrdinalIgnoreCase));
        int targetIndex = current.FindIndex(key => string.Equals(key, targetKey, StringComparison.OrdinalIgnoreCase));
        if (sourceIndex < 0 || targetIndex < 0 || sourceIndex == targetIndex) return;
        current.RemoveAt(sourceIndex);
        if (sourceIndex < targetIndex) targetIndex--;
        if (insertAfter) targetIndex++;
        current.Insert(Math.Clamp(targetIndex, 0, current.Count), sourceKey);
        modOrderKeys = current;
        SaveModsWorkspaceSettings();
        RefreshModsCatalog();
        foreach (ListViewItem item in modsList.Items)
            if (item.Tag is CrocModCatalogEntry entry && string.Equals(ModPreferenceKey(entry), sourceKey, StringComparison.OrdinalIgnoreCase))
            {
                item.Selected = true;
                item.EnsureVisible();
                break;
            }
    }

    void ConfigureModsWatcher()
    {
        if (string.IsNullOrWhiteSpace(modsDirectory)) return;
        string target = Path.GetFullPath(modsDirectory);
        bool targetExists = Directory.Exists(target);
        string watchRoot = targetExists ? target : Path.GetDirectoryName(target) ?? target;
        string watcherKey = watchRoot + (targetExists ? "|recursive" : "|parent");
        if (string.Equals(watcherKey, watchedModsDirectory, StringComparison.OrdinalIgnoreCase) && modsWatcher is not null)
            return;

        modsWatcher?.Dispose();
        modsWatcher = null;
        watchedModsDirectory = watcherKey;
        if (!Directory.Exists(watchRoot)) return;

        try
        {
            var watcher = new FileSystemWatcher(watchRoot)
            {
                IncludeSubdirectories = targetExists,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
            };
            FileSystemEventHandler changed = (_, args) =>
            {
                if (targetExists || string.Equals(Path.GetFullPath(args.FullPath), target, StringComparison.OrdinalIgnoreCase))
                    QueueModsCatalogRefresh();
            };
            RenamedEventHandler renamed = (_, args) =>
            {
                if (targetExists || string.Equals(Path.GetFullPath(args.FullPath), target, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Path.GetFullPath(args.OldFullPath), target, StringComparison.OrdinalIgnoreCase))
                    QueueModsCatalogRefresh();
            };
            watcher.Created += changed;
            watcher.Changed += changed;
            watcher.Deleted += changed;
            watcher.Renamed += renamed;
            watcher.Error += (_, _) => QueueModsCatalogRefresh();
            modsWatcher = watcher;
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            modsWatcher?.Dispose();
            modsWatcher = null;
        }
    }

    void QueueModsCatalogRefresh()
    {
        if (IsDisposed || route != "Mods" || !IsHandleCreated) return;
        try
        {
            BeginInvoke((Action)(() =>
            {
                if (IsDisposed || route != "Mods" || modsRefreshTimer is null) return;
                modsRefreshTimer.Stop();
                modsRefreshTimer.Start();
            }));
        }
        catch (InvalidOperationException) { }
    }

    void DisposeModsWatcher()
    {
        modsWatcher?.Dispose();
        modsWatcher = null;
        watchedModsDirectory = null;
        modsRefreshTimer?.Dispose();
        modsRefreshTimer = null;
    }

    void ShowSelectedModDetails()
    {
        if (modsDetails is null || modsList is null || modsHomepageLink is null) return;
        CrocModCatalogEntry? entry = modsList.SelectedItems.Count == 0
            ? null : modsList.SelectedItems[0]?.Tag as CrocModCatalogEntry;
        if (entry is null)
        {
            modsDetails.Text = "";
            modsDetails.Visible = false;
            modsHomepageUri = null;
            modsHomepageLink.Visible = false;
            return;
        }
        if (!entry.IsValid || entry.Manifest is not CrocModManifest manifest)
        {
            modsDetails.Text = $"{Path.GetFileName(entry.SourcePath)}\r\n{entry.Error}";
            modsDetails.Visible = true;
            modsHomepageUri = null;
            modsHomepageLink.Visible = false;
            return;
        }
        string contributions = manifest.Contributions.Count == 0
            ? "No content contributions declared."
            : string.Join("\r\n", manifest.Contributions.Select(item =>
                $"• {item.Type}: {item.Id}" + (string.IsNullOrWhiteSpace(item.Target) ? "" : $" → {item.Target}") +
                (string.IsNullOrWhiteSpace(item.RuntimeProfile) ? "" : $" · profile {item.RuntimeProfile}") +
                (string.IsNullOrWhiteSpace(item.File) ? "" : $" ({item.File})")));
        modsDetails.Text = $"{manifest.Name} {manifest.Version} · {manifest.Id} · priority {manifest.Priority}\r\n{manifest.Description}\r\n{contributions}";
        if (!CanLaunchMod(entry)) modsDetails.Text += "\r\nContribution not supported by this build.";
        modsDetails.Visible = true;
        modsHomepageUri = Uri.TryCreate(manifest.Homepage, UriKind.Absolute, out Uri? homepage) &&
            string.Equals(homepage.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                ? homepage : null;
        modsHomepageLink.Visible = modsHomepageUri is not null;
    }

    void OpenSelectedModHomepage()
    {
        if (modsHomepageUri is null) return;
        try { Process.Start(new ProcessStartInfo { FileName = modsHomepageUri.AbsoluteUri, UseShellExecute = true }); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            if (modsDetails is not null)
            {
                modsDetails.Text = $"Could not open mod page · {error.Message}";
                modsDetails.Visible = true;
            }
        }
    }

    void UpdateModsSummaries()
    {
        if (modsList is null || modsConflictSummary is null) return;
        // During native ItemChecked notification ListView.Items can contain an
        // unresolved row. Preferences and the last completed catalog have all
        // the information needed to summarize the newly requested state.
        var active = displayedMods
            .Where(entry => entry.IsValid && enabledModKeys.Contains(ModPreferenceKey(entry)))
            .ToList();
        var conflicts = active.SelectMany(entry => entry.Manifest!.Contributions.SelectMany(contribution =>
            new[]
            {
                (Kind: "target", Value: contribution.Target),
                (Kind: "runtime profile", Value: contribution.RuntimeProfile)
            }
            .Where(claim => !string.IsNullOrWhiteSpace(claim.Value))
            .Select(claim => (Entry: entry, Contribution: contribution, ClaimKind: claim.Kind,
                ClaimValue: claim.Value!, Key: (contribution.Type is "placements" or "model-obj" or "texture-png" ? "arc-delta" : contribution.Type) + "|" + claim.Kind + "|" + claim.Value))))
            .GroupBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Select(item => Path.GetFullPath(item.Entry.SourcePath))
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            .Select(group =>
            {
                // SelectMany and GroupBy preserve the incoming displayed order.
                var ordered = group.ToList();
                string winner = ordered[0].Entry.Manifest!.Name;
                string others = string.Join(", ", ordered.Skip(1).Select(item => item.Entry.Manifest!.Name).Distinct());
                var claim = group.First();
                if (claim.Contribution.Type == "level-portal") return $"{claim.ClaimValue} contains multiple triggers. Check their positions.";
                if (claim.Contribution.Type == "native-script")
                    return $"{claim.ClaimValue} · {winner} takes priority on overlapping operands only";
                if (claim.Contribution.Type is "arc-delta" or "placements" or "model-obj" or "texture-png")
                    return $"{claim.ClaimValue} · {winner} takes priority on overlapping edits only";
                return $"{claim.Contribution.Type} {claim.ClaimKind} '{claim.ClaimValue}': {winner} would win over {others}";
            }).OrderBy(conflict => conflict, StringComparer.OrdinalIgnoreCase).ToList();
        modsConflictSummary.Visible = active.Count > 0;
        modsConflictSummary.Text = conflicts.Count == 0
            ? $"{active.Count} enabled in manager preferences · no duplicate target/profile claims detected"
            : string.Join("\r\n", conflicts);
    }

    void ResizeModColumns()
    {
        if (modsList is null || modsList.Columns.Count < 5) return;
        int available = modsList.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - Dips(8);
        if (available <= 0) return;
        int order = Math.Min(Dips(76), available / 4);
        int version = available >= Dips(420) ? Dips(78) : 0;
        int author = available >= Dips(620) ? Dips(142) : 0;
        int size = available >= Dips(700) ? Dips(100) : 0;
        modsList.Columns[0].Width = order;
        modsList.Columns[1].Width = Math.Max(0, available - order - version - author - size);
        modsList.Columns[2].Width = version;
        modsList.Columns[3].Width = author;
        modsList.Columns[4].Width = size;
    }

    static string FormatModSize(long bytes) => bytes switch
    {
        >= 1_073_741_824 => $"{bytes / 1_073_741_824d:0.0} GiB",
        >= 1_048_576 => $"{bytes / 1_048_576d:0.0} MiB",
        >= 1024 => $"{bytes / 1024d:0.0} KiB",
        _ => $"{bytes} B"
    };
}
