using Gizmo86.Desktop.ViewModels;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Gameplay;

sealed partial class Workspace
{
    readonly RandomizerPreviewViewModel randomizer = new();

    void OpenRandomizer(TableLayoutPanel table)
    {
        bool liveShuffleBusy = false;
        var seed = new TextBox { Width = Dips(220), Text = randomizer.SeedInput, AccessibleName = "Seed" };
        var modes = Choice("Mode", randomizer.GameModes, randomizer.SelectedGameMode);
        var items = Choice("Items", randomizer.ItemPolicies, randomizer.SelectedItemPolicy);
        Field("Seed", seed);
        Field("Mode", modes);
        Field("Items", items);

        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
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
        Wide(actions);
        var liveShuffleActions = new FlowLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Top, WrapContents = true,
            AccessibleName = "Live item shuffle controls"
        };
        var enableLiveShuffle = ButtonFor("Apply item policy in Pitfall", null, Dips(205));
        var disableLiveShuffle = ButtonFor("Disable live item policy", null, Dips(190));
        liveShuffleActions.Controls.AddRange([enableLiveShuffle, disableLiveShuffle]);
        Wide(liveShuffleActions);
        var liveShuffleStatus = new Label
        {
            Text = "Grant Items keeps the seeded pickup shuffle and grants safely mapped missing requirements on level entry. No Items suppresses recognized inventory rewards.",
            AutoSize = true, ForeColor = Muted, AccessibleName = "Live item shuffle status"
        };
        Wide(liveShuffleStatus);
        var status = new Label { AutoSize = true, ForeColor = Muted };
        var summary = new Label { AutoSize = true, ForeColor = Ink };
        Wide(status);
        Wide(summary);
        var levels = new ListView { View = View.Details, FullRowSelect = true, Dock = DockStyle.Top,
            BackColor = PanelColor, ForeColor = Ink, AccessibleName = "Preview level order" };
        levels.Dock = DockStyle.Fill;
        levels.Columns.Add("Order", Dips(64));
        levels.Columns.Add("Level", Dips(245));
        levels.Columns.Add("Status", Dips(146));
        var itemsDraft = new ListView { View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill,
            BackColor = PanelColor, ForeColor = Ink, AccessibleName = "Draft item replacements" };
        itemsDraft.Columns.Add("Original item", Dips(175));
        itemsDraft.Columns.Add("Replacement", Dips(175));
        var views = new TabControl { Dock = DockStyle.Top, Height = Dips(315), AccessibleName = "Randomizer previews" };
        var levelPage = new TabPage("Level order");
        levelPage.Controls.Add(levels);
        var itemPage = new TabPage("Item pool draft") { BackColor = PanelColor };
        var draftNote = new Label { Text = "Seeded pickup shuffle · known missing location requirements are granted on entry",
            ForeColor = Muted, Dock = DockStyle.Top, Height = Dips(25), Padding = new(4, 4, 0, 0) };
        itemPage.Controls.Add(itemsDraft);
        itemPage.Controls.Add(draftNote);
        views.TabPages.AddRange([levelPage, itemPage]);
        Wide(views);
        seed.TextChanged += (_, _) => randomizer.SeedInput = seed.Text;
        modes.SelectedIndexChanged += (_, _) => randomizer.SelectedGameMode = (string)modes.SelectedItem!;
        items.SelectedIndexChanged += (_, _) => randomizer.SelectedItemPolicy = (string)items.SelectedItem!;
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
            if (!Equals(items.SelectedItem, randomizer.SelectedItemPolicy)) items.SelectedItem = randomizer.SelectedItemPolicy;
            generateSeed.Enabled = preview.Enabled = load.Enabled = seed.Enabled = modes.Enabled = items.Enabled = !randomizer.IsGenerating;
            save.Enabled = randomizer.CanExportManifest;
            if (e.PropertyName == nameof(randomizer.InventoryPoolDraft) || e.PropertyName == nameof(randomizer.SelectedItemPolicy)) UpdateItemDraft();
            UpdateLiveShuffleControls();
            status.Text = randomizer.Status;
            summary.Text = randomizer.HasPreview ? randomizer.Summary + " " + randomizer.PreviewFreshnessText : "Offline preview";
        }
        void LevelsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => UpdateLevels();
        void UpdateLevels()
        {
            levels.BeginUpdate();
            levels.Items.Clear();
            foreach (var level in randomizer.Levels)
                levels.Items.Add(new ListViewItem([level.Order.ToString(), level.Name, level.LoadabilityStatus]));
            levels.EndUpdate();
        }
        void UpdateItemDraft()
        {
            draftNote.Text = randomizer.SelectedItemPolicy == "No Items"
                ? "No Items suppresses nine recognized inventory rewards; non-inventory rewards remain unchanged."
                : "Seeded pickup shuffle · grants known missing location requirements on entry";
            itemsDraft.BeginUpdate();
            itemsDraft.Items.Clear();
            foreach (var entry in randomizer.InventoryPoolDraft)
                itemsDraft.Items.Add(new ListViewItem([entry.OriginalItem, entry.ReplacementItem]));
            itemsDraft.EndUpdate();
        }
        void UpdateLiveShuffleControls()
        {
            bool connected = processId is not null && install is { IsPlausible: true };
            bool previewReady = randomizer.TryGetLiveItemPolicy(out _, out _, out string reason);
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
            if (!randomizer.TryGetLiveItemPolicy(out uint[] mapping, out bool grantItems, out string reason))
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
                var result = await PcLiveItemRandomizerService.SetAsync(pid, executable, ShimSource, mapping, enabled: true, grantItems: grantItems);
                if (result.Success && grantItems)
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
                    liveShuffleStatus.Text = PcLevelRequirementGrantService.IsEnabled
                        ? PcLevelRequirementGrantService.LastStatus : result.Message;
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
        void Wide(Control control)
        {
            table.Controls.Add(control, 0, table.RowCount++);
            table.SetColumnSpan(control, 2);
        }
        void Field(string label, Control control)
        {
            int row = table.RowCount++;
            table.Controls.Add(new Label { Text = label, ForeColor = Muted, AutoSize = true, Margin = new(0, 6, 12, 6) }, 0, row);
            table.Controls.Add(control, 1, row);
        }
        ComboBox Choice(string label, IEnumerable<string> choices, string selected)
        {
            var control = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(150), AccessibleName = label };
            control.Items.AddRange(choices.Cast<object>().ToArray());
            control.SelectedItem = selected;
            return control;
        }
    }
}
