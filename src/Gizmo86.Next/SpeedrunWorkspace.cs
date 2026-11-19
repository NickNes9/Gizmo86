using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    readonly SpeedrunClock speedrun = new();
    readonly System.Windows.Forms.Timer speedrunPulse = new() { Interval = 15 };
    Action? showSpeedrun;

    void StartSpeedrunClock()
    {
        speedrunPulse.Tick += (_, _) =>
        {
            speedrun.Advance();
            if (route == "Speedrun") showSpeedrun?.Invoke();
        };
        speedrunPulse.Start();
    }

    void OpenSpeedrun(TableLayoutPanel table)
    {
        Row(table, "Global time");
        Row(table, "Timer status");
        var options = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        AddOption("Global timer", speedrun.GlobalTimerEnabled, value => speedrun.GlobalTimerEnabled = value);
        AddOption("Level visits", speedrun.LevelSplitsEnabled, value => speedrun.LevelSplitsEnabled = value);
        AddOption("Pause on focus loss", speedrun.AutoPauseTimersOnFocusLoss, value => speedrun.AutoPauseTimersOnFocusLoss = value);
        Wide(options);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        actions.Controls.Add(ButtonFor("Export CSV", () =>
        {
            using var picker = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "Gizmo86-speedrun.csv" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(picker.FileName, speedrun.CreateSpeedrunCsv());
                Set("Export status", "Timing CSV saved.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Set("Export status", error.Message); }
        }, Dips(130)));
        actions.Controls.Add(ButtonFor("Clear global", () =>
        {
            if (MessageBox.Show(this, "Clear saved global time?", "Speedrun", MessageBoxButtons.OKCancel) == DialogResult.OK)
                speedrun.ClearGlobalTimer();
        }, Dips(130)));
        actions.Controls.Add(ButtonFor("Clear visits", () =>
        {
            if (MessageBox.Show(this, "Clear the visit list?", "Speedrun", MessageBoxButtons.OKCancel) == DialogResult.OK)
                speedrun.ClearLevelSplits();
        }, Dips(130)));
        Wide(actions);
        Row(table, "Export status");
        var summaries = MakeList("Latest and personal best", Dips(152), ("Level", 210), ("Latest", 180), ("Personal best", 165));
        var visits = MakeList("Level visits", Dips(170), ("Visit", 62), ("Level", 190), ("Elapsed", 183), ("State", 108));
        showSpeedrun = () =>
        {
            Set("Global time", speedrun.GlobalElapsedWithFramesText);
            Set("Timer status", speedrun.SpeedrunTimerStatus);
            var splits = speedrun.LevelSplits;
            if (visits.Items.Count > splits.Count) visits.Items.Clear();
            for (int index = 0; index < splits.Count; index++)
            {
                var split = splits[index];
                if (index == visits.Items.Count)
                    visits.Items.Add(new ListViewItem([split.VisitLabel, split.LevelName, split.ElapsedWithFramesText, split.StateText]));
                else
                {
                    var row = visits.Items[index].SubItems;
                    if (row[2].Text != split.ElapsedWithFramesText) row[2].Text = split.ElapsedWithFramesText;
                    if (row[3].Text != split.StateText) row[3].Text = split.StateText;
                }
            }
            var records = speedrun.LevelVisitSummaries;
            if (summaries.Items.Count != records.Count)
            {
                summaries.Items.Clear();
                foreach (var summary in records) summaries.Items.Add(new ListViewItem([summary.LevelName, "", ""]));
            }
            for (int index = 0; index < records.Count; index++)
            {
                var summary = records[index];
                var item = summaries.Items[index];
                item.UseItemStyleForSubItems = false;
                item.SubItems[0].Text = summary.LevelName;
                string latest = summary.LatestWithFramesText;
                if (item.SubItems[1].Text != latest) item.SubItems[1].Text = latest;
                string best = summary.PersonalBestWithFramesText;
                if (item.SubItems[2].Text != best) item.SubItems[2].Text = best;
                item.SubItems[1].ForeColor = summary.PersonalBestTicks is not long reference ? Ink :
                    summary.LatestTicks < reference ? Color.LightGreen :
                    summary.LatestTicks > reference ? Color.LightSalmon : Ink;
            }
        };
        table.Disposed += (_, _) => showSpeedrun = null;
        showSpeedrun();

        ListView MakeList(string title, int height, params (string Name, int Width)[] columns)
        {
            Wide(new Label { Text = title, AutoSize = true, ForeColor = Accent });
            var list = new ListView { View = View.Details, Dock = DockStyle.Top, Height = height,
                AccessibleName = title, BackColor = PanelColor, ForeColor = Ink };
            foreach (var column in columns) list.Columns.Add(column.Name, Dips(column.Width));
            Wide(list);
            return list;
        }
        void Wide(Control control)
        {
            table.Controls.Add(control, 0, table.RowCount++);
            table.SetColumnSpan(control, 2);
        }
        void AddOption(string text, bool current, Action<bool> change)
        {
            var input = new CheckBox { Text = text, Checked = current, AutoSize = true };
            input.CheckedChanged += (_, _) => change(input.Checked);
            options.Controls.Add(input);
        }
    }
}
