using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.Tests;

// The installer's whole job is to be safe on someone else's computer, so these tests run
// against a temporary folder rather than a real install. What they check is the contract:
// it adds files, it removes exactly those files, and it never touches anything else.
public sealed class DisplayShimTests : IDisposable
{
    private readonly string _root = Path.Combine(
        AppContext.BaseDirectory, ".gizmo86-shim-tests", Guid.NewGuid().ToString("N"));

    private string GameDirectory => Path.Combine(_root, "Game");
    private string ShimSource => Path.Combine(_root, "payload", "gizmo86-d3d9-shim.dll");
    private string RecoveryRoot => Path.Combine(_root, "recovery");

    private DisplayShimOutcome Install(DisplayModeChoice mode, string? shimSource = null) =>
        DisplayShim.Install(GameDirectory, shimSource ?? ShimSource, mode, recoveryRoot: RecoveryRoot);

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

        DisplayShimOutcome outcome = Install(DisplayModes.All.First(m => m.Label == "1920 x 1080"));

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

        Install(DisplayModes.All[0]);

        Assert.Equal("the real executable would live here", File.ReadAllText(executable));
    }

    [Fact]
    public void RemoveDeletesExactlyWhatInstallAdded()
    {
        Directory.CreateDirectory(Path.Combine(GameDirectory, "data"));
        string dataFile = Path.Combine(GameDirectory, "data", "index.ind");
        File.WriteAllText(dataFile, "game data");
        File.WriteAllText(Path.Combine(GameDirectory, DisplayShim.LogFileName), "log");

        Install(DisplayModes.All[0]);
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
    public void InstanceBoundsDebugRemainsDisabledUntilCollisionGeometryExists()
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
            // The current overlay is an AABB diagnostic, not real collision geometry. The
            // release UI intentionally keeps it disabled until an actual geometry reader exists.
            Assert.Contains("instance_bounds_debug=0", File.ReadAllText(DisplayShim.ConfigPath(directory)), StringComparison.Ordinal);
            Assert.False(DisplayShim.ReadInstanceBoundsDebug(directory));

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

            Install(DisplayModes.All[0]);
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
        Install(DisplayModes.All[0]);

        DisplayModeChoice? read = DisplayShim.ReadMode(GameDirectory);

        Assert.NotNull(read);
        Assert.True(read.IsNative);
        Assert.Equal(0, read.Width);
    }

    [Fact]
    public void TheModeIsReadBackFromTheFileNotFromTheUi()
    {
        Install(DisplayModes.All.First(m => m.Label == "1920 x 1080"));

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
        Install(DisplayModes.All[0]);
        File.Delete(DisplayShim.ShimPath(GameDirectory));

        DisplayShimStatus status = DisplayShim.Inspect(GameDirectory);

        Assert.Equal(DisplayShimState.Quarantined, status.State);
        Assert.Contains("antivirus", status.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("d3d9.dll", status.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DllWithoutSettingsIsReportedAsIncomplete()
    {
        Install(DisplayModes.All[0]);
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
        DisplayShimOutcome outcome = Install(DisplayModes.All[0], Path.Combine(_root, "does-not-exist.dll"));

        Assert.False(outcome.Success);
        Assert.Contains("missing", outcome.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DefaultLaunchLeavesAFreshGameFolderUntouched()
    {
        Assert.False(ProfileDisplayLaunchPreparation.RequiresOwnershipPreflight(isLaunch: true,
            displayOverridesEnabled: false));
        var result = ProfileDisplayLaunchPreparation.PrepareForLaunch(false, Draft(), GameDirectory,
            ShimSource, RecoveryRoot);

        Assert.True(result.Success, result.Message);
        Assert.Null(result.Files);
        Assert.False(File.Exists(DisplayShim.ShimPath(GameDirectory)));
        Assert.False(File.Exists(DisplayShim.ConfigPath(GameDirectory)));
        Assert.False(Directory.Exists(Path.Combine(RecoveryRoot, "display-ownership")));
    }

    [Fact]
    public void ExplicitDisplayOverrideStagesHelperForFreshGameAndRollbackRemovesOnlyStagedFiles()
    {
        Assert.True(ProfileDisplayLaunchPreparation.RequiresOwnershipPreflight(isLaunch: true,
            displayOverridesEnabled: true));
        Assert.True(ProfileDisplayLaunchPreparation.RequiresOwnershipPreflight(isLaunch: false,
            displayOverridesEnabled: false));

        var result = ProfileDisplayLaunchPreparation.PrepareForLaunch(true, Draft(), GameDirectory,
            ShimSource, RecoveryRoot);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Files);
        Assert.True(DisplayShim.Inspect(GameDirectory).IsInstalled);
        Assert.True(DisplayShim.HasWindowedConfiguration(GameDirectory));

        DisplayShimOutcome rollback = result.Files!.Rollback();

        Assert.True(rollback.Success, rollback.Message);
        Assert.False(File.Exists(DisplayShim.ShimPath(GameDirectory)));
        Assert.False(File.Exists(DisplayShim.ConfigPath(GameDirectory)));
        string ownershipDirectory = Path.Combine(RecoveryRoot, "display-ownership");
        Assert.True(!Directory.Exists(ownershipDirectory) || !Directory.EnumerateFiles(ownershipDirectory).Any());
        Assert.Equal("stub", File.ReadAllText(Path.Combine(GameDirectory, GameInstallLocation.ExecutableName)));
    }

    [Fact]
    public void ExplicitDisplayOverrideUpdatesAnOwnedHelperAndRollbackRestoresExactPriorBytes()
    {
        Assert.True(Install(DisplayModes.All[0]).Success);
        byte[] priorShim = File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory));
        byte[] priorConfig = File.ReadAllBytes(DisplayShim.ConfigPath(GameDirectory));
        var updatedDraft = Draft() with { Resolution = DisplayModes.All.First(mode => mode.Width == 1920 && mode.Height == 1080) };

        var result = ProfileDisplayLaunchPreparation.PrepareForLaunch(true, updatedDraft, GameDirectory,
            ShimSource, RecoveryRoot);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(result.Files);
        Assert.NotEqual(priorConfig, File.ReadAllBytes(DisplayShim.ConfigPath(GameDirectory)));
        Assert.True(result.Files!.Rollback().Success);
        Assert.Equal(priorShim, File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory)));
        Assert.Equal(priorConfig, File.ReadAllBytes(DisplayShim.ConfigPath(GameDirectory)));
    }

    [Fact]
    public void SharedInstallUsesEachOptedInDraftAndPreservesItsLastConfigForAnUnchangedProfile()
    {
        string config = DisplayShim.ConfigPath(GameDirectory);
        var firstDraft = Draft() with {
            Resolution = DisplayModes.All.First(mode => mode.Width == 1280 && mode.Height == 720)
        };
        var secondDraft = firstDraft with {
            Resolution = DisplayModes.All.First(mode => mode.Width == 1920 && mode.Height == 1080)
        };

        Apply(firstDraft);
        byte[] first = File.ReadAllBytes(config);
        Assert.Equal(1280, DisplayShim.ReadMode(GameDirectory)?.Width);
        Apply(secondDraft);
        byte[] second = File.ReadAllBytes(config);
        Assert.NotEqual(first, second);
        Assert.Equal(1920, DisplayShim.ReadMode(GameDirectory)?.Width);

        var unchanged = ProfileDisplayLaunchPreparation.PrepareForLaunch(false, firstDraft, GameDirectory,
            ShimSource, RecoveryRoot);
        Assert.True(unchanged.Success, unchanged.Message);
        Assert.Null(unchanged.Files);
        Assert.Equal(second, File.ReadAllBytes(config));

        Apply(firstDraft);
        Assert.Equal(first, File.ReadAllBytes(config));

        void Apply(GameSettingsDraft draft)
        {
            var prepared = ProfileDisplayLaunchPreparation.PrepareForLaunch(true, draft, GameDirectory,
                ShimSource, RecoveryRoot);
            Assert.True(prepared.Success, prepared.Message);
            Assert.NotNull(prepared.Files);
            prepared.Files!.Complete();
        }
    }

    [Fact]
    public void ExplicitDisplayOverrideRefusesAndPreservesAForeignHelper()
    {
        byte[] foreign = [0x4D, 0x5A, 0x01, 0x02, 0x03];
        File.WriteAllBytes(DisplayShim.ShimPath(GameDirectory), foreign);

        var result = ProfileDisplayLaunchPreparation.PrepareForLaunch(true, Draft(), GameDirectory,
            ShimSource, RecoveryRoot);

        Assert.False(result.Success);
        Assert.Null(result.Files);
        Assert.Equal(foreign, File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory)));
        Assert.False(File.Exists(DisplayShim.ConfigPath(GameDirectory)));
        Assert.False(Directory.Exists(Path.Combine(RecoveryRoot, "display-ownership")));
    }

    [Fact]
    public void DefaultLaunchLeavesAForeignHelperAloneAndDoesNotRequireItToBeOwned()
    {
        byte[] foreign = [0x4D, 0x5A, 0xA1, 0xB2, 0xC3];
        File.WriteAllBytes(DisplayShim.ShimPath(GameDirectory), foreign);

        Assert.False(ProfileDisplayLaunchPreparation.RequiresOwnershipPreflight(isLaunch: true,
            displayOverridesEnabled: false));
        var result = ProfileDisplayLaunchPreparation.PrepareForLaunch(false, Draft(), GameDirectory,
            ShimSource, RecoveryRoot);

        Assert.True(result.Success, result.Message);
        Assert.Null(result.Files);
        Assert.Equal(foreign, File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory)));
        Assert.False(File.Exists(DisplayShim.ConfigPath(GameDirectory)));
    }

    [Fact]
    public void RuntimeUpgradeLeavesStockAndForeignFilesUntouched()
    {
        Assert.Null(OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot));
        byte[] foreign = [0x4D, 0x5A, 0xA1, 0xB2, 0xC3];
        File.WriteAllBytes(DisplayShim.ShimPath(GameDirectory), foreign);
        File.WriteAllText(DisplayShim.ConfigPath(GameDirectory), "# Written by Gizmo 86.\n");
        Assert.Null(OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot));
        Assert.Equal(foreign, File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory)));
        Assert.Equal("# Written by Gizmo 86.\n", File.ReadAllText(DisplayShim.ConfigPath(GameDirectory)));
        Assert.False(Directory.Exists(RecoveryRoot));
    }

    [Fact]
    public void RuntimeUpgradePreservesArbitraryOwnedConfigurationAndCanBeRolledBack()
    {
        StageKnownPriorHelper();
        Assert.True(Install(DisplayModes.All.First(m => m.Width == 2560 && m.Height == 1600)).Success);
        string shim = DisplayShim.ShimPath(GameDirectory);
        string config = DisplayShim.ConfigPath(GameDirectory);
        string owner = Directory.GetFiles(Path.Combine(RecoveryRoot, "display-ownership")).Single();
        byte[] priorHelper = File.ReadAllBytes(shim);
        byte[] priorConfig = File.ReadAllBytes(config);
        byte[] priorOwner = File.ReadAllBytes(owner);
        var configTime = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(config, configTime);
        Assert.Null(OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot));

        File.WriteAllText(ShimSource, "updated-helper");
        OwnedDisplayPreparation? upgrade = OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot);
        Assert.NotNull(upgrade);
        upgrade.Commit();
        Assert.Equal(File.ReadAllBytes(ShimSource), File.ReadAllBytes(shim));
        Assert.Equal(priorConfig, File.ReadAllBytes(config));
        Assert.Equal(configTime, File.GetLastWriteTimeUtc(config));
        Assert.True(OwnedDisplayPreparation.ValidateExisting(GameDirectory, ShimSource, RecoveryRoot).Success);
        Assert.Null(OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot));

        Assert.True(upgrade.Rollback().Success);
        Assert.Equal(priorHelper, File.ReadAllBytes(shim));
        Assert.Equal(priorConfig, File.ReadAllBytes(config));
        Assert.Equal(configTime, File.GetLastWriteTimeUtc(config));
        Assert.Equal(priorOwner, File.ReadAllBytes(owner));
    }

    [Fact]
    public void CompletedRuntimeUpgradeRetainsSnapshotForExplicitOwnershipRecovery()
    {
        StageKnownPriorHelper();
        Assert.True(Install(DisplayModes.All[0]).Success);
        string shim = DisplayShim.ShimPath(GameDirectory);
        string config = DisplayShim.ConfigPath(GameDirectory);
        byte[] originalConfig = File.ReadAllBytes(config);
        File.WriteAllText(ShimSource, "updated-helper");
        var upgrade = OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot);
        Assert.NotNull(upgrade);
        upgrade.Commit();
        upgrade.Complete();
        File.WriteAllText(config, "external edit");

        Assert.True(OwnedDisplayPreparation.CanRestoreLastOwnedFiles(GameDirectory, RecoveryRoot));
        Assert.True(OwnedDisplayPreparation.RestoreLastOwnedFiles(GameDirectory, RecoveryRoot).Success);
        Assert.Equal(originalConfig, File.ReadAllBytes(config));
        Assert.Equal(File.ReadAllBytes(ShimSource), File.ReadAllBytes(shim));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RuntimeUpgradeRefusesFilesChangedAfterOwnershipWasRecorded(bool editConfig)
    {
        StageKnownPriorHelper();
        Assert.True(Install(DisplayModes.All[0]).Success);
        string shim = DisplayShim.ShimPath(GameDirectory);
        string config = DisplayShim.ConfigPath(GameDirectory);
        File.AppendAllText(editConfig ? config : shim, "external edit");
        byte[] existingShim = File.ReadAllBytes(shim);
        byte[] existingConfig = File.ReadAllBytes(config);
        File.WriteAllText(ShimSource, "updated-helper");

        Assert.Null(OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot));
        Assert.Equal(existingShim, File.ReadAllBytes(shim));
        Assert.Equal(existingConfig, File.ReadAllBytes(config));
    }

    [Fact]
    public void RuntimeUpgradeStopsWhenConfigChangesAfterPreparation()
    {
        StageKnownPriorHelper();
        Assert.True(Install(DisplayModes.All[0]).Success);
        string shim = DisplayShim.ShimPath(GameDirectory);
        string config = DisplayShim.ConfigPath(GameDirectory);
        byte[] originalShim = File.ReadAllBytes(shim);
        File.WriteAllText(ShimSource, "updated-helper");
        var upgrade = OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot);
        Assert.NotNull(upgrade);
        File.WriteAllText(config, "external edit");

        Assert.Throws<IOException>(() => upgrade.Commit());
        Assert.True(upgrade.Rollback().Success);
        Assert.Equal(originalShim, File.ReadAllBytes(shim));
        Assert.Equal("external edit", File.ReadAllText(config));
    }

    [Fact]
    public void RuntimeUpgradeLeavesUnrecognizedOwnedVersionForExplicitSettingsApply()
    {
        Assert.True(Install(DisplayModes.All[0]).Success);
        byte[] priorShim = File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory));
        byte[] priorConfig = File.ReadAllBytes(DisplayShim.ConfigPath(GameDirectory));
        File.WriteAllText(ShimSource, "different-helper");

        Assert.Null(OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot));
        Assert.Equal(priorShim, File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory)));
        Assert.Equal(priorConfig, File.ReadAllBytes(DisplayShim.ConfigPath(GameDirectory)));
        var explicitApply = ProfileDisplayLaunchPreparation.PrepareForLaunch(true, Draft(), GameDirectory,
            ShimSource, RecoveryRoot);
        Assert.True(explicitApply.Success, explicitApply.Message);
        Assert.Equal(File.ReadAllBytes(ShimSource), File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory)));
    }

    [Fact]
    public void RuntimeUpgradeRequiresCompletedOwnershipJournalForArbitraryConfiguration()
    {
        StageKnownPriorHelper();
        Assert.True(Install(DisplayModes.All[0]).Success);
        string journalResult = Directory.GetFiles(Path.Combine(RecoveryRoot, "settings-apply"),
            "result.txt", SearchOption.AllDirectories).Single();
        File.WriteAllText(journalResult, "Incomplete");
        byte[] priorShim = File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory));
        File.WriteAllText(ShimSource, "updated-helper");

        Assert.Null(OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot));
        Assert.Equal(priorShim, File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory)));
    }

    [Fact]
    public void RuntimeUpgradeDoesNotReplaceKnownReleaseWithAnOlderKnownRelease()
    {
        StageKnownPriorHelper();
        Assert.True(Install(DisplayModes.All[0]).Success);
        string? older = Environment.GetEnvironmentVariable("GIZMO86_OLDER_HELPER_FIXTURE");
        if (string.IsNullOrEmpty(older))
            Assert.Skip("Set GIZMO86_OLDER_HELPER_FIXTURE to the RC181 shipped display helper.");
        byte[] priorShim = File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory));
        File.Copy(older, ShimSource, overwrite: true);

        Assert.Null(OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot));
        Assert.Equal(priorShim, File.ReadAllBytes(DisplayShim.ShimPath(GameDirectory)));
    }

    [Fact]
    public void RuntimeUpgradeRecognizesLatestLocalCandidateBeforeNextRelease()
    {
        // Read the payload as fixture bytes only. Never load a DLL from a release folder.
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "scripts", "publish-v1.ps1")))
            root = root.Parent;
        if (root == null) Assert.Skip("Run from a checkout containing the release scripts.");
        string releases = Path.Combine(root.FullName, "artifacts", "releases");
        if (!Directory.Exists(releases)) Assert.Skip("No local release candidates.");
        var latest = Directory.EnumerateDirectories(releases, "Gizmo86-v*-rc.*-win-x64")
            .Select(path => (path, match: System.Text.RegularExpressions.Regex.Match(
                Path.GetFileName(path), @"-rc\.(\d+)-win-x64$")))
            .Where(x => x.match.Success)
            .OrderByDescending(x => int.Parse(x.match.Groups[1].Value))
            .FirstOrDefault();
        if (latest.path == null) Assert.Skip("No local release candidates.");
        string archive = Path.Combine(latest.path, Path.GetFileName(latest.path) + ".zip");
        const string helper = "Data/gizmo86-d3d9-shim.dll";
        if (File.Exists(archive))
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(archive);
            var entry = Assert.Single(zip.Entries, e => e.FullName == helper);
            Assert.InRange(entry.Length, 1L, 16L * 1024 * 1024);
            using var source = entry.Open();
            using var output = File.Create(ShimSource);
            source.CopyTo(output);
        }
        else File.Copy(Path.Combine(latest.path, "Desktop", helper), ShimSource, true);

        Assert.True(Install(DisplayModes.All[0]).Success);
        File.WriteAllText(ShimSource, "next-build-fixture");
        var upgrade = OwnedDisplayPreparation.PrepareKnownRuntimeUpgrade(GameDirectory, ShimSource, RecoveryRoot);
        Assert.True(upgrade != null, $"Review the shipped helper in {Path.GetFileName(latest.path)} before the next release. Verify its hash and register it in PriorHelperRelease.");
    }

    private void StageKnownPriorHelper()
    {
        string? prior = Environment.GetEnvironmentVariable("GIZMO86_PRIOR_HELPER_FIXTURE");
        if (string.IsNullOrEmpty(prior))
            Assert.Skip("Set GIZMO86_PRIOR_HELPER_FIXTURE to a recognized RC186, RC187 or RC188 shipped display helper.");
        File.Copy(prior, ShimSource, overwrite: true);
    }

    private static GameSettingsDraft Draft() => new(
        new GameGraphicsOptions(false, false, false), 60,
        new DisplayModeChoice("Native", 0, 0, "auto", true), VideoScalingMode.Fit);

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
