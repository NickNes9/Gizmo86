using System.Diagnostics;
using System.ComponentModel;
using System.Globalization;
using Gizmo86.Core.GameProfiles;
using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop.ViewModels;
using Gizmo86.Next;

sealed partial class Workspace
{
    GameSettingsDraft? displayDraft;
    bool preparingLaunch;
    static string ShimSource => Path.Combine(AppContext.BaseDirectory, DisplayShim.PackagedShimFileName);
    static string RecoveryRoot => GizmoUserDataPaths.GizmoFile("backup");

    GameSettingsDraft LoadDisplayDraft(string directory, GameSettingsSnapshot settings)
    {
        var mode = DisplayShim.ReadMode(directory) ?? DisplayModes.All[0];
        bool configured = File.Exists(DisplayShim.ConfigPath(directory));
        return new(settings.Graphics, Math.Clamp(settings.Distance, 1, 100), mode,
            DisplayShim.ReadVideoScalingMode(directory), DisplayShim.ReadPresentationMode(directory),
            DisplayShim.ReadFovScale(directory), DisplayShim.ReadSkipIntro(directory),
            ModernHudCorners: !configured || DisplayShim.ReadModernHudCorners(directory) ||
                DisplayShim.NeedsHudPositionMigration(directory),
            ShowFpsCounter: DisplayShim.ReadShowFpsCounter(directory),
            FrameLimitFps: DisplayShim.ReadFrameLimitFps(directory), VSync: DisplayShim.ReadVSync(directory),
            WireframeMode: DisplayShim.ReadWireframeMode(directory),
            EffectorDebugDraw: DisplayShim.ReadEffectorDebugDraw(directory),
            FreeCameraExperiment: DisplayShim.ReadFreeCameraExperiment(directory),
            InstanceBoundsDebug: DisplayShim.ReadInstanceBoundsDebug(directory),
            SkipAllCutscenes: false, EngineTickRate: DisplayShim.ReadEngineTickRate(directory));
    }

    void OpenDisplaySettings(TableLayoutPanel table)
    {
        TableLayoutPanel? sectionContent = null;

        if (install?.IsPlausible != true)
        {
            Row(table, "Availability");
            Set("Availability", "Choose a game folder in Files > Install.");
            return;
        }
        var read = new AspyrGameSettingsStore().Read();
        if (read.Snapshot is not { } settings)
        {
            Row(table, "Availability");
            Set("Availability", read.Reason);
            return;
        }
        displayDraft ??= ReadProfileSetting<GameSettingsDraft>("displayDraft") ?? LoadDisplayDraft(install.GameDirectory, settings);
        var draft = displayDraft;
        bool synchronizingFields = false;
        var fields = new Dictionary<string, Control>(StringComparer.Ordinal);

        Section("Display and video");
        var prepareHelper = ButtonFor("Prepare on launch", null, 164);
        prepareHelper.Click += (_, _) => Change(d => d);
        prepareHelper.AccessibleDescription = "Apply the current display settings and prepare Gizmo's display helper when the profile next launches.";
        Field("Display settings and helper", prepareHelper);
        UpdateHelperPreparationState();
        ComboBox windowModeChoice = Pick("Window mode", new[] { PresentationMode.Windowed, PresentationMode.BorderlessFullscreen },
            draft.Presentation, value => Change(d => d with { Presentation = value }),
            value => value == PresentationMode.Windowed ? "Windowed" : "Borderless fullscreen");
        var resolutions = DisplayModes.SelectionOrder.ToList();
        bool currentIsPreset = resolutions.Any(mode => mode.Width == draft.Resolution.Width &&
            mode.Height == draft.Resolution.Height);
        if (!currentIsPreset) resolutions.Add(draft.Resolution);
        var resolution = resolutions.First(mode => mode.Width == draft.Resolution.Width && mode.Height == draft.Resolution.Height);
        ComboBox resolutionChoice = Pick("Resolution", resolutions, resolution,
            value => Change(d => d with { Resolution = value }), value => value.Label);
        Rectangle displayBounds = Screen.FromControl(this).Bounds;
        int initialWidth = draft.Resolution.Width > 0 ? draft.Resolution.Width : Math.Max(320, displayBounds.Width);
        int initialHeight = draft.Resolution.Height > 0 ? draft.Resolution.Height : Math.Max(240, displayBounds.Height);
        string? savedPresetLabel = ReadProfileSetting<string>("displayPresetResolution");
        DisplayModeChoice lastPreset = currentIsPreset
            ? resolution
            : DisplayModes.All.FirstOrDefault(mode =>
                string.Equals(mode.Label, savedPresetLabel, StringComparison.Ordinal))
                ?? DisplayModes.All.FirstOrDefault(mode => mode.Width == settings.Resolution.Width &&
                    mode.Height == settings.Resolution.Height)
                ?? DisplayModes.All.First(mode => mode.Width == 640 && mode.Height == 480);
        var useCustomResolution = new V3CheckBox { Text = "Custom window size", AutoSize = true,
            ForeColor = Ink, BackColor = PanelColor, FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false, Checked = !currentIsPreset && !draft.Resolution.IsNative,
            AccessibleDescription = "Use an explicit window width and height instead of a preset." };
        var customWidth = new CenteredNumberControl { Width = Dips(106), Maximum = 16384, Minimum = 320,
            Value = Math.Clamp(initialWidth, 320, 16384), Enabled = useCustomResolution.Checked,
            AccessibleName = "Custom window width in pixels" };
        var customHeight = new CenteredNumberControl { Width = Dips(106), Maximum = 16384, Minimum = 240,
            Value = Math.Clamp(initialHeight, 240, 16384), Enabled = useCustomResolution.Checked,
            AccessibleName = "Custom window height in pixels" };
        var customResolutionRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight, Margin = Padding.Empty };
        customResolutionRow.Controls.AddRange([useCustomResolution,
            new Label { Text = "Width", AutoSize = false, Width = Dips(42), Height = Dips(34),
                ForeColor = Muted, TextAlign = ContentAlignment.MiddleLeft, Margin = new(4, 0, 2, 0) },
            customWidth,
            new Label { Text = "Height", AutoSize = false, Width = Dips(46), Height = Dips(34),
                ForeColor = Muted, TextAlign = ContentAlignment.MiddleLeft, Margin = new(4, 0, 2, 0) },
            customHeight]);
        AlignDisplayRow(customResolutionRow);
        Field("Window size", customResolutionRow);
        DisplayModeChoice MakeCustomResolution()
        {
            int width = (int)customWidth.Value, height = (int)customHeight.Value;
            int divisor = GreatestCommonDivisor(width, height);
            string aspect = divisor > 0 ? $"{width / divisor}:{height / divisor}" : "custom";
            return new DisplayModeChoice($"{width} x {height} (custom)", width, height, aspect, IsNative: false);
        }
        static int GreatestCommonDivisor(int left, int right)
        {
            while (right != 0) (left, right) = (right, left % right);
            return Math.Abs(left);
        }
        void UpdateResolutionAvailability()
        {
            bool windowed = windowModeChoice.SelectedIndex == 0;
            resolutionChoice.Enabled = windowed && !useCustomResolution.Checked;
            useCustomResolution.Enabled = windowed;
            customWidth.Enabled = windowed && useCustomResolution.Checked;
            customHeight.Enabled = windowed && useCustomResolution.Checked;
            resolutionChoice.AccessibleDescription = windowed
                ? useCustomResolution.Checked
                    ? "The explicit width and height below are used for the game window."
                    : "Used for the game window size."
                : "Borderless fullscreen uses the current monitor size; this selection is not used.";
        }
        resolutionChoice.SelectedIndexChanged += (_, _) =>
        {
            if (synchronizingFields || resolutionChoice.SelectedIndex < 0 || useCustomResolution.Checked) return;
            lastPreset = resolutions[resolutionChoice.SelectedIndex];
            PersistProfileSetting("displayPresetResolution", lastPreset.Label);
            int width = lastPreset.Width > 0 ? lastPreset.Width : initialWidth;
            int height = lastPreset.Height > 0 ? lastPreset.Height : initialHeight;
            synchronizingFields = true;
            try
            {
                customWidth.Value = Math.Clamp(width, (int)customWidth.Minimum, (int)customWidth.Maximum);
                customHeight.Value = Math.Clamp(height, (int)customHeight.Minimum, (int)customHeight.Maximum);
            }
            finally { synchronizingFields = false; }
            UpdateResolutionAvailability();
        };
        useCustomResolution.CheckedChanged += (_, _) =>
        {
            if (synchronizingFields) return;
            if (useCustomResolution.Checked)
                Change(d => d with { Resolution = MakeCustomResolution() });
            else
            {
                synchronizingFields = true;
                try { resolutionChoice.SelectedItem = lastPreset.Label; }
                finally { synchronizingFields = false; }
                Change(d => d with { Resolution = lastPreset });
            }
            UpdateResolutionAvailability();
        };
        customWidth.ValueChanged += (_, _) =>
        {
            if (!synchronizingFields && useCustomResolution.Checked)
            {
                Change(d => d with { Resolution = MakeCustomResolution() });
                UpdateResolutionAvailability();
            }
        };
        customHeight.ValueChanged += (_, _) =>
        {
            if (!synchronizingFields && useCustomResolution.Checked)
            {
                Change(d => d with { Resolution = MakeCustomResolution() });
                UpdateResolutionAvailability();
            }
        };
        windowModeChoice.SelectedIndexChanged += (_, _) => UpdateResolutionAvailability();
        UpdateResolutionAvailability();
        Pick("Video fit", Enum.GetValues<VideoScalingMode>(), draft.VideoScaling,
            value => Change(d => d with { VideoScaling = value }), value => value.ToString());
        Check("Skip startup movies", draft.SkipIntro, value => Change(d => d with { SkipIntro = value }));
        Check("Widescreen HUD", draft.ModernHudCorners, value => Change(d => d with { ModernHudCorners = value }));

        Section("Rendering");
        Slider("Field of view scale", (int)Math.Round(draft.FovScale * 100),
            (int)(DisplayShim.MinimumFovScale * 100), (int)(DisplayShim.MaximumFovScale * 100),
            5, 25, value => Change(d => d with { FovScale = value / 100f }), value => $"{value / 100f:0.00}×");
        Slider("Draw distance", draft.Distance, 1, 100, 1, 10,
            value => Change(d => d with { Distance = value }), value => value.ToString(CultureInfo.InvariantCulture));
        Check("Anti-aliasing", draft.Graphics.FullScreenAntiAliasing, value => Change(d => d with { Graphics = d.Graphics with { FullScreenAntiAliasing = value } }));
        Check("Detailed shadows", draft.Graphics.DetailedShadows, value => Change(d => d with { Graphics = d.Graphics with { DetailedShadows = value } }));
        Check("High-resolution water", draft.Graphics.HiResWater, value => Change(d => d with { Graphics = d.Graphics with { HiResWater = value } }));
        Check("Fog", draft.Graphics.EnableFog, value => Change(d => d with { Graphics = d.Graphics with { EnableFog = value } }));
        Check("Particles", draft.Graphics.Particles, value => Change(d => d with { Graphics = d.Graphics with { Particles = value } }));
        Check("High-quality models", draft.Graphics.HighQualityModels, value => Change(d => d with { Graphics = d.Graphics with { HighQualityModels = value } }));
        Check("Distance clipping", draft.Graphics.EnableDistanceClipping, value => Change(d => d with { Graphics = d.Graphics with { EnableDistanceClipping = value } }));

        Section("Frame pacing");
        Check("FPS counter", draft.ShowFpsCounter, value => Change(d => d with { ShowFpsCounter = value }));
        Check("VSync", draft.VSync, value => Change(d => d with { VSync = value }));
        Number("FPS limit (0 = off)", draft.FrameLimitFps, 0, 240, value => Change(d => d with { FrameLimitFps = (int)value }));
        var customEngineRate = new V3CheckBox { Text = "Custom", AutoSize = true, ForeColor = Ink,
            BackColor = PanelColor, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
            Checked = draft.EngineTickRate > 0 };
        var engineRate = new CenteredNumberControl { Width = Dips(120), Minimum = 1, Maximum = 500,
            Value = draft.EngineTickRate > 0 ? draft.EngineTickRate : 60, Enabled = customEngineRate.Checked,
            AccessibleName = "Custom engine rate in Hz" };
        var modeLabel = new Label { AutoSize = true, ForeColor = Muted,
            Text = customEngineRate.Checked ? "Hz" : "Automatic (60 Hz)" };
        var engineRateRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        engineRateRow.Controls.AddRange([customEngineRate, engineRate, modeLabel]);
        customEngineRate.CheckedChanged += (_, _) =>
        {
            engineRate.Enabled = customEngineRate.Checked;
            modeLabel.Text = customEngineRate.Checked ? "Hz" : "Automatic (60 Hz)";
            Change(d => d with { EngineTickRate = customEngineRate.Checked ? (int)engineRate.Value : 0 });
        };
        engineRate.ValueChanged += (_, _) => Change(d => d with { EngineTickRate = (int)engineRate.Value });
        AlignDisplayRow(engineRateRow);
        Field("Engine rate", engineRateRow);
        var settingsActions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0, 5, 0, 5) };
        settingsActions.Controls.Add(ButtonFor("Restore known defaults", StageKnownDefaults));
        Field("Settings", settingsActions);

        void Change(Func<GameSettingsDraft, GameSettingsDraft> change)
        {
            if (synchronizingFields) return;
            displayDraft = change(displayDraft!);
            PersistProfileSetting("displayDraft", displayDraft);
            MarkNativeLaunchOverride(displaySettings: true);
            UpdateHelperPreparationState();
        }

        void UpdateHelperPreparationState()
        {
            bool staged = ReadProfileSetting<ProfileNativeLaunchOverrides>("nativeLaunchOverrides")?.DisplaySettings == true;
            prepareHelper.Text = staged ? "Staged for launch" : "Prepare on launch";
            prepareHelper.Enabled = !staged && activeProfile is not null;
        }

        void StageKnownDefaults()
        {
            DisplayModeChoice resolution = DisplayModes.All.First(mode => mode.Width == 640 && mode.Height == 480);
            lastPreset = resolution;
            PersistProfileSetting("displayPresetResolution", resolution.Label);
            displayDraft = displayDraft! with
            {
                Distance = GameSettingsDefaults.Distance,
                FovScale = 1.0f,
                Resolution = resolution,
                VideoScaling = GameSettingsDefaults.VideoScaling,
                Presentation = PresentationMode.Windowed,
                SkipIntro = false,
                ModernHudCorners = GameSettingsDefaults.ModernHudCorners,
                ShowFpsCounter = GameSettingsDefaults.ShowFpsCounter,
                FrameLimitFps = 0,
                VSync = true
            };
            PersistProfileSetting("displayDraft", displayDraft);
            MarkNativeLaunchOverride(displaySettings: true);
            UpdateHelperPreparationState();

            synchronizingFields = true;
            try
            {
                Select("Window mode", "Windowed");
                Select("Resolution", resolution.Label);
                useCustomResolution.Checked = false;
                customWidth.Value = Math.Clamp(resolution.Width > 0 ? resolution.Width : 640,
                    (int)customWidth.Minimum, (int)customWidth.Maximum);
                customHeight.Value = Math.Clamp(resolution.Height > 0 ? resolution.Height : 480,
                    (int)customHeight.Minimum, (int)customHeight.Maximum);
                UpdateResolutionAvailability();
                Select("Video fit", GameSettingsDefaults.VideoScaling.ToString());
                SetSlider("Field of view scale", 100);
                SetSlider("Draw distance", GameSettingsDefaults.Distance);
                SetNumber("FPS limit (0 = off)", 0);
                SetCheck("Skip startup movies", false);
                SetCheck("Widescreen HUD", GameSettingsDefaults.ModernHudCorners);
                SetCheck("FPS counter", GameSettingsDefaults.ShowFpsCounter);
                SetCheck("VSync", true);
            }
            finally { synchronizingFields = false; }


            void Select(string name, string value)
            {
                if (fields.TryGetValue(name, out Control? control) && control is ComboBox choice)
                    choice.SelectedItem = value;
            }
            void SetNumber(string name, decimal value)
            {
                if (fields.TryGetValue(name, out Control? control) && control is CenteredNumberControl number)
                    number.Value = Math.Clamp(value, number.Minimum, number.Maximum);
            }
            void SetSlider(string name, int value)
            {
                if (fields.TryGetValue(name, out Control? control) && control is V3Slider slider)
                    slider.Value = value;
            }
            void SetCheck(string name, bool value)
            {
                if (fields.TryGetValue(name, out Control? control) && control is CheckBox check)
                    check.Checked = value;
            }
        }

        void Section(string title)
        {
            sectionContent = CreateV3SectionContent();
            AddV3Section(table, title, sectionContent);
        }
        void AlignDisplayRow(FlowLayoutPanel row)
        {
            foreach (Control child in row.Controls)
            {
                child.AutoSize = false;
                if (child is V3CheckBox) child.Width = Dips(child.Text == "Custom" ? 90 : 168);
                if (row.Controls.Count == 3 && child is Label) child.Width = Dips(150);
                child.Height = Dips(38);
                child.Margin = new Padding(child.Margin.Left, 0, child.Margin.Right, 0);
                if (child is Label label) label.TextAlign = ContentAlignment.MiddleLeft;
            }
        }

        void Field(string name, Control control)
        {
            var target = sectionContent ?? table;
            AddV3Field(target, name, control);
            control.AccessibleName = name;
            fields[name] = control;
        }
        ComboBox Pick<T>(string name, IEnumerable<T> choices, T selected, Action<T> update, Func<T, string> format) where T : notnull
        {
            var options = choices.ToArray();
            var choice = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(188),
                BackColor = PanelColor, ForeColor = Ink };
            choice.Items.AddRange(options.Select(value => (object)format(value)).ToArray());
            choice.SelectedIndex = Array.IndexOf(options, selected);
            choice.SelectedIndexChanged += (_, _) =>
            {
                if (!synchronizingFields && choice.SelectedIndex >= 0)
                    update(options[choice.SelectedIndex]);
            };
            Field(name, choice);
            return choice;
        }
        void Check(string name, bool value, Action<bool> update)
        {
            var control = new V3CheckBox
            {
                Text = name,
                Checked = value,
                AutoSize = false,
                Dock = DockStyle.Fill,
                Height = Dips(34),
                Margin = Padding.Empty,
                ForeColor = Ink,
                BackColor = PanelColor,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                AccessibleName = name,
                AccessibleDescription = $"Toggle {name}."
            };
            control.CheckedChanged += (_, _) =>
            {
                if (!synchronizingFields) update(control.Checked);
            };
            var target = sectionContent ?? table;
            int row = target.RowCount++;
            target.Controls.Add(control, 0, row);
            target.SetColumnSpan(control, 2);
            fields[name] = control;
        }
        void Slider(string name, int value, int min, int max, int smallChange, int largeChange,
            Action<int> update, Func<int, string> format)
        {
            var slider = new V3Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max),
                SmallChange = smallChange, LargeChange = largeChange, Width = Dips(238), Height = Dips(34),
                AccessibleName = name };
            var current = new Label { AutoSize = false, Width = Dips(56), Height = Dips(34),
                Text = format(slider.Value), ForeColor = Ink, TextAlign = ContentAlignment.MiddleRight,
                Font = V3UiTheme.CreateFont(10, clean: true), Margin = new(0) };
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight,
                Margin = Padding.Empty, Padding = Padding.Empty, BackColor = V3UiTheme.Surface };
            row.Controls.AddRange([slider, current]);
            slider.ValueChanged += (_, _) =>
            {
                current.Text = format(slider.Value);
                if (!synchronizingFields) update(slider.Value);
            };
            Field(name, row);
            fields[name] = slider;
        }
        void Number(string name, decimal value, decimal min, decimal max, Action<decimal> update,
            int places = 0, decimal step = 1)
        {
            var control = new CenteredNumberControl { Width = Dips(106), Minimum = min, Maximum = max,
                Value = Math.Clamp(value, min, max), Increment = step };
            control.AccessibleName = name;
            control.ValueChanged += (_, _) =>
            {
                if (!synchronizingFields) update(control.Value);
            };
            Field(name, control);
        }
    }

    async Task LaunchPitfallAsync()
    {
        if (preparingLaunch || changingCheats) return;
        if (install?.IsPlausible != true)
        {
            SelectWorkflow("Settings");
            Report("Choose your Pitfall folder first.");
            return;
        }

        string directory = install.GameDirectory;
        string executable = PitfallExecutablePath;
        PitfallProcessLookup initialLookup = InspectGameProcess(executable);
        if (initialLookup.MayBeRunning)
        {
            Report(initialLookup.Message);
            return;
        }
        if (IsProfileGameProcessRunning())
        {
            Report("A Pitfall process is running or could not be verified for a profile. Close it yourself before launching another session.");
            return;
        }

        var store = new AspyrGameSettingsStore();
        GameSettingsDraft? draft = displayDraft;
        var startupCheats = playerCheats with { Character = "None" };
        preparingLaunch = true;
        Report("Preparing Pitfall...");
        try
        {
            ProfileNativeLaunchOverrides launchOverrides = activeProfile is not null
                ? ReadProfileSetting<ProfileNativeLaunchOverrides>("nativeLaunchOverrides")
                    ?? new ProfileNativeLaunchOverrides(false, false)
                : new ProfileNativeLaunchOverrides(false, false);

            GameSettingsRead? settingsRead = ProfileLaunchSettingsReadPolicy.ReadIfRequired(
                launchOverrides, store.Read);
            if (settingsRead is not null)
            {
                if (settingsRead.Snapshot is not { } settings)
                {
                    Report(settingsRead.Reason);
                    return;
                }
                draft ??= LoadDisplayDraft(directory, settings);
            }

            if (launchOverrides.DisplaySettings)
            {
                var ownership = await Task.Run(() =>
                    OwnedDisplayPreparation.ValidateExisting(directory, ShimSource, RecoveryRoot));
                if (!ownership.Success)
                {
                    bool canRestore = await Task.Run(() =>
                        OwnedDisplayPreparation.CanRestoreLastOwnedFiles(directory, RecoveryRoot));
                    if (!canRestore)
                    {
                        Report($"Settings were not applied. {ownership.Message} Gizmo could not match a saved copy to these files, so it left them untouched. Restore the display helper and its settings from your backup before retrying.");
                        return;
                    }

                    bool restoreApproved = await ConfirmInlineAsync(
                        "The display helper or settings changed outside Gizmo. Confirm to save the current files to recovery, restore Gizmo's verified copy, then continue with the launch settings.",
                        "Restore and continue");
                    if (!restoreApproved)
                    {
                        Report("Settings were not applied. The existing display files were left untouched.");
                        return;
                    }

                    var restored = await Task.Run(() =>
                        OwnedDisplayPreparation.RestoreLastOwnedFiles(directory, RecoveryRoot));
                    if (!restored.Success)
                    {
                        Report($"Settings could not be applied. {restored.Message}");
                        return;
                    }
                }
            }

            var modLog = new List<string>();
            var enabledMods = SelectedLaunchMods();
            var portals = enabledMods.Where(entry => Gizmo86.Core.Mods.PortalModPackage.IsPortal(entry.Manifest))
                .SelectMany(entry => Gizmo86.Core.Mods.PortalModPackage.ReadAll(entry.SourcePath).Select(p => ResolvePortal(entry.SourcePath, p))).ToArray();
            if (portals.Length > PortalVisualLimit) throw new InvalidDataException("At most 16 portal mods may be active.");
            string[] arcMods = enabledMods.Where(entry => Gizmo86.Core.Mods.ArcModSession.Targets(entry.Manifest!).Any() || Gizmo86.Core.Mods.ArcModSession.HasTreasureScales(entry.Manifest))
                .Select(entry => entry.SourcePath).ToArray();
            PortalSession? launchedPortals = null;
            string dataDirectory = Path.Combine(directory, "data");
            string result = await Task.Run(async () =>
            {
                PitfallProcessLookup existing = InspectGameProcess(executable);
                if (existing.MayBeRunning) return existing.Message;
                if (activeProfile is null) return "Select a profile before launching Pitfall.";
                using FileStream? launchGate = ProfileNativeSettingsTransaction.TryAcquireLaunchGate(
                    Path.Combine(profileStore.RootDirectory, "launch-gate.lock"), out string gateMessage);
                if (launchGate is null) return gateMessage;
                if (IsProfileGameProcessRunning())
                    return "Pitfall is already running for a profile. Close it before starting another session.";
                var validation = profileStore.ValidateLaunchPreparation(activeProfile.Id, SharedPitfallExecutablePath);
                if (!validation.Success) return validation.Message;
                ProfileSavePreparation preparedSave = profileStore.PrepareLaunch(activeProfile.Id, SharedPitfallExecutablePath);
                if (!preparedSave.Success) return preparedSave.Message;

                OwnedDisplayPreparation? displayFiles = null;
                string? settingsTransactionId = null;
                string journalPath = Path.Combine(profileStore.RootDirectory, "native-settings-launch.json");
                bool stagedMods = false;
                bool processStarted = false;
                try
                {
                    OwnedDisplayPreparation.EnsureOrdinaryPath(executable);
                    existing = InspectGameProcess(executable);
                    if (existing.MayBeRunning)
                        return RollbackBeforeStart(existing.Message);

                    GameSettingsDraft? launchDraft = draft is null ? null : draft with
                    {
                        KeyboardBindings = null,
                        GamepadBindings = null,
                        GamepadDevice = null
                    };
                    if (launchOverrides.Controls)
                    {
                        ProfileControlsDraft? controls = ReadProfileSetting<ProfileControlsDraft>("controlsDraft");
                        if (!IsValidProfileControlsDraft(controls))
                            return RollbackBeforeStart("The profile control overrides are incomplete or unsupported. Review Settings → Controls before launching.");
                        if (launchDraft is null)
                            return RollbackBeforeStart("Pitfall's settings could not be read for the selected control overrides.");
                        launchDraft = launchDraft with
                        {
                            KeyboardBindings = controls!.KeyboardBindings,
                            GamepadBindings = controls.GamepadBindings,
                            GamepadDevice = controls.GamepadDevice
                        };
                    }

                    // Only an explicit display override installs a helper in a fresh folder or
                    // rewrites its configuration. Stock/default launches may upgrade a verified
                    // existing helper while preserving its config and native settings.
                    if (launchOverrides.DisplaySettings)
                    {
                        if (launchDraft is null)
                            return RollbackBeforeStart("Pitfall's settings could not be read for the selected display overrides.");
                        var displayPreparation = ProfileDisplayLaunchPreparation.PrepareForLaunch(
                            true, launchDraft, directory, ShimSource, RecoveryRoot);
                        if (!displayPreparation.Success)
                            return RollbackBeforeStart(displayPreparation.Message);
                        displayFiles = displayPreparation.Files;
                    }
                    else
                    {
                        // Stock launches stay untouched. A verified older Gizmo helper
                        // needs an upgrade for inventory and character commands to work.
                        // This transaction preserves the existing display configuration.
                        displayFiles = OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(directory, ShimSource, RecoveryRoot);
                        if (displayFiles is not null) displayFiles.Commit();
                    }

                    if (launchOverrides.DisplaySettings || launchOverrides.Controls)
                    {
                        existing = InspectGameProcess(executable);
                        if (existing.MayBeRunning)
                            return RollbackBeforeStart(existing.Message);
                        var transaction = ProfileNativeSettingsTransaction.BeginForProfile(
                            new AspyrGameSettingsWriter(store), profileStore, activeProfile.Id,
                            executable, journalPath, launchDraft!);
                        if (!transaction.Success)
                            return RollbackBeforeStart($"Profile settings were not applied. {transaction.Message}");
                        settingsTransactionId = transaction.TransactionId;
                    }

                    existing = InspectGameProcess(executable);
                    if (existing.MayBeRunning)
                        return RollbackBeforeStart(existing.Message);
                    Gizmo86.Core.Mods.ArcModSession.Prepare(dataDirectory, arcMods, modLog.Add);
                    stagedMods = arcMods.Length > 0;
                    existing = InspectGameProcess(executable);
                    if (existing.MayBeRunning) return RollbackBeforeStart(existing.Message);
                    Process? started;
                    try
                    {
                        started = Process.Start(new ProcessStartInfo(executable)
                            { WorkingDirectory = directory, UseShellExecute = true });
                    }
                    catch (Win32Exception error)
                    {
                        return RollbackBeforeStart($"Windows could not start Pitfall. {error.Message}");
                    }
                    using var process = started;
                    if (process is null) return RollbackBeforeStart("Windows did not return a Pitfall process.");
                    if (process.HasExited)
                        return RollbackBeforeStart($"Pitfall exited during startup (code {process.ExitCode}).");
                    processStarted = true;
                    if (portals.Length != 0)
                        launchedPortals = new(process.Id, process.StartTime.ToUniversalTime(), executable, Guid.NewGuid(), portals);
                    displayFiles?.Complete();

                    if (settingsTransactionId is not null)
                    {
                        var attached = ProfileNativeSettingsTransaction.MarkProcessStarted(journalPath,
                            settingsTransactionId, process.Id);
                        if (!attached.Success)
                            LogPitfallEvent($"Profile settings recovery could not record the process ID · {attached.Message}");
                    }
                    if (startupCheats.SelectedCount == 0)
                        return "Pitfall started. Press Esc at the title screen to open the main menu.";
                    string cheatResult = await PcLaunchCheatService.ApplyAfterLaunchAsync(process, executable, startupCheats);
                    return "Pitfall started. Press Esc at the title screen to open the main menu. " + cheatResult;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                    InvalidOperationException or ArgumentException or System.Security.SecurityException or System.Text.Json.JsonException)
                {
                    if (processStarted) return $"Pitfall launched, but a follow-up step failed: {error.Message}";
                    return RollbackBeforeStart($"Pitfall launch preparation failed: {error.Message}");
                }

                string RollbackBeforeStart(string message)
                {
                    var details = new List<string> { message };
                    if (stagedMods && !InspectGameProcess(executable).MayBeRunning)
                    {
                        try { Gizmo86.Core.Mods.ArcModSession.Recover(dataDirectory); }
                        catch (IOException error) { details.Add("Mod recovery pending. " + error.Message); }
                    }
                    if (settingsTransactionId is not null)
                    {
                        var restored = ProfileNativeSettingsTransaction.CompleteAfterLaunchFailure(
                            new AspyrGameSettingsWriter(store),
                            Path.Combine(profileStore.RootDirectory, "native-settings-launch.json"),
                            settingsTransactionId);
                        details.Add(restored.Success ? restored.Message : $"Native settings recovery remains pending: {restored.Message}");
                    }
                    if (displayFiles is not null)
                    {
                        DisplayShimOutcome restored = displayFiles.Rollback();
                        if (!restored.Success) details.Add($"Display-file rollback needs attention: {restored.Message}");
                    }
                    if (preparedSave.GameSavePath is not null)
                    {
                        ProfileSavePreparation rollback = profileStore.RollbackPreparedLaunch(preparedSave);
                        details.Add(rollback.Message);
                    }
                    return string.Join(" ", details);
                }
            });
            if (!IsDisposed)
            {
                ClosePortalVisual();
                portalSession = launchedPortals;
                portalDispatching = false;
                lastPortalSample = 0;
                if (portalSession is not null) LogPitfallEvent($"Portal mods armed for PID {portalSession.Pid} · {portals.Length} portals");
                foreach (string line in modLog) LogPitfallEvent("ARC plan · " + line);
                Report(result);
            }
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or Win32Exception or UnauthorizedAccessException)
        {
            if (!IsDisposed) Report(error.Message);
        }
        catch (Exception error)
        {
            // This boundary includes the asynchronous ownership/recovery workflow.
            // Surface unexpected provider or serialization failures in the same
            // status channel rather than letting an async UI event fault silently.
            string message = $"Launch preparation failed ({error.GetType().Name}). {error.Message}";
            if (!IsDisposed) Report(message);
        }
        finally { preparingLaunch = false; }

        void Report(string message)
        {
            LogPitfallEvent($"Launch · {message}");
            // Keep the Escape-at-title-screen guidance in the timestamped session log.
            // The shared bottom strip is for concise state and actionable errors.
            const string launchGuidance = "Pitfall started. Press Esc at the title screen to open the main menu.";
            string status = message.StartsWith(launchGuidance, StringComparison.Ordinal)
                ? "Pitfall started." + message[launchGuidance.Length..]
                : message;
            refreshStatus.Text = status;
            launchStatusToolTip.SetToolTip(refreshStatus, status);
            launchStatusPanel.Visible = true;
        }
    }
}
