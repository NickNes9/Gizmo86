using System.Diagnostics;
using System.ComponentModel;
using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    GameSettingsDraft? displayDraft;
    bool preparingLaunch;
    string displayNotice = "";
    static string ShimSource => Path.Combine(AppContext.BaseDirectory, DisplayShim.PackagedShimFileName);
    static string RecoveryRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86", "backup");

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
        Row(table, "Launch settings");
        if (install?.IsPlausible != true)
        {
            Set("Launch settings", "Choose your game folder in Settings > Install.");
            return;
        }
        var read = new AspyrGameSettingsStore().Read();
        if (read.Snapshot is not { } settings)
        {
            Set("Launch settings", read.Reason);
            return;
        }
        displayDraft ??= ReadProfileSetting<GameSettingsDraft>("displayDraft") ?? LoadDisplayDraft(install.GameDirectory, settings);
        var draft = displayDraft;
        Set("Launch settings", displayNotice.Length == 0 ? "Launch Pitfall applies these settings automatically." : displayNotice);

        Section("Display and video");
        Pick("Window mode", new[] { PresentationMode.Windowed, PresentationMode.BorderlessFullscreen },
            draft.Presentation, value => Change(d => d with { Presentation = value }),
            value => value == PresentationMode.Windowed ? "Windowed" : "Borderless fullscreen");
        var resolutions = DisplayModes.All.ToList();
        if (!resolutions.Any(mode => mode.Width == draft.Resolution.Width && mode.Height == draft.Resolution.Height))
            resolutions.Add(draft.Resolution);
        var resolution = resolutions.First(mode => mode.Width == draft.Resolution.Width && mode.Height == draft.Resolution.Height);
        Pick("Resolution", resolutions, resolution, value => Change(d => d with { Resolution = value }), value => value.Label);
        Pick("Video fit", Enum.GetValues<VideoScalingMode>(), draft.VideoScaling,
            value => Change(d => d with { VideoScaling = value }), value => value.ToString());
        Check("Skip intro", draft.SkipIntro, value => Change(d => d with { SkipIntro = value }));
        var cutsceneSkip = new CheckBox { Checked = false, AutoSize = true, Enabled = false,
            AccessibleDescription = "Reserved for the game's real-time SKIP_CINEMATIC action. The action dispatch has not been mapped safely." };
        Field("Skip real-time cutscenes", cutsceneSkip);
        Row(table, "Cutscene skip");
        Set("Cutscene skip", "Not connected yet. This is for scripted in-game scenes, not Bink videos. The SKIP_CINEMATIC action exists by name, but its runtime dispatch is not safely mapped.");
        Check("Widescreen HUD", draft.ModernHudCorners, value => Change(d => d with { ModernHudCorners = value }));

        Section("Rendering");
        Number("Field of view scale", (decimal)draft.FovScale, (decimal)DisplayShim.MinimumFovScale,
            (decimal)DisplayShim.MaximumFovScale, value => Change(d => d with { FovScale = (float)value }), 2, 0.05m);
        Number("Draw distance", draft.Distance, 1, 100, value => Change(d => d with { Distance = (int)value }));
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
        Row(table, "Baseline");
        Set("Baseline", "An FPS limit above 60 enables high refresh mode. With VSync on, use your display refresh rate. Applies on launch.");
        Number("FPS limit (0 = off)", draft.FrameLimitFps, 0, 240, value => Change(d => d with { FrameLimitFps = (int)value }));
        var customEngineRate = new CheckBox { Text = "Custom", AutoSize = true, ForeColor = Ink,
            Checked = draft.EngineTickRate > 0 };
        var engineRate = new NumericUpDown { Width = Dips(90), Minimum = 1, Maximum = 500,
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
        Field("Engine rate", engineRateRow);
        table.Controls.Add(ButtonFor("Apply now", () => _ = ApplyDisplayAsync(launch: false)), 1, table.RowCount++);
        Section("Live debug");

        void Change(Func<GameSettingsDraft, GameSettingsDraft> change)
        {
            displayDraft = change(displayDraft!);
            PersistProfileSetting("displayDraft", displayDraft);
            displayNotice = "Changes pending.";
            Set("Launch settings", displayNotice);
        }
        void Section(string title)
        {
            var label = new Label { Text = title, AutoSize = true, ForeColor = Accent, Margin = new(0, 14, 0, 6) };
            table.Controls.Add(label, 0, table.RowCount++);
            table.SetColumnSpan(label, 2);
        }
        void Field(string name, Control control)
        {
            table.Controls.Add(new Label { Text = name, AutoSize = true, ForeColor = Muted, Margin = new(0, 7, 12, 7) },
                0, table.RowCount++);
            control.AccessibleName = name;
            control.Margin = new(0, 3, 0, 3);
            table.Controls.Add(control, 1, table.RowCount - 1);
        }
        void Pick<T>(string name, IEnumerable<T> choices, T selected, Action<T> update, Func<T, string> format) where T : notnull
        {
            var options = choices.ToArray();
            var choice = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(218),
                BackColor = PanelColor, ForeColor = Ink };
            choice.Items.AddRange(options.Select(value => (object)format(value)).ToArray());
            choice.SelectedIndex = Array.IndexOf(options, selected);
            choice.SelectedIndexChanged += (_, _) => update(options[choice.SelectedIndex]);
            Field(name, choice);
        }
        void Check(string name, bool value, Action<bool> update)
        {
            var control = new CheckBox { Checked = value, AutoSize = true };
            control.CheckedChanged += (_, _) => update(control.Checked);
            Field(name, control);
        }
        void Number(string name, decimal value, decimal min, decimal max, Action<decimal> update,
            int places = 0, decimal step = 1)
        {
            var control = new NumericUpDown { Width = Dips(96), Minimum = min, Maximum = max,
                Value = Math.Clamp(value, min, max), DecimalPlaces = places, Increment = step };
            control.ValueChanged += (_, _) => update(control.Value);
            Field(name, control);
        }
    }

    async Task ApplyDisplayAsync(bool launch)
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
        if (FindGameProcess(executable) is not null)
        {
            Report(launch ? "This copy of Pitfall is already running." : "Close Pitfall before applying launch settings.");
            return;
        }

        var store = new AspyrGameSettingsStore();
        var read = store.Read();
        if (read.Snapshot is not { } settings)
        {
            Report(read.Reason);
            return;
        }
        var draft = displayDraft ?? LoadDisplayDraft(directory, settings);
        var startupCheats = playerCheats with { Character = "None" };
        preparingLaunch = true;
        Report(launch ? "Preparing Pitfall..." : "Applying settings...");
        try
        {
            var ownership = await Task.Run(() =>
                OwnedDisplayPreparation.ValidateExisting(directory, ShimSource, RecoveryRoot));
            if (!ownership.Success && await Task.Run(() =>
                    OwnedDisplayPreparation.CanRestoreLastOwnedFiles(directory, RecoveryRoot)))
            {
                var choice = MessageBox.Show(this,
                    "The display helper or settings no longer match Gizmo's last verified copy. Gizmo can restore the exact bytes from its previous successful settings apply, save the current files in its recovery folder, and then apply your selected settings. Restore and continue?",
                    "Restore Gizmo display files", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (choice != DialogResult.Yes)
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

            string result = await Task.Run(async () =>
            {
                if (FindGameProcess(executable) is not null) return "This copy of Pitfall is already running.";
                var applied = GameSettingsApplication.Apply(new AspyrGameSettingsWriter(store), draft,
                    directory, ShimSource, RecoveryRoot);
                if (!launch) return applied.Message;
                if (!applied.Success) return $"Settings could not be applied. {applied.Message}";
                if (activeProfile is not null)
                {
                    PersistProfileSetting("displayDraft", draft);
                    CaptureActiveProfileGameSettings();
                    var preparedSave = profileStore.PrepareLaunch(activeProfile.Id);
                    if (!preparedSave.Success) return preparedSave.Message;
                }
                var ownership = OwnedDisplayPreparation.ValidateExisting(directory, ShimSource, RecoveryRoot);
                if (!ownership.Success) return $"The display helper could not be verified. {ownership.Message}";
                if (!DisplayShim.Inspect(directory).IsInstalled || !DisplayShim.HasWindowedConfiguration(directory))
                    return "Could not verify the display helper.";
                OwnedDisplayPreparation.EnsureOrdinaryPath(executable);
                if (FindGameProcess(executable) is not null) return "This copy of Pitfall is already running.";
                Process? started;
                try
                {
                    started = Process.Start(new ProcessStartInfo(executable)
                        { WorkingDirectory = directory, UseShellExecute = true });
                }
                catch (Win32Exception error)
                {
                    return $"Windows could not start Pitfall after settings were applied. {error.Message}";
                }
                using var process = started;
                if (process is null) return "Windows did not return a Pitfall process.";
                if (process.HasExited) return $"Pitfall exited during startup (code {process.ExitCode}).";
                if (startupCheats.SelectedCount == 0) return "Pitfall launched.";
                string cheatResult = await PcLaunchCheatService.ApplyAfterLaunchAsync(process, executable, startupCheats);
                return "Pitfall launched. " + cheatResult;
            });
            if (!IsDisposed) Report(result);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or Win32Exception or UnauthorizedAccessException)
        {
            if (!IsDisposed) Report(error.Message);
        }
        finally { preparingLaunch = false; }

        void Report(string message)
        {
            LogPitfallEvent($"{(launch ? "Launch" : "Apply settings")} · {message}");
            displayNotice = message;
            launchStatus.Text = message;
            launchStatus.Visible = true;
            Set("Launch settings", message);
        }
    }
}
