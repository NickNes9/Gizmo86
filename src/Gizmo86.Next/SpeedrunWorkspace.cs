using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    readonly SpeedrunClock speedrun = new();
    readonly NativeSpeedrunComparison nativeSpeedrun = new();
    readonly SpeedrunComClient speedrunComClient = new();
    // Clock display and frame counter consumption run independently of state sampling.
    readonly System.Windows.Forms.Timer speedrunPulse = new() { Interval = 4 };
    Action? showSpeedrun;
    PrecisionSpeedrunSampler? precisionSampler;

    void UpdatePrecisionSampler()
    {
        if (!speedrun.PrecisionMode || !speedrun.HasEnabledTimers ||
            processId is not int target || install is null)
        {
            StopPrecisionSampler();
            return;
        }

        string executable = PitfallExecutablePath;
        if (precisionSampler?.ProcessId != target ||
            !string.Equals(precisionSampler.Executable, executable, StringComparison.OrdinalIgnoreCase))
        {
            StopPrecisionSampler();
            precisionSampler = new PrecisionSpeedrunSampler(target, executable);
        }
        precisionSampler.Drain(speedrun.ObservePrecisionSample);
    }

    void StopPrecisionSampler()
    {
        if (precisionSampler is null) return;
        precisionSampler.Dispose();
        precisionSampler.Drain(speedrun.ObservePrecisionSample);
        speedrun.Advance();
        precisionSampler = null;
        speedrun.ResetPrecisionObservation();
    }
    IReadOnlyList<SpeedrunReferenceSplit> speedrunRoute = [];
    readonly Dictionary<uint, SpeedrunReferenceSplit> speedrunReferenceByCrc = [];
    readonly Dictionary<string, SpeedrunReferenceSplit> speedrunReferenceByName = new(StringComparer.Ordinal);
    SpeedrunComGameCatalog? speedrunComCatalog;
    SpeedrunComComparison? speedrunComComparison;
    bool speedrunComComparisonActive;
    string? speedrunComparisonProvenance;
    string? speedrunComparisonTimingBasis;

    void StartSpeedrunClock()
    {
        speedrunPulse.Tick += (_, _) =>
        {
            UpdatePrecisionSampler();
            speedrun.Advance();
            nativeSpeedrun.Poll(speedrun.PrecisionMode && speedrun.GlobalTimerEnabled ? processId : null,
                speedrun.GlobalElapsedTicks, speedrun.PauseInBook, speedrun.BookEdge);
            if (route == "Speedrun") showSpeedrun?.Invoke();
        };
        speedrunPulse.Start();
    }

    void OpenSpeedrun(TableLayoutPanel table)
    {
        Control host = table.Parent ?? table;
        if (host is ScrollableControl scrollHost) scrollHost.AutoScroll = false;
        table.AutoSize = false;
        table.Dock = DockStyle.Fill;
        table.MinimumSize = Size.Empty;
        table.MaximumSize = Size.Empty;
        table.RowStyles.Clear();

        int focusPanelRow = -1, detailsRow = -1;
        var viewPicker = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top,
            Margin = new(0, 0, 0, Dips(6)), AccessibleName = "Speedrun view and timing controls" };
        var focusPanel = new TableLayoutPanel { AutoSize = false,
            ColumnCount = 2, RowCount = 2, Dock = DockStyle.Fill, BackColor = Surface,
            Padding = new(Dips(12)), Margin = new(0, 0, 0, Dips(8)) };
        focusPanel.ColumnStyles.Add(new(SizeType.Percent, 39));
        focusPanel.ColumnStyles.Add(new(SizeType.Percent, 61));
        // The spanning timer label has AutoSize disabled. Reserve its height
        // explicitly so the clock cannot collapse during compact layout.
        focusPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, Dips(62)));
        focusPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var focusSummary = new TableLayoutPanel { AutoSize = false, ColumnCount = 1, RowCount = 0,
            Dock = DockStyle.Fill, BackColor = Surface, Margin = new(0, 0, Dips(10), 0) };
        focusSummary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var focusVisitsHost = new TableLayoutPanel { AutoSize = false, ColumnCount = 1, RowCount = 0,
            Dock = DockStyle.Fill, BackColor = Surface, Margin = new(0) };
        focusVisitsHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        focusPanel.Controls.Add(focusSummary, 0, 1);
        focusPanel.Controls.Add(focusVisitsHost, 1, 1);
        var details = new TableLayoutPanel { AutoSize = false,
            ColumnCount = 2, RowCount = 0, Dock = DockStyle.Fill, Margin = new(0), BackColor = Surface };
        details.ColumnStyles.Add(new(SizeType.AutoSize));
        details.ColumnStyles.Add(new(SizeType.Percent, 100));
        var focusLabels = new Dictionary<string, Label>(StringComparer.Ordinal);
        TextBox manualReferenceInput = null!;
        ComboBox manualReferenceBasis = null!;
        FlowLayoutPanel referenceEditor = null!;
        DataGridView focusVisits = null!;
        bool focusVisitResizePending = false;
        TableLayoutPanel detailLists = null!;
        DataGridView summaries = null!, visits = null!;
        bool detailsResizePending = false;
        FlowLayoutPanel options = null!;
        Button confirmCsvBasis = null!;
        FlowLayoutPanel onlineEditor = null!;
        ComboBox onlineCategoryPicker = null!, onlinePlatformPicker = null!, onlineTimingPicker = null!, onlineRankPicker = null!;
        Button onlineLoadButton = null!, onlineOpenButton = null!;
        Label onlineStatus = null!;
        bool populatingOnlinePickers = false;
        bool onlineComparisonStale = false;
        bool onlineRequestActive = false;
        string? rankingsError = null;
        var savedRun = ReadProfileSetting<SavedOnlineRun>("lastOnlineRun");
        bool rankingSelectionEdited = false;
        CancellationTokenSource? onlineRequestCancellation = null;
        string? manualReferenceProfileId = null;
        ManualSpeedrunReference? manualReference = null;
        Button focusButton = null!;
        Button detailsButton = null!;
        Button enableGlobalTimer = null!;
        focusButton = ButtonFor("Focus", () => SetView(true), Dips(100));
        detailsButton = ButtonFor("Details", () => SetView(false), Dips(100));
        var includeLoads = new V3CheckBox
        {
            Text = "Include loads", Checked = speedrun.IncludeLoadingTime, AutoSize = true,
            ForeColor = Ink, BackColor = Surface, FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false, AccessibleName = "Include loading time in the speedrun timer"
        };
        includeLoads.CheckedChanged += (_, _) =>
        {
            speedrun.IncludeLoadingTime = includeLoads.Checked;
            showSpeedrun?.Invoke();
        };
        viewPicker.Controls.Add(focusButton);
        viewPicker.Controls.Add(detailsButton);
        AddPageWide(viewPicker);
        BuildFocusPanel();
        if (speedrunComCatalog is not null) ConfigureOnlineCatalog();

        var diagnosticsToggle = ButtonFor("Show timing diagnostics", null, Dips(205));
        diagnosticsToggle.AccessibleName = "Show or hide timing diagnostics";
        diagnosticsToggle.AccessibleDescription = "Optional technical clock and native event details.";
        var timingDiagnostics = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2, RowCount = 0, Dock = DockStyle.Top, Visible = false, Margin = new(0) };
        timingDiagnostics.ColumnStyles.Add(new(SizeType.AutoSize));
        timingDiagnostics.ColumnStyles.Add(new(SizeType.Percent, 100));
        Row(timingDiagnostics, "Clock source");
        Row(timingDiagnostics, "Native events");
        diagnosticsToggle.Click += (_, _) =>
        {
            timingDiagnostics.Visible = !timingDiagnostics.Visible;
            diagnosticsToggle.Text = timingDiagnostics.Visible ? "Hide timing diagnostics" : "Show timing diagnostics";
            diagnosticsToggle.AccessibleDescription = timingDiagnostics.Visible
                ? "Hide the technical clock and native event details."
                : "Show the technical clock and native event details.";
            details.PerformLayout();
        };
        Wide(diagnosticsToggle);
        Wide(timingDiagnostics);
        Set("Clock source", speedrun.TimingSourceText);
        options = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top,
            FlowDirection = FlowDirection.LeftToRight, Margin = new(0, Dips(4), 0, Dips(8)),
            AccessibleDescription = "Timer type, split, pause, and display options. These affect the local practice timer only." };
        FlowLayoutPanel OptionGroup(string title)
        {
            var group = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1, RowCount = 2, Width = Dips(235), BackColor = Surface,
                Margin = new(0, 0, Dips(20), Dips(6)), Padding = Padding.Empty };
            group.ColumnStyles.Add(new(SizeType.Percent, 100));
            group.RowStyles.Add(new(SizeType.AutoSize));
            group.RowStyles.Add(new(SizeType.AutoSize));
            group.Controls.Add(new Label { Text = title, AutoSize = true, ForeColor = Muted,
                Font = V3UiTheme.CreateFont(8.5f, FontStyle.Bold), Margin = new(0, 0, 0, Dips(4)) }, 0, 0);
            var rows = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.TopDown,
                BackColor = Surface, Margin = Padding.Empty, Padding = Padding.Empty };
            group.Controls.Add(rows, 0, 1);
            options.Controls.Add(group);
            return rows;
        }
        FlowLayoutPanel optionTarget = OptionGroup("TIMER");
        optionTarget.Controls.Add(includeLoads);
        AddOption("Record level visits", speedrun.LevelSplitsEnabled, value =>
        {
            speedrun.LevelSplitsEnabled = value;
            showSpeedrun?.Invoke();
        });
        AddOption("Precision timer", speedrun.PrecisionMode, value =>
        {
            if (!value) StopPrecisionSampler();
            speedrun.PrecisionMode = value;
            UpdatePrecisionSampler();
        });
        AddOption("Global timer", speedrun.GlobalTimerEnabled, value => speedrun.GlobalTimerEnabled = value);
        optionTarget = OptionGroup("PAUSE");
        AddOption("Pause when unfocused", speedrun.AutoPauseTimersOnFocusLoss, value => speedrun.AutoPauseTimersOnFocusLoss = value);
        AddOption("Pause in book menu", speedrun.PauseInBook, value => speedrun.PauseInBook = value);
        optionTarget = OptionGroup("TIME DISPLAY");
        nativeSpeedrun.RoundUpToMilliseconds = speedrun.RoundNativeTimeToMilliseconds;
        AddOption("Show milliseconds", speedrun.RoundNativeTimeToMilliseconds, value =>
        {
            speedrun.RoundNativeTimeToMilliseconds = value;
            nativeSpeedrun.RoundUpToMilliseconds = value;
            showSpeedrun?.Invoke();
        });
        options.Visible = true;
        options.AccessibleName = "Speedrun timer options";
        AddPageWide(options);
        AddPageWide(focusPanel);
        AddPageWide(details);
        SetView(true);
        host.SizeChanged += ResizeSpeedrunFocus;
        ResizeSpeedrunFocus(host, EventArgs.Empty);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        actions.Controls.Add(ButtonFor("Copy timing comparison", () =>
        {
            try
            {
                Clipboard.SetText(nativeSpeedrun.Report);
                refreshStatus.Text = "Timing comparison copied.";
            }
            catch (System.Runtime.InteropServices.ExternalException error)
            {
                refreshStatus.Text = error.Message;
            }
        }, Dips(186)));
        actions.Controls.Add(ButtonFor("Export CSV", () =>
        {
            using var picker = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "Gizmo86-speedrun.csv" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(picker.FileName, speedrun.CreateSpeedrunCsv());
                refreshStatus.Text = "Timing CSV saved.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { refreshStatus.Text = error.Message; }
        }, Dips(130)));
        actions.Controls.Add(ButtonFor("Clear global", async () =>
        {
            if (await ConfirmSpeedrunAction("Clear the saved global time?", "Clear global"))
            {
                speedrun.ClearGlobalTimer();
                showSpeedrun?.Invoke();
            }
        }, Dips(130)));
        actions.Controls.Add(ButtonFor("Clear visits", async () =>
        {
            if (await ConfirmSpeedrunAction("Clear saved visits, Latest times, and personal bests? The current level timer will restart at zero.",
                    "Clear visits"))
            {
                speedrun.ClearLevelSplits();
                showSpeedrun?.Invoke();
            }
        }, Dips(130)));
        async Task ClearFocusTimings()
        {
            if (!await ConfirmSpeedrunAction(
                    "Clear the saved global time, level visits and personal bests? The current level timer will restart at zero.",
                    "Clear timings")) return;
            speedrun.ClearGlobalTimer();
            speedrun.ClearLevelSplits();
            showSpeedrun?.Invoke();
        }
        async Task ClearAllSpeedrunData()
        {
            if (!await ConfirmSpeedrunAction(
                    "Clear the saved global time, level visits and personal bests, and the loaded comparison? The current level timer will restart at zero.",
                    "Clear all data")) return;
            speedrun.ClearGlobalTimer();
            speedrun.ClearLevelSplits();
            speedrunRoute = [];
            speedrunReferenceByCrc.Clear();
            speedrunReferenceByName.Clear();
            ClearOnlineSnapshot();
            speedrunComComparison = null;
            speedrunComComparisonActive = false;
            speedrunComparisonProvenance = null;
            speedrunComparisonTimingBasis = null;
            Set("Comparison", "No comparison loaded.");
            showSpeedrun?.Invoke();
        }
        actions.Controls.Add(ButtonFor("Clear all speedrun data", () => _ = ClearAllSpeedrunData(), Dips(185)));
        actions.Controls.Add(ButtonFor("Import comparison…", () =>
        {
            using var picker = new OpenFileDialog { Filter = "Speedrun CSV (*.csv)|*.csv|All files (*.*)|*.*" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                string csv = File.ReadAllText(picker.FileName);
                var imported = SpeedrunComparisonCsvImporter.Parse(csv);
                var route = SpeedrunComparisonCsvImporter.ParseRoute(csv);
                onlineRequestCancellation?.Cancel();
                rankingsError = null;
                speedrunRoute = route;
                speedrunReferenceByCrc.Clear();
                speedrunReferenceByName.Clear();
                foreach (SpeedrunReferenceSplit split in imported)
                {
                    if (split.LevelCrc is uint crc) speedrunReferenceByCrc[crc] = split;
                    else speedrunReferenceByName[NormalizeComparisonName(split.LevelName)] = split;
                }
                speedrunComparisonProvenance = Path.GetFileName(picker.FileName);
                speedrunComparisonTimingBasis = null;
                speedrunComComparisonActive = false;
                onlineComparisonStale = false;
                Set("Comparison", $"{imported.Count:N0} level times · {speedrunComparisonProvenance}");
                showSpeedrun?.Invoke();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            { Set("Comparison", "Could not read comparison: " + error.Message); }
        }, Dips(165)));
        actions.Controls.Add(ButtonFor("Clear comparison", () =>
        {
            speedrunRoute = [];
            speedrunReferenceByCrc.Clear();
            speedrunReferenceByName.Clear();
            ClearOnlineSnapshot();
            speedrunComComparison = null;
            speedrunComComparisonActive = false;
            onlineComparisonStale = false;
            speedrunComparisonProvenance = null;
            speedrunComparisonTimingBasis = null;
            Set("Comparison", "No comparison imported.");
            showSpeedrun?.Invoke();
        }, Dips(145)));
        actions.Controls.Add(ButtonFor("Open timing trace", () =>
        {
            UpdatePrecisionSampler();
            string path = precisionSampler?.TracePath ?? PrecisionSpeedrunSampler.DefaultTracePath;
            try
            {
                if (File.Exists(path))
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = false });
                else refreshStatus.Text = "Enable Speedrun mode and start Pitfall to create the timing trace.";
            }
            catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { refreshStatus.Text = error.Message; }
        }, Dips(150)));
        Wide(actions);
        Row(details, "Comparison");
        summaries = NewList("Latest, personal best, and comparison",
            "Level", "Latest", "Best", "Other runner", "Difference");
        visits = NewList("Level visits", "Visit", "Level", "Elapsed", "State");
        detailLists = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            BackColor = Surface, Margin = new(0) };
        detailLists.ColumnStyles.Add(new(SizeType.Percent, 50));
        detailLists.ColumnStyles.Add(new(SizeType.Percent, 50));
        detailLists.RowStyles.Add(new(SizeType.AutoSize));
        detailLists.RowStyles.Add(new(SizeType.Percent, 100));
        var summaryHeading = new Label { Text = "Latest, personal best, and comparison", AutoSize = true,
            ForeColor = Accent, Margin = new(0, 0, 0, Dips(5)) };
        var visitsHeading = new Label { Text = "Level visits", AutoSize = true,
            ForeColor = Accent, Margin = new(0, 0, 0, Dips(5)) };
        detailLists.Controls.Add(summaryHeading, 0, 0);
        detailLists.Controls.Add(visitsHeading, 1, 0);
        detailLists.Controls.Add(summaries, 0, 1);
        detailLists.Controls.Add(visits, 1, 1);
        int listGridRow = details.RowCount++;
        details.Controls.Add(detailLists, 0, listGridRow);
        details.SetColumnSpan(detailLists, 2);
        while (details.RowStyles.Count < listGridRow) details.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        details.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        detailLists.SizeChanged += (_, _) =>
        {
            ArrangeDetailsLists();
            QueueDetailsListResize();
        };
        summaries.HandleCreated += (_, _) => QueueDetailsListResize();
        visits.HandleCreated += (_, _) => QueueDetailsListResize();
        ArrangeDetailsLists();
        showSpeedrun = () =>
        {
            Set("Clock source", speedrun.TimingSourceText);
            Set("Native events", nativeSpeedrun.Status);
            var splits = speedrun.LevelSplits;
            var activeSplit = splits.LastOrDefault(split => split.IsActive);
            int importedTargetCount = CurrentComparisonReferences().Count;
            string profileId = activeProfile?.Id ?? "";
            if (!string.Equals(manualReferenceProfileId, profileId, StringComparison.Ordinal))
            {
                manualReference = ReadProfileSetting<ManualSpeedrunReference>("manualSpeedrunReference");
                manualReferenceInput.Text = manualReference is null ? "" : ManualSpeedrunReference.Format(manualReference.ElapsedTicks);
                manualReferenceBasis.SelectedIndex = manualReference?.PrecisionMode == true ? 0 : 1;
                manualReferenceProfileId = profileId;
            }
            SpeedrunFocusPresentation focus = SpeedrunFocusPresentation.Create(
                speedrun.PrecisionMode,
                speedrun.IncludeLoadingTime,
                speedrun.PrecisionMode ? "Elapsed time" : $"{speedrun.NominalFrameRate} FPS frame clock",
                FormatTime(DisplayTicks(speedrun.GlobalElapsedTicks)),
                speedrun.GlobalTimerStateText,
                speedrun.PauseInBook,
                activeSplit?.VisitLabel,
                activeSplit?.LevelName,
                activeSplit is null ? null : FormatWithFrames(activeSplit.ElapsedTicks, activeSplit.FramesInSecond),
                activeSplit?.ElapsedTicks,
                null,
                null,
                null,
                FormatDifference);
            SetFocus("Clock mode", focus.ClockModeLabel);
            SetFocus("Timer behavior", focus.ClockDetails);
            SetFocus("Manual total source", manualReference is null ? "No manual total entered" : "User-entered target · unverified");
            SetFocusVisible("Manual total", manualReference is not null);
            SetFocusVisible("Run vs manual total", manualReference is not null);
            SetFocus("Manual total", manualReference is null ? "-" : ManualSpeedrunReference.Format(manualReference.ElapsedTicks));
            SetFocus("Run vs manual total", manualReference is null ? "-" :
                manualReference.PrecisionMode != speedrun.PrecisionMode ? "Timing basis differs" :
                FormatDifference(speedrun.GlobalElapsedTicks, manualReference.ElapsedTicks));
            SetFocus("Current time", focus.GlobalTime);
            SetFocus("Timer state", focus.TimerState);
            enableGlobalTimer.Visible = !speedrun.GlobalTimerEnabled;
            SetFocus("Visit status", !speedrun.LevelSplitsEnabled
                ? "Level visits are off. Enable them above to record new visits."
                : splits.Count == 0 && importedTargetCount > 0 ? "No local visits yet · comparison targets are listed below."
                : splits.Count == 0 ? "Waiting for a loaded level to start the first visit."
                : $"Level visits · * current · {ComparisonSourceShortName()} marks an unvisited target");
            SetFocus("Imported benchmark", CurrentComparisonStatus());
            SetFocus("Online whole-run reference", OnlineGlobalComparisonText());
            SetFocusVisible("Online whole-run reference", speedrunComComparisonActive &&
                speedrunComComparison?.Category.Type == "per-game");
            onlineStatus.Text = onlineRequestActive ? "Contacting speedrun.com…" : CurrentOnlineStatusText();
            onlineOpenButton.Enabled = !onlineRequestActive && speedrunComComparison is not null && !onlineComparisonStale &&
                TrustedSpeedrunComLink(CurrentOnlineBoardUrl());
            confirmCsvBasis.Enabled = !speedrunComComparisonActive && speedrunComparisonProvenance is not null &&
                speedrunComparisonTimingBasis != speedrun.VisitTimingBasis;
            confirmCsvBasis.Visible = !speedrunComComparisonActive && speedrunComparisonProvenance is not null;
            UpdateFocusVisits();
            if (visits.Rows.Count > splits.Count) visits.Rows.Clear();
            for (int index = 0; index < splits.Count; index++)
            {
                var split = splits[index];
                if (index == visits.Rows.Count)
                    visits.Rows.Add(split.VisitLabel, split.LevelName, FormatWithFrames(split.ElapsedTicks, split.FramesInSecond), split.StateText);
                else
                {
                    var row = visits.Rows[index];
                    if (!Equals(row.Cells[0].Value, split.VisitLabel)) row.Cells[0].Value = split.VisitLabel;
                    if (!Equals(row.Cells[1].Value, split.LevelName)) row.Cells[1].Value = split.LevelName;
                    string elapsed = FormatWithFrames(split.ElapsedTicks, split.FramesInSecond);
                    if (!Equals(row.Cells[2].Value, elapsed)) row.Cells[2].Value = elapsed;
                    if (!Equals(row.Cells[3].Value, split.StateText)) row.Cells[3].Value = split.StateText;
                }
            }
            var records = speedrun.LevelVisitSummaries;
            IReadOnlyList<SpeedrunReferenceSplit> currentReferences = CurrentComparisonReferences();
            var displayRows = new List<(string Key, string Name, SpeedrunLevelSummary? Local, SpeedrunReferenceSplit? Reference)>(
                records.Count + currentReferences.Count);
            var usedReferences = new HashSet<SpeedrunReferenceSplit>();
            foreach (var summary in records)
            {
                SpeedrunReferenceSplit? imported = FindReference(summary.LevelCrc, summary.LevelName);
                if (imported is not null) usedReferences.Add(imported);
                displayRows.Add((ComparisonKey(summary.LevelCrc, summary.LevelName), summary.LevelName, summary, imported));
            }
            var listedReferences = new HashSet<SpeedrunReferenceSplit>();
            foreach (SpeedrunReferenceSplit imported in currentReferences)
            {
                if (usedReferences.Contains(imported) || !listedReferences.Add(imported)) continue;
                displayRows.Add((ComparisonKey(imported.LevelCrc, imported.LevelName), imported.LevelName, null, imported));
            }
            displayRows.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
            bool rebuildRows = summaries.Rows.Count != displayRows.Count;
            if (!rebuildRows)
                for (int index = 0; index < displayRows.Count; index++)
                    if (!Equals(summaries.Rows[index].Tag, displayRows[index].Key)) { rebuildRows = true; break; }
            if (rebuildRows)
            {
                summaries.Rows.Clear();
                foreach (var row in displayRows)
                {
                    int index = summaries.Rows.Add(row.Name, "—", "—", "—", "—");
                    summaries.Rows[index].Tag = row.Key;
                }
            }
            for (int index = 0; index < displayRows.Count; index++)
            {
                var (key, name, local, imported) = displayRows[index];
                var item = summaries.Rows[index];
                if (item.Tag is null) item.Tag = key;
                if (!Equals(item.Cells[0].Value, name)) item.Cells[0].Value = name;
                string latest = local is null ? "—" : FormatWithFrames(local.LatestTicks, local.LatestFramesInSecond);
                if (!Equals(item.Cells[1].Value, latest)) item.Cells[1].Value = latest;
                string best = local?.PersonalBestTicks is long personalBestTicks
                    ? FormatWithFrames(personalBestTicks, local.PersonalBestFramesInSecond) : "—";
                if (!Equals(item.Cells[2].Value, best)) item.Cells[2].Value = best;
                Color latestColor = Ink;
                if (local is { PersonalBestTicks: long personalBest })
                {
                    if (local.LatestTicks < personalBest) latestColor = V3UiTheme.Good;
                    else if (local.LatestTicks > personalBest) latestColor = V3UiTheme.Error;
                }
                if (item.Cells[1].Style.ForeColor != latestColor) item.Cells[1].Style.ForeColor = latestColor;
                string comparisonTime = imported is null ? "—" : FormatReference(imported);
                if (!Equals(item.Cells[3].Value, comparisonTime)) item.Cells[3].Value = comparisonTime;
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
                if (!Equals(item.Cells[4].Value, difference)) item.Cells[4].Value = difference;
                Color differenceColor = Ink;
                if (imported is not null && localBest is long bestForColor)
                {
                    if (bestForColor < imported.ElapsedTicks) differenceColor = V3UiTheme.Good;
                    else if (bestForColor > imported.ElapsedTicks) differenceColor = V3UiTheme.Error;
                }
                if (item.Cells[4].Style.ForeColor != differenceColor) item.Cells[4].Style.ForeColor = differenceColor;
            }
            if (currentReferences.Count == 0 && !speedrunComComparisonActive)
                Set("Comparison", speedrunComparisonProvenance is null ? "No comparison loaded." : CurrentComparisonStatus());
        };
        table.Disposed += (_, _) =>
        {
            host.SizeChanged -= ResizeSpeedrunFocus;
            onlineRequestCancellation?.Cancel();
            onlineRequestCancellation?.Dispose();
            onlineRequestCancellation = null;
            showSpeedrun = null;
        };
        showSpeedrun();

        void Wide(Control control)
        {
            int row = details.RowCount++;
            details.Controls.Add(control, 0, row);
            details.SetColumnSpan(control, 2);
            while (details.RowStyles.Count < row) details.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (details.RowStyles.Count == row) details.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }
        DataGridView NewList(string title, params string[] columns)
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, AccessibleName = title, BackColor = Surface, ForeColor = Ink,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                AutoGenerateColumns = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
                ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ReadOnly = true, RowHeadersVisible = false, MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect, TabStop = true,
                GridColor = V3UiTheme.Border, BackgroundColor = V3UiTheme.Panel,
                ColumnHeadersDefaultCellStyle = { SelectionBackColor = V3UiTheme.Raised, SelectionForeColor = V3UiTheme.Text },
                DefaultCellStyle = { SelectionBackColor = V3UiTheme.Hover, SelectionForeColor = V3UiTheme.Text }
            };
            foreach (string column in columns)
                grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = column, Name = column, SortMode = DataGridViewColumnSortMode.NotSortable,
                    MinimumWidth = 2, AutoSizeMode = DataGridViewAutoSizeColumnMode.None
                });
            V3UiTheme.ApplyPage(grid);
            grid.HandleCreated += (_, _) => QueueDetailsListResize();
            grid.Resize += (_, _) => QueueDetailsListResize();
            return grid;
        }
        void QueueDetailsListResize()
        {
            if (detailsResizePending || detailLists is null || detailLists.IsDisposed || !detailLists.IsHandleCreated) return;
            detailsResizePending = true;
            try
            {
                detailLists.BeginInvoke((Action)(() =>
                {
                    detailsResizePending = false;
                    if (!detailLists.IsDisposed && detailLists.IsHandleCreated) ResizeDetailsLists();
                }));
            }
            catch (InvalidOperationException) { detailsResizePending = false; }
        }
        void ResizeDetailsLists()
        {
            if (detailLists is null || detailLists.IsDisposed || summaries is null || visits is null ||
                !summaries.IsHandleCreated || !visits.IsHandleCreated || summaries.Columns.Count < 5 || visits.Columns.Count < 4) return;
            bool sideBySide = detailLists.ColumnCount == 2;
            int half = Math.Max(0, sideBySide
                ? detailLists.ClientSize.Width / 2 - Dips(8) - SystemInformation.VerticalScrollBarWidth
                : detailLists.ClientSize.Width - Dips(4) - SystemInformation.VerticalScrollBarWidth);
            int[] summary = [25, 17, 17, 17, 24];
            int assigned = 0;
            for (int i = 0; i < summary.Length; i++)
            {
                int width = i == summary.Length - 1 ? Math.Max(1, half - assigned) : Math.Max(1, half * summary[i] / 100);
                summaries.Columns[i].Width = width;
                assigned += width;
            }
            int[] visit = [12, 36, 29, 23];
            assigned = 0;
            for (int i = 0; i < visit.Length; i++)
            {
                int width = i == visit.Length - 1 ? Math.Max(1, half - assigned) : Math.Max(1, half * visit[i] / 100);
                visits.Columns[i].Width = width;
                assigned += width;
            }
        }
        void ArrangeDetailsLists()
        {
            if (detailLists.IsDisposed) return;
            int columns = detailLists.ClientSize.Width < Dips(980) ? 1 : 2;
            int rows = columns == 1 ? 4 : 2;
            if (detailLists.ColumnCount == columns && detailLists.RowCount == rows) return;

            detailLists.SuspendLayout();
            detailLists.ColumnStyles.Clear();
            detailLists.RowStyles.Clear();
            detailLists.ColumnCount = columns;
            detailLists.RowCount = rows;
            for (int column = 0; column < columns; column++)
                detailLists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            for (int row = 0; row < rows; row++)
                detailLists.RowStyles.Add(new RowStyle(row % 2 == 0 ? SizeType.AutoSize : SizeType.Percent,
                    row % 2 == 0 ? 0 : columns == 1 ? 50 : 100));

            detailLists.SetCellPosition(summaryHeading, new TableLayoutPanelCellPosition(0, 0));
            detailLists.SetCellPosition(summaries, new TableLayoutPanelCellPosition(0, 1));
            detailLists.SetCellPosition(visitsHeading, new TableLayoutPanelCellPosition(columns == 1 ? 0 : 1, columns == 1 ? 2 : 0));
            detailLists.SetCellPosition(visits, new TableLayoutPanelCellPosition(columns == 1 ? 0 : 1, columns == 1 ? 3 : 1));
            detailLists.ResumeLayout(true);
            QueueDetailsListResize();
        }
        void AddPageWide(Control control)
        {
            int row = table.RowCount++;
            table.Controls.Add(control, 0, row);
            table.SetColumnSpan(control, 2);
            if (ReferenceEquals(control, focusPanel))
            {
                focusPanelRow = row;
                table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            }
            else if (ReferenceEquals(control, details))
            {
                detailsRow = row;
                table.RowStyles.Add(new RowStyle(SizeType.Percent, 0));
            }
            else table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }
        void SetView(bool showFocus)
        {
            focusPanel.Visible = showFocus;
            details.Visible = !showFocus;
            if (focusPanelRow >= 0) table.RowStyles[focusPanelRow].Height = showFocus ? 100 : 0;
            if (detailsRow >= 0) table.RowStyles[detailsRow].Height = showFocus ? 0 : 100;
            focusButton.BackColor = showFocus ? Accent : PanelColor;
            focusButton.ForeColor = showFocus ? V3UiTheme.AccentText : Ink;
            detailsButton.BackColor = showFocus ? PanelColor : Accent;
            detailsButton.ForeColor = showFocus ? Ink : V3UiTheme.AccentText;
            table.PerformLayout();
            ResizeSpeedrunFocus(host, EventArgs.Empty);
        }
        void BuildFocusPanel()
        {
            // Font sizes are points. Scaling them with Dips() also applied DPI in the font renderer.
            AddFocusLabel("Clock mode", 9.5f, FontStyle.Bold, Accent, new(0, 0, 0, Dips(2)));
            AddFocusLabel("Current time", 28f, FontStyle.Bold, Accent, new(0, 0, 0, Dips(5)));
            focusLabels["Current time"].AutoSize = false;
            focusLabels["Current time"].AutoEllipsis = false;
            focusLabels["Current time"].TextAlign = ContentAlignment.MiddleLeft;
            focusLabels["Current time"].Height = Dips(52);
            focusLabels["Current time"].MinimumSize = new Size(1, Dips(52));
            focusLabels["Current time"].Dock = DockStyle.Fill;
            AddFocusLabel("Timer state", 9f, FontStyle.Regular, Muted, new(0, 0, 0, Dips(2)));
            enableGlobalTimer = ButtonFor("Enable global timer", () =>
            {
                speedrun.GlobalTimerEnabled = true;
                showSpeedrun?.Invoke();
            }, Dips(170));
            focusSummary.Controls.Add(enableGlobalTimer, 0, focusSummary.RowCount++);
            focusSummary.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var clearTimings = ButtonFor("Clear timings", () => _ = ClearFocusTimings(), Dips(145));
            focusSummary.Controls.Add(clearTimings, 0, focusSummary.RowCount++);
            focusSummary.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            AddFocusLabel("Timer behavior", 9f, FontStyle.Regular, Muted, new(0, 0, 0, Dips(7)));
            AddFocusLabel("Manual total source", 9.5f, FontStyle.Bold, Accent, new(0, Dips(8), 0, Dips(2)));
            AddFocusLabel("Manual total", 9.5f, FontStyle.Regular, Ink, new(0, 0, 0, Dips(2)));
            AddFocusLabel("Run vs manual total", 9.5f, FontStyle.Bold, Ink, new(0, 0, 0, Dips(3)));
            AddFocusLabel("Online whole-run reference", 9f, FontStyle.Regular, Muted, new(0, 0, 0, Dips(3)));
            SetFocusVisible("Online whole-run reference", false);

            referenceEditor = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top,
                Margin = new(0, Dips(8), 0, 0), AccessibleName = "Manual speedrun reference editor" };
            manualReferenceInput = new V3TextBox { Width = Dips(145), AccessibleName = "Reference time in hours minutes seconds" };
            manualReferenceInput.PlaceholderText = "HH:MM:SS.fffffff";
            manualReferenceBasis = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(200),
                AccessibleName = "Reference timing basis" };
            manualReferenceBasis.Items.AddRange(["RTA / loadless · high-resolution clock", "Loadless · presented-frame clock"]);
            manualReferenceBasis.SelectedIndex = speedrun.PrecisionMode ? 0 : 1;
            referenceEditor.Controls.Add(manualReferenceInput);
            referenceEditor.Controls.Add(manualReferenceBasis);
            referenceEditor.Controls.Add(ButtonFor("Save manual total", SaveManualReference, Dips(155)));
            referenceEditor.Controls.Add(ButtonFor("Clear manual total", ClearManualReference, Dips(150)));
            focusSummary.Controls.Add(referenceEditor, 0, focusSummary.RowCount++);
            focusSummary.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            AddFocusLabel("Manual reference status", 9f, FontStyle.Regular, Muted, new(0, 0, 0, Dips(2)));
            SetFocusVisible("Manual reference status", false);

            AddFocusLabel("Imported benchmark", 9f, FontStyle.Regular, Muted, new(0, 0, 0, Dips(3)));
            onlineEditor = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top,
                Margin = new(0, 0, 0, Dips(3)), AccessibleName = "Speedrun.com ranking comparison" };
            onlineCategoryPicker = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(245),
                Enabled = false, AccessibleName = "Speedrun.com category" };
            onlinePlatformPicker = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(165),
                Enabled = false, AccessibleName = "Speedrun.com platform" };
            onlineTimingPicker = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(210),
                Enabled = false, AccessibleName = "Speedrun.com timing" };
            onlineTimingPicker.Items.AddRange(["Realtime · loads", "Realtime · loadless", "In-game"]);
            onlineTimingPicker.SelectedIndex = speedrun.IncludeLoadingTime ? 0 : 1;
            onlineRankPicker = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(90),
                Enabled = false, AccessibleName = "Speedrun.com rank" };
            onlineRankPicker.Items.AddRange(Enumerable.Range(1, 10).Select(rank => $"#{rank}").Cast<object>().ToArray());
            onlineRankPicker.SelectedIndex = 0;
            onlineLoadButton = ButtonFor("Load rankings", () => _ = LoadSpeedrunComComparisonAsync(), Dips(125));
            onlineOpenButton = ButtonFor("Open board", OpenSpeedrunComBoard, Dips(100));
            onlineOpenButton.Enabled = false;
            onlineCategoryPicker.SelectedIndexChanged += (_, _) => OnlineRankingSelectionChanged();
            onlinePlatformPicker.SelectedIndexChanged += (_, _) => OnlineRankingSelectionChanged();
            onlineTimingPicker.SelectedIndexChanged += (_, _) => OnlineRankingSelectionChanged();
            onlineRankPicker.SelectedIndexChanged += (_, _) => OnlineRankingSelectionChanged();
            onlineEditor.Controls.AddRange([onlineCategoryPicker, onlinePlatformPicker, onlineTimingPicker,
                onlineRankPicker, onlineLoadButton, onlineOpenButton]);
            focusVisitsHost.Controls.Add(onlineEditor, 0, focusVisitsHost.RowCount++);
            focusVisitsHost.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            onlineStatus = new Label { AutoSize = true, Text = "Rankings load from speedrun.com when requested.",
                ForeColor = Muted, BackColor = Surface, Margin = new(0, 0, 0, Dips(3)),
                AccessibleName = "Speedrun.com comparison status" };
            focusVisitsHost.Controls.Add(onlineStatus, 0, focusVisitsHost.RowCount++);
            focusVisitsHost.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            confirmCsvBasis = ButtonFor("Match CSV timing basis", () => _ = ConfirmCsvTimingBasis(), Dips(181));
            focusVisitsHost.Controls.Add(confirmCsvBasis, 0, focusVisitsHost.RowCount++);
            focusVisitsHost.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            AddFocusLabel("Visit status", 9.5f, FontStyle.Bold, Accent, new(0, 0, 0, Dips(3)));
            focusVisits = NewList("Recorded level visits and imported comparison targets",
                "Visit", "Level", "Split", "Delta", "Benchmark", "State");
            focusVisits.Font = V3UiTheme.CreateFont(9f, clean: true);
            focusVisits.Margin = new(0, 0, 0, Dips(6));
            focusVisits.Resize += (_, _) => QueueFocusVisitResize();
            focusVisits.HandleCreated += (_, _) => QueueFocusVisitResize();
            focusVisitsHost.Controls.Add(focusVisits, 0, focusVisitsHost.RowCount++);
            focusVisitsHost.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            QueueFocusVisitResize();
        }
        void ResizeSpeedrunFocus(object? sender, EventArgs e)
        {
            int width = Math.Max(1, host.ClientSize.Width - host.Padding.Horizontal);
            table.Size = new Size(width, Math.Max(1, host.ClientSize.Height - host.Padding.Vertical));
            focusPanel.MaximumSize = new Size(width, 0);
            details.MaximumSize = new Size(width, 0);
            options.MaximumSize = new Size(width, 0);
            int summaryWidth = Math.Max(1, (focusPanel.ClientSize.Width * 39 / 100) - focusSummary.Margin.Horizontal);
            int innerWidth = Math.Max(1, summaryWidth - focusSummary.Padding.Horizontal);
            foreach (var label in focusLabels.Values)
            {
                int available = label.AccessibleName == "Current time"
                    ? Math.Max(1, focusPanel.ClientSize.Width - focusPanel.Padding.Horizontal - label.Margin.Horizontal)
                    : ReferenceEquals(label.Parent, focusVisitsHost)
                    ? Math.Max(1, focusVisitsHost.ClientSize.Width - label.Margin.Horizontal)
                    : Math.Max(1, innerWidth - label.Margin.Horizontal);
                label.MaximumSize = new Size(available, 0);
            }
            referenceEditor.MaximumSize = new Size(innerWidth, 0);
            onlineEditor.MaximumSize = new Size(Math.Max(1, focusVisitsHost.ClientSize.Width), 0);
            onlineStatus.MaximumSize = new Size(Math.Max(1, focusVisitsHost.ClientSize.Width), 0);
            QueueFocusVisitResize();
            QueueDetailsListResize();
        }
        void QueueFocusVisitResize()
        {
            if (focusVisitResizePending || focusVisits is null || focusVisits.IsDisposed || !focusVisits.IsHandleCreated) return;
            focusVisitResizePending = true;
            try
            {
                focusVisits.BeginInvoke((Action)(() =>
                {
                    focusVisitResizePending = false;
                    if (!focusVisits.IsDisposed && focusVisits.IsHandleCreated) ResizeFocusVisitColumns();
                }));
            }
            catch (InvalidOperationException) { focusVisitResizePending = false; }
        }
        void ResizeFocusVisitColumns()
        {
            if (focusVisits.IsDisposed || !focusVisits.IsHandleCreated || focusVisits.Columns.Count < 6) return;
            int width = Math.Max(0, focusVisits.ClientSize.Width - Dips(3) - SystemInformation.VerticalScrollBarWidth);
            int visit = Math.Min(Dips(42), Math.Max(1, width / 6));
            int time = TextRenderer.MeasureText("+00:00:00.0000000", focusVisits.Font).Width + Dips(8);
            int benchmark = width >= visit + time * 3 + Dips(92) ? time : 0;
            int state = benchmark > 0 && width >= visit + time * 3 + Dips(170) ? Dips(76) : 0;
            if (width < visit + 2 * time + Dips(72))
                time = Math.Max(0, Math.Min(time, (width - visit - Dips(58)) / 2));
            visit = Math.Min(visit, width / 4);
            bool wasCompact = !focusVisits.Columns[4].Visible;
            bool compact = benchmark == 0;
            int[] widths = [visit, Math.Max(1, width - visit - 2 * time - benchmark - state), time, time, benchmark, state];
            for (int index = 0; index < widths.Length; index++)
            {
                bool visible = index < 4 || index == 4 ? (index != 4 || benchmark > 0) : state > 0;
                focusVisits.Columns[index].Visible = visible;
                if (visible && focusVisits.Columns[index].Width != widths[index])
                    focusVisits.Columns[index].Width = Math.Max(2, widths[index]);
            }
            focusVisits.Columns[2].HeaderText = compact ? "Split / target" : "Split";
            if (compact != wasCompact && focusVisits.Rows.Count != 0)
                UpdateFocusVisits();
        }
        async Task<bool> ConfirmSpeedrunAction(string message, string confirmLabel)
        {
            bool confirmed = await ConfirmInlineAsync(message, confirmLabel);
            DismissInlineStatus();
            return confirmed;
        }

        async Task ConfirmCsvTimingBasis()
        {
            if (speedrunComparisonProvenance is not { } file) return;
            string timing = speedrun.PrecisionMode
                ? $"QPC elapsed; level loads are {(speedrun.IncludeLoadingTime ? "included" : "excluded")}"
                : $"presented frames at {speedrun.NominalFrameRate} fps; level loads are {(speedrun.IncludeLoadingTime ? "included with QPC elapsed time" : "excluded")}";
            string book = speedrun.PauseInBook ? "pauses" : "does not pause";
            string focusLoss = speedrun.AutoPauseTimersOnFocusLoss ? "pauses" : "does not pause";
            if (!await ConfirmSpeedrunAction(
                    $"Was {file} recorded with the same timing rules? {timing}; {book} in the book menu; {focusLoss} on focus loss.",
                    "Match timing")) return;
            speedrunComparisonTimingBasis = speedrun.VisitTimingBasis;
            showSpeedrun?.Invoke();
        }
        void UpdateFocusVisits()
        {
            var splits = speedrun.LevelSplits;
            SpeedrunReferenceSplit[] references = CurrentComparisonReferences()
                .OrderBy(reference => reference.SourceOrder).ToArray();
            var matchedReferences = new HashSet<SpeedrunReferenceSplit>();
            foreach (SpeedrunLevelSplit split in splits)
                if (FindReference(split.LevelCrc, split.LevelName) is { } matched)
                    matchedReferences.Add(matched);
            SpeedrunReferenceSplit[] pendingReferences = references
                .Where(reference => !matchedReferences.Contains(reference)).ToArray();
            bool ordered = !speedrunComComparisonActive && speedrunRoute.Count > 0;
            int prefix = 0;
            if (ordered)
            {
                prefix = SpeedrunComparisonCsvImporter.MatchingPrefix(speedrunRoute,
                    splits.Select(s => (s.LevelCrc, s.LevelName)));
                pendingReferences = prefix == splits.Count ? speedrunRoute.Skip(prefix).ToArray() : [];
                if (speedrun.LevelSplitsEnabled)
                    SetFocus("Visit status", prefix < splits.Count
                        ? $"Route differs at visit {prefix + 1} · comparison stopped"
                        : $"CSV route · {prefix} / {speedrunRoute.Count} visits matched");
            }
            int rowCount = splits.Count + pendingReferences.Length;
            bool rebuild = focusVisits.Rows.Count != rowCount;
            if (!rebuild)
            {
                int row = 0;
                foreach (SpeedrunLevelSplit split in splits)
                {
                    string key = $"visit:{split.VisitNumber}:{ComparisonKey(split.LevelCrc, split.LevelName)}";
                    if (!Equals(focusVisits.Rows[row++].Tag, key)) { rebuild = true; break; }
                }
                if (!rebuild)
                    foreach (SpeedrunReferenceSplit reference in pendingReferences)
                    {
                        string key = "target:" + ComparisonKey(reference.LevelCrc, reference.LevelName);
                        if (!Equals(focusVisits.Rows[row++].Tag, key)) { rebuild = true; break; }
                    }
            }
            if (rowCount == 0)
            {
                if (focusVisits.Rows.Count != 0) focusVisits.Rows.Clear();
                return;
            }
            if (rebuild)
            {
                focusVisits.Rows.Clear();
                for (int index = 0; index < rowCount; index++)
                    focusVisits.Rows.Add("", "", "", "", "", "");
            }
            for (int index = 0; index < splits.Count; index++)
            {
                SpeedrunLevelSplit split = splits[index];
                SpeedrunReferenceSplit? reference = ordered
                    ? index < prefix ? speedrunRoute[index] : null
                    : FindReference(split.LevelCrc, split.LevelName);
                string referenceBasis = speedrunComparisonTimingBasis ?? "";
                string referenceLabel = ComparisonSourceLabel();
                var row = SpeedrunFocusPresentation.CreateVisit(split.VisitLabel, split.LevelName, split.IsActive,
                    split.CompletedVisit, DisplayTicks(split.ElapsedTicks),
                    !ordered && split.PriorBestTicks is long best ? DisplayTicks(best) : null, split.TimingBasis,
                    reference is not null ? DisplayTicks(reference.ElapsedTicks) : null,
                    reference is null ? null : referenceBasis, FormatTime, referenceLabel);
                var item = focusVisits.Rows[index];
                item.Tag = $"visit:{split.VisitNumber}:{ComparisonKey(split.LevelCrc, split.LevelName)}";
                UpdateCell(item, 0, split.IsActive ? $"{split.VisitNumber}*" : split.VisitNumber.ToString());
                UpdateCell(item, 1, row.Level);
                UpdateCell(item, 2, row.Split);
                UpdateCell(item, 3, row.Delta == "-" ? "\u2014" : row.Delta);
                UpdateCell(item, 4, row.Benchmark);
                UpdateCell(item, 5, row.State);
                string hint = $"{row.Number}: {row.Level} ({row.State})\nSplit: {row.Split}\nBenchmark: {row.Benchmark}\nDelta: {row.Delta}";
                if (item.Cells[0].ToolTipText != hint) item.Cells[0].ToolTipText = hint;
                SetCellColor(item, 0, split.IsActive ? Accent : Ink);
                SetCellColor(item, 2, Ink);
                SetCellColor(item, 3, row.Direction < 0 ? V3UiTheme.Good : row.Direction > 0 ? V3UiTheme.Error : Ink);
                SetCellColor(item, 5, split.IsActive ? Accent : Ink);
            }
            for (int offset = 0; offset < pendingReferences.Length; offset++)
            {
                SpeedrunReferenceSplit reference = pendingReferences[offset];
                int index = splits.Count + offset;
                var item = focusVisits.Rows[index];
                item.Tag = "target:" + ComparisonKey(reference.LevelCrc, reference.LevelName);
                bool compact = !focusVisits.Columns[4].Visible;
                UpdateCell(item, 0, ComparisonSourceShortName());
                UpdateCell(item, 1, reference.LevelName);
                UpdateCell(item, 2, compact ? FormatTime(DisplayTicks(reference.ElapsedTicks)) : "—");
                UpdateCell(item, 3, "—");
                UpdateCell(item, 4, FormatReference(reference));
                string targetState = speedrunComparisonTimingBasis is null
                    ? "Target · basis unconfirmed"
                    : speedrunComparisonTimingBasis == speedrun.VisitTimingBasis
                        ? "Target"
                        : "Target · basis differs";
                UpdateCell(item, 5, targetState);
                item.Cells[0].ToolTipText = $"Comparison target · not visited in this run\n{reference.LevelName}: {FormatReference(reference)}\nSource: {CurrentComparisonProvenance()}";
                SetCellColor(item, 0, Muted);
                SetCellColor(item, 2, Muted);
                SetCellColor(item, 3, Ink);
                SetCellColor(item, 5, Muted);
            }
        }
        static void UpdateCell(DataGridViewRow item, int index, string text)
        {
            if (!Equals(item.Cells[index].Value, text)) item.Cells[index].Value = text;
        }
        static void SetCellColor(DataGridViewRow item, int index, Color color)
        {
            if (item.Cells[index].Style.ForeColor != color) item.Cells[index].Style.ForeColor = color;
        }
        void SaveManualReference()
        {
            bool precision = manualReferenceBasis.SelectedIndex == 0;
            if (!ManualSpeedrunReference.TryParse(manualReferenceInput.Text, precision, out ManualSpeedrunReference? reference))
            {
                SetManualReferenceStatus("Enter a total from 00:00:00.0000001 to 168:00:00.0000000, using HH:MM:SS.fraction.");
                return;
            }
            PersistProfileSetting("manualSpeedrunReference", reference!);
            manualReference = reference;
            manualReferenceProfileId = activeProfile?.Id;
            SetManualReferenceStatus("Manual target saved to this profile; it is unverified.");
            showSpeedrun?.Invoke();
        }
        void ClearManualReference()
        {
            PersistProfileSetting<ManualSpeedrunReference?>("manualSpeedrunReference", null);
            manualReference = null;
            manualReferenceInput.Clear();
            manualReferenceProfileId = activeProfile?.Id;
            SetManualReferenceStatus("Manual target cleared for this profile.");
            showSpeedrun?.Invoke();
        }
        void AddFocusLabel(string key, float fontSize, FontStyle style, Color color, Padding margin)
        {
            var label = new Label
            {
                AutoSize = true, Text = "—", ForeColor = color, BackColor = Surface,
                Font = V3UiTheme.CreateFont(fontSize, style, clean: true), Margin = margin,
                AccessibleName = key
            };
            focusLabels[key] = label;
            if (key == "Current time")
            {
                focusPanel.Controls.Add(label, 0, 0);
                focusPanel.SetColumnSpan(label, 2);
                return;
            }
            TableLayoutPanel owner = key is "Visit status" or "Imported benchmark" ? focusVisitsHost : focusSummary;
            int row = owner.RowCount++;
            owner.Controls.Add(label, 0, row);
            owner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }
        void SetFocus(string key, string text)
        {
            if (!focusLabels.TryGetValue(key, out Label? label) || label.Text == text) return;
            label.Text = text;
        }
        void SetFocusVisible(string key, bool visible)
        {
            if (focusLabels.TryGetValue(key, out Label? label)) label.Visible = visible;
        }
        void SetManualReferenceStatus(string text)
        {
            SetFocus("Manual reference status", text);
            SetFocusVisible("Manual reference status", true);
        }
        void AddOption(string text, bool current, Action<bool> change)
        {
            var input = new V3CheckBox
            {
                Text = text, Checked = current, AutoSize = true,
                ForeColor = Ink, BackColor = Surface, FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false
            };
            input.CheckedChanged += (_, _) => change(input.Checked);
            input.AccessibleDescription = text;
            optionTarget.Controls.Add(input);
        }

        async Task LoadSpeedrunComComparisonAsync()
        {
            if (onlineRequestActive) return;
            var requestProfile = activeProfile?.Id;
            rankingsError = null;
            onlineRequestActive = true;
            onlineRequestCancellation?.Cancel();
            onlineRequestCancellation?.Dispose();
            onlineRequestCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            CancellationToken cancellationToken = onlineRequestCancellation.Token;
            onlineLoadButton.Enabled = false;
            onlineOpenButton.Enabled = false;
            onlineCategoryPicker.Enabled = false;
            onlinePlatformPicker.Enabled = false;
            onlineTimingPicker.Enabled = false;
            onlineRankPicker.Enabled = false;
            onlineStatus.Text = "Contacting speedrun.com…";
            try
            {
                if (speedrunComCatalog is null)
                {
                    var catalog = await speedrunComClient.LoadGameCatalogAsync(cancellationToken);
                    if (onlineStatus.IsDisposed || requestProfile != activeProfile?.Id || cancellationToken.IsCancellationRequested) return;
                    speedrunComCatalog = catalog;
                    ConfigureOnlineCatalog();
                }
                if (onlineCategoryPicker.SelectedItem is not SpeedrunComCategory category)
                    throw new InvalidDataException("Select a speedrun.com category.");
                string? platformId = (onlinePlatformPicker.SelectedItem as SpeedrunComPlatform)?.Id;
                SpeedrunComTiming timing = SelectedOnlineTiming();
                int rank = onlineRankPicker.SelectedIndex + 1;
                SpeedrunComComparison loaded = await speedrunComClient.LoadComparisonAsync(
                    speedrunComCatalog, category, timing, platformId, rank, cancellationToken);
                if (onlineStatus.IsDisposed || requestProfile != activeProfile?.Id || cancellationToken.IsCancellationRequested) return;
                if (savedRun is { } pinned && (!rankingSelectionEdited ||
                    (pinned.CategoryId == category.Id && pinned.PlatformId == platformId &&
                     pinned.Timing == timing && pinned.Place == rank)))
                {
                    var refreshed = pinned.Refresh(loaded);
                    if (refreshed is null)
                    {
                        rankingsError = "Saved run unavailable. Change selection or clear comparison to choose another.";
                        return;
                    }
                    loaded = refreshed;
                    populatingOnlinePickers = true;
                    try { onlineRankPicker.SelectedIndex = loaded.RequestedRank - 1; }
                    finally { populatingOnlinePickers = false; }
                }
                if (SavedOnlineRun.From(loaded) is { } snapshot)
                {
                    rankingSelectionEdited = false;
                    savedRun = snapshot;
                    try { PersistProfileSetting("lastOnlineRun", snapshot); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { rankingsError = "Ranking loaded. Offline copy could not be saved."; }
                }
                else rankingSelectionEdited = true;
                speedrunComComparison = loaded;
                speedrunComComparisonActive = true;
                onlineComparisonStale = false;
                onlineLoadButton.Text = "Refresh rankings";
                Set("Comparison", SpeedrunComSummary(loaded));
                showSpeedrun?.Invoke();
            }
            catch (Exception error) when (error is HttpRequestException or InvalidDataException or TaskCanceledException or IOException)
            {
                if (!onlineStatus.IsDisposed)
                    rankingsError = error is TaskCanceledException
                        ? "Rankings request timed out."
                        : "Rankings unavailable. Use a manual total or CSV.";
            }
            finally
            {
                onlineRequestActive = false;
                if (!onlineStatus.IsDisposed) onlineStatus.Text = CurrentOnlineStatusText();
                if (!onlineLoadButton.IsDisposed)
                    onlineLoadButton.Enabled = true;
                if (!onlineCategoryPicker.IsDisposed)
                {
                    onlineCategoryPicker.Enabled = speedrunComCatalog is not null;
                    onlinePlatformPicker.Enabled = speedrunComCatalog is not null;
                    onlineTimingPicker.Enabled = speedrunComCatalog is not null;
                    onlineRankPicker.Enabled = speedrunComCatalog is not null;
                }
                onlineRequestCancellation?.Dispose();
                onlineRequestCancellation = null;
            }
        }

        void ConfigureOnlineCatalog()
        {
            if (speedrunComCatalog is null) return;
            populatingOnlinePickers = true;
            try
            {
                string? previousCategory = speedrunComComparison?.Category.Id ?? savedRun?.CategoryId;
                string? previousPlatform = speedrunComComparison is { } prior ? prior.PlatformId : savedRun?.PlatformId;
                SpeedrunComTiming? previousTiming = speedrunComComparison?.Timing ?? savedRun?.Timing;
                int previousRank = speedrunComComparison?.RequestedRank ?? savedRun?.Place ?? 1;
                onlineCategoryPicker.Items.Clear();
                SpeedrunComCategory[] availableCategories = speedrunComCatalog.Categories
                    .Where(item => !item.Miscellaneous).ToArray();
                onlineCategoryPicker.Items.AddRange(availableCategories.Cast<object>().ToArray());
                int categoryIndex = previousCategory is null ? -1 :
                    Array.FindIndex(availableCategories, item => item.Id == previousCategory);
                if (categoryIndex < 0)
                    categoryIndex = Array.FindIndex(availableCategories, item => item.Type == "per-game" &&
                        item.Name.Contains("Any", StringComparison.OrdinalIgnoreCase));
                if (categoryIndex < 0)
                    categoryIndex = Math.Max(0, Array.FindIndex(availableCategories, item => item.Type == "per-game"));
                if (onlineCategoryPicker.Items.Count > 0) onlineCategoryPicker.SelectedIndex = categoryIndex;

                onlinePlatformPicker.Items.Clear();
                onlinePlatformPicker.Items.Add("All platforms");
                foreach (SpeedrunComPlatform platform in speedrunComCatalog.Platforms)
                    onlinePlatformPicker.Items.Add(platform);
                int platformIndex = previousPlatform is null ? -1 :
                    Enumerable.Range(0, onlinePlatformPicker.Items.Count).FirstOrDefault(index =>
                        onlinePlatformPicker.Items[index] is SpeedrunComPlatform platform && platform.Id == previousPlatform, -1);
                if (previousPlatform is null && previousCategory is not null) platformIndex = 0;
                if (platformIndex < 0)
                    platformIndex = Enumerable.Range(0, onlinePlatformPicker.Items.Count).FirstOrDefault(index =>
                        onlinePlatformPicker.Items[index] is SpeedrunComPlatform platform &&
                        platform.Name.Contains("PC", StringComparison.OrdinalIgnoreCase), 0);
                onlinePlatformPicker.SelectedIndex = platformIndex;
                onlineTimingPicker.SelectedIndex = previousTiming is SpeedrunComTiming timing ? (int)timing :
                    speedrun.IncludeLoadingTime ? 0 : 1;
                onlineRankPicker.SelectedIndex = Math.Clamp(previousRank, 1, 10) - 1;
                onlineCategoryPicker.Enabled = onlinePlatformPicker.Enabled = onlineTimingPicker.Enabled = onlineRankPicker.Enabled = true;
                onlineLoadButton.Text = "Refresh rankings";
                onlineStatus.Text = "Choose a category, platform, timing and rank, then load the ranking.";
            }
            finally { populatingOnlinePickers = false; }
        }

        void OnlineRankingSelectionChanged()
        {
            if (populatingOnlinePickers) return;
            rankingSelectionEdited = true;
            rankingsError = null;
            if (speedrunComComparison is null) return;
            onlineComparisonStale = !OnlineSelectionMatchesLoadedComparison();
            if (speedrunComComparisonActive)
            {
                if (onlineComparisonStale) onlineStatus.Text = "Selection changed · refresh rankings before comparing.";
                showSpeedrun?.Invoke();
            }
        }

        bool OnlineSelectionMatchesLoadedComparison() => speedrunComComparison is { } loaded &&
            onlineCategoryPicker.SelectedItem is SpeedrunComCategory category && category.Id == loaded.Category.Id &&
            (onlinePlatformPicker.SelectedItem as SpeedrunComPlatform)?.Id == loaded.PlatformId &&
            SelectedOnlineTiming() == loaded.Timing && onlineRankPicker.SelectedIndex + 1 == loaded.RequestedRank;

        SpeedrunComTiming SelectedOnlineTiming() => onlineTimingPicker.SelectedIndex switch
        {
            0 => SpeedrunComTiming.Realtime,
            1 => SpeedrunComTiming.RealtimeNoLoads,
            2 => SpeedrunComTiming.InGame,
            _ => SpeedrunComTiming.RealtimeNoLoads
        };

        void OpenSpeedrunComBoard()
        {
            string? url = CurrentOnlineBoardUrl();
            if (!TrustedSpeedrunComLink(url)) return;
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url!) { UseShellExecute = true });
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
            { onlineStatus.Text = "Could not open speedrun.com: " + error.Message; }
        }

        bool TrustedSpeedrunComLink(string? value) => Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) &&
            uri.Scheme == Uri.UriSchemeHttps && (uri.Host.Equals("speedrun.com", StringComparison.OrdinalIgnoreCase) ||
                uri.Host.Equals("www.speedrun.com", StringComparison.OrdinalIgnoreCase));

        string? CurrentOnlineBoardUrl()
        {
            if (speedrunComComparison is not { } loaded || onlineComparisonStale) return null;
            return loaded.Boards.FirstOrDefault(board => board.Runs.Count > 0)?.Weblink ?? loaded.Category.Weblink;
        }

        string SpeedrunComSummary(SpeedrunComComparison loaded)
        {
            int rankedEntries = loaded.Boards.Count(board => board.Runs.Any(run => run.Place == loaded.RequestedRank));
            string scope = loaded.Category.Type == "per-game" ? "full game" : $"{rankedEntries} individual-level boards";
            string text = $"Speedrun.com · {loaded.Category.Name} · {loaded.PlatformName} · {SpeedrunComClient.TimingLabel(loaded.Timing)} · rank #{loaded.RequestedRank} · {scope} · read-only";
            return loaded.PartialWarning is { Length: > 0 } warning ? text + " · " + warning : text;
        }

        void ClearOnlineSnapshot()
        {
            onlineRequestCancellation?.Cancel();
            rankingsError = null;
            savedRun = null;
            try { PersistProfileSetting<SavedOnlineRun?>("lastOnlineRun", null); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { rankingsError = "Could not clear the saved online reference."; }
        }

        string CurrentOnlineStatusText()
        {
            if (rankingsError != null || (!speedrunComComparisonActive && speedrunComCatalog is null && savedRun != null))
            {
                string prefix = rankingsError == null ? "" : rankingsError + " ";
                if (savedRun is not { } cached) return prefix;
                string basis = cached.Timing switch {
                    SpeedrunComTiming.Realtime => "RTA", SpeedrunComTiming.RealtimeNoLoads => "Loadless", _ => "IGT" };
                return $"{prefix}Last reference · {cached.FetchedAt:yyyy-MM-dd} · {cached.Category} · {cached.Platform} · {cached.Player} ({cached.RunId}) · {basis} {FormatTime(cached.ElapsedTicks)}";
            }
            if (!speedrunComComparisonActive) return speedrunComCatalog is null
                ? "Rankings load from speedrun.com when requested."
                : "Choose a category, platform, timing and rank, then load the ranking.";
            if (onlineComparisonStale) return "Selection changed · refresh rankings before comparing.";
            if (speedrunComComparison is not { } loaded) return "No online ranking loaded.";
            int runs = loaded.Boards.Sum(board => board.Runs.Count);
            string text = runs == 0 ? "No ranked runs were returned for these filters."
                : loaded.Category.Type == "per-game"
                    ? LoadedRunSummary(loaded.Boards.FirstOrDefault(), loaded.RequestedRank)
                    : "Individual challenge boards are reference only; campaign visits are not mapped to them.";
            text += " Online deltas disabled · " + SpeedrunComTimingPolicy.DifferenceReason(loaded.Timing,
                speedrun.PrecisionMode, speedrun.IncludeLoadingTime, speedrun.PauseInBook, speedrun.AutoPauseTimersOnFocusLoss);
            if (loaded.PartialWarning is { Length: > 0 } warning) text += " " + warning;
            return text;
        }

        string LoadedRunSummary(SpeedrunComLeaderboard? board, int rank)
        {
            SpeedrunComRun? run = board?.Runs.FirstOrDefault(item => item.Place == rank);
            return run is null ? $"No run at rank #{rank} for these filters."
                : $"#{rank} {run.Player} · {FormatTime(run.ElapsedTicks)} · {run.Platform}";
        }

        string OnlineGlobalComparisonText()
        {
            if (!speedrunComComparisonActive || speedrunComComparison?.Category.Type != "per-game") return "—";
            if (onlineComparisonStale) return "Ranking options changed · refresh before comparing.";
            SpeedrunComComparison loaded = speedrunComComparison;
            SpeedrunComLeaderboard? board = loaded.Boards.FirstOrDefault();
            SpeedrunComRun? target = board?.Runs.FirstOrDefault(run => run.Place == loaded.RequestedRank);
            if (target is null) return $"No run at rank #{loaded.RequestedRank}.";
            string runner = $"#{target.Place} {target.Player} · {FormatTime(target.ElapsedTicks)}";
            return "Online reference · " + runner + " · in-game timing parity unverified";
        }

        IReadOnlyList<SpeedrunReferenceSplit> CurrentComparisonReferences()
        {
            if (speedrunComComparisonActive) return [];
            return speedrunReferenceByCrc.Values.Concat(speedrunReferenceByName.Values).Distinct().ToArray();
        }

        string ComparisonSourceLabel() => speedrunComComparisonActive
            ? $"SRC #{speedrunComComparison?.RequestedRank ?? 1}" : "CSV";

        string ComparisonSourceShortName() => speedrunComComparisonActive ? "SRC" : "CSV";

        string CurrentComparisonProvenance() => speedrunComComparisonActive
            ? CurrentOnlineBoardUrl() ?? "speedrun.com"
            : speedrunComparisonProvenance ?? "CSV import";

        string CurrentComparisonStatus()
        {
            if (speedrunComComparisonActive)
                return onlineComparisonStale ? "Speedrun.com selection changed · refresh before comparing."
                    : speedrunComComparison is { } online ? SpeedrunComSummary(online) : "No speedrun.com ranking loaded.";
            if (speedrunComparisonProvenance is not { } csv) return "No comparison loaded.";
            return speedrunComparisonTimingBasis is null ? $"{csv} · displayed only until timing basis is confirmed"
                : speedrunComparisonTimingBasis == speedrun.VisitTimingBasis ? $"{csv} · timing basis confirmed by you"
                : $"{csv} · confirmed for different timing settings";
        }

        SpeedrunReferenceSplit? FindReference(uint crc, string name)
        {
            if (speedrunComComparisonActive) return null;
            return speedrunReferenceByCrc.GetValueOrDefault(crc) ??
                speedrunReferenceByName.GetValueOrDefault(NormalizeComparisonName(name));
        }

        static string ComparisonKey(uint? crc, string name) => crc is uint value
            ? $"crc:{value:X8}"
            : "name:" + NormalizeComparisonName(name);

        static string NormalizeComparisonName(string value) =>
            new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        long DisplayTicks(long ticks)
        {
            if (!speedrun.RoundNativeTimeToMilliseconds) return ticks;
            const long step = TimeSpan.TicksPerMillisecond;
            long remainder = ticks % step;
            return remainder == 0 ? ticks : (long)Int128.Min((Int128)ticks + step - remainder, long.MaxValue);
        }

        string FormatTime(long ticks)
        {
            TimeSpan elapsed = TimeSpan.FromTicks(ticks);
            long hours = ticks / TimeSpan.TicksPerHour;
            string fraction = speedrun.RoundNativeTimeToMilliseconds
                ? elapsed.Milliseconds.ToString("D3")
                : (ticks % TimeSpan.TicksPerSecond).ToString("D7");
            return $"{hours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}.{fraction}";
        }

        string FormatWithFrames(long ticks, long? frames) =>
            $"{FormatTime(DisplayTicks(ticks))} {SpeedrunLevelSplit.FormatFrames(frames)}";

        string FormatReference(SpeedrunReferenceSplit reference)
        {
            string formatted = FormatTime(DisplayTicks(reference.ElapsedTicks));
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

        string FormatDifference(long localTicks, long referenceTicks)
        {
            localTicks = DisplayTicks(localTicks);
            referenceTicks = DisplayTicks(referenceTicks);
            if (localTicks == referenceTicks) return "";
            bool faster = localTicks < referenceTicks;
            long deltaTicks = faster ? referenceTicks - localTicks : localTicks - referenceTicks;
            return faster ? $"−{FormatTime(deltaTicks)} faster" : $"+{FormatTime(deltaTicks)} slower";
        }
    }
}


