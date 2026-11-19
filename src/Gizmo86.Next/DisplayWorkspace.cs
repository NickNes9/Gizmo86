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
            InstanceBoundsDebug: DisplayShim.ReadInstanceBoundsDebug(directory));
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
        displayDraft ??= LoadDisplayDraft(install.GameDirectory, settings);
        var draft = displayDraft;
        Set("Launch settings", displayNotice.Length == 0 ? "Changes take effect at the next launch." : displayNotice);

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
        Set("Baseline", "60 FPS with VSync on. Higher caps and capped VSync off are experimental.");
        Number("FPS limit (0 = off)", draft.FrameLimitFps, 0, 240, value => Change(d => d with { FrameLimitFps = (int)value }));
        table.Controls.Add(ButtonFor("Apply settings", () => _ = ApplyDisplayAsync(launch: false)), 1, table.RowCount++);
        OpenCompatibility(table);
        Section("Live debug");

        void Change(Func<GameSettingsDraft, GameSettingsDraft> change)
        {
            displayDraft = change(displayDraft!);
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
            var choice = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(218) };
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
        string executable = Path.Combine(directory, GameInstallLocation.ExecutableName);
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
        var selectedPlayer = playerCheats;
        preparingLaunch = true;
        Report(launch ? "Preparing Pitfall..." : "Applying settings...");
        try
        {
            string result = await Task.Run(async () =>
            {
                if (FindGameProcess(executable) is not null) return "This copy of Pitfall is already running.";
                var applied = GameSettingsApplication.Apply(new AspyrGameSettingsWriter(store), draft,
                    directory, ShimSource, RecoveryRoot);
                if (!launch || !applied.Success) return applied.Message;
                var ownership = OwnedDisplayPreparation.ValidateExisting(directory, ShimSource, RecoveryRoot);
                if (!ownership.Success) return ownership.Message;
                if (!DisplayShim.Inspect(directory).IsInstalled || !DisplayShim.HasWindowedConfiguration(directory))
                    return "Could not verify the display helper.";
                OwnedDisplayPreparation.EnsureOrdinaryPath(executable);
                if (FindGameProcess(executable) is not null) return "This copy of Pitfall is already running.";
                using var process = Process.Start(new ProcessStartInfo(executable)
                    { WorkingDirectory = directory, UseShellExecute = true });
                if (process is null) return "Windows did not return a Pitfall process.";
                if (selectedPlayer.SelectedCount == 0) return "Pitfall launched.";
                string cheatResult = await PcLaunchCheatService.ApplyAfterLaunchAsync(process, executable, selectedPlayer);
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
            displayNotice = message;
            launchStatus.Text = message;
            launchStatus.Visible = true;
            Set("Launch settings", message);
        }
    }
}
