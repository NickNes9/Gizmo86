using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Gizmo86.Core.Gameplay;
using Gizmo86.Core.GameProfiles;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Mods;
using Gizmo86.Desktop;
using Gizmo86.Desktop.ViewModels;
using Gizmo86.Next;

static class Program
{
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    [STAThread]
    static void Main()
    {
        // Give the desktop process a consistent taskbar identity before creating windows.
        SetCurrentProcessExplicitAppUserModelID("Gizmo86.Desktop");
        ApplicationConfiguration.Initialize();
        V3UiTheme.Initialize();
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
    const uint VkEnd = 0x23;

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

    static readonly Color Surface = V3UiTheme.Surface;
    static readonly Color PanelColor = V3UiTheme.Panel;
    static readonly Color Ink = V3UiTheme.Text;
    static readonly Color Muted = V3UiTheme.Muted;
    static readonly Color Accent = V3UiTheme.Accent;
    readonly Panel top = new() { Dock = DockStyle.Fill, BackColor = PanelColor, Margin = new(0), Padding = new(24, 0, 20, 0) };
    readonly FlowLayoutPanel topItems = new() { Dock = DockStyle.Left, FlowDirection = FlowDirection.LeftToRight,
        WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new(0), Padding = new(0) };
    readonly FlowLayoutPanel side = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Margin = new(0), Padding = new(0, 32, 0, 16) };
    readonly BufferedPanel main = new() { Dock = DockStyle.Fill, BackColor = Surface };
    readonly Dictionary<string, BufferedPanel> pageCache = new(StringComparer.Ordinal);
    readonly Dictionary<string, Dictionary<string, Label>> pageValueCache = new(StringComparer.Ordinal);
    readonly Dictionary<string, CheckBox[]> pageDebugSwitchCache = new(StringComparer.Ordinal);
    readonly Dictionary<string, Button> navigation = new(StringComparer.Ordinal);
    Action<bool>? updateProfileSessionAvailability;
    BufferedPanel pageHost = null!;
    BufferedPanel? activePage;
    readonly Dictionary<string, Label> values = new();
    readonly List<Button> workflows = new();
    static readonly Dictionary<string, string[]> Pages = new()
    {
        ["Game"] = ["Overview", "Map", "Inventory", "Speedrun", "Ghost", "Randomizer", "Cheats", "Statistics", "Mods"],
        ["Settings"] = [.. SettingsPageCatalog.Pages],
        ["Multiplayer"] = ["Host", "Join", "Session"],
        ["Files"] = ["Install", "Assets", "Memory captures", "Session log", "Level entities", "Atlases", "Credits & sources"],
        ["Editor"] = ["Mod Editor", "Save Editor", "Level Editor", "Particle Editor"]
    };
    static string NavigationLabel(string key) => key switch
    {
        "Save Editor" or "Level Editor" or "Particle Editor" or "Atlases" => key + " · WIP",
        _ => key
    };
    readonly TableLayoutPanel layout = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Margin = new(0) };
    readonly V3NavigationButton pitfallButton;
    readonly ToolTip launchToolTip = V3UiTheme.CreateToolTip();
    readonly TableLayoutPanel launchStatusPanel = new() { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1,
        Margin = new(0), Padding = new(0), BackColor = PanelColor };
    readonly Label versionStatus = new() { AutoSize = false, ForeColor = Muted, Dock = DockStyle.Fill,
        Padding = new(10, 1, 4, 1), TextAlign = ContentAlignment.MiddleLeft };
    readonly FlowLayoutPanel launchStatusActions = new() { AutoSize = true, Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new(0), Padding = new(0, 2, 8, 2) };
    TaskCompletionSource<bool>? inlineConfirmation;
    readonly ToolTip launchStatusToolTip = V3UiTheme.CreateToolTip();
    readonly Label refreshStatus = new() { AutoSize = false, ForeColor = Muted, Dock = DockStyle.Fill,
        Padding = new(10, 1, 0, 1), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    readonly Label confirmationStatus = new() { AutoSize = false, ForeColor = Ink, Dock = DockStyle.Fill, Visible = false,
        Padding = new(10, 1, 0, 1), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };
    readonly HarryLoadingIndicator loadingIndicator = new() { Dock = DockStyle.Fill, Margin = new(2), Visible = false };
    bool assetsBusy;
    Control? focusBeforeConfirmation;
    PcLiveInventoryResult? inventorySnapshot;
    InventorySessionAvailability inventorySessionAvailability = InventorySessionAvailability.Checking;
    string? inventorySessionVerifiedPath;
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
    V3Slider? cameraSmoothingSlider;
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
    GameInstallLocation? sharedInstall;
    readonly GizmoProfileStore profileStore = new(ProfileDataRoot);
    ProfileSettingsSession profileSettings = null!;
    GizmoProfileSummary? activeProfile;
    string PitfallExecutablePath => !string.IsNullOrWhiteSpace(activeProfile?.LauncherPath)
        ? activeProfile.LauncherPath
        : install?.IsPlausible == true ? Path.Combine(install.GameDirectory, GameInstallLocation.ExecutableName) : "";
    string SharedPitfallExecutablePath => sharedInstall?.IsPlausible == true
        ? Path.Combine(sharedInstall.GameDirectory, GameInstallLocation.ExecutableName) : "";
    InventorySessionAvailability CurrentInventorySessionAvailability =>
        InventorySessionPresentation.ForSelectedInstall(inventorySessionAvailability,
            inventorySessionVerifiedPath, PitfallExecutablePath);
    string route = "";
    int? processId;
    PitfallExitWatch? trackedPitfallProcess;
    string? lastVerifiedPitfallExit;
    bool reading;
    bool refreshAllQueued;
    long lastLiveUiDisplayTimestamp;
    long lastLiveDetailSampleTimestamp;
    int? lastLiveDetailSamplePid;
    string? lastLiveDetailSampleRoute;
    bool autosplitterLoadingReadInFlight;
    bool wasGameLoading;
    int? helperStatusProcessId;
    bool? lastHelperAttached;
    string? helperIdentityError;
    long helperCheckedAt;
    bool playerCharacterHotkeyRegistered;
    bool playerCharacterSwapKeyDown;
    IntPtr playerCharacterKeyboardHook;
    LowLevelKeyboardProc? playerCharacterKeyboardCallback;

    static string Preference => GizmoUserDataPaths.NextFile("game-install.txt");
    static string ProfileDataRoot => GizmoUserDataPaths.NextFile("profiles");
    static string WindowPreference => Path.Combine(Path.GetDirectoryName(Preference)!, "window-placement.json");
    sealed record WindowPlacement(int X, int Y, int Width, int Height, bool Maximized);
    bool wasMaximized;

    public Workspace()
    {
        profileSettings = new ProfileSettingsSession(profileStore);
        string? version = typeof(Workspace).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), inherit: false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;
        Text = version is null ? "Gizmo86" : $"Gizmo86 {version.Split('+', 2)[0]}";
        MinimumSize = new(740, 480);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = V3UiTheme.CreateFont(12.75f);
        BackColor = Surface;
        ForeColor = Ink;
        using (Stream iconStream = typeof(Workspace).Assembly.GetManifestResourceStream("Gizmo86.WindowIcon")
            ?? throw new InvalidOperationException("Gizmo86 window icon is missing."))
        using (var icon = new Icon(iconStream))
            Icon = (Icon)icon.Clone();
        ShowIcon = true;
        layout.ColumnStyles.Add(new(SizeType.Absolute, Dips(194)));
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, Dips(76)));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        // The status strip owns a fixed footer row; long messages ellipsize and
        // remain available through the tooltip instead of expanding over page content.
        layout.RowStyles.Add(new(SizeType.Absolute, Dips(43)));
        side.BackColor = PanelColor;
        top.Controls.Add(topItems);
        var brand = new PictureBox
        {
            Width = Dips(48), Height = Dips(48), SizeMode = PictureBoxSizeMode.Zoom,
            Margin = new(0, Dips(14), Dips(12), 0), AccessibleName = "Gizmo86",
            AccessibleDescription = "Gizmo86 application icon"
        };
        using (Stream? iconStream = typeof(Workspace).Assembly.GetManifestResourceStream("Gizmo86.BrandIcon"))
        {
            if (iconStream is not null)
            {
                using var iconImage = Image.FromStream(iconStream);
                brand.Image = new Bitmap(iconImage);
            }
        }
        topItems.Controls.Add(brand);
        topItems.Controls.Add(new Label
        {
            Width = Dips(126), Height = Dips(76), AutoEllipsis = true, Text = "Gizmo86", ForeColor = Ink,
            Font = V3UiTheme.CreateFont(16.5f), UseCompatibleTextRendering = true, TextAlign = ContentAlignment.MiddleLeft,
            Margin = new(0), AccessibleName = "Gizmo86 wordmark"
        });
        foreach (var workflow in Pages.Keys)
        {
            var button = NavigationButtonFor(NavigationLabel(workflow), () => SelectWorkflow(workflow), topTab: true);
            button.Tag = workflow;
            workflows.Add(button);
            topItems.Controls.Add(button);
        }
        foreach (string page in SettingsPageCatalog.NavigationOrder(Pages.Values))
        {
            var button = NavigationButtonFor(NavigationLabel(page), () => Open(page));
            button.Tag = page;
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.Visible = false;
            button.TabIndex = side.Controls.Count;
            navigation.Add(page, button);
            side.Controls.Add(button);
        }
        pitfallButton = NavigationButtonFor("Launch Pitfall", TogglePitfall, topTab: true);
        pitfallButton.EnableHoverAnimation("Gizmo86.Loading.HarryRun");
        pitfallButton.AccessibleRole = AccessibleRole.PushButton;
        pitfallButton.Dock = DockStyle.Right;
        pitfallButton.Margin = new(0, Dips(5), 0, Dips(5));
        pitfallButton.AccessibleDescription = "Launch Pitfall, or request a normal close from the verified Pitfall window. Save in-game first.";
        top.Controls.Add(pitfallButton);
        foreach (Label label in new[] { refreshStatus, confirmationStatus, versionStatus })
        {
            label.Font = V3UiTheme.CreateFont(10);
            label.UseCompatibleTextRendering = true;
        }
        refreshStatus.AccessibleName = "Application status and errors";
        refreshStatus.AccessibleDescription = "Current status or the latest error. Hover to read the full message.";
        confirmationStatus.AccessibleName = "Pending confirmation";
        refreshStatus.TextChanged += (_, _) =>
        {
            launchStatusToolTip.SetToolTip(refreshStatus, refreshStatus.Text);
            UpdateLoadingIndicator();
        };
        versionStatus.Text = version?.Split('+', 2)[0] ?? "Version unavailable";
        versionStatus.AccessibleName = "Gizmo version";
        launchStatusPanel.RowStyles.Add(new(SizeType.Percent, 100));
        launchStatusPanel.ColumnStyles.Add(new(SizeType.Absolute, Dips(88)));
        launchStatusPanel.ColumnStyles.Add(new(SizeType.Percent, 100));
        launchStatusPanel.ColumnStyles.Add(new(SizeType.AutoSize));
        launchStatusPanel.Controls.Add(versionStatus, 0, 0);
        var statusMessages = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            Margin = Padding.Empty, Padding = Padding.Empty, BackColor = PanelColor };
        statusMessages.ColumnStyles.Add(new(SizeType.Absolute, Dips(28)));
        statusMessages.ColumnStyles.Add(new(SizeType.Percent, 100));
        statusMessages.RowStyles.Add(new(SizeType.Percent, 100));
        var statusText = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = PanelColor };
        var statusDot = new Panel { Dock = DockStyle.Left, Width = Dips(20), AccessibleName = "Pitfall status" };
        statusDot.Paint += (_, e) =>
        {
            bool busy = IsLoadingMessage(refreshStatus.Text);
            bool connected = processId.HasValue;
            statusDot.AccessibleDescription = busy ? "Loading" : connected ? "Connected" : "Idle";
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var dot = new SolidBrush(busy ? Accent : connected ? V3UiTheme.Good : Muted);
            int size = Dips(8);
            e.Graphics.FillEllipse(dot, Dips(3), (statusDot.Height - size) / 2, size, size);
        };
        refreshStatus.TextChanged += (_, _) => statusDot.Invalidate();
        statusText.Controls.Add(refreshStatus);
        statusText.Controls.Add(confirmationStatus);
        statusText.Controls.Add(statusDot);
        statusMessages.Controls.Add(loadingIndicator, 0, 0);
        statusMessages.Controls.Add(statusText, 1, 0);
        launchStatusPanel.Controls.Add(statusMessages, 1, 0);
        launchStatusPanel.Controls.Add(launchStatusActions, 2, 0);
        layout.Controls.Add(top, 0, 0);
        layout.SetColumnSpan(top, 2);
        layout.Controls.Add(side, 0, 1);
        layout.Controls.Add(main, 1, 1);
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Margin = Padding.Empty, Padding = Padding.Empty, BackColor = PanelColor };
        footer.ColumnStyles.Add(new(SizeType.Percent, 100));
        footer.RowStyles.Add(new(SizeType.Absolute, Dips(1)));
        footer.RowStyles.Add(new(SizeType.Percent, 100));
        footer.Controls.Add(new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Surface,
            AccessibleName = "Footer divider" }, 0, 0);
        footer.Controls.Add(launchStatusPanel, 0, 1);
        layout.Controls.Add(footer, 0, 2);
        layout.SetColumnSpan(footer, 2);
        Controls.Add(layout);
        main.Resize += (_, _) => UpdatePagePadding();
        try
        {
            if (File.Exists(Preference))
                install = GameInstallLocation.FromRoot(File.ReadAllText(Preference).Trim());
            if ((install is null || !Directory.Exists(install.Root)) && !GizmoUserDataPaths.HasIsolatedOverride)
                install = new AspyrGameSettingsStore().ReadInstallLocation();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
        sharedInstall = install;
        string? initialExecutable = install?.IsPlausible == true
            ? Path.Combine(install.GameDirectory, GameInstallLocation.ExecutableName) : null;
        string? initialSave = initialExecutable is null ? null
            : Path.Combine(Path.GetDirectoryName(initialExecutable)!, "Save", "save.dat");
        activeProfile = profileStore.EnsureDefaultProfile(initialExecutable, initialSave);
        if (!string.IsNullOrWhiteSpace(activeProfile.LauncherPath))
            install = GameInstallLocation.FromRoot(Path.GetDirectoryName(activeProfile.LauncherPath)!);
        LoadActiveProfilePreferences();
        LoadProfileRouteTrace();
        RecoverPendingProfileSave();
        RecoverPendingProfileNativeSettings();
        if (install?.IsPlausible == true) RecoverArcMods(PitfallExecutablePath);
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
        FormClosing += (_, _) => CompleteInlineConfirmation(accepted: false);
        DpiChanged += (_, _) => BeginInvoke(SizeNavigation);
        pulse.Tick += async (_, _) =>
        {
            await RefreshLive(false);
            if (trackedPitfallProcess is { QueuedAt: not null } closing && closing.ProcessId == processId)
                return;
            QueueBackgroundAbilityObservation();
            QueueBackgroundInventoryOwnershipObservation();
            PublishLiveGhostControl();
        };
        pulse.Start();
        overviewFramePulse.Tick += SampleOverviewFrames;
        overviewFramePulse.Start();
        autosplitterLoadingPulse.Tick += async (_, _) =>
        {
            if (autosplitterLoadingReadInFlight || speedrun.PrecisionMode || !speedrun.HasEnabledTimers ||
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
                if (speedrun.PrecisionMode || processId != target || install is null ||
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
            ClosePortalVisual();
            StopOverview();
            overviewFramePulse.Dispose();
            overviewFrameReader.Dispose();
            SaveWindowPlacement();
            launchStatusToolTip.Dispose();
            pulse.Dispose();
            autosplitterLoadingPulse.Dispose();
            StopPrecisionSampler();
            PcLaunchCheatService.CloseAutosplitterStateReader();
            speedrunPulse.Dispose();
            if (processId is not null) SaveObservations();
            trackedPitfallProcess?.Dispose();
            trackedPitfallProcess = null;
            speedrun.Dispose();
            nativeSpeedrun.Dispose();
            gpu.Dispose();
            messageOverlay.Dispose();
            launchToolTip.Dispose();
            DisposeModsWatcher();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        V3UiTheme.ApplyWindowChrome(this);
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
        if (code >= 0 && (uint)System.Runtime.InteropServices.Marshal.PtrToStructure<LowLevelKeyboardData>(data).VirtualKey == VkEnd)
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
        int standardHeight = Dips(42);
        var font = V3UiTheme.CreateFont(10, clean: true);
        var padding = new Padding(Dips(14), 0, Dips(14), 0);
        int measuredWidth = TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue),
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + padding.Horizontal + Dips(16);
        int buttonWidth = Math.Max(width, Math.Max(standardHeight, measuredWidth));
        var button = new ContrastButton { Text = text, AutoEllipsis = false, UseMnemonic = false, Width = buttonWidth,
            Height = standardHeight,
            MinimumSize = new(buttonWidth, standardHeight),
            FlatStyle = FlatStyle.Flat, Padding = padding,
            Font = font,
            ForeColor = Ink, BackColor = PanelColor, TextAlign = ContentAlignment.MiddleCenter, UseVisualStyleBackColor = false };
        button.FlatAppearance.BorderColor = V3UiTheme.Border;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = V3UiTheme.Hover;
        if (action is not null) button.Click += (_, _) => action();
        return button;
    }

    V3NavigationButton NavigationButtonFor(string text, Action action, bool topTab = false)
    {
        var button = new V3NavigationButton
        {
            Text = text, AutoSize = false, UseMnemonic = false,
            Width = Dips(topTab ? 88 : 144), Height = Dips(topTab ? 52 : 42),
            MinimumSize = new(Dips(52), Dips(topTab ? 52 : 42)),
            Font = V3UiTheme.CreateFont(12.75f),
            ForeColor = Ink, BackColor = PanelColor,
            TextAlign = topTab ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleLeft,
            IsTopTab = topTab, Margin = new(0)
        };
        button.AccessibleRole = AccessibleRole.PageTab;
        button.Click += (_, _) => action();
        return button;
    }

    int Dips(int size) => (int)Math.Ceiling(size * DeviceDpi / 96d);

    void SizeNavigation()
    {
        if (IsDisposed) return;
        float navPointSize = ClientSize.Width <= Dips(850) ? 11.25f : 12.75f;
        using Font navFont = V3UiTheme.CreateFont(navPointSize);
        int rail = ClientSize.Width <= Dips(1050) ? Dips(155) : Dips(194);
        rail = Math.Max(rail, Pages.Values.SelectMany(items => items)
            .Max(text => TextRenderer.MeasureText(text, navFont).Width) + Dips(30));
        layout.ColumnStyles[0].Width = rail;
        foreach (Button button in side.Controls)
        {
            button.Width = rail - side.Padding.Horizontal;
            button.Height = Dips(42);
            button.Margin = new(0, 0, 0, Dips(6));
            if (button.Font.Size != navPointSize) button.Font = V3UiTheme.CreateFont(navPointSize);
        }
        foreach (var button in workflows)
        {
            if (button.Font.Size != navPointSize) button.Font = V3UiTheme.CreateFont(navPointSize);
            var label = TextRenderer.MeasureText(button.Text, button.Font);
            button.Width = Math.Max(Dips(88), label.Width + Dips(22));
            button.Height = Dips(76);
        }
        pitfallButton.Width = Math.Max(Dips(190),
            TextRenderer.MeasureText(pitfallButton.Text, pitfallButton.Font).Width + Dips(70));
        pitfallButton.Height = Dips(40);
        layout.RowStyles[0].Height = Dips(76);
        int headerItemsWidth = topItems.Controls.Cast<Control>().Sum(item => item.Width + item.Margin.Horizontal) + topItems.Padding.Horizontal;
        topItems.Width = headerItemsWidth;
        topItems.Margin = new Padding(top.Padding.Left, 0, Dips(8), 0);
        int headerWidth = headerItemsWidth + pitfallButton.Width + top.Padding.Horizontal + Dips(16);
        MinimumSize = new(Math.Max(Dips(740), headerWidth + Width - ClientSize.Width), Dips(480));
        UpdatePagePadding();
    }

    System.Windows.Forms.Padding ResponsivePagePadding()
    {
        int pad = Math.Clamp((int)Math.Round(ClientSize.Width * .025), Dips(24), Dips(76));
        return new System.Windows.Forms.Padding(pad);
    }

    static bool UsesFullPage(string page) => page is "Overview" or "Assets" or "Level Editor" or "Particle Editor" or "Mod Editor";

    void UpdatePagePadding()
    {
        if (IsDisposed || pageHost is null || pageHost.IsDisposed) return;
        System.Windows.Forms.Padding padding = ResponsivePagePadding();
        foreach (var entry in pageCache)
            entry.Value.Padding = UsesFullPage(entry.Key) ? Padding.Empty : padding;
        pageHost.Padding = UsesFullPage(route) ? Padding.Empty : padding;
    }

    void SelectWorkflow(string workflow)
    {
        foreach (var button in workflows)
        {
            bool selected = Equals(button.Tag, workflow);
            if (button is V3NavigationButton nav && nav.IsSelected != selected)
            {
                nav.IsSelected = selected;
                nav.Invalidate();
            }
        }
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
        // Keep the old route name usable for any existing caller while exposing
        // inventory and move unlocks together as one page.
        if (page == "Player abilities") page = "Inventory";
        route = page;
        foreach (Button button in side.Controls)
        {
            bool selected = Equals(button.Tag, page);
            if (button is V3NavigationButton nav && nav.IsSelected != selected)
            {
                nav.IsSelected = selected;
                nav.Invalidate();
            }
        }
        if (pageCache.TryGetValue(page, out var cachedPage))
        {
            pageHost = cachedPage;
            values.Clear();
            foreach (var pair in pageValueCache[page]) values.Add(pair.Key, pair.Value);
            graphicsSwitches.Clear();
            if (pageDebugSwitchCache.TryGetValue(page, out var cachedSwitches)) graphicsSwitches.AddRange(cachedSwitches);
            ShowPage(cachedPage);
            DisplayLive();
            if (page == "Install") UpdateInstall();
            // Map progress can change while its cached page is hidden (for example,
            // an idol pickup is observed from the session pulse). Refresh the map's
            // retained progress projection when the user returns to it so collected
            // pins and area totals do not wait for another level or save event.
            if (page == "Map") refreshMapProgressDisplay?.Invoke();
            // Statistics capture runs from the application-wide session pulse, but
            // the cached page's labels are otherwise only repainted by that pulse
            // while this page is visible. Refresh from the retained ledger on entry
            // so events captured while another page was open appear immediately.
            if (page == "Statistics") DisplayStatistics();
            if (page == "Overview")
            {
                DisplayLive();
                _ = RefreshLive(false);
            }
            if (page is "Cheats" or "Inventory") _ = RefreshLive(false);
            if (page == "Inventory") _ = RefreshAndObserveAbilitiesAsync();

            if (page == "Session log") _ = RefreshGameLogAsync();
            if (page == "Level entities") _ = RefreshLive(true);
            if (page == "Mods") RefreshModsCatalog();
            if (page == "Mod Editor") refreshModEditor?.Invoke();
            return;
        }

        pageHost = new BufferedPanel { Dock = DockStyle.Fill, AutoScroll = true,
            Padding = UsesFullPage(page) ? Padding.Empty : ResponsivePagePadding(), BackColor = Surface, Bounds = main.ClientRectangle };
        values.Clear();
        graphicsSwitches.Clear();
        if (page == "Overview")
        {
            pageHost.Padding = Padding.Empty;
            OpenOverview();
            CacheAndShowPage(page);
            DisplayLive();
            _ = RefreshLive(false);
            return;
        }
        if (page is "Assets" or "Mods" or "Mod Editor" or "Map" or "Level Editor" or "Particle Editor" or "Host" or "Join" or "Session")
        {
            if (page == "Map") OpenMap();
            else if (page == "Mods") OpenMods();
            else if (page == "Mod Editor") OpenModEditor();
            else if (page == "Level Editor") OpenLevelEditor();
            else if (page == "Particle Editor") OpenParticleEditor();
            else if (page is "Host" or "Join" or "Session") OpenMultiplayer(page);
            else OpenAssets();
            CacheAndShowPage(page);
            if (page == "Map") DisplayLive();
            return;
        }
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, RowCount = 0, Margin = new(0),
            BackColor = V3UiTheme.Surface };
        table.ColumnStyles.Add(new(SizeType.AutoSize));
        table.ColumnStyles.Add(new(SizeType.Percent, 100));
        void ResizeTableWidth()
        {
            if (page == "Speedrun") return;
            int width = Math.Max(400, pageHost.ClientSize.Width - pageHost.Padding.Horizontal -
                (pageHost.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));
            var pageSize = new Size(width, 0);
            table.MinimumSize = pageSize;
            table.MaximumSize = pageSize;
        }
        pageHost.SizeChanged += (_, _) => ResizeTableWidth();
        ResizeTableWidth();
        pageHost.Controls.Add(table);
        if (page == "Cheats")
        {
            OpenCheats(table);
            _ = RefreshLive(false);
        }
        else if (page == "Inventory")
        {
            var inventoryTable = CreateV3SectionContent();
            var moddedTable = CreateV3SectionContent();
            AddInventoryActions(inventoryTable, inventory: true, moddedSection: moddedTable);
            AddV3Section(table, "", inventoryTable);

            var abilityTable = CreateV3SectionContent();
            foreach (string label in PcLiveResourceAmountService.MoveUnlocks.Select(move => move.Name))
                Row(abilityTable, label);
            AddInventoryActions(abilityTable, inventory: false);
            AddV3Section(table, "Abilities", abilityTable);
            AddV3Section(table, "Modded items", moddedTable);
            var classics = CreateV3SectionContent();
            AddClassicGameControls(classics);
            AddV3Section(table, "Classic games", classics);
            DisplayLive();
            if (inventorySnapshot is null) _ = RefreshLive(true);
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
        else if (page == SettingsPageCatalog.Display)
        {
            OpenDisplaySettings(table);
        }
        else if (page == SettingsPageCatalog.GameAndProfiles)
        {
            OpenProfiles(table);
        }
        else if (page == "Save Editor")
        {
            var state = new Label { AutoSize = true, ForeColor = Accent,
                Font = V3UiTheme.CreateFont(11, FontStyle.Bold), Text = "WORK IN PROGRESS" };
            table.Controls.Add(state, 0, table.RowCount++);
            table.SetColumnSpan(state, 2);
            var note = new Label { AutoSize = true, ForeColor = Muted,
                Text = "Profile saves, imports and backups are in Settings → Game and profiles." };
            table.Controls.Add(note, 0, table.RowCount++);
            table.SetColumnSpan(note, 2);
        }
        else if (page == "Memory captures")
        {
            OpenMemoryWatch(table);
        }
        else if (page == "Session log")
        {
            OpenGameLog(table);
            _ = RefreshGameLogAsync();
        }
        else if (page == "Level entities")
        {
            Row(table, "Level entity list");
            _ = RefreshLive(true);
        }
        else if (page == SettingsPageCatalog.Advanced)
        {
            OpenAdvancedSettings(table);
            _ = RefreshLive(false);
        }
        else if (page == "Atlases")
        {
            OpenAtlases(table);
        }
        else if (page == "Credits & sources")
        {
            AddCredit("Special thanks to Richard Ham, the entire Pitfall team, and David Crane, creator of Pitfall.");
            AddCredit("Pitfall: The Lost Expedition · Edge of Reality, Activision and Aspyr");
            AddLinkedCredit("Pitfall research and tools · DaveUltra, Avasam, creepy koala, Blupee and Gizmod",
                ("DaveUltra", "https://github.com/DaveUltra/ptle"),
                ("Avasam", "https://github.com/Avasam/ptle-tools"),
                ("creepy koala", "https://github.com/DaveUltra/ptle"),
                ("Blupee", "https://github.com/blupeecounter/pitfall-tracker"),
                ("Gizmod", "https://github.com/DaveUltra/ptle/tree/master/Mods/PTLE_Mods"));
            AddLinkedCredit("Research reference · Wilster / ProdigyWill (PTLE Multiplayer)",
                ("Wilster / ProdigyWill", "https://github.com/ProdigyWill/ptle-multiplayer"));
            AddLinkedCredit("Asset tools · Helco and UltiNaruto",
                ("Helco", "https://github.com/Helco/Pitfall"),
                ("UltiNaruto", "https://github.com/UltiNaruto/PitfallARCTool"));
            AddLinkedCredit("GPU preview · OpenTK GLControl",
                ("OpenTK GLControl", "https://github.com/opentk/GLControl"));
            LinkRow(table, "Community", "Pitfall Discord", "https://discord.gg/uvXSkZsEtV");
            AddCredit("Created by NickNes9");

            void AddLinkedCredit(string text, params (string Name, string Url)[] sources)
            {
                var credit = new LinkLabel { Text = text, AutoSize = true, ForeColor = Ink,
                    LinkColor = Accent, ActiveLinkColor = Ink, VisitedLinkColor = Accent,
                    LinkBehavior = LinkBehavior.HoverUnderline, MaximumSize = new Size(Dips(660), 0),
                    Margin = new(0, Dips(6), 0, Dips(6)) };
                credit.Links.Clear();
                foreach (var (name, url) in sources)
                {
                    int start = text.IndexOf(name, StringComparison.Ordinal);
                    if (start >= 0) credit.Links.Add(start, name.Length, url);
                }
                credit.LinkClicked += (_, e) =>
                {
                    if (e.Link?.LinkData is not string url) return;
                    try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                    catch (System.ComponentModel.Win32Exception) { refreshStatus.Text = "Could not open the link."; }
                };
                table.Controls.Add(credit, 0, table.RowCount++);
                table.SetColumnSpan(credit, 2);
            }

            void AddCredit(string text)
            {
                var credit = new Label { Text = text, AutoSize = true, ForeColor = Ink,
                    MaximumSize = new Size(Dips(660), 0), Margin = new(0, Dips(6), 0, Dips(6)) };
                table.Controls.Add(credit, 0, table.RowCount++);
                table.SetColumnSpan(credit, 2);
            }
        }
        else if (page == "Install")
        {
            table.ColumnStyles.Clear();
            table.ColumnCount = 2;
            table.RowCount = 1;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            var installDetails = CreateV3SectionContent();
            Row(installDetails, "Game folder in use");
            Row(installDetails, "Default game folder");
            Row(installDetails, "Game executable");
            Row(installDetails, "Display helper");
            Row(installDetails, "Install status");
            var installActions = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = true,
                Margin = new Padding(0, Dips(8), 0, 0),
                Padding = Padding.Empty,
                BackColor = V3UiTheme.Surface
            };
            var chooseDefaultFolder = ButtonFor("Choose game folder…", ChooseInstall, Dips(190));
            chooseDefaultFolder.AccessibleDescription =
                "Choose the shared Pitfall folder used for launch and Files assets. A profile with its own game folder keeps using that folder.";
            installActions.Controls.Add(chooseDefaultFolder);
            installDetails.Controls.Add(installActions, 0, installDetails.RowCount++);
            installDetails.SetColumnSpan(installActions, 2);

            var installColumn = CreateV3SectionContent();
            AddV3Section(installColumn, "Pitfall install", installDetails);

            var launchDetails = CreateV3SectionContent();
            Row(launchDetails, "Active profile");
            Row(launchDetails, "Profile game folder");
            Row(launchDetails, "Launch settings");
            var launchNote = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(Dips(420), 0),
                ForeColor = Muted,
                Font = V3UiTheme.CreateFont(10, clean: true),
                Text = "Use Launch Pitfall in the top bar. Profile settings are applied only when the game starts.",
                Margin = new Padding(0, Dips(8), 0, 0)
            };
            launchDetails.Controls.Add(launchNote, 0, launchDetails.RowCount++);
            launchDetails.SetColumnSpan(launchNote, 2);
            var launchColumn = CreateV3SectionContent();
            AddV3Section(launchColumn, "Launch", launchDetails);

            table.Controls.Add(installColumn, 0, 0);
            table.Controls.Add(launchColumn, 1, 0);
            void ResizeInstallGrid()
            {
                if (table.IsDisposed) return;
                int contentWidth = pageHost.ClientSize.Width - pageHost.Padding.Horizontal -
                    (pageHost.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0);
                bool stack = contentWidth < Dips(790);
                table.SuspendLayout();
                table.SetColumn(launchColumn, stack ? 0 : 1);
                table.SetRow(launchColumn, stack ? 1 : 0);
                table.ColumnCount = stack ? 1 : 2;
                table.RowCount = stack ? 2 : 1;
                table.ColumnStyles.Clear();
                if (stack) table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                else
                {
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
                }
                table.RowStyles.Clear();
                table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                if (stack) table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                table.ResumeLayout(true);
            }
            pageHost.SizeChanged += (_, _) => ResizeInstallGrid();
            ResizeTableWidth();
            ResizeInstallGrid();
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
        NormalizePageCheckboxes(pageHost);
        V3UiTheme.ApplyPage(pageHost);
        pageCache[page] = pageHost;
        pageValueCache[page] = new Dictionary<string, Label>(values, StringComparer.Ordinal);
        pageDebugSwitchCache[page] = graphicsSwitches.ToArray();
        ShowPage(pageHost);
    }

    void NormalizePageCheckboxes(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (child is V3CheckBox modernCheckBox)
            {
                modernCheckBox.ForeColor = modernCheckBox.Enabled ? Ink : Muted;
                modernCheckBox.BackColor = modernCheckBox.Parent?.BackColor ?? PanelColor;
            }
            else if (child is CheckBox checkBox && checkBox.Appearance == Appearance.Normal)
            {
                checkBox.FlatStyle = FlatStyle.Flat;
                checkBox.UseVisualStyleBackColor = false;
                checkBox.CheckAlign = ContentAlignment.MiddleLeft;
                checkBox.TextAlign = ContentAlignment.MiddleLeft;
                checkBox.Padding = new Padding(Dips(2), 0, Dips(3), 0);
                checkBox.FlatAppearance.MouseOverBackColor = V3UiTheme.Hover;
                checkBox.ForeColor = checkBox.Enabled ? Ink : Muted;
                if (checkBox.BackColor == SystemColors.Control)
                    checkBox.BackColor = checkBox.Parent?.BackColor ?? PanelColor;
            }
            if (child.HasChildren) NormalizePageCheckboxes(child);
        }
    }

    void ShowPage(BufferedPanel next)
    {
        main.SuspendLayout();
        try
        {
            var previous = activePage;
            if (ReferenceEquals(previous, next)) return;
            next.Visible = false;
            if (!main.Controls.Contains(next)) main.Controls.Add(next);
            next.BringToFront();
            activePage = next;
            if (previous is not null) previous.Visible = false;
            next.Visible = true;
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

    static PitfallProcessLookup InspectGameProcess(string path)
    {
        string processName = Path.GetFileNameWithoutExtension(path);
        Process[] processes;
        try { processes = Process.GetProcessesByName(processName); }
        catch (Exception error) when (IsProcessInspectionError(error))
        {
            return PitfallProcessLookup.Classify(path, [], error.Message);
        }

        var candidates = new List<PitfallProcessCandidate>(processes.Length);
        foreach (Process process in processes)
        {
            using (process)
            {
                int pid;
                try { pid = process.Id; }
                catch (Exception error) when (IsProcessInspectionError(error))
                {
                    candidates.Add(new(0, processName, null, null, false, error.Message));
                    continue;
                }

                bool exited;
                try { exited = process.HasExited; }
                catch (Exception error) when (IsProcessInspectionError(error))
                {
                    candidates.Add(new(pid, processName, null, null, false, error.Message));
                    continue;
                }
                if (exited) continue;

                string? title = null;
                try { title = process.MainWindowTitle; }
                catch (Exception error) when (IsProcessInspectionError(error)) { }

                try
                {
                    string? executable = process.MainModule?.FileName;
                    candidates.Add(new(pid, processName, executable, title, false,
                        executable is null ? "Windows did not return the executable path" : null));
                }
                catch (Exception error) when (IsProcessInspectionError(error))
                {
                    candidates.Add(new(pid, processName, null, title, false, error.Message));
                }
            }
        }
        return PitfallProcessLookup.Classify(path, candidates);
    }

    static bool IsProcessInspectionError(Exception error) => error is
        System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException or
        NotSupportedException or IOException or ArgumentException or System.Security.SecurityException;

    void TogglePitfall()
    {
        if (install?.IsPlausible != true)
        {
            if (install is null) ChooseInstall();
            if (install is null) return;
            if (!install.IsPlausible)
            {
                refreshStatus.Text = "This folder is available in Files → Assets. Launch Pitfall needs a Windows PC installation.";
                return;
            }
        }
        string path = PitfallExecutablePath;
        PitfallProcessLookup lookup = FindLivePitfall(path);
        if (lookup.State == PitfallProcessLookupState.Unknown)
        {
            UpdatePitfallUnavailableUi(lookup.Message);
            return;
        }
        if (lookup.State == PitfallProcessLookupState.Running && lookup.ProcessId is int target)
        {
            if (processId != target) ResetLive(target);
            ExitPitfall(target, path);
            return;
        }
        lastVerifiedPitfallExit = null;
        LogPitfallEvent("Launch Pitfall requested.");
        _ = LaunchPitfallAsync();
    }

    PitfallProcessLookup FindLivePitfall(string path)
    {
        if (trackedPitfallProcess is { } watch && watch.Matches(path))
        {
            PitfallProcessObservation observation = watch.Observe();
            if (observation.State == PitfallProcessState.Running)
                return new(PitfallProcessLookupState.Running, watch.ProcessId,
                    "The selected Pitfall executable is running.");
            if (observation.State == PitfallProcessState.Unknown)
                return PitfallProcessLookup.Classify(path, [],
                    $"the retained process handle for PID {watch.ProcessId} could not confirm exit");
        }
        if (processId is int current && IsExpectedProcess(current, path))
            return new(PitfallProcessLookupState.Running, current,
                "The selected Pitfall executable is running.");
        return InspectGameProcess(path);
    }

    void UpdatePitfallUnavailableUi(string message)
    {
        pitfallButton.Text = "Pitfall status unavailable";
        pitfallButton.Enabled = false;
        launchToolTip.SetToolTip(pitfallButton, message);
        pitfallButton.AccessibleDescription = message;
        refreshStatus.Text = message;
        amountsSnapshot = null;
        inventorySnapshot = null;
        inventorySessionAvailability = InventorySessionAvailability.Unknown;
        inventorySessionVerifiedPath = null;
        abilitiesSnapshot = null;
        telemetrySnapshot = null;
        entityReport = null;
        usage = "—";
        SizeNavigation();
        if (route is "Overview" or "Inventory" or "Level entities" or SettingsPageCatalog.Advanced) DisplayLive();
    }

    string? pitfallExitNotice;
    long pitfallExitNoticeAt;

    void ShowPitfallExitNotice(string message)
    {
        pitfallExitNotice = message;
        pitfallExitNoticeAt = Stopwatch.GetTimestamp();
        refreshStatus.Text = message;
    }

    void ExitPitfall(int target, string path)
    {
        try
        {
            if (trackedPitfallProcess is null)
                trackedPitfallProcess = PitfallExitWatch.TryOpen(target, path);
            if (trackedPitfallProcess is not { } watch || watch.ProcessId != target || !watch.Matches(path))
            {
                ShowPitfallExitNotice("Could not verify Pitfall. Save and close it in-game.");
                return;
            }
            pitfallExitNotice = null;
            PitfallExitReply reply = watch.RequestClose(Stopwatch.GetTimestamp(), () =>
            {
                using Process process = Process.GetProcessById(target);
                return process.MainWindowHandle;
            });
            switch (reply.Action)
            {
                case PitfallExitAction.Posted:
                    LogPitfallEvent($"Exit Pitfall · PID {target} · WM_CLOSE queued once for verified game window");
                    break;
                case PitfallExitAction.NoWindow:
                    ShowPitfallExitNotice("No verified game window. Save and close Pitfall in-game.");
                    LogPitfallEvent($"Exit Pitfall · PID {target} · no owned main window received a request");
                    break;
                case PitfallExitAction.WindowNotResponding:
                    ShowPitfallExitNotice("Windows reports that Pitfall is not responding. No close request was sent.");
                    LogPitfallEvent($"Exit Pitfall: PID {target} window is not responding; no request sent.");
                    break;
                case PitfallExitAction.ProcessUnavailable:
                    ShowPitfallExitNotice("Could not verify that Pitfall is still running. No close request sent.");
                    break;
                case PitfallExitAction.PostFailed:
                    ShowPitfallExitNotice("Could not request close. Save and close Pitfall in-game.");
                    LogPitfallEvent($"Exit Pitfall · PID {target} · WM_CLOSE was not queued (Win32 error {reply.Error})");
                    break;
            }
            UpdatePitfallCloseUi(target);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or
            System.ComponentModel.Win32Exception or UnauthorizedAccessException or IOException)
        {
            ShowPitfallExitNotice("Could not request close. Save and close Pitfall in-game.");
            LogPitfallEvent($"Exit Pitfall · PID {target} · {error.Message}");
        }
    }

    bool UpdatePitfallCloseUi(int? pid)
    {
        long now = Stopwatch.GetTimestamp();
        PitfallCloseProgress progress = trackedPitfallProcess is { } watch && watch.ProcessId == pid
            ? watch.GetProgress(now) : PitfallCloseProgress.Idle;
        launchToolTip.SetToolTip(pitfallButton, pid is null
            ? "Launch the selected PC game installation."
            : "Save in-game first. Exit asks Pitfall to close normally; if it remains open, close it in-game.");
        pitfallButton.AccessibleDescription = pid is null
            ? "Launch Pitfall from the selected game folder."
            : "Save in-game first, then request a normal close from the verified Pitfall window.";
        string label = progress switch
        {
            PitfallCloseProgress.Confirm => "Confirm exit",
            PitfallCloseProgress.Queued or PitfallCloseProgress.StillRunning => "Closing Pitfall…",
            _ => pid is null ? "Launch Pitfall" : "Exit Pitfall"
        };
        if (pitfallButton.Text != label)
        {
            pitfallButton.Text = label;
            SizeNavigation();
        }
        pitfallButton.Enabled = !preparingLaunch && progress is not (PitfallCloseProgress.Queued or PitfallCloseProgress.StillRunning);
        string? message = progress switch
        {
            PitfallCloseProgress.Confirm => "Save in Pitfall first. Click Confirm exit when ready, or press Esc to cancel.",
            PitfallCloseProgress.Queued => "Pitfall is still running. Waiting for it to close.",
            PitfallCloseProgress.StillRunning => "Pitfall is still open. Finish any quit prompt in-game. Gizmo won’t force it to close.",
            _ => pitfallExitNoticeAt != 0 && Stopwatch.GetElapsedTime(pitfallExitNoticeAt, now) < TimeSpan.FromSeconds(8)
                ? pitfallExitNotice : null
        };
        if (message is null) return false;
        refreshStatus.Text = message;
        return true;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && trackedPitfallProcess?.CancelConfirmation(Stopwatch.GetTimestamp()) == true)
        {
            ShowPitfallExitNotice("Pitfall exit cancelled. The game was left running.");
            UpdatePitfallCloseUi(processId);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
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

    Task<bool> ConfirmInlineAsync(string message, string confirmLabel, string cancelLabel = "Cancel")
    {
        ClearInlineConfirmation();
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        inlineConfirmation = completion;
        focusBeforeConfirmation = FindFocusedControl(this);
        confirmationStatus.Text = message;
        confirmationStatus.Visible = true;
        refreshStatus.Visible = false;
        // Action buttons use the shared 40-DIP control height. Keep the row
        // fixed at that height while a confirmation is visible; never wrap it
        // into a panel that can overlap or push over the page.
        layout.RowStyles[2].Height = Dips(41);
        launchStatusToolTip.SetToolTip(confirmationStatus, message);
        launchStatusPanel.Visible = true;
        Button cancel = ButtonFor(cancelLabel, () => CompleteInlineConfirmation(false), Dips(88));
        launchStatusActions.Controls.AddRange([
            ButtonFor(confirmLabel, () => CompleteInlineConfirmation(true), Dips(150)),
            cancel
        ]);
        cancel.AccessibleDescription = message;
        cancel.Focus();
        return completion.Task;
    }

    static Control? FindFocusedControl(Control parent)
    {
        while (!parent.Focused)
        {
            Control? child = parent.Controls.Cast<Control>().FirstOrDefault(control => control.ContainsFocus);
            if (child is null) return null;
            parent = child;
        }
        return parent;
    }

    void DismissInlineStatus()
    {
        if (IsDisposed || Disposing || refreshStatus.IsDisposed || inlineConfirmation is not null) return;
        refreshStatus.Text = "Ready.";
        launchStatusToolTip.SetToolTip(refreshStatus, "");
        launchStatusPanel.Visible = true;
        layout.RowStyles[2].Height = Dips(43);
    }

    void ClearInlineConfirmation()
    {
        TaskCompletionSource<bool>? previous = inlineConfirmation;
        inlineConfirmation = null;
        ResetConfirmationFooter();
        previous?.TrySetResult(false);
    }

    void CompleteInlineConfirmation(bool accepted)
    {
        TaskCompletionSource<bool>? completion = inlineConfirmation;
        if (completion is null) return;
        inlineConfirmation = null;
        ResetConfirmationFooter();
        refreshStatus.Text = accepted ? "Confirmed. Continuing…" : "Cancelled. No changes made.";
        launchStatusToolTip.SetToolTip(refreshStatus, refreshStatus.Text);
        launchStatusPanel.Visible = true;
        completion.TrySetResult(accepted);
    }

    void ResetConfirmationFooter()
    {
        bool restoreFocus = launchStatusActions.ContainsFocus;
        foreach (Control action in launchStatusActions.Controls.Cast<Control>().ToArray())
            action.Dispose();
        confirmationStatus.Visible = false;
        refreshStatus.Visible = true;
        layout.RowStyles[2].Height = Dips(43);
        if (restoreFocus && focusBeforeConfirmation is { CanFocus: true } previous) previous.Focus();
        focusBeforeConfirmation = null;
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
        var label = new Label { Text = key, ForeColor = V3UiTheme.Muted, AutoSize = true,
            Font = V3UiTheme.CreateFont(9.5f, clean: true), BackColor = table.BackColor,
            Padding = new Padding(Dips(10), Dips(4), 0, Dips(4)), Margin = new Padding(0, 0, Dips(2), Dips(2)) };
        var value = new Label { Text = "—", ForeColor = Ink, AutoSize = true, Dock = DockStyle.Fill,
            Font = V3UiTheme.CreateFont(10, clean: true), BackColor = table.BackColor,
            Padding = new Padding(Dips(10), Dips(4), Dips(10), Dips(4)), Margin = new Padding(0, 0, 0, Dips(2)),
            AccessibleName = $"{key} value" };
        if (key == "Continues")
        {
            value.AccessibleDescription = "Not read by Gizmo means the continue count has no verified live reader; it does not mean zero.";
            launchStatusToolTip.SetToolTip(value, value.AccessibleDescription);
        }
        table.Controls.Add(label, 0, row);
        table.Controls.Add(value, 1, row);
        values[key] = value;
    }

    void Set(string key, string text)
    {
        if (values.TryGetValue(key, out var label) && label.Text != text) label.Text = text;
        else if (key is "Pitfall" or "Edit status" or "Message status" or "Status" or "Launch settings")
            refreshStatus.Text = text;
    }

    static bool IsLoadingMessage(string? text)
    {
        string message = text?.TrimStart() ?? "";
        return message.StartsWith("Loading", StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("Reading", StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("Exporting", StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("Preparing export", StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("Finding loose Bink", StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("Checking clip and skin palettes", StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("Launching", StringComparison.OrdinalIgnoreCase) ||
            message.StartsWith("Applying display", StringComparison.OrdinalIgnoreCase);
    }

    void SetAssetLoading(bool isLoading)
    {
        assetsBusy = isLoading;
        UpdateLoadingIndicator();
    }

    void UpdateLoadingIndicator()
    {
        if (loadingIndicator.IsDisposed) return;
        loadingIndicator.Visible = assetsBusy || IsLoadingMessage(refreshStatus.Text);
    }

    void ChooseInstall()
    {
        if (IsPitfallRunningForAnyProfile())
        {
            refreshStatus.Text = "Close Pitfall before changing the default game folder.";
            return;
        }
        using var picker = new FolderBrowserDialog { Description = "Choose the default Pitfall game or source folder. Profiles with a custom folder keep using it.",
            SelectedPath = sharedInstall?.Root ?? install?.Root ?? "", UseDescriptionForTitle = true };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var chosen = GameInstallLocation.FromRoot(picker.SelectedPath);
        if (string.Equals(chosen.Root, sharedInstall?.Root, StringComparison.OrdinalIgnoreCase)) return;
        ResetLive(null);
        lastVerifiedPitfallExit = null;
        sharedInstall = chosen;
        // The Files picker changes the shared default only. A profile's explicit
        // custom executable is independent and must not be silently replaced.
        if (string.IsNullOrWhiteSpace(activeProfile?.LauncherPath)) install = chosen;
        foreach (string page in pageCache.Keys.ToArray()) InvalidatePage(page);
        var previousPage = activePage;
        activePage = null;
        previousPage?.Dispose();
        displayDraft = null;
        ClearInlineConfirmation();
        SelectWorkflow("Files");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Preference)!);
            File.WriteAllText(Preference, chosen.Root);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            UpdateInstall();
            refreshStatus.Text = "Default folder selected for this session. Gizmo could not save the preference.";
            return;
        }
        UpdateInstall();
        refreshStatus.Text = string.IsNullOrWhiteSpace(activeProfile?.LauncherPath)
            ? "Default game folder updated."
            : "Default game folder updated; the active profile keeps its custom install.";
    }

    void UpdateInstall()
    {
        if (inventorySessionAvailability == InventorySessionAvailability.Verified &&
            !string.Equals(inventorySessionVerifiedPath, PitfallExecutablePath, StringComparison.OrdinalIgnoreCase))
            inventorySessionAvailability = InventorySessionAvailability.Checking;
        string? profileInstallRoot = !string.IsNullOrWhiteSpace(activeProfile?.LauncherPath)
            ? Path.GetDirectoryName(activeProfile.LauncherPath)
            : install?.Root;
        Set("Game folder in use", profileInstallRoot ?? "Choose a folder");
        Set("Default game folder", sharedInstall?.Root ?? "Choose a folder");
        Set("Game executable", File.Exists(PitfallExecutablePath)
            ? Path.GetFileName(PitfallExecutablePath)
            : "Not found in selected folder");
        DisplayShimStatus helper = DisplayShim.Inspect(Path.GetDirectoryName(PitfallExecutablePath) ?? "");
        Set("Display helper", helper.State switch
        {
            DisplayShimState.Installed => "Helper and settings present",
            DisplayShimState.NotInstalled => "Not installed",
            DisplayShimState.Quarantined => "Helper missing; settings remain",
            DisplayShimState.Incomplete => "Helper present; settings missing",
            _ => "Game executable not found"
        });
        Set("Active profile", activeProfile?.Name ?? "Default profile");
        bool customProfileInstall = !string.IsNullOrWhiteSpace(activeProfile?.LauncherPath);
        Set("Profile game folder", customProfileInstall ? "Profile-specific install" : "Shared default install");
        Set("Launch settings", "Applied when Pitfall starts");
        string status = customProfileInstall
            ? File.Exists(PitfallExecutablePath) && install?.IsPlausible == true
                ? "Profile-specific game and assets"
                : "Profile-specific game path unavailable"
            : install?.IsPlausible == true ? "Windows game and assets"
                : install is not null ? "Browse source files in Files → Assets" : "No game selected";
        Set("Install status", status);
        if (route == "Inventory") DisplayLive();
    }

    double previousCpuSeconds;
    long previousCpuTime;
    uint lastLoggedLevel;
    void ResetLive(int? pid)
    {
        if (processId is int previousPid && previousPid != pid)
            LogObservedPitfallExit(previousPid);
        if (processId != pid && trackedPitfallProcess?.ProcessId != pid)
        {
            trackedPitfallProcess?.Dispose();
            trackedPitfallProcess = null;
        }
        if (processId != pid && pid is int attachedPid)
        {
            lastVerifiedPitfallExit = null;
            try
            {
                if (trackedPitfallProcess is null && install?.IsPlausible == true)
                    trackedPitfallProcess = PitfallExitWatch.TryOpen(attachedPid, PitfallExecutablePath);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or
                System.ComponentModel.Win32Exception or NotSupportedException or IOException or UnauthorizedAccessException) { }
        }
        if (processId != pid)
            PcLevelRequirementGrantService.Clear();
        if (processId != pid)
            LogPitfallEvent(pid is int attached ? $"Connected to Pitfall (PID {attached})." : $"Disconnected from Pitfall (PID {processId}).");
        if (processId != pid)
        {
            StopPrecisionSampler();
            PcLaunchCheatService.CloseAutosplitterStateReader();
            int chosenFps = 0;
            if (pid is not null && install is not null)
            {
                try { chosenFps = DisplayShim.ReadFrameLimitFps(install.GameDirectory); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    LogPitfallEvent($"Could not read the FPS limit for frame timing: {error.Message}");
                }
            }
            speedrun.NominalFrameRate = chosenFps > 0 ? chosenFps : 60;
        }
        if (processId is int ghostDetachPid && ghostDetachPid != pid && liveGhostConfigured)
            PublishLiveGhostControl(ghostDetachPid, false);
        ResetRun(pid);
        speedrun.UpdateSession(pid, null);
        processId = pid;
        ResetPortalSession(pid);
        helperCheckedAt = 0;
        helperIdentityError = null;
        helperStatusProcessId = null;
        inventorySessionAvailability = pid is null
            ? InventorySessionAvailability.Offline : InventorySessionAvailability.Checking;
        inventorySessionVerifiedPath = null;
        if (pid is not null && liveGhostConfigured) PublishLiveGhostControl(pid);
        launchToolTip.SetToolTip(pitfallButton, pid is null
            ? "Launch the selected PC game installation."
            : "Save in-game first. Exit asks Pitfall to close normally; if it remains open, close it in-game.");
        pitfallButton.AccessibleDescription = pid is null
            ? "Launch Pitfall from the selected game folder."
            : "Save in-game first, then request a normal close from the verified Pitfall window.";
        UpdatePitfallCloseUi(pid);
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
        // Profile actions are gated by the same live-process state. Refresh them
        // as soon as attachment changes, rather than waiting for the next page pulse.
        updateProfileSessionAvailability?.Invoke(IsPitfallRunningForAnyProfile());
    }

    void LogObservedPitfallExit(int previousPid)
    {
        if (trackedPitfallProcess is not { } watch || watch.ProcessId != previousPid)
        {
            LogPitfallEvent($"Pitfall exit not verified · PID {previousPid} · no retained process handle");
            return;
        }
        PitfallProcessObservation observed = watch.Observe();
        if (observed.State != PitfallProcessState.Exited) return;
        RecoverArcMods(watch.ExecutablePath);
        string exitSummary = observed.ExitCode is uint code ? $"Windows exit code 0x{code:X8}" : "Windows exit code unavailable";
        lastVerifiedPitfallExit = observed.ExitCode == 0 ? "Pitfall closed." : $"Pitfall exited ({exitSummary}).";
        LogPitfallEvent($"Pitfall process exited · PID {previousPid} · {exitSummary}");
        if (watch.QueuedAt is long queued)
            LogPitfallEvent($"Pitfall close response · PID {previousPid} · verified process exit after {Stopwatch.GetElapsedTime(queued).TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture)} ms");
        try
        {
            var settingsRestore = ProfileNativeSettingsTransaction.CompleteAfterConfirmedExit(
                new AspyrGameSettingsWriter(),
                Path.Combine(profileStore.RootDirectory, "native-settings-launch.json"),
                watch.ExecutablePath, previousPid);
            if (!settingsRestore.Success)
                LogPitfallEvent($"Profile native settings restore pending · {settingsRestore.Message}");
            else if (settingsRestore.TransactionId is not null)
                LogPitfallEvent($"Profile native settings restored · {settingsRestore.Message}");
            CapturePendingProfileSaveForExitedGame(watch.ExecutablePath);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or
            NotSupportedException or IOException or UnauthorizedAccessException)
        {
            LogPitfallEvent($"Pitfall exit cleanup pending · PID {previousPid} · {error.Message}");
        }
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
                inventorySessionAvailability = InventorySessionAvailability.Unknown;
                inventorySessionVerifiedPath = null;
                refreshStatus.Text = install is null ? "Choose game folder" : "Asset browsing mode";
                return;
            }
            string path = PitfallExecutablePath;
            PitfallProcessLookup lookup = FindLivePitfall(path);
            if (lookup.State == PitfallProcessLookupState.Unknown)
            {
                UpdatePitfallUnavailableUi(lookup.Message);
                return;
            }
            int? pid = lookup.ProcessId;
            if (processId != pid) ResetLive(pid);
            if (pid is not int target)
            {
                inventorySessionAvailability = InventorySessionAvailability.Offline;
                inventorySessionVerifiedPath = null;
                if (!UpdatePitfallCloseUi(null))
                    refreshStatus.Text = lastVerifiedPitfallExit ?? "No running Pitfall detected.";
                return;
            }
            inventorySessionAvailability = InventorySessionAvailability.Checking;
            inventorySessionVerifiedPath = null;
            if (trackedPitfallProcess is { } activeWatch && activeWatch.ProcessId == target)
            {
                if (activeWatch.Observe().State == PitfallProcessState.Unknown)
                {
                    UpdatePitfallUnavailableUi(
                        "Pitfall status is unavailable. Gizmo has not confirmed an exit and will not send a close request. Close Pitfall yourself, then refresh.");
                    return;
                }
                if (activeWatch.QueuedAt is not null)
                {
                    UpdatePitfallCloseUi(target);
                    return; // Recheck only exit state while the game is shutting down.
                }
            }
            long inventoryGenerationAtReadStart = Volatile.Read(ref inventoryMutationGeneration);
            bool detailSampleDue = all || lastLiveDetailSamplePid != target ||
                !string.Equals(lastLiveDetailSampleRoute, route, StringComparison.Ordinal) ||
                lastLiveDetailSampleTimestamp == 0 ||
                Stopwatch.GetElapsedTime(lastLiveDetailSampleTimestamp) >= TimeSpan.FromMilliseconds(750);
            var stateTask = PcLaunchCheatService.ReadRuntimeTelemetryAsync(target, path);
            var amountTask = all || (detailSampleDue && recording is null && route is ("Overview" or "Cheats"))
                ? PcLiveResourceAmountService.ReadAsync(target, path) : null;
            var inventoryTask = all || (detailSampleDue && route is "Inventory" or "Overview")
                ? PcLiveResourceAmountService.ReadInventoryAsync(target, path) : null;
            if (amountTask is not null || inventoryTask is not null)
            {
                lastLiveDetailSampleTimestamp = Stopwatch.GetTimestamp();
                lastLiveDetailSamplePid = target;
                lastLiveDetailSampleRoute = route;
            }
            var entitiesTask = all && route == "Level entities" ? PcLaunchCheatService.ReadLevelEntitiesAsync(target, path) : null;
            await stateTask;
            if (amountTask is not null) await amountTask;
            if (inventoryTask is not null) await inventoryTask;
            if (entitiesTask is not null) await entitiesTask;
            if (IsDisposed || (trackedPitfallProcess is { QueuedAt: not null } closingWatch &&
                closingWatch.ProcessId == target)) return;
            if (!IsExpectedProcess(target, path) ||
                !string.Equals(path, PitfallExecutablePath, StringComparison.OrdinalIgnoreCase))
            {
                inventorySessionAvailability = InventorySessionAvailability.Unknown;
                inventorySessionVerifiedPath = null;
                return;
            }
            inventorySessionAvailability = InventorySessionAvailability.Verified;
            inventorySessionVerifiedPath = path;
            telemetrySnapshot = stateTask.Result.Telemetry;
            if (stateTask.Result.IsLoading == true && !wasGameLoading)
            {
                ResetLocalMapPathTrail();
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
                overviewArrival = Stopwatch.GetTimestamp();
                lastLoggedLevel = enteredLevel;
                LogPitfallEvent($"Gameplay level observed · {PcLevelNames.Resolve(enteredLevel)} · {enteredLevel:X8}");
            }
            if (telemetrySnapshot?.CurrentLevelCrc is uint activeRequirementLevel && activeRequirementLevel != 0 &&
                PcLevelRequirementGrantService.IsEnabled)
                _ = PcLevelRequirementGrantService.ProcessLevelEntryAsync(target, path, ShimSource, activeRequirementLevel);
            mapFrontEnd = stateTask.Result.InFrontEnd;
            mapWorldCrc = stateTask.Result.MapWorldCrc;
            PollPortalMods(target, path, stateTask.Result);
            if (amountTask is not null) amountsSnapshot = amountTask.Result.Amounts;
            // Progress persistence retries belong to the app-wide session pulse,
            // not to the Map page or a later pickup event.
            RetryPendingMapProgressSaveIfDue();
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
            if (speedrun.PrecisionMode)
            {
                precisionSampler?.TraceRuntimeTelemetry(telemetrySnapshot?.CurrentLevelCrc, stateTask.Result.IsLoading);
                var exit = precisionSampler?.ProcessId == target ? precisionSampler.LatestWorldExit : null;
                nativeSpeedrun.ObserveMenu(target, mapFrontEnd, telemetrySnapshot?.CurrentLevelCrc,
                    stateTask.Result.IsLoading, exit);
            }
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
            bool helperAttached = false;
            try
            {
                helperAttached = PcLiveDebug.TryRead(target, out _, out _, out _, out _);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // A process handle alone is not evidence that the D3D helper attached.
            }
            // The debug channel can be live even when the command protocol is incompatible.
            // Verify once per connection, off the UI thread. Command handlers still recheck.
            if (!helperAttached)
            {
                helperCheckedAt = 0;
                helperIdentityError = null;
            }
            else if (helperCheckedAt == 0 || (helperIdentityError != null &&
                     Stopwatch.GetElapsedTime(helperCheckedAt).TotalSeconds >= 5))
            {
                string? issue = await Task.Run(() =>
                {
                    try
                    {
                        using var game = Process.GetProcessById(target);
                        return PcLaunchCheatService.TryVerifyLiveCharacterHelper(game, path, ShimSource, out var reason)
                            ? null : reason ?? "Could not verify the game helper.";
                    }
                    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
                    {
                        return ex.Message;
                    }
                });
                if (IsDisposed || processId != target || !string.Equals(path, PitfallExecutablePath, StringComparison.OrdinalIgnoreCase)) return;
                helperIdentityError = issue;
                helperCheckedAt = Stopwatch.GetTimestamp();
            }
            helperAttached &= helperIdentityError == null;
            if (helperStatusProcessId != target || lastHelperAttached != helperAttached)
            {
                LogPitfallEvent(helperAttached
                    ? $"Live helper attached · PID {target}"
                    : $"Pitfall running without a confirmed live helper · PID {target} · {helperIdentityError ?? "waiting for debug channel"}");
                helperStatusProcessId = target;
                lastHelperAttached = helperAttached;
            }
            if (!UpdatePitfallCloseUi(target)) refreshStatus.Text = GameWindowNotResponding(target)
                ? "Pitfall is running, but its window is not responding to Windows."
                : helperAttached
                ? ""
                : helperIdentityError ?? "Pitfall running · waiting for game helper";
            if (route == "Overview" && recording is null) SampleUsage(target);
        }
        finally
        {
            reading = false;
            if (!IsDisposed)
            {
                // Keep the global sampling pulse fast enough for run/statistics
                // observations, but do not repaint every live page at 10 Hz.
                // Readout text (especially animated player-state names) otherwise
                // makes the whole WinForms surface appear to flicker in-game.
                long now = Stopwatch.GetTimestamp();
                if (processId is null || lastLiveUiDisplayTimestamp == 0 ||
                    Stopwatch.GetElapsedTime(lastLiveUiDisplayTimestamp, now) >= TimeSpan.FromMilliseconds(250))
                {
                    lastLiveUiDisplayTimestamp = now;
                    DisplayLive();
                }
                if (refreshAllQueued && !preparingLaunch)
                {
                    refreshAllQueued = false;
                    _ = RefreshLive(true);
                }
            }
        }
    }

    bool GameWindowNotResponding(int pid)
    {
        if (trackedPitfallProcess is not { } watch || watch.ProcessId != pid) return false;
        try
        {
            using Process process = Process.GetProcessById(pid);
            return watch.IsWindowNotResponding(process.MainWindowHandle);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or
            System.ComponentModel.Win32Exception)
        {
            return false;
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
        if (reading || preparingLaunch || changingCheats || abilityObservationInFlight ||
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
            if (IsDisposed || processId != pid || !ReferenceEquals(install, location) || changingCheats ||
                generation != abilityObservationGeneration || wasGameLoading || state.IsLoading != false ||
                state.Telemetry?.CurrentLevelCrc != levelCrc ||
                telemetrySnapshot?.CurrentLevelCrc != levelCrc || currentVisit != levelVisit ||
                !IsExpectedProcess(pid, path)) return;
            abilitiesSnapshot = sample;
            ObserveAbilityUnlocks(sample, levelCrc, levelVisit, generation);
            if (route == "Inventory") DisplayLive();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
            ArgumentException or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        {
            // A failed read is not evidence of a state change; retain the last valid baseline.
        }
        finally
        {
            // A newer observation may already be running after a character/level change
            // or an explicit ability edit invalidated this request.
            if (generation == abilityObservationGeneration) abilityObservationInFlight = false;
        }
    }

    void ResetAbilityObservationBaseline()
    {
        abilityObservationGeneration++;
        abilityObservationInFlight = false;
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
        string[] names = ["Wireframe", "Trigger volumes", "Collision geometry", "Free camera", "Built-in UFO camera (experimental)", "First-person camera"];
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            int row = table.RowCount++;
            var option = new Panel { Dock = DockStyle.Fill, Height = Dips(38), MinimumSize = new(0, Dips(38)),
                BackColor = Surface, Margin = new(0, Dips(3), 0, Dips(3)) };
            bool supported = i != 2;
            var control = new V3CheckBox { Text = names[i], AutoSize = false,
                Dock = DockStyle.Fill, Appearance = Appearance.Normal,
                Enabled = false, ForeColor = Ink, BackColor = Surface, FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false, CheckAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(Dips(5), 0, 0, 0),
                Margin = new(0), Cursor = Cursors.Hand,
                Tag = (Known: false, Supported: supported, ActionName: names[i]),
                AccessibleName = names[i] };
            RefreshGraphicsToggle(control);
            control.CheckedChanged += (_, _) =>
            {
                RefreshGraphicsToggle(control);
                if (showingDebugState || processId is not int pid) return;
                try
                {
                    if (PcLiveDebug.Request(pid, index, control.Checked))
                    {
                        LogPitfallEvent($"{names[index]} requested · PID {pid} · {(control.Checked ? "on" : "off")}");
                    }
                    else ShowGraphicsState();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    ShowGraphicsState();
                }
            };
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
        cameraSmoothingSlider = new V3Slider { Minimum = 0, Maximum = 100,
            Value = Math.Clamp(pendingCameraSmoothing ?? 25, 0, 100),
            SmallChange = 1, LargeChange = 5, Width = Dips(340), Height = Dips(48),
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
    }

    void ShowGraphicsState()
    {
        showingDebugState = true;
        try
        {
            if (processId is int pid && PcLiveDebug.TryRead(pid, out var requested, out _,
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
                    SetGraphicsToggleState(graphicsSwitches[i], known: true, supported: i != 2);
                    graphicsSwitches[i].Checked = i != 2 && requested[i] == 1;
                    RefreshGraphicsToggle(graphicsSwitches[i]);
                }
                if (cameraSmoothingSlider is not null)
                {
                    cameraSmoothingSlider.Enabled = true;
                    cameraSmoothingSlider.Value = Math.Clamp(pendingCameraSmoothing ?? cameraSmoothing, cameraSmoothingSlider.Minimum,
                        cameraSmoothingSlider.Maximum);
                }
                if (cameraSmoothingValue is not null)
                    cameraSmoothingValue.Text = $"{(pendingCameraSmoothing ?? cameraSmoothing).ToString(CultureInfo.InvariantCulture)}%";
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        finally { showingDebugState = false; }
        for (int i = 0; i < graphicsSwitches.Count; i++)
        {
            graphicsSwitches[i].Enabled = false;
            SetGraphicsToggleState(graphicsSwitches[i], known: false, supported: i != 2);
            graphicsSwitches[i].Checked = false;
            RefreshGraphicsToggle(graphicsSwitches[i]);
        }
        if (cameraSmoothingSlider is not null) cameraSmoothingSlider.Enabled = true;
    }

    static void RefreshGraphicsToggle(CheckBox control)
    {
        if (control.Tag is not ValueTuple<bool, bool, string> state) return;
        bool known = state.Item1, supported = state.Item2;
        control.Text = state.Item3;
        control.BackColor = Surface;
        control.ForeColor = supported && known ? Ink : Muted;
        control.AccessibleDescription = !supported ? "Unavailable: collision geometry is not decoded."
            : known ? $"Currently {(control.Checked ? "on" : "off")}. Click to change this live view."
            : "State unknown until a supported live game read succeeds.";
    }

    static void SetGraphicsToggleState(CheckBox control, bool known, bool supported)
    {
        if (control.Tag is ValueTuple<bool, bool, string> state)
            control.Tag = (known, supported, state.Item3);
        else
            control.Tag = (known, supported, control.AccessibleName ?? "Live view");
    }

    void DisplayLive()
    {
        // Live telemetry keeps sampling on its normal cadence, but repainting a
        // page while a native dropdown popup is open can dismiss the popup. Apply
        // the latest labels on the next pulse after the user closes it.
        if (V3ComboBox.IsAnyDropDownOpen) return;
        // Inventory cards are live-bound to game memory. Do not repaint their
        // state while the user is pressing or dragging a control; the next pulse
        // applies the sample after the interaction and keeps the current scroll.
        if (route == "Inventory" && Control.MouseButtons != MouseButtons.None) return;

        var visiblePage = pageHost;
        bool preserveInventoryScroll = route == "Inventory" && visiblePage.AutoScroll;
        Point inventoryScroll = preserveInventoryScroll
            ? new Point(Math.Max(0, -visiblePage.AutoScrollPosition.X), Math.Max(0, -visiblePage.AutoScrollPosition.Y))
            : Point.Empty;
        try
        {
            DisplayLiveCore();
        }
        finally
        {
            if (preserveInventoryScroll && !visiblePage.IsDisposed && ReferenceEquals(visiblePage, pageHost))
                visiblePage.AutoScrollPosition = inventoryScroll;
        }
    }

    void DisplayLiveCore()
    {
        if (route == SettingsPageCatalog.GameAndProfiles)
        {
            updateProfileSessionAvailability?.Invoke(IsPitfallRunningForAnyProfile());
            return;
        }
        if (route == "Map") { displayMap?.Invoke(); return; }
        if (route == SettingsPageCatalog.Advanced)
        {
            ShowGraphicsState();
            return;
        }
        if (route == "Level entities")
        {
            Set("Level entity list", entityReport ?? "No entity list captured.");
            return;
        }
        if (route == "Cheats") { displayCheats?.Invoke(); return; }
        if (route == "Statistics") { DisplayStatistics(); return; }
        if (route == "Ghost") { displayGhost?.Invoke(); return; }
        if (route is not ("Overview" or "Inventory")) return;
        if (route == "Overview")
        {
            UpdateOverview();
        }
        else if (route == "Inventory")
        {
            displayPogo?.Invoke();
            refreshMagicCrystal?.Invoke();
            refreshPuscaAttacks?.Invoke();
            displayInventoryOwnership?.Invoke();
            if (inventorySnapshot is { Success: false } inventoryFailure) Set("Pitfall", inventoryFailure.Message);
            if (abilitiesSnapshot is { Success: false } abilityFailure) Set("Pitfall", abilityFailure.Message);
            foreach (var move in PcLiveResourceAmountService.MoveUnlocks)
                Set(move.Name, abilitiesSnapshot?.UnlockedMoves?.TryGetValue(move.Id, out bool? unlocked) == true && unlocked.HasValue
                    ? (unlocked.Value ? "Unlocked" : "Locked") : "Unknown");
            displayAbilityActions?.Invoke();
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
