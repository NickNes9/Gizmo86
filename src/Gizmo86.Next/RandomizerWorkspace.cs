using Gizmo86.Desktop.ViewModels;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Gameplay;

sealed partial class Workspace
{
    readonly RandomizerPreviewViewModel randomizer = new();

    void OpenRandomizer(TableLayoutPanel table)
    {
        bool liveShuffleBusy = false;
        var seed = new V3TextBox { Width = Dips(220), Text = randomizer.SeedInput, AccessibleName = "Seed" };
        var modes = Choice("Game ruleset", randomizer.GameModes, randomizer.SelectedGameMode);
        var itemChoices = new[]
        {
            new KeyValuePair<string, string>("Shuffle + grant gear", "Shuffle pickups + grant required gear"),
            new KeyValuePair<string, string>("Shuffle only", "Shuffle pickups only"),
            new KeyValuePair<string, string>("Grant on entry", "Grant required gear on entry"),
            new KeyValuePair<string, string>("No rewards", "No item rewards")
        };
        var items = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(190),
            DisplayMember = nameof(KeyValuePair<string, string>.Key),
            ValueMember = nameof(KeyValuePair<string, string>.Value),
            AccessibleName = "Item behavior",
            AccessibleDescription = "Choose pickup shuffle, mapped missing-gear grants on level entry, both, or no recognized item rewards." };
        items.DataSource = itemChoices;
        items.SelectedValue = randomizer.SelectedItemPolicy;
        Control host = table.Parent ?? table;
        var settingCaptions = new Label[3];
        Control[] settingFields = [seed, modes, items];
        var settings = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            ColumnCount = 3,
            RowCount = 2,
            Margin = new Padding(0, 0, 0, Dips(10)),
            Padding = Padding.Empty,
            BackColor = Surface,
            AccessibleName = "Randomizer settings"
        };
        for (int column = 0; column < 3; column++)
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        int settingsColumns = 0;
        AddSetting("Seed", seed, 0);
        AddSetting("Ruleset", modes, 1);
        AddSetting("Item behavior", items, 2);
        ArrangeSettings();
        EventHandler settingsResize = (_, _) => ArrangeSettings();
        host.SizeChanged += settingsResize;
        table.Disposed += (_, _) => host.SizeChanged -= settingsResize;
        Wide(settings);

        void AddSetting(string label, Control control, int column)
        {
            var caption = new Label
            {
                Text = label,
                AutoSize = true,
                ForeColor = Muted,
                Font = V3UiTheme.CreateFont(10f),
                Margin = new Padding(0, 0, Dips(10), Dips(6)),
                Anchor = AnchorStyles.Left
            };
            settingCaptions[column] = caption;
            control.Dock = DockStyle.Fill;
            control.Margin = new Padding(0, 0, Dips(10), 0);
            settings.Controls.Add(caption, column, 0);
            settings.Controls.Add(control, column, 1);
        }

        void ArrangeSettings()
        {
            int columns = host.ClientSize.Width < Dips(700) ? 1 : host.ClientSize.Width < Dips(1040) ? 2 : 3;
            if (settingsColumns == columns) return;
            settings.SuspendLayout();
            settings.ColumnStyles.Clear();
            settings.RowStyles.Clear();
            settings.ColumnCount = columns;
            settings.RowCount = columns == 3 ? 2 : columns == 2 ? 4 : 6;
            for (int column = 0; column < columns; column++)
                settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            for (int row = 0; row < settings.RowCount; row++)
                settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            for (int index = 0; index < settingFields.Length; index++)
            {
                int column = columns == 3 ? index : index % columns;
                int captionRow = columns == 3 ? 0 : (index / columns) * 2;
                int fieldRow = columns == 3 ? 1 : captionRow + 1;
                settings.SetCellPosition(settingCaptions[index], new TableLayoutPanelCellPosition(column, captionRow));
                settings.SetCellPosition(settingFields[index], new TableLayoutPanelCellPosition(column, fieldRow));
            }
            settingsColumns = columns;
            settings.ResumeLayout(true);
        }

        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true,
            Margin = Padding.Empty, Padding = Padding.Empty };
        var generateSeed = ButtonFor("Randomize seed", () => randomizer.GenerateSeedCommand.Execute(null), Dips(145));
        var preview = ButtonFor("Generate preview", () => randomizer.GeneratePreviewCommand.Execute(null), Dips(160));
        var load = ButtonFor("Load manifest", async () =>
        {
            using var picker = new OpenFileDialog { Filter = "Randomizer manifest (*.json)|*.json" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try { await randomizer.ImportManifestAsync(await File.ReadAllBytesAsync(picker.FileName)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { randomizer.SetStatus(error.Message); }
        }, Dips(135));
        var save = ButtonFor("Save manifest", () =>
        {
            if (!randomizer.CanExportManifest) return;
            using var picker = new SaveFileDialog
            { Filter = "Randomizer manifest (*.json)|*.json", FileName = randomizer.ManifestFileName };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(picker.FileName, randomizer.ManifestJson);
                randomizer.SetStatus("Manifest saved.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { randomizer.SetStatus(error.Message); }
        }, Dips(135));
        actions.Controls.AddRange([generateSeed, preview, load, save]);
        var liveShuffleActions = new FlowLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Top, WrapContents = true,
            AccessibleName = "Live item shuffle controls", Margin = Padding.Empty, Padding = Padding.Empty
        };
        var enableLiveShuffle = ButtonFor("Apply item policy in Pitfall", null, Dips(205));
        var disableLiveShuffle = ButtonFor("Disable live item policy", null, Dips(190));
        liveShuffleActions.Controls.AddRange([enableLiveShuffle, disableLiveShuffle]);
        var liveShuffleStatus = new Label
        {
            Text = "Generate a fresh preview before applying.",
            Dock = DockStyle.Top, AutoSize = true, ForeColor = Muted,
            Margin = new Padding(0, Dips(6), 0, 0), AccessibleName = "Live item shuffle status"
        };
        var workflow = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, Dips(10)),
            Padding = Padding.Empty, BackColor = Surface, AccessibleName = "Randomizer actions"
        };
        var previewActionsPane = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1, RowCount = 2, BackColor = Surface,
            Padding = new Padding(Dips(10)), Margin = new Padding(0, 0, Dips(6), 0),
            AccessibleName = "Preview and manifest actions"
        };
        previewActionsPane.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        previewActionsPane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        previewActionsPane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        previewActionsPane.Controls.Add(new Label
        {
            Text = "Preview and manifest", AutoSize = true, ForeColor = Accent,
            Font = V3UiTheme.CreateFont(10f, FontStyle.Bold), Margin = new Padding(0, 0, 0, Dips(8))
        }, 0, 0);
        previewActionsPane.Controls.Add(actions, 0, 1);
        var livePolicyPane = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1, RowCount = 3, BackColor = Surface,
            Padding = new Padding(Dips(10)), Margin = new Padding(Dips(6), 0, 0, 0),
            AccessibleName = "Live item policy actions"
        };
        livePolicyPane.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < 3; row++) livePolicyPane.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        livePolicyPane.Controls.Add(new Label
        {
            Text = "Live item policy", AutoSize = true, ForeColor = Accent,
            Font = V3UiTheme.CreateFont(10f, FontStyle.Bold), Margin = new Padding(0, 0, 0, Dips(8))
        }, 0, 0);
        livePolicyPane.Controls.Add(liveShuffleActions, 0, 1);
        livePolicyPane.Controls.Add(liveShuffleStatus, 0, 2);
        workflow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        workflow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        workflow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        workflow.Controls.Add(previewActionsPane, 0, 0);
        workflow.Controls.Add(livePolicyPane, 1, 0);
        int workflowColumns = 0;
        void ArrangeWorkflow()
        {
            int columns = host.ClientSize.Width < Dips(760) ? 1 : 2;
            if (workflowColumns == columns) return;
            workflow.SuspendLayout();
            workflow.ColumnStyles.Clear();
            workflow.RowStyles.Clear();
            workflow.ColumnCount = columns;
            workflow.RowCount = columns;
            for (int column = 0; column < columns; column++)
                workflow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            for (int row = 0; row < workflow.RowCount; row++)
                workflow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            workflow.SetCellPosition(previewActionsPane, new TableLayoutPanelCellPosition(0, 0));
            workflow.SetCellPosition(livePolicyPane, new TableLayoutPanelCellPosition(columns == 2 ? 1 : 0,
                columns == 2 ? 0 : 1));
            previewActionsPane.Margin = columns == 2 ? new Padding(0, 0, Dips(6), 0) : new Padding(0, 0, 0, Dips(6));
            livePolicyPane.Margin = columns == 2 ? new Padding(Dips(6), 0, 0, 0) : Padding.Empty;
            workflowColumns = columns;
            workflow.ResumeLayout(true);
        }
        ArrangeWorkflow();
        Wide(workflow);
        var status = new Label { AutoSize = true, ForeColor = Muted };
        var summary = new Label { AutoSize = true, ForeColor = Ink };
        status.Margin = new Padding(0, 0, 0, Dips(4));
        summary.Margin = new Padding(0, 0, 0, Dips(8));
        Wide(status);
        Wide(summary);
        var levels = NewPreviewGrid("Preview level order", "Order", "Level", "Status");
        var itemsDraft = NewPreviewGrid("Draft item replacements", "Original item", "Replacement");
        var views = new TableLayoutPanel { Dock = DockStyle.Top, Height = Dips(300),
            ColumnCount = 2, RowCount = 1, AccessibleName = "Randomizer level order and item pool draft" };
        views.ColumnStyles.Add(new(SizeType.Percent, 50));
        views.ColumnStyles.Add(new(SizeType.Percent, 50));
        views.RowStyles.Add(new(SizeType.Percent, 100));
        var levelPane = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Surface, Padding = new(Dips(10)), Margin = new(0, 0, Dips(5), 0),
            AccessibleName = "Preview level order pane" };
        levelPane.RowStyles.Add(new(SizeType.AutoSize));
        levelPane.RowStyles.Add(new(SizeType.Percent, 100));
        levelPane.Controls.Add(new Label { Text = "Level order", AutoSize = true, ForeColor = Accent,
            Font = V3UiTheme.CreateFont(10f, FontStyle.Bold), Margin = new(0, 0, 0, Dips(8)) }, 0, 0);
        levelPane.Controls.Add(levels, 0, 1);
        var itemPane = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Surface, Padding = new(Dips(10)), Margin = new(Dips(5), 0, 0, 0),
            AccessibleName = "Draft item pool pane" };
        itemPane.RowStyles.Add(new(SizeType.AutoSize));
        itemPane.RowStyles.Add(new(SizeType.Percent, 100));
        itemPane.Controls.Add(new Label { Text = "Item pool", AutoSize = true, ForeColor = Accent,
            Font = V3UiTheme.CreateFont(10f, FontStyle.Bold), Margin = new(0, 0, 0, Dips(8)) }, 0, 0);
        itemPane.Controls.Add(itemsDraft, 0, 1);
        views.Controls.Add(levelPane, 0, 0);
        views.Controls.Add(itemPane, 1, 0);
        Wide(views);
        int previewColumns = 2;
        void ArrangePreviewViews()
        {
            if (views.IsDisposed) return;
            // Use the width the preview tables actually receive, not the outer
            // page width (which also includes navigation and page padding). At
            // typical desktop sizes this lets both drafts sit side by side;
            // compact windows still stack them before either table gets cramped.
            int columns = views.ClientSize.Width < Dips(760) ? 1 : 2;
            if (previewColumns == columns) return;
            views.SuspendLayout();
            views.ColumnStyles.Clear();
            views.RowStyles.Clear();
            views.ColumnCount = columns;
            views.RowCount = columns == 1 ? 2 : 1;
            for (int column = 0; column < columns; column++)
                views.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            for (int row = 0; row < views.RowCount; row++)
                views.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / views.RowCount));
            views.SetCellPosition(levelPane, new TableLayoutPanelCellPosition(0, 0));
            views.SetCellPosition(itemPane, new TableLayoutPanelCellPosition(columns == 2 ? 1 : 0, columns == 2 ? 0 : 1));
            levelPane.Margin = columns == 2 ? new(0, 0, Dips(5), 0) : new(0, 0, 0, Dips(6));
            itemPane.Margin = columns == 2 ? new(Dips(5), 0, 0, 0) : new(0);
            previewColumns = columns;
            views.ResumeLayout(true);
        }
        bool resizePreviewPending = false;
        void QueuePreviewResize(object? sender, EventArgs e)
        {
            if (resizePreviewPending || views.IsDisposed || !views.IsHandleCreated) return;
            resizePreviewPending = true;
            try
            {
                views.BeginInvoke((Action)(() =>
                {
                    resizePreviewPending = false;
                    if (!views.IsDisposed && views.IsHandleCreated) ResizePreviewViews(null, EventArgs.Empty);
                }));
            }
            catch (InvalidOperationException) { resizePreviewPending = false; }
        }
        void ResizePreviewViews(object? sender, EventArgs e)
        {
            if (views.IsDisposed) return;
            ArrangeWorkflow();
            ArrangePreviewViews();
            int desiredHeight = Math.Max(Dips(220), host.ClientSize.Height - Dips(235));
            if (views.Height != desiredHeight) views.Height = desiredHeight;
        }
        host.SizeChanged += QueuePreviewResize;
        views.SizeChanged += QueuePreviewResize;
        QueuePreviewResize(null, EventArgs.Empty);
        seed.TextChanged += (_, _) => randomizer.SeedInput = seed.Text;
        modes.SelectedIndexChanged += (_, _) => randomizer.SelectedGameMode = (string)modes.SelectedItem!;
        items.SelectedIndexChanged += (_, _) =>
        {
            if (items.SelectedValue is string policy) randomizer.SelectedItemPolicy = policy;
        };
        randomizer.PropertyChanged += Changed;
        randomizer.Levels.CollectionChanged += LevelsChanged;
        var liveShuffleTimer = new System.Windows.Forms.Timer { Interval = 750 };
        liveShuffleTimer.Tick += (_, _) =>
        {
            UpdateLiveShuffleControls();
            if (PcLevelRequirementGrantService.IsEnabled && !liveShuffleBusy &&
                !string.IsNullOrWhiteSpace(PcLevelRequirementGrantService.LastStatus))
                liveShuffleStatus.Text = PcLevelRequirementGrantService.LastStatus;
        };
        liveShuffleTimer.Start();
        table.Disposed += (_, _) =>
        {
            host.SizeChanged -= QueuePreviewResize;
            views.SizeChanged -= QueuePreviewResize;
            randomizer.PropertyChanged -= Changed;
            randomizer.Levels.CollectionChanged -= LevelsChanged;
            liveShuffleTimer.Stop();
            liveShuffleTimer.Dispose();
        };
        Changed(null, new(null));
        UpdateLevels();
        UpdateItemDraft();

        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (seed.Text != randomizer.SeedInput) seed.Text = randomizer.SeedInput;
            if (!Equals(modes.SelectedItem, randomizer.SelectedGameMode)) modes.SelectedItem = randomizer.SelectedGameMode;
            if (!Equals(items.SelectedValue, randomizer.SelectedItemPolicy)) items.SelectedValue = randomizer.SelectedItemPolicy;
            generateSeed.Enabled = preview.Enabled = load.Enabled = seed.Enabled = modes.Enabled = items.Enabled = !randomizer.IsGenerating;
            save.Enabled = randomizer.CanExportManifest;
            if (e.PropertyName == nameof(randomizer.InventoryPoolDraft) || e.PropertyName == nameof(randomizer.SelectedItemPolicy)) UpdateItemDraft();
            UpdateLiveShuffleControls();
            status.Text = randomizer.Status;
            string conciseSummary = randomizer.Summary;
            int fingerprint = conciseSummary.IndexOf(" · world model SHA-256", StringComparison.Ordinal);
            if (fingerprint >= 0) conciseSummary = conciseSummary[..fingerprint];
            summary.Text = randomizer.HasPreview ? conciseSummary + " · " + randomizer.PreviewFreshnessText : "";
            summary.AccessibleDescription = randomizer.Summary;
        }
        void LevelsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => UpdateLevels();
        void UpdateLevels()
        {
            levels.SuspendLayout();
            levels.Rows.Clear();
            foreach (var level in randomizer.Levels)
                levels.Rows.Add(level.Order.ToString(), level.Name, level.LoadabilityStatus);
            levels.ResumeLayout();
        }
        void UpdateItemDraft()
        {
            itemsDraft.SuspendLayout();
            itemsDraft.Rows.Clear();
            if (randomizer.SelectedItemPolicy is not ("No Items" or "No item rewards"))
                foreach (var entry in randomizer.InventoryPoolDraft)
                    itemsDraft.Rows.Add(entry.OriginalItem, entry.ReplacementItem);
            itemsDraft.ResumeLayout();
        }

        DataGridView NewPreviewGrid(string title, params string[] headers)
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, AccessibleName = title, BackColor = V3UiTheme.Panel,
                ForeColor = V3UiTheme.Text, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, AllowUserToResizeColumns = false, AutoGenerateColumns = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, ReadOnly = true,
                RowHeadersVisible = false, MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                GridColor = V3UiTheme.Border, BackgroundColor = V3UiTheme.Panel,
                ColumnHeadersDefaultCellStyle = { SelectionBackColor = V3UiTheme.Raised, SelectionForeColor = V3UiTheme.Text },
                DefaultCellStyle = { SelectionBackColor = V3UiTheme.Hover, SelectionForeColor = V3UiTheme.Text }
            };
            for (int index = 0; index < headers.Length; index++)
            {
                string header = headers[index];
                grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = header, Name = header, SortMode = DataGridViewColumnSortMode.NotSortable,
                    MinimumWidth = 2, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                    FillWeight = headers.Length == 3 ? index switch { 0 => 14, 1 => 52, _ => 34 } : 50
                });
            }
            V3UiTheme.ApplyPage(grid);
            return grid;
        }
        void UpdateLiveShuffleControls()
        {
            bool connected = processId is not null && install is { IsPlausible: true };
            bool previewReady = randomizer.TryGetLiveItemPolicy(out _, out _, out _, out string reason);
            enableLiveShuffle.Enabled = !randomizer.IsGenerating && !liveShuffleBusy &&
                connected && previewReady;
            disableLiveShuffle.Enabled = !liveShuffleBusy && connected;
            if (!connected)
                liveShuffleStatus.Text = "Connect to Pitfall to apply or disable a live item policy.";
            else if (!previewReady && !liveShuffleBusy)
                liveShuffleStatus.Text = reason;
        }
        enableLiveShuffle.Click += async (_, _) =>
        {
            if (liveShuffleBusy) return;
            if (!randomizer.TryGetLiveItemPolicy(out uint[] mapping, out bool enableItemRewards,
                    out bool grantRequirements, out string reason))
            {
                liveShuffleStatus.Text = reason;
                return;
            }
            if (processId is not int pid || install is not { IsPlausible: true } location)
            {
                liveShuffleStatus.Text = "Connect to the selected PC game before applying the shuffle.";
                return;
            }
            liveShuffleBusy = true;
            UpdateLiveShuffleControls();
            liveShuffleStatus.Text = "Applying the item policy on Pitfall's game thread…";
            try
            {
                string executable = PitfallExecutablePath;
                var result = await PcLiveItemRandomizerService.SetAsync(pid, executable, ShimSource, mapping,
                    enabled: true, grantItems: enableItemRewards);
                if (result.Success && grantRequirements)
                {
                    PcLevelRequirementGrantService.Configure(pid, executable, ShimSource,
                        RandomizerSeededOrder.NormalizeSeed(randomizer.SeedInput), turnOn: true);
                    if (telemetrySnapshot?.CurrentLevelCrc is uint currentLevel && currentLevel != 0)
                    {
                        string grantStatus = await PcLevelRequirementGrantService.ProcessLevelEntryAsync(
                            pid, executable, ShimSource, currentLevel);
                        if (!string.IsNullOrWhiteSpace(grantStatus)) liveShuffleStatus.Text = grantStatus;
                    }
                    else if (!liveShuffleStatus.IsDisposed)
                        liveShuffleStatus.Text = result.Message + " Location requirements will be checked on the next level load.";
                }
                else if (result.Success)
                    PcLevelRequirementGrantService.Configure(pid, executable, ShimSource, "", turnOn: false);
                if (!liveShuffleStatus.IsDisposed && processId == pid && ReferenceEquals(install, location))
                    liveShuffleStatus.Text = !result.Success ? result.Message :
                        grantRequirements && PcLevelRequirementGrantService.IsEnabled
                            ? PcLevelRequirementGrantService.LastStatus
                            : ItemBehaviorSummary(randomizer.SelectedItemPolicy);
            }
            finally
            {
                liveShuffleBusy = false;
                if (!liveShuffleStatus.IsDisposed) UpdateLiveShuffleControls();
            }
        };
        disableLiveShuffle.Click += async (_, _) =>
        {
            if (liveShuffleBusy || processId is not int pid ||
                install is not { IsPlausible: true } location) return;
            liveShuffleBusy = true;
            UpdateLiveShuffleControls();
            liveShuffleStatus.Text = "Disabling the live item shuffle…";
            try
            {
                string executable = PitfallExecutablePath;
                var result = await PcLiveItemRandomizerService.SetAsync(pid, executable, ShimSource, [], enabled: false, grantItems: true);
                if (result.Success) PcLevelRequirementGrantService.Configure(pid, executable, ShimSource, "", turnOn: false);
                if (!liveShuffleStatus.IsDisposed && processId == pid && ReferenceEquals(install, location))
                    liveShuffleStatus.Text = result.Message;
            }
            finally
            {
                liveShuffleBusy = false;
                if (!liveShuffleStatus.IsDisposed) UpdateLiveShuffleControls();
            }
        };
        string ItemBehaviorSummary(string policy) => policy switch
        {
            "Shuffle pickups only" or "Shuffle items only" or "Shuffle only" => "Pickups shuffled; entry grants off.",
            "Grant required gear on entry" or "Grant missing gear only" or "Grant requirements only" => "Original pickups; mapped requirements granted on entry.",
            "No item rewards" or "No Items" => "Nine recognized rewards suppressed; other rewards unchanged.",
            _ => "Pickups shuffled; mapped missing gear granted on entry."
        };

        void Wide(Control control)
        {
            table.Controls.Add(control, 0, table.RowCount++);
            table.SetColumnSpan(control, 2);
        }
        ComboBox Choice(string label, IEnumerable<string> choices, string selected)
        {
            var control = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(150), AccessibleName = label };
            control.Items.AddRange(choices.Cast<object>().ToArray());
            control.SelectedItem = selected;
            return control;
        }
    }
}
