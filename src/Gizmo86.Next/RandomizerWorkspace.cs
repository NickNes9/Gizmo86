using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    readonly RandomizerPreviewViewModel randomizer = new();

    void OpenRandomizer(TableLayoutPanel table)
    {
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
        var status = new Label { AutoSize = true, ForeColor = Muted };
        var summary = new Label { AutoSize = true, ForeColor = Ink };
        Wide(status);
        Wide(summary);
        var levels = new ListView { View = View.Details, FullRowSelect = true, Dock = DockStyle.Top,
            Height = Dips(300), BackColor = PanelColor, ForeColor = Ink, AccessibleName = "Preview level order" };
        levels.Columns.Add("Order", Dips(64));
        levels.Columns.Add("Level", Dips(245));
        levels.Columns.Add("Status", Dips(146));
        Wide(levels);
        seed.TextChanged += (_, _) => randomizer.SeedInput = seed.Text;
        modes.SelectedIndexChanged += (_, _) => randomizer.SelectedGameMode = (string)modes.SelectedItem!;
        items.SelectedIndexChanged += (_, _) => randomizer.SelectedItemPolicy = (string)items.SelectedItem!;
        randomizer.PropertyChanged += Changed;
        randomizer.Levels.CollectionChanged += LevelsChanged;
        table.Disposed += (_, _) =>
        {
            randomizer.PropertyChanged -= Changed;
            randomizer.Levels.CollectionChanged -= LevelsChanged;
        };
        Changed(null, new(null));
        UpdateLevels();

        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (seed.Text != randomizer.SeedInput) seed.Text = randomizer.SeedInput;
            if (!Equals(modes.SelectedItem, randomizer.SelectedGameMode)) modes.SelectedItem = randomizer.SelectedGameMode;
            if (!Equals(items.SelectedItem, randomizer.SelectedItemPolicy)) items.SelectedItem = randomizer.SelectedItemPolicy;
            generateSeed.Enabled = preview.Enabled = load.Enabled = seed.Enabled = modes.Enabled = items.Enabled = !randomizer.IsGenerating;
            save.Enabled = randomizer.CanExportManifest;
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
