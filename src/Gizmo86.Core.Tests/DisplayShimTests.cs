using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.Tests;

// The installer's whole job is to be safe on someone else's computer, so these tests run
// against a temporary folder rather than a real install. What they check is the contract:
// it adds files, it removes exactly those files, and it never touches anything else.
public sealed class DisplayShimTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "gizmo86-shim-tests", Guid.NewGuid().ToString("N"));

    private string GameDirectory => Path.Combine(_root, "Game");
    private string ShimSource => Path.Combine(_root, "payload", "gizmo86-d3d9-shim.dll");

    public DisplayShimTests()
    {
        Directory.CreateDirectory(GameDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(ShimSource)!);
        // The installer only needs the file to exist; its contents are the shim's business.
        File.WriteAllText(Path.Combine(GameDirectory, GameInstallLocation.ExecutableName), "stub");
        File.WriteAllText(ShimSource, "stub-dll");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
        GC.SuppressFinalize(this);
    }

    private static GameInstallLocation LocationFor(string root) =>
        GameInstallLocation.FromRoot(root);

    [Fact]
    public void AFreshGameFolderReportsNotInstalled()
    {
        DisplayShimStatus status = DisplayShim.Inspect(GameDirectory);

        Assert.Equal(DisplayShimState.NotInstalled, status.State);
        Assert.False(status.IsInstalled);
    }

    [Fact]
    public void InstallAddsTwoFilesAndNothingElse()
    {
        string[] before = Directory.GetFiles(GameDirectory).Select(Path.GetFileName).OrderBy(n => n).ToArray()!;

        DisplayShimOutcome outcome = DisplayShim.Install(
            GameDirectory, ShimSource, DisplayModes.All.First(m => m.Label == "1920 x 1080"));

        Assert.True(outcome.Success, outcome.Message);
        string[] after = Directory.GetFiles(GameDirectory).Select(Path.GetFileName).OrderBy(n => n).ToArray()!;
        Assert.Equal(before.Concat(new[] { DisplayShim.ConfigFileName, DisplayShim.ShimFileName }).OrderBy(n => n), after);

        Assert.Equal(DisplayShimState.Installed, DisplayShim.Inspect(GameDirectory).State);
    }

    [Fact]
    public void InstallNeverTouchesTheGamesOwnFiles()
    {
        string executable = Path.Combine(GameDirectory, GameInstallLocation.ExecutableName);
        File.WriteAllText(executable, "the real executable would live here");

        DisplayShim.Install(GameDirectory, ShimSource, DisplayModes.All[0]);

        Assert.Equal("the real executable would live here", File.ReadAllText(executable));
    }

    [Fact]
    public void RemoveDeletesExactlyWhatInstallAdded()
    {
        Directory.CreateDirectory(Path.Combine(GameDirectory, "data"));
        string dataFile = Path.Combine(GameDirectory, "data", "index.ind");
        File.WriteAllText(dataFile, "game data");
        File.WriteAllText(Path.Combine(GameDirectory, DisplayShim.LogFileName), "log");

        DisplayShim.Install(GameDirectory, ShimSource, DisplayModes.All[0]);
        DisplayShimOutcome outcome = DisplayShim.Remove(GameDirectory, ShimSource);

        Assert.True(outcome.Success, outcome.Message);
        Assert.False(File.Exists(DisplayShim.ShimPath(GameDirectory)));
        Assert.False(File.Exists(DisplayShim.ConfigPath(GameDirectory)));
        Assert.False(File.Exists(DisplayShim.LogPath(GameDirectory)));
        // The game's own data is still there, which is the whole point.
        Assert.Equal("game data", File.ReadAllText(dataFile));
    }

    [Fact]
    public void RemoveOnACleanFolderIsNotAnError()
    {
        DisplayShimOutcome outcome = DisplayShim.Remove(GameDirectory, ShimSource);

        Assert.True(outcome.Success);
    }

    [Fact]
    public void RemoveRefusesAHelperItCannotProveIsOurs()
    {
        File.WriteAllText(DisplayShim.ShimPath(GameDirectory), "someone else's d3d9.dll");
        File.WriteAllText(DisplayShim.ConfigPath(GameDirectory), "# Written by Gizmo 86.\nwindowed=1\n");

        DisplayShimOutcome outcome = DisplayShim.Remove(GameDirectory, ShimSource);

        Assert.False(outcome.Success);
        Assert.True(File.Exists(DisplayShim.ShimPath(GameDirectory)));
        Assert.True(File.Exists(DisplayShim.ConfigPath(GameDirectory)));
    }

    // The config is the whole contract between the app and the shim, so a change to either
    // side that is not mirrored here would fail at run time with the game quietly doing
    // nothing. The keys are asserted rather than round-tripped, because the shim's reader is
    // a plain key=value loop and a subtle mismatch is exactly what would go unnoticed.
    [Fact]
    public void TheConfigCarriesTheKeysTheShimReads()
    {
        string config = DisplayShim.RenderConfig(DisplayModes.All.First(m => m.Label == "2560 x 1600"));

        Assert.Contains("windowed=1", config, StringComparison.Ordinal);
        Assert.Contains("width=2560", config, StringComparison.Ordinal);
        Assert.Contains("height=1600", config, StringComparison.Ordinal);
        Assert.Contains("log=1", config, StringComparison.Ordinal);
        Assert.Contains("skip_intro=0", config, StringComparison.Ordinal);
        Assert.Contains("fps_counter=0", config, StringComparison.Ordinal);
        Assert.Contains("wireframe_mode=0", config, StringComparison.Ordinal);
        Assert.Contains("hud_position=modern", config, StringComparison.Ordinal);
        Assert.Contains("hud_position_version=2", config, StringComparison.Ordinal);
    }

    [Fact]
    public void StartupMovieSkipRoundTripsThroughTheConfig()
    {
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-skip-intro-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(DisplayShim.ConfigPath(directory), DisplayShim.RenderConfig(
                DisplayModes.All[0], VideoScalingMode.Fit, PresentationMode.Windowed, 1.0f, skipIntro: true));

            Assert.Contains("skip_intro=1", File.ReadAllText(DisplayShim.ConfigPath(directory)), StringComparison.Ordinal);
            Assert.True(DisplayShim.ReadSkipIntro(directory));
            File.WriteAllText(DisplayShim.ConfigPath(directory), "skip_intro=0\n");
            Assert.False(DisplayShim.ReadSkipIntro(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void FpsCounterSettingRoundTripsThroughTheConfig()
    {
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-fps-counter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(DisplayShim.ConfigPath(directory), DisplayShim.RenderConfig(
                DisplayModes.All[0], VideoScalingMode.Fit, PresentationMode.Windowed,
                showFpsCounter: true));
            Assert.True(DisplayShim.ReadShowFpsCounter(directory));

            File.WriteAllText(DisplayShim.ConfigPath(directory), DisplayShim.RenderConfig(
                DisplayModes.All[0], VideoScalingMode.Fit, PresentationMode.Windowed,
                showFpsCounter: false));
            Assert.False(DisplayShim.ReadShowFpsCounter(directory));

            File.WriteAllText(DisplayShim.ConfigPath(directory), "windowed=1\n");
            Assert.Equal(GameSettingsDefaults.ShowFpsCounter, DisplayShim.ReadShowFpsCounter(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void WireframeDebugSettingRoundTripsThroughTheConfig()
    {
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-wireframe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(DisplayShim.ConfigPath(directory), DisplayShim.RenderConfig(
                DisplayModes.All[0], VideoScalingMode.Fit, PresentationMode.Windowed, wireframeMode: true));
            Assert.True(DisplayShim.ReadWireframeMode(directory));

            File.WriteAllText(DisplayShim.ConfigPath(directory), "wireframe_mode=0\n");
            Assert.False(DisplayShim.ReadWireframeMode(directory));
            File.WriteAllText(DisplayShim.ConfigPath(directory), "windowed=1\n");
            Assert.False(DisplayShim.ReadWireframeMode(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void EffectorDebugDrawSettingRoundTripsThroughTheConfigAndDefaultsOff()
    {
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-effector-debug-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string rendered = DisplayShim.RenderConfig(
                DisplayModes.All[0], VideoScalingMode.Fit, PresentationMode.Windowed);
            File.WriteAllText(DisplayShim.ConfigPath(directory), rendered);
            Assert.Contains("effector_debug_draw=0", rendered);
            Assert.False(DisplayShim.ReadEffectorDebugDraw(directory));

            File.WriteAllText(DisplayShim.ConfigPath(directory), DisplayShim.RenderConfig(
                DisplayModes.All[0], VideoScalingMode.Fit, PresentationMode.Windowed,
                effectorDebugDraw: true));
            Assert.True(DisplayShim.ReadEffectorDebugDraw(directory));

            File.WriteAllText(DisplayShim.ConfigPath(directory), "effector_debug_draw=0\n");
            Assert.False(DisplayShim.ReadEffectorDebugDraw(directory));
            File.WriteAllText(DisplayShim.ConfigPath(directory), "windowed=1\n");
            Assert.False(DisplayShim.ReadEffectorDebugDraw(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void FreeCameraExperimentRoundTripsAndDefaultsOff()
    {
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-free-camera-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string rendered = DisplayShim.RenderConfig(
                DisplayModes.All[0], VideoScalingMode.Fit, PresentationMode.Windowed);
            File.WriteAllText(DisplayShim.ConfigPath(directory), rendered);
            Assert.Contains("free_camera_experiment=0", rendered, StringComparison.Ordinal);
            Assert.False(DisplayShim.ReadFreeCameraExperiment(directory));

            File.WriteAllText(DisplayShim.ConfigPath(directory), DisplayShim.RenderConfig(
                DisplayModes.All[0], VideoScalingMode.Fit, PresentationMode.Windowed,
                freeCameraExperiment: true));
            Assert.True(DisplayShim.ReadFreeCameraExperiment(directory));

            File.WriteAllText(DisplayShim.ConfigPath(directory), "free_camera_experiment=0\n");
            Assert.False(DisplayShim.ReadFreeCameraExperiment(directory));
            File.WriteAllText(DisplayShim.ConfigPath(directory), "windowed=1\n");
            Assert.False(DisplayShim.ReadFreeCameraExperiment(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void InstanceBoundsDebugRoundTripsAndDefaultsOff()
    {
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-instance-bounds-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string rendered = DisplayShim.RenderConfig(
                DisplayModes.All[0], VideoScalingMode.Fit, PresentationMode.Windowed);
            File.WriteAllText(DisplayShim.ConfigPath(directory), rendered);
            Assert.Contains("instance_bounds_debug=0", rendered, StringComparison.Ordinal);
            Assert.False(DisplayShim.ReadInstanceBoundsDebug(directory));

            File.WriteAllText(DisplayShim.ConfigPath(directory), DisplayShim.RenderConfig(
                DisplayModes.All[0], VideoScalingMode.Fit, PresentationMode.Windowed,
                instanceBoundsDebug: true));
            Assert.True(DisplayShim.ReadInstanceBoundsDebug(directory));

            File.WriteAllText(DisplayShim.ConfigPath(directory), "instance_bounds_debug=0\n");
            Assert.False(DisplayShim.ReadInstanceBoundsDebug(directory));
            File.WriteAllText(DisplayShim.ConfigPath(directory), "windowed=1\n");
            Assert.False(DisplayShim.ReadInstanceBoundsDebug(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ModernHudCornerSettingRoundTripsThroughTheConfig()
    {
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-hud-position-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(DisplayShim.ConfigPath(directory), DisplayShim.RenderConfig(
                DisplayModes.All[0], VideoScalingMode.Fit, PresentationMode.Windowed,
                modernHudCorners: true));

            Assert.True(DisplayShim.ReadModernHudCorners(directory));
            File.WriteAllText(DisplayShim.ConfigPath(directory), "hud_position=original\nhud_position_version=2\n");
            Assert.False(DisplayShim.ReadModernHudCorners(directory));
            Assert.False(DisplayShim.NeedsHudPositionMigration(directory));
            File.WriteAllText(DisplayShim.ConfigPath(directory), "hud_position=original\n");
            Assert.True(DisplayShim.ReadModernHudCorners(directory));
            Assert.True(DisplayShim.NeedsHudPositionMigration(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }


    [Fact]
    public void TheFovScaleRoundTripsThroughTheConfigTheShimReads()
    {
        // The helper parses fov_scale with its own 0.5..2.0 guard, so an out-of-range value
        // here would be silently dropped at run time and the page would claim a change it
        // never made.
        string config = DisplayShim.RenderConfig(DisplayModes.All[0], VideoScalingMode.Fit,
            PresentationMode.Windowed, 1.2f);

        Assert.Contains("fov_scale=1.2", config, StringComparison.Ordinal);

        DisplayShim.Install(GameDirectory, ShimSource, DisplayModes.All[0]);
        // The default carries no explicit multiplier's worth of meaning: 1.0 keeps the game's
        // own field of view, so a fresh install reads back as 1.
        Assert.Equal(1.0f, DisplayShim.ReadFovScale(GameDirectory), 3);
    }

    [Theory]
    [InlineData(0.4f)]
    [InlineData(2.5f)]
    [InlineData(float.NaN)]
    public void AnUnusableFovScaleReadsBackAsTheGamesOwn(float value)
    {
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-fov-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(DisplayShim.ConfigPath(directory), $"windowed=1\nfov_scale={value}\n");
            Assert.Equal(1.0f, DisplayShim.ReadFovScale(directory), 3);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
    [Fact]
    public void NativeIsWrittenAsZeroSoTheShimResolvesItAtRunTime()
    {
        // Not the display's size: a hard-coded size here would be wrong on every other
        // machine, and GetSystemMetrics would report the DPI-virtualised one anyway.
        DisplayShim.Install(GameDirectory, ShimSource, DisplayModes.All[0]);

        DisplayModeChoice? read = DisplayShim.ReadMode(GameDirectory);

        Assert.NotNull(read);
        Assert.True(read.IsNative);
        Assert.Equal(0, read.Width);
    }

    [Fact]
    public void TheModeIsReadBackFromTheFileNotFromTheUi()
    {
        DisplayShim.Install(GameDirectory, ShimSource, DisplayModes.All.First(m => m.Label == "1920 x 1080"));

        DisplayModeChoice? read = DisplayShim.ReadMode(GameDirectory);

        Assert.NotNull(read);
        Assert.Equal(1920, read.Width);
        Assert.Equal(1080, read.Height);
    }

    // Antispyware deleting the shim is not an edge case for a DLL beside a game executable;
    // it is the likely case. Saying "it is missing" would leave a user stuck.
    [Fact]
    public void SettingsWithoutTheDllIsReportedAsQuarantined()
    {
        DisplayShim.Install(GameDirectory, ShimSource, DisplayModes.All[0]);
        File.Delete(DisplayShim.ShimPath(GameDirectory));

        DisplayShimStatus status = DisplayShim.Inspect(GameDirectory);

        Assert.Equal(DisplayShimState.Quarantined, status.State);
        Assert.Contains("antivirus", status.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("d3d9.dll", status.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DllWithoutSettingsIsReportedAsIncomplete()
    {
        DisplayShim.Install(GameDirectory, ShimSource, DisplayModes.All[0]);
        File.Delete(DisplayShim.ConfigPath(GameDirectory));

        Assert.Equal(DisplayShimState.Incomplete, DisplayShim.Inspect(GameDirectory).State);
    }

    [Fact]
    public void AFolderWithoutTheGameIsNotOffered()
    {
        string empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(empty);

        Assert.Equal(DisplayShimState.NoGame, DisplayShim.Inspect(empty).State);
        Assert.Equal(DisplayShimState.NoGame, DisplayShim.Inspect(string.Empty).State);
    }

    [Fact]
    public void AMissingShimBinaryIsReportedNotThrown()
    {
        DisplayShimOutcome outcome = DisplayShim.Install(
            GameDirectory, Path.Combine(_root, "does-not-exist.dll"), DisplayModes.All[0]);

        Assert.False(outcome.Success);
        Assert.Contains("missing", outcome.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheGameFolderIsFoundFromEitherTheRootOrItsGameSubfolder()
    {
        GameInstallLocation fromRoot = LocationFor(_root);
        GameInstallLocation fromGame = LocationFor(GameDirectory);

        Assert.Equal(GameDirectory, fromRoot.GameDirectory);
        Assert.Equal(GameDirectory, fromGame.GameDirectory);
        Assert.True(fromRoot.IsPlausible);
    }
}
