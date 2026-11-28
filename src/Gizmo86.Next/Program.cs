using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Gizmo86.Core.Gameplay;
using Gizmo86.Core.GameProfiles;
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
    const int WhKeyboardLl = 13;
    const int WmKeyDown = 0x0100;
    const int WmKeyUp = 0x0101;
    const int WmSysKeyDown = 0x0104;
    const int WmSysKeyUp = 0x0105;
    const uint VkN = 0x4E;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct LowLevelKeyboardData
    {
        public uint VirtualKey;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    delegate IntPtr LowLevelKeyboardProc(int code, IntPtr message, IntPtr data);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int hookType, LowLevelKeyboardProc callback, IntPtr module, uint threadId);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    static extern bool UnhookWindowsHookEx(IntPtr hook);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? moduleName);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    static readonly Color Surface = Color.FromArgb(25, 28, 27);
    static readonly Color PanelColor = Color.FromArgb(33, 37, 36);
    static readonly Color Ink = Color.FromArgb(239, 240, 234);
    static readonly Color Muted = Color.FromArgb(170, 183, 176);
    static readonly Color Accent = Color.FromArgb(230, 192, 114);
    readonly Panel top = new() { Dock = DockStyle.Fill, BackColor = PanelColor, Padding = new(12, 7, 10, 4) };
    readonly FlowLayoutPanel topItems = new() { Dock = DockStyle.Left, FlowDirection = FlowDirection.LeftToRight,
        WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new(0), Padding = new(0) };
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
        ["Game"] = ["Overview", "Map", "Cheats", "Inventory", "Player abilities", "Randomizer", "Speedrun", "Statistics", "Ghost"],
        ["Multiplayer"] = ["Host", "Join", "Session"],
        ["Settings"] = ["Profiles", "Graphics", "Controls", "Watch", "Developer tools", "Game Log"],
        ["Files"] = ["Install", "Assets", "Level Editor", "Particle Editor", "Atlases", "Credits & sources"]
    };
    readonly TableLayoutPanel layout = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = new(0) };
    readonly Button refreshButton;
    readonly Button gameFolderButton;
    readonly ToolTip gameFolderTooltip = new();
    readonly Button pitfallButton;
    readonly Label launchStatus = new() { AutoSize = true, ForeColor = Accent, Dock = DockStyle.Bottom, Padding = new(12, 2, 0, 3), Visible = false };
    readonly Label refreshStatus = new() { AutoSize = true, ForeColor = Muted, Margin = new(8, 10, 0, 0) };
    PcLiveInventoryResult? inventorySnapshot;
    readonly Dictionary<string, bool> inventoryOwnershipOverrides = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, DateTimeOffset> inventoryOwnershipOverrideAt = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> inventoryOwnershipMismatchLogged = new(StringComparer.OrdinalIgnoreCase);
    int? inventoryOwnershipOverridePid;
    PcLiveMoveUnlockResult? abilitiesSnapshot;
    PcRuntimeTelemetrySnapshot? telemetrySnapshot;
    bool mapFrontEnd;
    uint mapWorldCrc;
    PcLiveResourceAmounts? amountsSnapshot;
    string usage = "—";
    readonly List<CheckBox> graphicsSwitches = [];
    TrackBar? cameraSmoothingSlider;
    Label? cameraSmoothingValue;
    int? pendingCameraSmoothing;
    bool showingDebugState;
    string? entityReport;
    readonly System.Windows.Forms.Timer pulse = new() { Interval = 750 };
    // Match the speedrun clock's 15 ms UI cadence while timers are enabled. Only
    // the two guarded read-only autosplitter fields are sampled on this pulse.
    readonly System.Windows.Forms.Timer autosplitterLoadingPulse = new() { Interval = 15 };
    readonly Stopwatch session = new();
    readonly WindowsGpuEngineUsageMonitor gpu = new();
    GameInstallLocation? install;
    readonly GizmoProfileStore profileStore = new(ProfileDataRoot);
    GizmoProfileSummary? activeProfile;
    string PitfallExecutablePath => !string.IsNullOrWhiteSpace(activeProfile?.LauncherPath)
        ? activeProfile.LauncherPath
        : install?.IsPlausible == true ? Path.Combine(install.GameDirectory, GameInstallLocation.ExecutableName) : "";
    string route = "";
    int? processId;
    Process? trackedPitfallProcess;
    bool reading;
    bool refreshAllQueued;
    bool autosplitterLoadingReadInFlight;
    bool wasGameLoading;
    bool playerCharacterHotkeyRegistered;
    bool playerCharacterSwapKeyDown;
    IntPtr playerCharacterKeyboardHook;
    LowLevelKeyboardProc? playerCharacterKeyboardCallback;

    static string Preference => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Gizmo86.Next", "game-install.txt");
    static string ProfileDataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Gizmo86.Next", "profiles");
    static string WindowPreference => Path.Combine(Path.GetDirectoryName(Preference)!, "window-placement.json");
    sealed record WindowPlacement(int X, int Y, int Width, int Height, bool Maximized);
    bool wasMaximized;

    public Workspace()
    {
        string? version = typeof(Workspace).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), inherit: false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;
        Text = version is null ? "Gizmo86" : $"Gizmo86 {version.Split('+', 2)[0]}";
        MinimumSize = new(740, 480);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new("Segoe UI", 10);
        BackColor = Surface;
        ForeColor = Ink;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        layout.ColumnStyles.Add(new(SizeType.Absolute, 168));
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, Dips(54)));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        side.BackColor = PanelColor;
        top.Controls.Add(topItems);
        foreach (var workflow in Pages.Keys)
        {
            var button = ButtonFor(workflow, () => SelectWorkflow(workflow), 88);
            workflows.Add(button);
            topItems.Controls.Add(button);
        }
        foreach (string page in Pages.Values.SelectMany(items => items).Distinct(StringComparer.Ordinal))
        {
            var button = ButtonFor(page, () => Open(page));
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.Visible = false;
            navigation.Add(page, button);
            side.Controls.Add(button);
        }
        refreshButton = ButtonFor("Refresh", () =>
        {
            if (route == "Game Log") _ = RefreshGameLogAsync();
            else _ = RefreshAndObserveAbilitiesAsync();
        }, 96);
        topItems.Controls.Add(refreshButton);
        gameFolderButton = ButtonFor("Game folder…", ChooseInstall, 124);
        topItems.Controls.Add(gameFolderButton);
        pitfallButton = ButtonFor("Launch Pitfall", TogglePitfall, 142);
        pitfallButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        pitfallButton.AccessibleDescription = "Launch Pitfall, or request a normal close from the verified Pitfall window. Save in-game first.";
        top.Controls.Add(pitfallButton);
        refreshStatus.Dock = DockStyle.Bottom;
        refreshStatus.Padding = new(12, 2, 0, 3);
        Controls.Add(launchStatus);
        Controls.Add(refreshStatus);
        Controls.Add(new Label { Text = version?.Split('+', 2)[0] ?? "Version unavailable",
            AutoSize = true, Dock = DockStyle.Bottom, ForeColor = Muted, Padding = new(12, 2, 0, 3) });
        layout.Controls.Add(top, 0, 0);
        layout.SetColumnSpan(top, 2);
        layout.Controls.Add(side, 0, 1);
        layout.Controls.Add(main, 1, 1);
        Controls.Add(layout);
        try
        {
            if (File.Exists(Preference))
                install = GameInstallLocation.FromRoot(File.ReadAllText(Preference).Trim());
            if (install is null || !Directory.Exists(install.Root))
                install = new AspyrGameSettingsStore().ReadInstallLocation();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
        string? initialExecutable = install?.IsPlausible == true
            ? Path.Combine(install.GameDirectory, GameInstallLocation.ExecutableName) : null;
        string? initialSave = initialExecutable is null ? null
            : Path.Combine(Path.GetDirectoryName(initialExecutable)!, "Save", "save.dat");
        activeProfile = profileStore.EnsureDefaultProfile(initialExecutable, initialSave);
        if (!string.IsNullOrWhiteSpace(activeProfile.LauncherPath) && File.Exists(activeProfile.LauncherPath))
            install = GameInstallLocation.FromRoot(Path.GetDirectoryName(activeProfile.LauncherPath)!);
        RestoreActiveProfileGameSettings();
        RecoverPendingProfileSave();
        UpdateInstall();
        RestoreObservations();
        SelectWorkflow("Game");
        RestoreWindowPlacement();
        Resize += (_, _) =>
        {
            if (WindowState != FormWindowState.Minimized)
                wasMaximized = WindowState == FormWindowState.Maximized;
        };
        Shown += (_, _) => SizeNavigation();
        DpiChanged += (_, _) => BeginInvoke(SizeNavigation);
        pulse.Tick += async (_, _) =>
        {
            await RefreshLive(false);
            QueueBackgroundAbilityObservation();
            QueueBackgroundInventoryOwnershipObservation();
            PublishLiveGhostControl();
        };
        pulse.Start();
        autosplitterLoadingPulse.Tick += async (_, _) =>
        {
            if (autosplitterLoadingReadInFlight || !speedrun.HasEnabledTimers ||
                processId is not int target || install is null) return;
            string expectedPath = PitfallExecutablePath;
            autosplitterLoadingReadInFlight = true;
            try
            {
                PcAutosplitterState sample = await PcLaunchCheatService.ReadAutosplitterStateAsync(target, expectedPath);
                if (IsDisposed)
                {
                    PcLaunchCheatService.CloseAutosplitterStateReader();
                    return;
                }
                if (processId != target || install is null ||
                    !string.Equals(expectedPath,
                        PitfallExecutablePath,
                        StringComparison.OrdinalIgnoreCase)) return;
                speedrun.UpdateAutosplitterState(target, sample.IsLoading, sample.ZoneCrc);
            }
            finally
            {
                autosplitterLoadingReadInFlight = false;
            }
        };
        autosplitterLoadingPulse.Start();
        StartSpeedrunClock();
        FormClosed += (_, _) =>
        {
            StopLiveGhostControl();
            SaveWindowPlacement();
            pulse.Dispose();
            autosplitterLoadingPulse.Dispose();
            PcLaunchCheatService.CloseAutosplitterStateReader();
            speedrunPulse.Dispose();
            if (processId is not null) SaveObservations();
            trackedPitfallProcess?.Dispose();
            trackedPitfallProcess = null;
            speedrun.Dispose();
            gpu.Dispose();
            messageOverlay.Dispose();
            gameFolderTooltip.Dispose();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        playerCharacterKeyboardCallback = HandlePlayerCharacterKeyboard;
        playerCharacterKeyboardHook = SetWindowsHookEx(WhKeyboardLl,
            playerCharacterKeyboardCallback, GetModuleHandle(null), 0);
        playerCharacterHotkeyRegistered = playerCharacterKeyboardHook != IntPtr.Zero;
        UpdatePlayerCharacterHotkeyStatus(playerCharacterHotkeyRegistered);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (playerCharacterHotkeyRegistered)
        {
            UnhookWindowsHookEx(playerCharacterKeyboardHook);
            playerCharacterKeyboardHook = IntPtr.Zero;
            playerCharacterKeyboardCallback = null;
            playerCharacterHotkeyRegistered = false;
            playerCharacterSwapKeyDown = false;
        }
        base.OnHandleDestroyed(e);
    }

    IntPtr HandlePlayerCharacterKeyboard(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0 && (uint)System.Runtime.InteropServices.Marshal.PtrToStructure<LowLevelKeyboardData>(data).VirtualKey == VkN)
        {
            int keyMessage = message.ToInt32();
            if ((keyMessage == WmKeyUp || keyMessage == WmSysKeyUp) && playerCharacterSwapKeyDown)
            {
                playerCharacterSwapKeyDown = false;
                return new IntPtr(1);
            }
            if ((keyMessage == WmKeyDown || keyMessage == WmSysKeyDown) &&
                !playerCharacterSwapKeyDown && IsPitfallForeground())
            {
                playerCharacterSwapKeyDown = true;
                CyclePlayerCharacterFromHotkey();
                return new IntPtr(1);
            }
        }
        return CallNextHookEx(playerCharacterKeyboardHook, code, message, data);
    }

    bool IsPitfallForeground()
    {
        if (processId is not int expectedProcessId) return false;
        _ = GetWindowThreadProcessId(GetForegroundWindow(), out uint foregroundProcessId);
        return foregroundProcessId == (uint)expectedProcessId;
    }

    void RestoreWindowPlacement()
    {
        Rectangle workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new(
            (int)Math.Round(Math.Max(740, Math.Min(workArea.Width - 24, workArea.Width * .96)) * .60),
            (int)Math.Round(Math.Max(480, Math.Min(workArea.Height - 48, workArea.Height * .96)) * .60));
        Location = new(workArea.Left + (workArea.Width - Width) / 2,
            workArea.Top + (workArea.Height - Height) / 2);

        try
        {
            if (!File.Exists(WindowPreference) ||
                JsonSerializer.Deserialize<WindowPlacement>(File.ReadAllText(WindowPreference)) is not
                    { Width: > 0, Height: > 0 } saved)
                return;

            // Keep the window reachable if a monitor was disconnected or its resolution changed.
            Screen? previousScreen = Screen.AllScreens.FirstOrDefault(screen =>
                screen.WorkingArea.Contains(saved.X, saved.Y));
            workArea = previousScreen?.WorkingArea ?? workArea;
            int width = Math.Max(MinimumSize.Width, Math.Min(saved.Width, workArea.Width));
            int height = Math.Max(MinimumSize.Height, Math.Min(saved.Height, workArea.Height));
            Bounds = new(
                Math.Clamp(saved.X, workArea.Left, Math.Max(workArea.Left, workArea.Right - width)),
                Math.Clamp(saved.Y, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - height)),
                width, height);
            wasMaximized = saved.Maximized;
            if (wasMaximized) WindowState = FormWindowState.Maximized;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
    }

    void SaveWindowPlacement()
    {
        Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(WindowPreference)!);
            File.WriteAllText(WindowPreference, JsonSerializer.Serialize(
                new WindowPlacement(bounds.X, bounds.Y, bounds.Width, bounds.Height, wasMaximized)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    Button ButtonFor(string text, Action? action, int width = 144)
    {
        var button = new Button { Text = text, AutoEllipsis = false, UseMnemonic = false, Width = width,
            Height = Math.Max(34, TextRenderer.MeasureText(text, Font).Height + 8),
            MinimumSize = new(TextRenderer.MeasureText(text, Font).Width + 12, 0),
            FlatStyle = FlatStyle.Flat, Padding = new(4, 0, 4, 0),
            ForeColor = Ink, BackColor = PanelColor, TextAlign = ContentAlignment.MiddleCenter, UseVisualStyleBackColor = false };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(47, 53, 50);
        if (action is not null) button.Click += (_, _) => action();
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
        gameFolderButton.Width = Math.Max(Dips(124), TextRenderer.MeasureText(gameFolderButton.Text, gameFolderButton.Font).Width + Dips(22));
        gameFolderButton.Height = refreshButton.Height;
        pitfallButton.Width = Math.Max(Dips(142), TextRenderer.MeasureText(pitfallButton.Text, pitfallButton.Font).Width + Dips(22));
        pitfallButton.Height = refreshButton.Height;
        layout.RowStyles[0].Height = Dips(54);
        int headerItemsWidth = topItems.Controls.Cast<Control>().Sum(item => item.Width + item.Margin.Horizontal) + topItems.Padding.Horizontal;
        topItems.Width = headerItemsWidth;
        pitfallButton.Location = new(Math.Max(top.Padding.Left + headerItemsWidth + Dips(8),
            top.ClientSize.Width - top.Padding.Right - pitfallButton.Width),
            Math.Max(0, (top.ClientSize.Height - pitfallButton.Height) / 2));
        int headerWidth = headerItemsWidth + pitfallButton.Width + top.Padding.Horizontal + Dips(16);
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
            // Statistics capture runs from the application-wide session pulse, but
            // the cached page's labels are otherwise only repainted by that pulse
            // while this page is visible. Refresh from the retained ledger on entry
            // so events captured while another page was open appear immediately.
            if (page == "Statistics") DisplayStatistics();
            if (page is "Cheats" or "Inventory") _ = RefreshLive(false);
            else if (page == "Player abilities") _ = RefreshAndObserveAbilitiesAsync();
            if (page == "Game Log") _ = RefreshGameLogAsync();
            return;
        }

        pageHost = new BufferedPanel { Dock = DockStyle.Fill, AutoScroll = true,
            Padding = new(24, 18, 24, 18), BackColor = Surface, Bounds = main.ClientRectangle };
        values.Clear();
        graphicsSwitches.Clear();
        if (page is "Assets" or "Map" or "Game Log" or "Level Editor" or "Particle Editor" or "Host" or "Join" or "Session")
        {
            if (page == "Map") OpenMap();
            else if (page == "Game Log") OpenGameLog();
            else if (page == "Level Editor") OpenLevelEditor();
            else if (page == "Particle Editor") OpenParticleEditor();
            else if (page is "Host" or "Join" or "Session") OpenMultiplayer(page);
            else OpenAssets();
            CacheAndShowPage(page);
            if (page == "Map") DisplayLive();
            if (page == "Game Log") _ = RefreshGameLogAsync();
            return;
        }
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, RowCount = 1, Margin = new(0) };
        table.ColumnStyles.Add(new(SizeType.AutoSize));
        table.ColumnStyles.Add(new(SizeType.Percent, 100));
        void ResizeTableWidth()
        {
            int width = Math.Max(400, pageHost.ClientSize.Width - pageHost.Padding.Horizontal -
                (pageHost.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));
            table.MinimumSize = new Size(width, 0);
        }
        pageHost.SizeChanged += (_, _) => ResizeTableWidth();
        ResizeTableWidth();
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
            if (inventory && inventorySnapshot is null)
                _ = RefreshLive(true);
            else if (!inventory)
                _ = RefreshAndObserveAbilitiesAsync();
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
            OpenCompatibility(table);
            _ = RefreshLive(false);
        }
        else if (page == "Watch")
        {
            OpenMemoryWatch(table);
        }
        else if (page == "Profiles")
        {
            OpenProfiles(table);
        }
        else if (page == "Atlases")
        {
            OpenAtlases(table);
        }
        else if (page == "Developer tools")
        {
            Row(table, "Pitfall");
            Row(table, "Process ID");
            Row(table, "Loading");
            Row(table, "Current level");
            Row(table, "Level ID");
            Row(table, "Active character");
            Row(table, "Player position");
            Row(table, "Heading");
            Row(table, "Player state");
            Row(table, "Health");
            Row(table, "Idols");
            Row(table, "Current level objects");
            DisplayLive();
        }
        else if (page == "Credits & sources")
        {
            LinkRow(table, "Gizmo86", "NickNes9", "https://github.com/NickNes9");
            LinkRow(table, "PC research", "DaveUltra", "https://github.com/DaveUltra/ptle");
            LinkRow(table, "Game tools", "Avasam", "https://github.com/Avasam/ptle-tools");
            LinkRow(table, "PC transition research", "Avasam and creepy koala", "https://github.com/DaveUltra/ptle");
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
            Row(table, "Change source");
            Set("Change source", "Use Game folder in the top bar.");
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

    void TogglePitfall()
    {
        if (install?.IsPlausible != true)
        {
            if (install is null) ChooseInstall();
            if (install is null) return;
            if (!install.IsPlausible)
            {
                MessageBox.Show(this, "The selected folder is available in Files → Assets. Launch Pitfall requires a Windows PC installation in that folder.",
                    "Windows game executable unavailable", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }
        if (install?.IsPlausible == true)
        {
            string path = PitfallExecutablePath;
            if (FindGameProcess(path) is not null)
            {
                ExitPitfall();
                return;
            }
        }
        LogPitfallEvent("Launch Pitfall requested.");
        _ = ApplyDisplayAsync(launch: true);
    }

    bool exitPitfallPending;

    async void ExitPitfall()
    {
        if (install?.IsPlausible != true) return;
        string path = PitfallExecutablePath;
        int? pid = processId is int current && IsExpectedProcess(current, path)
            ? current : FindGameProcess(path);
        if (pid is not int target) return;
        if (exitPitfallPending) return;
        exitPitfallPending = true;
        Process? game = null;
        try
        {
            game = Process.GetProcessById(target);
            if (game.HasExited || game.MainModule?.FileName is not { } exe ||
                !string.Equals(Path.GetFullPath(exe), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) return;
            // Ask the game's own window to close so its normal save/runtime cleanup
            // can run. Never kill the process as a fallback: that would bypass the
            // cleanup path and could discard progress. If Pitfall's close handler
            // raises R6025, that is a game-side shutdown defect and needs a runtime
            // trace; forcibly ending the process would only hide it.
            refreshStatus.Text = "Close requested for Pitfall…";
            bool closeAccepted = await Task.Run(game.CloseMainWindow);
            LogPitfallEvent($"Exit Pitfall · PID {target} · graceful close request {(closeAccepted ? "accepted" : "not accepted")} for verified game executable");
            if (!closeAccepted)
            {
                refreshStatus.Text = "Pitfall did not accept the close request. Save and close it in-game.";
                game.Dispose();
                game = null;
                return;
            }
            trackedPitfallProcess?.Dispose();
            trackedPitfallProcess = game;
            game = null;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            refreshStatus.Text = "Could not close Pitfall.";
            LogPitfallEvent($"Exit Pitfall error · PID {target} · {error.Message}");
        }
        finally { exitPitfallPending = false; game?.Dispose(); }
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
        using var picker = new FolderBrowserDialog { Description = "Choose a Pitfall game or prototype folder",
            SelectedPath = install?.Root ?? "", UseDescriptionForTitle = true };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var chosen = GameInstallLocation.FromRoot(picker.SelectedPath);
        if (string.Equals(chosen.Root, install?.Root, StringComparison.OrdinalIgnoreCase)) return;
        ResetLive(null);
        install = chosen;
        if (activeProfile is not null)
        {
            string launcher = chosen.IsPlausible
                ? Path.Combine(chosen.GameDirectory, GameInstallLocation.ExecutableName) : "";
            profileStore.SetLauncherPath(activeProfile.Id, launcher);
            activeProfile = profileStore.ActiveProfile;
        }
        foreach (string page in pageCache.Keys.ToArray()) InvalidatePage(page);
        var previousPage = activePage;
        activePage = null;
        previousPage?.Dispose();
        displayDraft = null;
        displayNotice = "";
        launchStatus.Visible = false;
        SelectWorkflow("Files");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Preference)!);
            File.WriteAllText(Preference, chosen.Root);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            UpdateInstall();
            MessageBox.Show(this, "Folder selected for this session. Gizmo could not save the preference.",
                "Game folder", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        UpdateInstall();
    }

    void UpdateInstall()
    {
        gameFolderTooltip.SetToolTip(gameFolderButton, install?.Root ?? "Choose the folder used for assets and launch.");
        Set("Game folder", install?.Root ?? "Choose a folder");
        Set("Status", install?.IsPlausible == true ? "Windows game and assets"
            : install is not null ? "Browse source files in Files → Assets" : "No game selected");
    }

    double previousCpuSeconds;
    long previousCpuTime;
    uint lastLoggedLevel;
    void ResetLive(int? pid)
    {
        if (processId is int previousPid && previousPid != pid)
            LogObservedPitfallExit(previousPid);
        if (processId != pid)
        {
            trackedPitfallProcess?.Dispose();
            trackedPitfallProcess = null;
            if (pid is int attachedPid)
            {
                try
                {
                    var observed = Process.GetProcessById(attachedPid);
                    string? executable = observed.MainModule?.FileName;
                    string? expected = install?.IsPlausible == true
                        ? PitfallExecutablePath : null;
                    if (executable is not null && expected is not null &&
                        string.Equals(Path.GetFullPath(executable), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase))
                        trackedPitfallProcess = observed;
                    else observed.Dispose();
                }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or
                    System.ComponentModel.Win32Exception or NotSupportedException or IOException or UnauthorizedAccessException) { }
            }
        }
        if (processId != pid)
            PcLevelRequirementGrantService.Clear();
        if (processId != pid)
            LogPitfallEvent(pid is int attached ? $"Connected to Pitfall (PID {attached})." : $"Disconnected from Pitfall (PID {processId}).");
        if (processId != pid)
            PcLaunchCheatService.CloseAutosplitterStateReader();
        if (processId is int ghostDetachPid && ghostDetachPid != pid && liveGhostConfigured)
            PublishLiveGhostControl(ghostDetachPid, false);
        ResetRun(pid);
        speedrun.UpdateSession(pid, null);
        processId = pid;
        if (pid is not null && liveGhostConfigured) PublishLiveGhostControl(pid);
        pitfallButton.Text = pid is null ? "Launch Pitfall" : "Exit Pitfall";
        gameFolderTooltip.SetToolTip(pitfallButton, pid is null
            ? "Launch the selected PC game installation."
            : "Save in-game first. Exit asks Pitfall to close normally; if it remains open, close it in-game.");
        pitfallButton.AccessibleDescription = pid is null
            ? "Launch Pitfall from the selected game folder."
            : "Save in-game first, then request a normal close from the verified Pitfall window.";
        SizeNavigation();
        pulse.Interval = pid is null ? 750 : 100;
        session.Reset();
        if (pid is not null) session.Start();
        previousCpuTime = 0;
        gpu.Reset();
        inventorySnapshot = null;
        inventoryOwnershipOverrides.Clear();
        inventoryOwnershipOverrideAt.Clear();
        inventoryOwnershipMismatchLogged.Clear();
        inventoryOwnershipOverridePid = pid;
        // Stink Bomb is deliberately disabled in the helper's default profile.
        // Its game-side ownership row can briefly reappear during HUD refreshes,
        // so seed the UI from the requested default rather than the transient row.
        if (pid is not null)
        {
            inventoryOwnershipOverrides["stink-bomb"] = false;
            inventoryOwnershipOverrideAt["stink-bomb"] = DateTimeOffset.UtcNow;
        }
        abilitiesSnapshot = null;
        telemetrySnapshot = null;
        lastLoggedLevel = 0;
        wasGameLoading = false;
        mapFrontEnd = false;
        mapWorldCrc = 0;
        amountsSnapshot = null;
        entityReport = null;
        usage = "—";
    }

    void LogObservedPitfallExit(int previousPid)
    {
        string? expectedPath = install?.IsPlausible == true
            ? PitfallExecutablePath : null;
        Process? game = null;
        bool ownsHandle = false;
        try
        {
            if (trackedPitfallProcess?.Id == previousPid) game = trackedPitfallProcess;
            else
            {
                game = Process.GetProcessById(previousPid);
                ownsHandle = true;
            }
            if (!game.HasExited || expectedPath is null) return;
            if (!ReferenceEquals(game, trackedPitfallProcess) &&
                (game.MainModule?.FileName is not { } executable ||
                 !string.Equals(Path.GetFullPath(executable), Path.GetFullPath(expectedPath), StringComparison.OrdinalIgnoreCase))) return;
            LogPitfallEvent($"Pitfall process exited · PID {previousPid} · Windows exit code 0x{unchecked((uint)game.ExitCode):X8}");
            if (activeProfile is not null)
            {
                string? captured = profileStore.CaptureAfterExit(activeProfile.Id, GameSavePathFor(expectedPath));
                if (captured is not null) LogPitfallEvent($"Profile save captured · {activeProfile.Name} · {captured}");
            }
        }
        catch (ArgumentException)
        {
            LogPitfallEvent($"Pitfall process exited · PID {previousPid} · Windows exit code unavailable after process handle closed");
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or
            NotSupportedException or IOException or UnauthorizedAccessException)
        {
            LogPitfallEvent($"Pitfall process exit details unavailable · PID {previousPid} · {error.Message}");
        }
        finally { if (ownsHandle) game?.Dispose(); }
    }

    async Task RefreshLive(bool all)
    {
        if (reading || preparingLaunch)
        {
            // Explicit full refreshes issued while a slower read is in flight must
            // not disappear. In particular, an inventory mutation can finish
            // while an older snapshot read is still unwinding.
            if (reading && all) refreshAllQueued = true;
            return;
        }
        reading = true;
        refreshAllQueued = false;
        if (all) refreshStatus.Text = "Reading…";
        try
        {
            if (install?.IsPlausible != true)
            {
                if (processId is not null) ResetLive(null);
                refreshStatus.Text = install is null ? "Choose game folder" : "Asset browsing mode";
                return;
            }
            string path = PitfallExecutablePath;
            int? pid = processId is int currentPid && IsExpectedProcess(currentPid, path)
                ? currentPid
                : FindGameProcess(path);
            if (processId != pid) ResetLive(pid);
            if (pid is not int target)
            {
                refreshStatus.Text = "Game closed";
                return;
            }
            long inventoryGenerationAtReadStart = Volatile.Read(ref inventoryMutationGeneration);
            var stateTask = PcLaunchCheatService.ReadRuntimeTelemetryAsync(target, path);
            var amountTask = all || (recording is null && route is ("Overview" or "Cheats")) ? PcLiveResourceAmountService.ReadAsync(target, path) : null;
            var inventoryTask = all || route == "Inventory"
                ? PcLiveResourceAmountService.ReadInventoryAsync(target, path) : null;
            var entitiesTask = all && route == "Developer tools" ? PcLaunchCheatService.ReadLevelEntitiesAsync(target, path) : null;
            await stateTask;
            if (amountTask is not null) await amountTask;
            if (inventoryTask is not null) await inventoryTask;
            if (entitiesTask is not null) await entitiesTask;
            if (IsDisposed || !IsExpectedProcess(target, path) ||
                !string.Equals(path, PitfallExecutablePath,
                    StringComparison.OrdinalIgnoreCase)) return;
            telemetrySnapshot = stateTask.Result.Telemetry;
            if (stateTask.Result.IsLoading == true && !wasGameLoading)
            {
                lastLoggedLevel = 0;
                ResetObservationBaseline();
                ResetAbilityObservationBaseline();
                PcLevelRequirementGrantService.ResetLevelEntry();
            }
            wasGameLoading = stateTask.Result.IsLoading == true;
            if (telemetrySnapshot?.CurrentLevelCrc is uint loadedLevel && loadedLevel == 0)
            {
                if (lastLoggedLevel != 0 || abilityObservationLevelCrc != 0)
                    ResetAbilityObservationBaseline();
                ResetObservationBaseline();
                lastLoggedLevel = 0;
                PcLevelRequirementGrantService.ResetLevelEntry();
            }
            if (telemetrySnapshot?.CurrentLevelCrc is uint enteredLevel && enteredLevel != 0 && enteredLevel != lastLoggedLevel)
            {
                ResetObservationBaseline();
                ResetAbilityObservationBaseline();
                lastLoggedLevel = enteredLevel;
                LogPitfallEvent($"Gameplay level observed · {PcLevelNames.Resolve(enteredLevel)} · {enteredLevel:X8}");
            }
            if (telemetrySnapshot?.CurrentLevelCrc is uint activeRequirementLevel && activeRequirementLevel != 0 &&
                PcLevelRequirementGrantService.IsEnabled)
                _ = PcLevelRequirementGrantService.ProcessLevelEntryAsync(target, path, ShimSource, activeRequirementLevel);
            mapFrontEnd = stateTask.Result.InFrontEnd;
            mapWorldCrc = stateTask.Result.MapWorldCrc;
            if (amountTask is not null) amountsSnapshot = amountTask.Result.Amounts;
            // Run observations belong to the Pitfall session, not the visible
            // page. An unavailable loading flag must not disable sampling when
            // telemetry still identifies a live gameplay level.
            if (stateTask.Result.IsLoading != true)
                ObserveRun(telemetrySnapshot);
            else
                ResetObservationBaseline();
            if (stateTask.Result.IsLoading != true && telemetrySnapshot is { CurrentLevelCrc: not 0 } currentTelemetry)
                StartEnemyDeathSample(target, path, currentTelemetry.CurrentLevelCrc);
            // SpeedrunClock advances from the global session pulse even when its
            // page is closed; only a confirmed game loading state pauses it.
            speedrun.UpdateSession(target, telemetrySnapshot?.CurrentLevelCrc, stateTask.Result.IsLoading);
            if (inventoryTask is not null && !changingCheats &&
                inventoryGenerationAtReadStart == Volatile.Read(ref inventoryMutationGeneration))
            {
                PcLiveInventoryResult currentInventory = inventoryTask.Result;
                if (currentInventory is { Success: true, OwnedItems: { } observedItems } &&
                    inventoryOwnershipOverridePid == target)
                {
                    foreach ((string itemId, bool requestedOwned) in inventoryOwnershipOverrides.ToArray())
                    {
                        if (!observedItems.TryGetValue(itemId, out bool observedOwned)) continue;
                        DateTimeOffset requestedAt = inventoryOwnershipOverrideAt.GetValueOrDefault(itemId);
                        if (itemId.Equals("stink-bomb", StringComparison.OrdinalIgnoreCase) && !requestedOwned)
                        {
                            if (!observedOwned)
                                inventoryOwnershipMismatchLogged.Remove(itemId);
                            else if (requestedAt != default &&
                                DateTimeOffset.UtcNow - requestedAt >= TimeSpan.FromSeconds(3) &&
                                inventoryOwnershipMismatchLogged.Add(itemId))
                                LogPitfallEvent("Stink Bomb remains disabled in Gizmo, but Pitfall still reports it owned; the helper is retrying the native remove routine.");
                            // Keep the user's explicit disabled choice for this process.
                            // The native helper reconciles a later game-side re-add; allowing
                            // a stale/full-table read to clear this override made the box
                            // appear permanently owned after a confirmed Remove.
                            continue;
                        }
                        bool settled = observedOwned == requestedOwned || requestedAt == default ||
                            DateTimeOffset.UtcNow - requestedAt >= TimeSpan.FromSeconds(3);
                        if (!settled) continue; // Ignore one stale full-table read just after the game-thread mutation.
                        inventoryOwnershipOverrides.Remove(itemId);
                        inventoryOwnershipOverrideAt.Remove(itemId);
                        inventoryOwnershipMismatchLogged.Remove(itemId);
                        if (observedOwned != requestedOwned)
                        {
                            string itemName = PcLiveResourceAmountService.InventoryItems
                                .FirstOrDefault(item => string.Equals(item.Id, itemId, StringComparison.OrdinalIgnoreCase))?.Name ?? itemId;
                            LogPitfallEvent($"Inventory ownership readback diverged after settling · {itemName} requested={(requestedOwned ? "owned" : "not owned")} freshRead={(observedOwned ? "owned" : "not owned")}");
                        }
                    }
                }
                inventorySnapshot = currentInventory;
                uint? inventoryLevel = telemetrySnapshot?.CurrentLevelCrc;
                if (route == "Inventory" && !inventoryOwnershipObservationInFlight && !changingCheats &&
                    currentInventory is { Success: true } && currentInventory.OwnedItems is { } ownedItems &&
                    stateTask.Result.IsLoading == false && inventoryLevel is uint currentInventoryLevel &&
                    currentInventoryLevel != 0 && telemetrySnapshot?.CurrentLevelCrc == currentInventoryLevel &&
                    !wasGameLoading)
                {
                    int? inventoryVisit = levelVisitByCrc.TryGetValue(currentInventoryLevel, out int knownInventoryVisit)
                        ? knownInventoryVisit : null;
                    ObserveInventoryOwnership(ownedItems, currentInventoryLevel,
                        inventoryVisit, inventoryOwnershipObservationGeneration);
                }
            }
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
                if (refreshAllQueued && !preparingLaunch)
                {
                    refreshAllQueued = false;
                    _ = RefreshLive(true);
                }
            }
        }
    }

    async Task RefreshAndObserveAbilitiesAsync()
    {
        bool refreshWasAlreadyRunning = reading;
        await RefreshLive(true);
        if (!refreshWasAlreadyRunning) QueueBackgroundAbilityObservation(force: true);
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

    void QueueBackgroundAbilityObservation(bool force = false)
    {
        if (reading || preparingLaunch || abilityObservationInFlight ||
            processId is not int pid || install is not { IsPlausible: true } location ||
            telemetrySnapshot?.CurrentLevelCrc is not uint activeLevel || activeLevel == 0 || wasGameLoading) return;

        long now = Stopwatch.GetTimestamp();
        if (!force && lastAbilityObservationReadTimestamp != 0 &&
            Stopwatch.GetElapsedTime(lastAbilityObservationReadTimestamp, now) < TimeSpan.FromMilliseconds(1500)) return;
        lastAbilityObservationReadTimestamp = now;
        abilityObservationInFlight = true;
        int? levelVisit = levelVisitByCrc.TryGetValue(activeLevel, out int knownVisit) ? knownVisit : null;
        // Poll independently so a slow/unavailable move read never delays the normal UI refresh.
        _ = SampleAbilityUnlocksAsync(pid, PitfallExecutablePath,
            location, activeLevel, levelVisit, abilityObservationGeneration);
    }

    async Task SampleAbilityUnlocksAsync(int pid, string path, GameInstallLocation location,
        uint levelCrc, int? levelVisit, long generation)
    {
        try
        {
            PcLiveMoveUnlockResult sample = await PcLiveResourceAmountService.ReadMoveUnlocksAsync(pid, path);
            PcRuntimeTelemetryResult state = await PcLaunchCheatService.ReadRuntimeTelemetryAsync(pid, path);
            int? currentVisit = levelVisitByCrc.TryGetValue(levelCrc, out int currentKnownVisit)
                ? currentKnownVisit : null;
            if (IsDisposed || processId != pid || !ReferenceEquals(install, location) ||
                generation != abilityObservationGeneration || wasGameLoading || state.IsLoading != false ||
                state.Telemetry?.CurrentLevelCrc != levelCrc ||
                telemetrySnapshot?.CurrentLevelCrc != levelCrc || currentVisit != levelVisit ||
                !IsExpectedProcess(pid, path)) return;
            abilitiesSnapshot = sample;
            ObserveAbilityUnlocks(sample, levelCrc, levelVisit, generation);
            if (route == "Player abilities") DisplayLive();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
            ArgumentException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        {
            // A failed read is not evidence of a state change; retain the last valid baseline.
        }
        finally
        {
            abilityObservationInFlight = false;
        }
    }

    void ResetAbilityObservationBaseline()
    {
        abilityObservationGeneration++;
        abilityObservationBaseline = null;
        abilityObservationPlayerAddress = null;
        abilityObservationLevelCrc = 0;
        abilityObservationLevelVisit = null;
        lastAbilityObservationReadTimestamp = 0;
    }

    void ObserveAbilityUnlocks(PcLiveMoveUnlockResult current, uint levelCrc, int? levelVisit, long generation)
    {
        if (generation != abilityObservationGeneration || current is not
            { Success: true, UnlockedMoves: not null, PlayerAddress: long playerAddress }) return;
        abilityUnlockAvailable = true;
        IReadOnlyDictionary<string, bool?>? previous = abilityObservationBaseline;
        IReadOnlyDictionary<string, bool?> currentMoves = current.UnlockedMoves;
        bool sameContext = abilityObservationPlayerAddress == playerAddress &&
            abilityObservationLevelCrc == levelCrc && abilityObservationLevelVisit == levelVisit;

        if (previous is not null && sameContext)
        {
            foreach (PcLiveMoveUnlock move in PcLiveResourceAmountService.MoveUnlocks)
            {
                if (!previous.TryGetValue(move.Id, out bool? wasUnlocked) || wasUnlocked != false ||
                    !currentMoves.TryGetValue(move.Id, out bool? isUnlocked) || isUnlocked != true)
                    continue;
                DateTimeOffset observedAt = DateTimeOffset.UtcNow;
                runLedger.TryRecord(new(
                    ObservationId: $"ability-unlocked:{runId:N}:{levelCrc:X8}:{move.Id}:{observedAt.UtcTicks}",
                    Kind: GameplayEventKind.AbilityUnlocked,
                    LevelArchiveId: PcLevelNames.Resolve(levelCrc),
                    LevelVisit: levelVisit,
                    ObservedAtUtc: observedAt,
                    GameFrame: null,
                    SubjectId: move.Id,
                    Details: "Ownership changed from locked to unlocked between two successful live reads; the unlock source is unknown."));
                abilityUnlockAvailable = true;
                LogPitfallEvent($"Ability unlock observed · {move.Name} · level {levelCrc:X8}");
            }
        }
        abilityObservationBaseline = new Dictionary<string, bool?>(currentMoves, StringComparer.Ordinal);
        abilityObservationPlayerAddress = playerAddress;
        abilityObservationLevelCrc = levelCrc;
        abilityObservationLevelVisit = levelVisit;
    }

    void QueueBackgroundInventoryOwnershipObservation(bool force = false)
    {
        if (reading || preparingLaunch || changingCheats || route == "Inventory" || inventoryOwnershipObservationInFlight ||
            processId is not int pid || install is not { IsPlausible: true } location ||
            telemetrySnapshot?.CurrentLevelCrc is not uint activeLevel || activeLevel == 0 || wasGameLoading) return;

        long now = Stopwatch.GetTimestamp();
        if (!force && lastInventoryOwnershipObservationReadTimestamp != 0 &&
            Stopwatch.GetElapsedTime(lastInventoryOwnershipObservationReadTimestamp, now) < TimeSpan.FromMilliseconds(1500)) return;
        lastInventoryOwnershipObservationReadTimestamp = now;
        inventoryOwnershipObservationInFlight = true;
        int? levelVisit = levelVisitByCrc.TryGetValue(activeLevel, out int knownVisit) ? knownVisit : null;
        _ = SampleInventoryOwnershipAsync(pid, PitfallExecutablePath,
            location, activeLevel, levelVisit, inventoryOwnershipObservationGeneration);
    }

    async Task SampleInventoryOwnershipAsync(int pid, string path, GameInstallLocation location,
        uint levelCrc, int? levelVisit, long generation)
    {
        try
        {
            PcLiveInventoryResult sample = await PcLiveResourceAmountService.ReadInventoryAsync(pid, path);
            PcRuntimeTelemetryResult state = await PcLaunchCheatService.ReadRuntimeTelemetryAsync(pid, path);
            int? currentVisit = levelVisitByCrc.TryGetValue(levelCrc, out int knownVisit) ? knownVisit : null;
            if (IsDisposed || !sample.Success || sample.OwnedItems is null || processId != pid ||
                !ReferenceEquals(install, location) || generation != inventoryOwnershipObservationGeneration ||
                changingCheats || wasGameLoading || state.IsLoading != false || state.Telemetry?.CurrentLevelCrc != levelCrc ||
                telemetrySnapshot?.CurrentLevelCrc != levelCrc || currentVisit != levelVisit || !IsExpectedProcess(pid, path)) return;

            ObserveInventoryOwnership(sample.OwnedItems, levelCrc, levelVisit, generation);
            if (route == "Statistics") DisplayStatistics();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
            ArgumentException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        {
            // A failed read cannot establish an item ownership transition.
        }
        finally
        {
            inventoryOwnershipObservationInFlight = false;
        }
    }

    void OpenGraphics(TableLayoutPanel table)
    {
        Row(table, "Pitfall");
        string[] names = ["Wireframe", "Trigger volumes", "Collision geometry", "Free camera", "Built-in UFO camera (experimental)", "First-person camera"];
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            int row = table.RowCount++;
            var option = new Panel { Dock = DockStyle.Fill, Height = Dips(38), MinimumSize = new(0, Dips(38)),
                BackColor = PanelColor, Margin = new(0, Dips(3), 0, Dips(3)) };
            var control = new CheckBox { Text = "", AutoSize = false, Width = Dips(36), Dock = DockStyle.Left,
                Enabled = false, ForeColor = Ink, BackColor = PanelColor, FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false, CheckAlign = ContentAlignment.MiddleCenter, Margin = new(0),
                AccessibleName = names[i] };
            control.CheckedChanged += (_, _) =>
            {
                if (showingDebugState || processId is not int pid) return;
                try
                {
                    if (PcLiveDebug.Request(pid, index, control.Checked))
                    {
                        LogPitfallEvent($"{names[index]} requested · PID {pid} · {(control.Checked ? "on" : "off")}");
                        Set("Pitfall", "Applying…");
                    }
                    else ShowGraphicsState();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    ShowGraphicsState();
                }
            };
            var label = new Label { Text = i == 2 ? "Collision geometry (not decoded yet)" : names[i],
                AutoSize = false, Dock = DockStyle.Fill, ForeColor = Ink, BackColor = PanelColor,
                TextAlign = ContentAlignment.MiddleLeft, Margin = new(0), Cursor = Cursors.Hand };
            label.Click += (_, _) => { if (control.Enabled) control.Checked = !control.Checked; };
            option.Controls.Add(label);
            option.Controls.Add(control);
            graphicsSwitches.Add(control);
            table.Controls.Add(option, 0, row);
            table.SetColumnSpan(option, 2);
        }
        int smoothingLabelRow = table.RowCount++;
        var smoothingLabel = new Label { Text = "Camera smoothing", AutoSize = true, ForeColor = Muted,
            Margin = new(0, Dips(10), 0, Dips(2)) };
        table.Controls.Add(smoothingLabel, 0, smoothingLabelRow);
        table.SetColumnSpan(smoothingLabel, 2);
        int smoothingRow = table.RowCount++;
        var smoothingControls = new FlowLayoutPanel { AutoSize = true, WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight, BackColor = Surface, Margin = new(0), Padding = new(0),
            MinimumSize = new(0, Dips(52)) };
        cameraSmoothingSlider = new TrackBar { Minimum = 0, Maximum = 100,
            Value = Math.Clamp(pendingCameraSmoothing ?? 25, 0, 100),
            TickFrequency = 10, SmallChange = 1, LargeChange = 5, Width = Dips(340), Height = Dips(48),
            AutoSize = false, Enabled = true, BackColor = Surface,
            AccessibleName = "Camera smoothing, zero is locked and one hundred is smoothest",
            Margin = new(0, 0, Dips(10), 0) };
        cameraSmoothingValue = new Label { Text = $"{cameraSmoothingSlider.Value}%", AutoSize = true, ForeColor = Ink,
            Margin = new(0, Dips(14), 0, 0), AccessibleName = "Camera smoothing percentage" };
        cameraSmoothingSlider.ValueChanged += (_, _) =>
        {
            int value = cameraSmoothingSlider.Value;
            cameraSmoothingValue.Text = $"{value.ToString(CultureInfo.InvariantCulture)}%";
            if (showingDebugState) return;
            pendingCameraSmoothing = value;
            if (processId is not int pid) return;
            try
            {
                if (PcLiveDebug.SetCameraSmoothing(pid, value))
                {
                    pendingCameraSmoothing = null;
                    LogPitfallEvent($"First-person camera smoothing set · PID {pid} · {value}%");
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
        };
        smoothingControls.Controls.Add(cameraSmoothingSlider);
        smoothingControls.Controls.Add(cameraSmoothingValue);
        table.Controls.Add(smoothingControls, 0, smoothingRow);
        table.SetColumnSpan(smoothingControls, 2);
        int smoothingHintRow = table.RowCount++;
        var smoothingHint = new Label { Text = "Smoothing affects vertical head movement only    ·    0 = locked    ·    100 = smoothest    ·    default 25",
            AutoSize = true, ForeColor = Muted, Margin = new(0, 0, 0, Dips(8)) };
        table.Controls.Add(smoothingHint, 0, smoothingHintRow);
        table.SetColumnSpan(smoothingHint, 2);
        Row(table, "UFO controls");
        Set("UFO controls", "For keyboard movement, use Free camera: I/J/K/L to move, O/U for height, Q/E to turn, R/F to tilt.");
        Row(table, "First-person view");
        Set("First-person view", "Mouse look is built in. Move the mouse to animate the active character's head and move the view with it; Pitfall's separate Look mode is not activated. The cursor is captured only while Pitfall is focused.");
        Row(table, "Debug menu");
        Set("Debug menu", "Unavailable: no working retail PC toggle route was found.");
    }

    void ShowGraphicsState()
    {
        showingDebugState = true;
        try
        {
            if (processId is int pid && PcLiveDebug.TryRead(pid, out var requested, out var applied,
                    out _, out int cameraSmoothing))
            {
                if (pendingCameraSmoothing is int pending && PcLiveDebug.SetCameraSmoothing(pid, pending))
                {
                    cameraSmoothing = pending;
                    pendingCameraSmoothing = null;
                }
                for (int i = 0; i < graphicsSwitches.Count; i++)
                {
                    graphicsSwitches[i].Enabled = i != 2;
                    graphicsSwitches[i].Checked = i != 2 && requested[i] == 1;
                }
                if (cameraSmoothingSlider is not null)
                {
                    cameraSmoothingSlider.Enabled = true;
                    cameraSmoothingSlider.Value = Math.Clamp(pendingCameraSmoothing ?? cameraSmoothing, cameraSmoothingSlider.Minimum,
                        cameraSmoothingSlider.Maximum);
                }
                if (cameraSmoothingValue is not null)
                    cameraSmoothingValue.Text = $"{(pendingCameraSmoothing ?? cameraSmoothing).ToString(CultureInfo.InvariantCulture)}%";
                Set("Pitfall", applied.Contains(-1) ? "One or more views are unavailable in this session."
                    : requested.Where((_, index) => index != 2).SequenceEqual(applied.Where((_, index) => index != 2))
                        ? "Live debug views ready · collision geometry is not decoded" : "Waiting for the game · collision geometry is not decoded");
                Set("Debug menu", "Unavailable: no working retail PC toggle route was found.");
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        finally { showingDebugState = false; }
        foreach (var control in graphicsSwitches) control.Enabled = false;
        if (cameraSmoothingSlider is not null) cameraSmoothingSlider.Enabled = true;
        Set("Pitfall", "Launch Pitfall with the current Gizmo helper for live controls.");
        Set("Debug menu", "Unavailable: no working retail PC toggle route was found.");
    }

    void DisplayLive()
    {
        if (route == "Map") { displayMap?.Invoke(); return; }
        if (route == "Graphics") { ShowGraphicsState(); return; }
        if (route == "Cheats") { displayCheats?.Invoke(); return; }
        if (route == "Statistics") { DisplayStatistics(); return; }
        if (route == "Ghost") { displayGhost?.Invoke(); return; }
        if (route == "Developer tools")
        {
            Set("Pitfall", processId is null ? "Not running" : "Connected");
            Set("Process ID", processId?.ToString(CultureInfo.InvariantCulture) ?? "—");
            Set("Loading", wasGameLoading ? "Yes" : processId is null ? "—" : "No");
            Set("Current level", telemetrySnapshot is { CurrentLevelCrc: not 0 } liveLevel
                ? PcLevelNames.Resolve(liveLevel.CurrentLevelCrc) : "Waiting for gameplay");
            Set("Level ID", telemetrySnapshot is { CurrentLevelCrc: not 0 } levelId
                ? $"0x{levelId.CurrentLevelCrc:X8}" : "—");
            Set("Active character", telemetrySnapshot?.ActiveCharacter ?? "—");
            Set("Player position", telemetrySnapshot is { } position
                ? $"X {position.HarryX:0.00} · Y {position.HarryY:0.00} · Z {position.HarryZ:0.00}" : "—");
            Set("Heading", telemetrySnapshot?.HeadingRadians is float heading
                ? $"{heading * (180d / Math.PI):0.0}°" : "—");
            Set("Player state", telemetrySnapshot?.PlayerStateName is { } state
                ? $"{state} ({telemetrySnapshot.PlayerStateIndex})" : "—");
            Set("Health", telemetrySnapshot?.Health is { } health
                ? $"{health.Current}/{health.Maximum}" : "—");
            Set("Idols", telemetrySnapshot?.IdolCount?.ToString(CultureInfo.InvariantCulture) ?? "—");
            Set("Current level objects", entityReport ?? "Use Refresh to list objects the game currently has loaded, including their IDs when available.");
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
            displayPogo?.Invoke();
            refreshMagicCrystal?.Invoke();
            displayInventoryOwnership?.Invoke();
            if (inventorySnapshot is { Success: false } failure) Set("Pitfall", failure.Message);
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
