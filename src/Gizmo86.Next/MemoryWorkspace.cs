using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Memory;
using Gizmo86.Next;

sealed partial class Workspace
{
    void OpenMemoryWatch(TableLayoutPanel table)
    {
        pageHost.AutoScroll = false;
        table.SuspendLayout();
        table.AutoSize = false;
        table.Dock = DockStyle.Fill;
        table.RowStyles.Clear();
        Row(table, "Capture");
        Set("Capture", "Start a read-only snapshot of the selected Pitfall process.");
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        var results = new V3RichTextBox { Dock = DockStyle.Fill, MinimumSize = Size.Empty, ReadOnly = true,
            WordWrap = false, BackColor = PanelColor, ForeColor = Ink, AccessibleName = "Memory changes" };
        var cancellation = new CancellationTokenSource();
        var watchPage = pageHost;
        var live = new V3CheckBox
        {
            Text = "Scan live", AutoSize = true, Enabled = false,
            ForeColor = Ink, BackColor = PanelColor, FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false, Margin = new(6, 8, 0, 0)
        };
        var scanTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        IReadOnlyList<KnownMemorySymbol> known = [];
        ReadOnlyMemoryWatchSession? watch = null;
        MemoryWatchSnapshot? latest = null;
        bool busy = false;
        Button[] captureButtons = [];
        string output = GizmoUserDataPaths.NextFile("memory-captures");
        var baseline = ButtonFor("Start capture", () => _ = Work(async () =>
        {
            if (install?.IsPlausible != true) { Set("Capture", "Choose your Pitfall folder first."); return; }
            string executable = PitfallExecutablePath;
            PitfallProcessLookup lookup = InspectGameProcess(executable);
            if (lookup.State == PitfallProcessLookupState.Unknown) { Set("Capture", lookup.Message); return; }
            if (lookup.State != PitfallProcessLookupState.Running || lookup.ProcessId is not int pid)
            { Set("Capture", "Launch Pitfall first."); return; }
            Set("Capture", "Reading the baseline snapshot...");
            var selectedSymbols = known;
            var session = await Task.Run(() => ReadOnlyMemoryWatchSession.Start(pid, output, selectedSymbols,
                cancellationToken: cancellation.Token));
            if (table.IsDisposed)
            {
                session.Dispose();
                return;
            }
            watch?.Dispose();
            watch = session;
            latest = null;
            results.Clear();
            Set("Capture", $"Baseline saved: {session.Baseline.ReadableBytes:N0} readable bytes.");
        }), Dips(132));
        var scan = ButtonFor("Scan changes", () => _ = Work(Scan), Dips(135));
        scanTimer.Tick += (_, _) =>
        {
            if (watch?.IsTargetAlive == true) _ = Work(Scan);
            else live.Checked = false;
        };
        void UpdateScanTimer() => scanTimer.Enabled = live.Checked && watchPage.Visible;
        live.CheckedChanged += (_, _) => UpdateScanTimer();
        watchPage.VisibleChanged += (_, _) => UpdateScanTimer();
        async Task Scan()
        {
            if (watch is null) return;
            var changes = await Task.Run(watch.CaptureChanges);
            if (table.IsDisposed) return;
            results.Lines = changes.Changes.Take(500).Select(change =>
                $"0x{change.Address:X8}    {change.BeforeHex}  ->  {change.AfterHex}    {string.Join(", ", change.KnownNames)}").ToArray();
            Set("Capture", $"{changes.ChangedWords:N0} changed cells. Showing {results.Lines.Length:N0}.");
        }
        var snapshot = ButtonFor("Save snapshot", () => _ = Work(async () =>
        {
            if (watch is null) return;
            latest = await Task.Run(() => watch.CaptureSnapshot(cancellationToken: cancellation.Token));
            if (!table.IsDisposed) Set("Capture", $"Snapshot saved: {latest.ReadableBytes:N0} readable bytes.");
        }), Dips(138));
        var compare = ButtonFor("Compare", () => _ = Work(async () =>
        {
            if (watch is null || latest is null) return;
            var comparison = await Task.Run(() => MemorySnapshotComparer.Compare(watch.BaselineSnapshot, latest, 500));
            if (table.IsDisposed) return;
            results.Lines = comparison.Changes.Select(change =>
                $"0x{change.Address:X8}    {change.BeforeHex}  ->  {change.AfterHex}").ToArray();
            Set("Capture", $"{comparison.ChangedCells:N0} changed cells. Showing {comparison.Changes.Count:N0}.");
        }), Dips(110));
        var folder = ButtonFor("Open captures", () =>
        {
            try
            {
                Directory.CreateDirectory(output);
                using var explorer = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(output) { UseShellExecute = true });
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            { Set("Capture", error.Message); }
        }, Dips(130));
        var symbols = ButtonFor("Load symbols", () =>
        {
            using var picker = new OpenFileDialog { Filter = "Cheat Engine tables (*.ct)|*.ct" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var result = CheatEngineTableReader.Read(picker.FileName);
                known = result.Symbols;
                Set("Capture", $"{known.Count:N0} named addresses ready for the next capture.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
            { Set("Capture", error.Message); }
        }, Dips(130));
        captureButtons = [baseline, scan, snapshot, compare];
        actions.Controls.AddRange([..captureButtons, symbols, folder, live]);
        AddWide(actions);
        AddWide(results);
        for (int row = 0; row < table.RowCount; row++)
            table.RowStyles.Add(new RowStyle(row == table.RowCount - 1 ? SizeType.Percent : SizeType.AutoSize,
                row == table.RowCount - 1 ? 100 : 0));
        table.Disposed += (_, _) =>
        {
            scanTimer.Dispose();
            cancellation.Cancel();
            if (!busy) CloseSession();
        };
        UpdateButtons();
        table.ResumeLayout(true);

        async Task Work(Func<Task> action)
        {
            if (busy) return;
            busy = true;
            UpdateButtons();
            try { await action(); }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                ArgumentException or System.ComponentModel.Win32Exception)
            {
                if (!table.IsDisposed)
                {
                    live.Checked = false;
                    Set("Capture", error.Message);
                }
            }
            finally
            {
                busy = false;
                if (table.IsDisposed) CloseSession();
                else UpdateButtons();
            }
        }
        void UpdateButtons()
        {
            captureButtons[0].Enabled = !busy;
            captureButtons[1].Enabled = captureButtons[2].Enabled = !busy && watch is not null;
            captureButtons[3].Enabled = !busy && latest is not null;
            live.Enabled = watch is not null;
        }
        void CloseSession()
        {
            watch?.Dispose();
            cancellation.Dispose();
        }
        void AddWide(Control control)
        {
            table.Controls.Add(control, 0, table.RowCount++);
            table.SetColumnSpan(control, 2);
        }
    }
}
