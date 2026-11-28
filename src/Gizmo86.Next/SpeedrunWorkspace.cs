using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    readonly SpeedrunClock speedrun = new();
    // Sample the shared Present counter frequently enough for high-refresh displays.
    // The game-memory loading/zone sampler remains separately capped at 15 ms.
    readonly System.Windows.Forms.Timer speedrunPulse = new() { Interval = 4 };
    Action? showSpeedrun;
    readonly Dictionary<uint, SpeedrunReferenceSplit> speedrunReferenceByCrc = [];
    readonly Dictionary<string, SpeedrunReferenceSplit> speedrunReferenceByName = new(StringComparer.Ordinal);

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
            {
                speedrun.ClearGlobalTimer();
                showSpeedrun?.Invoke();
            }
        }, Dips(130)));
        actions.Controls.Add(ButtonFor("Clear visits", () =>
        {
            if (MessageBox.Show(this, "Clear saved visits, Latest times, and personal bests? The current level timer will restart at zero.",
                    "Speedrun", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK)
            {
                speedrun.ClearLevelSplits();
                showSpeedrun?.Invoke();
            }
        }, Dips(130)));
        actions.Controls.Add(ButtonFor("Clear all speedrun data", () =>
        {
            if (MessageBox.Show(this,
                    "Clear the saved global time, level visits and personal bests, and the imported comparison? The current level timer will restart at zero.",
                    "Speedrun", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            speedrun.ClearGlobalTimer();
            speedrun.ClearLevelSplits();
            speedrunReferenceByCrc.Clear();
            speedrunReferenceByName.Clear();
            Set("Comparison", "No comparison imported.");
            showSpeedrun?.Invoke();
        }, Dips(185)));
        actions.Controls.Add(ButtonFor("Import comparison…", () =>
        {
            using var picker = new OpenFileDialog { Filter = "Speedrun CSV (*.csv)|*.csv|All files (*.*)|*.*" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                IReadOnlyList<SpeedrunReferenceSplit> imported = SpeedrunComparisonCsvImporter.Parse(File.ReadAllText(picker.FileName));
                speedrunReferenceByCrc.Clear();
                speedrunReferenceByName.Clear();
                foreach (SpeedrunReferenceSplit split in imported)
                {
                    if (split.LevelCrc is uint crc) speedrunReferenceByCrc[crc] = split;
                    speedrunReferenceByName[NormalizeComparisonName(split.LevelName)] = split;
                }
                Set("Comparison", $"{imported.Count:N0} level times · {Path.GetFileName(picker.FileName)}");
                showSpeedrun?.Invoke();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            { Set("Comparison", "Could not read comparison: " + error.Message); }
        }, Dips(165)));
        actions.Controls.Add(ButtonFor("Clear comparison", () =>
        {
            speedrunReferenceByCrc.Clear();
            speedrunReferenceByName.Clear();
            Set("Comparison", "No comparison imported.");
            showSpeedrun?.Invoke();
        }, Dips(145)));
        Wide(actions);
        Row(table, "Export status");
        Row(table, "Comparison");
        var summaries = MakeList("Latest, personal best, and comparison", Dips(170),
            ("Level", 190), ("Latest", 160), ("Personal best", 150), ("Other runner", 155), ("Difference", 145));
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
                    if (row[0].Text != split.VisitLabel) row[0].Text = split.VisitLabel;
                    if (row[1].Text != split.LevelName) row[1].Text = split.LevelName;
                    if (row[2].Text != split.ElapsedWithFramesText) row[2].Text = split.ElapsedWithFramesText;
                    if (row[3].Text != split.StateText) row[3].Text = split.StateText;
                }
            }
            var records = speedrun.LevelVisitSummaries;
            var displayRows = new List<(string Key, string Name, SpeedrunLevelSummary? Local, SpeedrunReferenceSplit? Reference)>(
                records.Count + speedrunReferenceByCrc.Count + speedrunReferenceByName.Count);
            var usedReferences = new HashSet<SpeedrunReferenceSplit>();
            foreach (var summary in records)
            {
                SpeedrunReferenceSplit? imported = FindReference(summary.LevelCrc, summary.LevelName);
                if (imported is not null) usedReferences.Add(imported);
                displayRows.Add((ComparisonKey(summary.LevelCrc, summary.LevelName), summary.LevelName, summary, imported));
            }
            var listedReferences = new HashSet<SpeedrunReferenceSplit>();
            foreach (SpeedrunReferenceSplit imported in speedrunReferenceByCrc.Values.Concat(speedrunReferenceByName.Values))
            {
                if (usedReferences.Contains(imported) || !listedReferences.Add(imported)) continue;
                displayRows.Add((ComparisonKey(imported.LevelCrc, imported.LevelName), imported.LevelName, null, imported));
            }
            displayRows.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
            bool rebuildRows = summaries.Items.Count != displayRows.Count;
            if (!rebuildRows)
                for (int index = 0; index < displayRows.Count; index++)
                    if (!Equals(summaries.Items[index].Tag, displayRows[index].Key)) { rebuildRows = true; break; }
            if (rebuildRows)
            {
                summaries.Items.Clear();
                foreach (var row in displayRows)
                    summaries.Items.Add(new ListViewItem([row.Name, "—", "—", "—", "—"]) { Tag = row.Key });
            }
            for (int index = 0; index < displayRows.Count; index++)
            {
                var (key, name, local, imported) = displayRows[index];
                var item = summaries.Items[index];
                if (item.UseItemStyleForSubItems) item.UseItemStyleForSubItems = false;
                if (item.Tag is null) item.Tag = key;
                if (item.SubItems[0].Text != name) item.SubItems[0].Text = name;
                string latest = local?.LatestWithFramesText ?? "—";
                if (item.SubItems[1].Text != latest) item.SubItems[1].Text = latest;
                string best = local?.PersonalBestWithFramesText ?? "—";
                if (item.SubItems[2].Text != best) item.SubItems[2].Text = best;
                Color latestColor = Ink;
                if (local is { PersonalBestTicks: long personalBest })
                {
                    if (local.LatestTicks < personalBest) latestColor = Color.LightGreen;
                    else if (local.LatestTicks > personalBest) latestColor = Color.LightSalmon;
                }
                if (item.SubItems[1].ForeColor != latestColor) item.SubItems[1].ForeColor = latestColor;
                string comparisonTime = imported is null ? "—" : FormatReference(imported);
                if (item.SubItems[3].Text != comparisonTime) item.SubItems[3].Text = comparisonTime;
                long? localBest = local?.PersonalBestTicks;
                string difference = "—";
                if (imported is not null && localBest is long bestTicks)
                {
                    var parts = new List<string>();
                    string timeDifference = FormatDifference(bestTicks, imported.ElapsedTicks);
                    if (timeDifference.Length > 0) parts.Add(timeDifference);
                    // A time tie is displayed as a dash, even if the imported
                    // frame count differs. Do not let the secondary frame delta
                    // turn an equal-time result back into a slower/faster label.
                    if (timeDifference.Length > 0 && imported.TotalFrames is long referenceFrames &&
                        local?.PersonalBestTotalFrames is long localFrames)
                    {
                        string frameDifference = FormatFrameDifference(localFrames, referenceFrames);
                        if (frameDifference.Length > 0) parts.Add(frameDifference);
                    }
                    difference = parts.Count == 0 ? "—" : string.Join(" · ", parts);
                }
                if (item.SubItems[4].Text != difference) item.SubItems[4].Text = difference;
                Color differenceColor = Ink;
                if (imported is not null && localBest is long bestForColor)
                {
                    if (bestForColor < imported.ElapsedTicks) differenceColor = Color.LightGreen;
                    else if (bestForColor > imported.ElapsedTicks) differenceColor = Color.LightSalmon;
                }
                if (item.SubItems[4].ForeColor != differenceColor) item.SubItems[4].ForeColor = differenceColor;
            }
            if (speedrunReferenceByCrc.Count == 0 && speedrunReferenceByName.Count == 0)
                Set("Comparison", "No comparison imported.");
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

        SpeedrunReferenceSplit? FindReference(uint crc, string name) =>
            speedrunReferenceByCrc.GetValueOrDefault(crc) ??
            speedrunReferenceByName.GetValueOrDefault(NormalizeComparisonName(name));

        static string ComparisonKey(uint? crc, string name) => crc is uint value
            ? $"crc:{value:X8}"
            : "name:" + NormalizeComparisonName(name);

        static string NormalizeComparisonName(string value) =>
            new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        static string FormatReference(SpeedrunReferenceSplit reference)
        {
            TimeSpan elapsed = TimeSpan.FromTicks(reference.ElapsedTicks);
            long hours = (long)Math.Floor(elapsed.TotalHours);
            string formatted = $"{hours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}:{elapsed.Milliseconds:000}";
            return reference.TotalFrames is long frames ? $"{formatted} ({frames:N0} frames)" : formatted;
        }

        static string FormatFrameDifference(long localFrames, long referenceFrames)
        {
            if (localFrames == referenceFrames) return "";
            bool faster = localFrames < referenceFrames;
            bool slower = localFrames > referenceFrames;
            ulong magnitude = faster ? (ulong)referenceFrames - (ulong)localFrames
                : slower ? (ulong)localFrames - (ulong)referenceFrames : 0;
            string sign = faster ? "−" : slower ? "+" : "±";
            string relation = faster ? " faster" : slower ? " slower" : " equal";
            return $"{sign}{magnitude:N0} frames{relation}";
        }

        static string FormatDifference(long localTicks, long referenceTicks)
        {
            // The comparison is displayed to millisecond precision. Values that
            // round to the same displayed time are ties, not "slower" runs.
            if (localTicks / TimeSpan.TicksPerMillisecond == referenceTicks / TimeSpan.TicksPerMillisecond)
                return "";
            bool faster = localTicks < referenceTicks;
            bool slower = localTicks > referenceTicks;
            long deltaTicks = faster ? -(referenceTicks - localTicks)
                : slower ? localTicks - referenceTicks : 0;
            double totalTicks = Math.Abs((double)deltaTicks);
            TimeSpan difference = TimeSpan.FromTicks((long)Math.Min(totalTicks, TimeSpan.MaxValue.Ticks));
            long hours = (long)Math.Floor(difference.TotalHours);
            string sign = faster ? "−" : slower ? "+" : "±";
            string relation = faster ? " faster" : slower ? " slower" : " equal";
            return $"{sign}{hours:00}:{difference.Minutes:00}:{difference.Seconds:00}:{difference.Milliseconds:000}{relation}";
        }
    }
}
