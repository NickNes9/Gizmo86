using System.Diagnostics;
using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop;
using Gizmo86.Desktop.ViewModels;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Workspace());
    }
}

sealed partial class Workspace : Form
{
    static readonly Color Surface = Color.FromArgb(25, 28, 27);
    static readonly Color PanelColor = Color.FromArgb(33, 37, 36);
    static readonly Color Ink = Color.FromArgb(239, 240, 234);
    static readonly Color Muted = Color.FromArgb(170, 183, 176);
    static readonly Color Accent = Color.FromArgb(230, 192, 114);
    readonly FlowLayoutPanel top = new() { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true, Margin = new(0), Padding = new(12, 7, 10, 4) };
    readonly FlowLayoutPanel side = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Margin = new(0), Padding = new(10) };
    readonly BufferedPanel main = new() { Dock = DockStyle.Fill, BackColor = Surface };
    readonly Dictionary<string, BufferedPanel> pageCache = new(StringComparer.Ordinal);
    readonly Dictionary<string, Dictionary<string, Label>> pageValueCache = new(StringComparer.Ordinal);
    readonly Dictionary<string, CheckBox[]> pageDebugSwitchCache = new(StringComparer.Ordinal);
    readonly Dictionary<string, Button> navigation = new(StringComparer.Ordinal);
    BufferedPanel pageHost = null!;
    BufferedPanel? activePage;
    readonly Dictionary<string, Label> values = new();
    readonly List<Button> workflows = new();
    static readonly Dictionary<string, string[]> Pages = new()
    {
        ["Game"] = ["Overview", "Cheats", "Inventory", "Player abilities", "Randomizer", "Speedrun", "Statistics", "Ghost"],
        ["Settings"] = ["Install", "Graphics", "Controls"],
        ["Files"] = ["Assets", "Credits & sources"],
        ["Memory"] = ["Watch", "Developer tools", "Atlases"]
    };
    readonly TableLayoutPanel layout = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = new(0) };
    readonly Button refreshButton;
    readonly Button launchButton;
    readonly Label launchStatus = new() { AutoSize = true, ForeColor = Accent, Dock = DockStyle.Bottom, Padding = new(12, 2, 0, 3), Visible = false };
    readonly Label refreshStatus = new() { AutoSize = true, ForeColor = Muted, Margin = new(8, 10, 0, 0) };
    PcLiveInventoryResult? inventorySnapshot;
    PcLiveMoveUnlockResult? abilitiesSnapshot;
    PcRuntimeTelemetrySnapshot? telemetrySnapshot;
    PcLiveResourceAmounts? amountsSnapshot;
    string usage = "—";
    readonly List<CheckBox> graphicsSwitches = [];
    bool showingDebugState;
    string? entityReport;
    readonly System.Windows.Forms.Timer pulse = new() { Interval = 750 };
    readonly Stopwatch session = new();
    readonly WindowsGpuEngineUsageMonitor gpu = new();
    GameInstallLocation? install;
    string route = "";
    int? processId;
    bool reading;

    static string Preference => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Gizmo86.Next", "game-install.txt");

    public Workspace()
    {
        Text = "Gizmo86";
        ClientSize = new(1100, 690);
        MinimumSize = new(740, 480);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new("Segoe UI", 10);
        BackColor = Surface;
        ForeColor = Ink;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        layout.ColumnStyles.Add(new(SizeType.Absolute, 168));
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        top.AutoSize = true;
        top.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        top.BackColor = side.BackColor = PanelColor;
        top.Controls.Add(new Label { Text = "Gizmo86", Font = new(Font, FontStyle.Bold), ForeColor = Accent,
            TextAlign = ContentAlignment.MiddleLeft, AutoSize = true, Padding = new(0, 8, 16, 8) });
        foreach (var workflow in Pages.Keys)
        {
            var button = ButtonFor(workflow, () => SelectWorkflow(workflow), 88);
            workflows.Add(button);
            top.Controls.Add(button);
        }
        foreach (string page in Pages.Values.SelectMany(items => items).Distinct(StringComparer.Ordinal))
        {
            var button = ButtonFor(page, () => Open(page));
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.Visible = false;
            navigation.Add(page, button);
            side.Controls.Add(button);
        }
        refreshButton = ButtonFor("Refresh", () => _ = RefreshLive(true), 96);
        top.Controls.Add(refreshButton);
        launchButton = ButtonFor("Launch Pitfall", () => _ = ApplyDisplayAsync(launch: true), 130);
        top.Controls.Add(launchButton);
        refreshStatus.Dock = DockStyle.Bottom;
        refreshStatus.Padding = new(12, 2, 0, 3);
        Controls.Add(launchStatus);
        Controls.Add(refreshStatus);
        layout.Controls.Add(top, 0, 0);
        layout.SetColumnSpan(top, 2);
        layout.Controls.Add(side, 0, 1);
        layout.Controls.Add(main, 1, 1);
        Controls.Add(layout);
        try
        {
            if (File.Exists(Preference))
                install = GameInstallLocation.FromRoot(File.ReadAllText(Preference).Trim());
            if (install?.IsPlausible != true) install = new AspyrGameSettingsStore().ReadInstallLocation();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
        RestoreObservations();
        SelectWorkflow("Game");
        Shown += (_, _) => SizeNavigation();
        DpiChanged += (_, _) => BeginInvoke(SizeNavigation);
        pulse.Tick += async (_, _) => { await RefreshLive(false); };
        pulse.Start();
        StartSpeedrunClock();
        FormClosed += (_, _) =>
        {
            pulse.Dispose();
            speedrunPulse.Dispose();
            if (processId is not null) SaveObservations();
            speedrun.Dispose();
            gpu.Dispose();
            messageOverlay.Dispose();
        };
    }

    Button ButtonFor(string text, Action action, int width = 144)
    {
        var button = new Button { Text = text, AutoEllipsis = false, UseMnemonic = false, Width = width,
            Height = 34, FlatStyle = FlatStyle.Flat, Padding = new(8, 0, 8, 0),
            ForeColor = Ink, BackColor = PanelColor, TextAlign = ContentAlignment.MiddleCenter, UseVisualStyleBackColor = false };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(47, 53, 50);
        button.Click += (_, _) => action();
        return button;
    }

    int Dips(int size) => (int)Math.Ceiling(size * DeviceDpi / 96d);

    void SizeNavigation()
    {
        if (IsDisposed) return;
        int rail = Math.Max(Dips(168), Pages.Values.SelectMany(items => items)
            .Max(text => TextRenderer.MeasureText(text, Font).Width) + Dips(42));
        layout.ColumnStyles[0].Width = rail;
        foreach (Button button in side.Controls)
        {
            button.Width = rail - Dips(24);
            button.Height = Math.Max(Dips(34), TextRenderer.MeasureText(button.Text, button.Font).Height + Dips(12));
        }
        foreach (var button in workflows)
        {
            var label = TextRenderer.MeasureText(button.Text, button.Font);
            button.Width = Math.Max(Dips(88), label.Width + Dips(22));
            button.Height = Math.Max(Dips(34), label.Height + Dips(12));
        }
        refreshButton.Width = Math.Max(Dips(96), TextRenderer.MeasureText(refreshButton.Text, refreshButton.Font).Width + Dips(22));
        refreshButton.Height = Math.Max(Dips(34), TextRenderer.MeasureText(refreshButton.Text, refreshButton.Font).Height + Dips(12));
        launchButton.Width = Math.Max(Dips(130), TextRenderer.MeasureText(launchButton.Text, launchButton.Font).Width + Dips(22));
        launchButton.Height = refreshButton.Height;
        int headerWidth = top.Controls.Cast<Control>().Where(item => item != refreshStatus).Sum(item => item.Width + item.Margin.Horizontal) + top.Padding.Horizontal;
        MinimumSize = new(Math.Max(Dips(740), headerWidth + Width - ClientSize.Width), Dips(480));
    }

    void SelectWorkflow(string workflow)
    {
        foreach (var button in workflows) button.ForeColor = button.Text == workflow ? Accent : Ink;
        string[] pages = Pages[workflow];
        side.SuspendLayout();
        try
        {
            foreach (var (page, button) in navigation)
                button.Visible = pages.Contains(page, StringComparer.Ordinal);
        }
        finally { side.ResumeLayout(true); }
        SizeNavigation();
        Open(pages[0]);
    }

    void Open(string page)
    {
        route = page;
        foreach (Button button in side.Controls) button.ForeColor = button.Text == page ? Accent : Ink;
        if (pageCache.TryGetValue(page, out var cachedPage))
        {
            pageHost = cachedPage;
            values.Clear();
            foreach (var pair in pageValueCache[page]) values.Add(pair.Key, pair.Value);
            graphicsSwitches.Clear();
            if (pageDebugSwitchCache.TryGetValue(page, out var cachedSwitches)) graphicsSwitches.AddRange(cachedSwitches);
            ShowPage(cachedPage);
            DisplayLive();
            return;
        }

        pageHost = new BufferedPanel { Dock = DockStyle.Fill, AutoScroll = true,
            Padding = new(24, 18, 24, 18), BackColor = Surface, Bounds = main.ClientRectangle };
        values.Clear();
        graphicsSwitches.Clear();
        if (page == "Assets")
        {
            OpenAssets();
            CacheAndShowPage(page);
            return;
        }
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new(0) };
        table.ColumnStyles.Add(new(SizeType.AutoSize));
        table.ColumnStyles.Add(new(SizeType.Percent, 100));
        var heading = new Label { Text = page, AutoSize = true, ForeColor = Ink, Font = new("Segoe UI", 20, FontStyle.Bold),
            Margin = new(0, 0, 0, 14) };
        table.Controls.Add(heading, 0, 0);
        table.SetColumnSpan(heading, 2);
        pageHost.Controls.Add(table);
        if (page == "Overview")
        {
            Row(table, "Pitfall");
            Row(table, "Current level");
            Row(table, "Health");
            Row(table, "Canteen");
            Row(table, "Idols");
            Row(table, "Harry position");
            Row(table, "System usage");
            Row(table, "Connected time");
            Row(table, "Speedrun time");
            DisplayLive();
            _ = RefreshLive(false);
        }
        else if (page == "Cheats")
        {
            OpenCheats(table);
            _ = RefreshLive(false);
        }
        else if (page is "Inventory" or "Player abilities")
        {
            bool inventory = page == "Inventory";
            Row(table, "Pitfall");
            foreach (string label in inventory
                ? PcLiveResourceAmountService.InventoryItems.Select(item => item.Name)
                : PcLiveResourceAmountService.MoveUnlocks.Select(move => move.Name))
                Row(table, label);
            AddInventoryActions(table, inventory);
            DisplayLive();
            if (inventory ? inventorySnapshot is null : abilitiesSnapshot is null)
                _ = RefreshLive(true);
        }
        else if (page == "Speedrun")
        {
            OpenSpeedrun(table);
        }
        else if (page == "Statistics")
        {
            OpenStatistics(table);
            _ = RefreshLive(false);
        }
        else if (page == "Ghost")
        {
            OpenGhost(table);
            _ = RefreshLive(false);
        }
        else if (page == "Randomizer")
        {
            OpenRandomizer(table);
        }
        else if (page == "Controls")
        {
            OpenControls(table);
        }
        else if (page == "Graphics")
        {
            OpenDisplaySettings(table);
            OpenGraphics(table);
            _ = RefreshLive(false);
        }
        else if (page == "Watch")
        {
            OpenMemoryWatch(table);
        }
        else if (page == "Atlases")
        {
            OpenAtlases(table);
        }
        else if (page == "Developer tools")
        {
            Row(table, "Pitfall");
            Row(table, "Player state");
            Row(table, "Level entities");
            DisplayLive();
        }
        else if (page == "Credits & sources")
        {
            LinkRow(table, "Gizmo86", "NickNes9", "https://github.com/NickNes9");
            LinkRow(table, "PC research", "DaveUltra", "https://github.com/DaveUltra/ptle");
            LinkRow(table, "Game tools", "Avasam", "https://github.com/Avasam/ptle-tools");
            LinkRow(table, "Map research", "Blupee", "https://github.com/blupeecounter/pitfall-tracker");
            LinkRow(table, "GPU preview", "OpenTK GLControl", "https://github.com/opentk/GLControl");
            var note = new Label { AutoSize = true, ForeColor = Muted,
                Text = "Pitfall: The Lost Expedition — Edge of Reality, Activision and Aspyr." };
            int row = table.RowCount++;
            table.Controls.Add(note, 0, row);
            table.SetColumnSpan(note, 2);
        }
        else if (page == "Install")
        {
            Row(table, "Game folder");
            Row(table, "Status");
            int row = table.RowCount++;
            table.Controls.Add(ButtonFor("Choose folder…", ChooseInstall), 1, row);
            UpdateInstall();
        }
        else
        {
            var note = new Label { AutoSize = true, ForeColor = Muted, Margin = new(0, 8, 0, 0),
                Text = page == "Assets" ? "The asset workspace is not in this preview build yet."
                    : "Developer tools are not in this preview build yet." };
            table.Controls.Add(note, 0, 1);
            table.SetColumnSpan(note, 2);
        }
        CacheAndShowPage(page);
    }

    void CacheAndShowPage(string page)
    {
        pageCache[page] = pageHost;
        pageValueCache[page] = new Dictionary<string, Label>(values, StringComparer.Ordinal);
        pageDebugSwitchCache[page] = graphicsSwitches.ToArray();
        ShowPage(pageHost);
    }

    void ShowPage(BufferedPanel next)
    {
        main.SuspendLayout();
        try
        {
            var previous = activePage;
            if (!main.Controls.Contains(next)) main.Controls.Add(next);
            next.Visible = true;
            next.BringToFront();
            activePage = next;
            if (previous is not null && !ReferenceEquals(previous, next)) previous.Visible = false;
        }
        finally { main.ResumeLayout(true); }
    }

    void InvalidatePage(string page)
    {
        if (!pageCache.Remove(page, out var cached)) return;
        pageValueCache.Remove(page);
        pageDebugSwitchCache.Remove(page);
        if (!ReferenceEquals(cached, activePage)) cached.Dispose();
    }

    static int? FindGameProcess(string path)
    {
        int? selected = null;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
        {
            using (process)
            {
                if (selected is not null) continue;
                try
                {
                    if (string.Equals(process.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase))
                        selected = process.Id;
                }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            }
        }
        return selected;
    }

    static bool IsExpectedProcess(int processId, string path)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            string? executable = process.MainModule?.FileName;
            return !process.HasExited && executable is not null &&
                string.Equals(Path.GetFullPath(executable), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or
            NotSupportedException or IOException or UnauthorizedAccessException)
        { return false; }
    }

    void LinkRow(TableLayoutPanel table, string label, string name, string url)
    {
        Row(table, label);
        int row = table.GetRow(values[label]);
        values[label].Dispose();
        values.Remove(label);
        var link = new LinkLabel { Text = name, LinkColor = Accent, ActiveLinkColor = Ink,
            VisitedLinkColor = Accent, AutoSize = true, Margin = new(0, 7, 0, 7) };
        link.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { refreshStatus.Text = "Could not open the link."; }
        };
        table.Controls.Add(link, 1, row);
    }

    void Row(TableLayoutPanel table, string key)
    {
        int row = table.RowCount++;
        var label = new Label { Text = key, ForeColor = Muted, AutoSize = true, Margin = new(0, 7, 8, 7) };
        var value = new Label { Text = "—", ForeColor = Ink, AutoSize = true, Dock = DockStyle.Fill, Margin = new(0, 7, 0, 7) };
        table.Controls.Add(label, 0, row);
        table.Controls.Add(value, 1, row);
        values[key] = value;
    }

    void Set(string key, string text)
    {
        if (values.TryGetValue(key, out var label) && label.Text != text) label.Text = text;
    }

    void ChooseInstall()
    {
        if (preparingLaunch) return;
        using var picker = new FolderBrowserDialog { Description = "Choose your Pitfall installation",
            SelectedPath = install?.Root ?? "", UseDescriptionForTitle = true };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var chosen = GameInstallLocation.FromRoot(picker.SelectedPath);
        if (!chosen.IsPlausible) { Set("Status", "Pitfall was not found in that folder."); return; }
        install = chosen;
        foreach (string page in new[] { "Graphics", "Controls", "Assets" }) InvalidatePage(page);
        displayDraft = null;
        displayNotice = "";
        launchStatus.Visible = false;
        ResetLive(null);
        session.Reset();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Preference)!);
            File.WriteAllText(Preference, chosen.Root);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            UpdateInstall();
            Set("Status", "Folder selected for this session. Could not save the preference.");
            return;
        }
        UpdateInstall();
    }

    void UpdateInstall()
    {
        Set("Game folder", install?.Root ?? "Choose a folder");
        Set("Status", install?.IsPlausible == true ? "Pitfall found" : "No game selected");
    }

    double previousCpuSeconds;
    long previousCpuTime;
    void ResetLive(int? pid)
    {
        ResetRun(pid);
        speedrun.UpdateSession(pid, null);
        processId = pid;
        pulse.Interval = pid is null ? 750 : 100;
        session.Reset();
        if (pid is not null) session.Start();
        previousCpuTime = 0;
        gpu.Reset();
        inventorySnapshot = null;
        abilitiesSnapshot = null;
        telemetrySnapshot = null;
        amountsSnapshot = null;
        entityReport = null;
        usage = "—";
    }

    async Task RefreshLive(bool all)
    {
        if (reading || preparingLaunch) return;
        reading = true;
        if (all) refreshStatus.Text = "Reading…";
        try
        {
            if (install?.IsPlausible != true)
            {
                ResetLive(null);
                refreshStatus.Text = "Choose game folder";
                return;
            }
            string path = Path.Combine(install.GameDirectory, GameInstallLocation.ExecutableName);
            int? pid = processId is int currentPid && IsExpectedProcess(currentPid, path)
                ? currentPid
                : FindGameProcess(path);
            if (processId != pid) ResetLive(pid);
            if (pid is not int target)
            {
                refreshStatus.Text = "Game closed";
                return;
            }
            var stateTask = PcLaunchCheatService.ReadRuntimeTelemetryAsync(target, path);
            var amountTask = all || (recording is null && route is ("Overview" or "Cheats")) ? PcLiveResourceAmountService.ReadAsync(target, path) : null;
            var inventoryTask = all ? PcLiveResourceAmountService.ReadInventoryAsync(target, path) : null;
            var abilitiesTask = all ? PcLiveResourceAmountService.ReadMoveUnlocksAsync(target, path) : null;
            var entitiesTask = all && route == "Developer tools" ? PcLaunchCheatService.ReadLevelEntitiesAsync(target, path) : null;
            await stateTask;
            if (amountTask is not null) await amountTask;
            if (inventoryTask is not null) await inventoryTask;
            if (abilitiesTask is not null) await abilitiesTask;
            if (entitiesTask is not null) await entitiesTask;
            if (IsDisposed || !IsExpectedProcess(target, path) ||
                !string.Equals(path, Path.Combine(install.GameDirectory, GameInstallLocation.ExecutableName),
                    StringComparison.OrdinalIgnoreCase)) return;
            telemetrySnapshot = stateTask.Result.Telemetry;
            if (amountTask is not null) amountsSnapshot = amountTask.Result.Amounts;
            ObserveRun(telemetrySnapshot);
            if (telemetrySnapshot is { CurrentLevelCrc: not 0 } currentTelemetry)
                StartEnemyDeathSample(target, path, currentTelemetry.CurrentLevelCrc);
            speedrun.UpdateSession(target, telemetrySnapshot?.CurrentLevelCrc);
            if (inventoryTask is not null) inventorySnapshot = inventoryTask.Result;
            if (abilitiesTask is not null) abilitiesSnapshot = abilitiesTask.Result;
            if (entitiesTask is not null) entityReport = entitiesTask.Result.Message;
            refreshStatus.Text = telemetrySnapshot is null ? "Waiting for gameplay" : "Connected";
            if (route == "Overview" && recording is null) SampleUsage(target);
        }
        finally
        {
            reading = false;
            if (!IsDisposed)
            {
                DisplayLive();
            }
        }
    }

    void SampleUsage(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            long now = Stopwatch.GetTimestamp();
            double cpu = process.TotalProcessorTime.TotalSeconds;
            string load = previousCpuTime > 0
                ? $"{Math.Clamp((cpu - previousCpuSeconds) / Stopwatch.GetElapsedTime(previousCpuTime, now).TotalSeconds / Environment.ProcessorCount * 100, 0, 100):0.#}%"
                : "—";
            string graphics = gpu.ReadMax3DEnginePercent(pid) is double percent ? $"{percent:0}%" : "—";
            usage = $"CPU {load}   ·   GPU {graphics}   ·   RAM {process.WorkingSet64 / 1048576:N0} MB";
            previousCpuSeconds = cpu;
            previousCpuTime = now;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            usage = "—";
        }
    }

    void OpenGraphics(TableLayoutPanel table)
    {
        Row(table, "Pitfall");
        string[] names = ["Wireframe", "Trigger volumes", "Instance bounds", "Free camera"];
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            int row = table.RowCount++;
            var control = new CheckBox { Text = names[i], AutoSize = true, Enabled = false, Margin = new(0, 8, 0, 8) };
            control.CheckedChanged += (_, _) =>
            {
                if (showingDebugState || processId is not int pid) return;
                try
                {
                    if (PcLiveDebug.Request(pid, index, control.Checked)) Set("Pitfall", "Applying…");
                    else ShowGraphicsState();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    ShowGraphicsState();
                }
            };
            graphicsSwitches.Add(control);
            table.Controls.Add(control, 0, row);
            table.SetColumnSpan(control, 2);
        }
    }

    void ShowGraphicsState()
    {
        showingDebugState = true;
        try
        {
            if (processId is int pid && PcLiveDebug.TryRead(pid, out var requested, out var applied))
            {
                for (int i = 0; i < graphicsSwitches.Count; i++)
                {
                    graphicsSwitches[i].Enabled = true;
                    graphicsSwitches[i].Checked = requested[i] == 1;
                }
                Set("Pitfall", applied.Contains(-1) ? "One or more views are unavailable in this session."
                    : requested.SequenceEqual(applied) ? "Live debug views ready" : "Waiting for the game");
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        finally { showingDebugState = false; }
        foreach (var control in graphicsSwitches) control.Enabled = false;
        Set("Pitfall", "Launch Pitfall with the current Gizmo helper for live controls.");
    }

    void DisplayLive()
    {
        if (route == "Graphics") { ShowGraphicsState(); return; }
        if (route == "Cheats") { displayCheats?.Invoke(); return; }
        if (route == "Statistics") { DisplayStatistics(); return; }
        if (route == "Ghost") { displayGhost?.Invoke(); return; }
        if (route == "Developer tools")
        {
            Set("Pitfall", processId is null ? "Not running" : "Connected");
            Set("Player state", telemetrySnapshot?.PlayerStateName is { } state
                ? $"{state} ({telemetrySnapshot.PlayerStateIndex})" : "Waiting for gameplay");
            Set("Level entities", entityReport ?? "Use Refresh to read the current level’s entity index.");
            return;
        }
        if (route is not ("Overview" or "Inventory" or "Player abilities")) return;
        Set("Pitfall", processId is null ? refreshStatus.Text : "Connected");
        if (route == "Overview")
        {
            var telemetry = telemetrySnapshot;
            var amounts = amountsSnapshot;
            Set("System usage", usage);
            Set("Connected time", processId is null ? "—" : session.Elapsed.ToString(@"hh\:mm\:ss"));
            Set("Speedrun time", speedrun.GlobalTimerEnabled ? speedrun.GlobalElapsedWithFramesText : "Off");
            Set("Current level", telemetry is null ? "—" : PcLevelNames.Resolve(telemetry.CurrentLevelCrc));
            Set("Health", telemetry?.Health is { } hp ? $"{hp.Current} / {hp.Maximum}" : "—");
            Set("Canteen", amounts is null ? "—" : $"{amounts.CanteenCurrent} / {amounts.CanteenMaximum}");
            Set("Idols", telemetry?.IdolCount?.ToString() ?? "—");
            Set("Harry position", telemetry is null ? "—" : $"X {telemetry.HarryX:0.00}   Y {telemetry.HarryY:0.00}   Z {telemetry.HarryZ:0.00}");
        }
        else if (route == "Inventory")
        {
            if (inventorySnapshot is { Success: false } failure) Set("Pitfall", failure.Message);
            foreach (var item in PcLiveResourceAmountService.InventoryItems)
                Set(item.Name, inventorySnapshot?.OwnedItems?.TryGetValue(item.Id, out bool owned) == true
                    ? (owned ? "Owned" : "Not owned") : "—");
        }
        else
        {
            if (abilitiesSnapshot is { Success: false } failure) Set("Pitfall", failure.Message);
            foreach (var move in PcLiveResourceAmountService.MoveUnlocks)
                Set(move.Name, abilitiesSnapshot?.UnlockedMoves?.TryGetValue(move.Id, out bool? unlocked) == true && unlocked.HasValue
                    ? (unlocked.Value ? "Unlocked" : "Locked") : "—");
        }
    }
}

sealed class BufferedPanel : Panel
{
    public BufferedPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }
}
