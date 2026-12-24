using System.Text;

namespace Gizmo86.Core.GameSettings;

/// <summary>
/// Installs and removes the display shim next to the game executable.
/// </summary>
/// <remarks>
/// The contract this class keeps, and the reason it exists as a separate type rather
/// than being inlined in the view model:
///
/// <list type="bullet">
/// <item>It adds files and never modifies one. Disabling deletes exactly what was added
/// and nothing else, so the install returns to the state it was found in.</item>
/// <item>It never touches anything under <c>Game\data</c>, and never touches the
/// executable itself. The registry key is read for the install path and never written.</item>
/// <item>Every failure is reported as a sentence a user can act on. "Needs administrator"
/// and "your antivirus removed the file" are the two that will actually happen.</item>
/// </list>
///
/// The shim is a DLL that loads beside a game executable, which is textually the shape
/// of malware. That is a real cost of this approach and the status text says so rather
/// than hiding it: an unsigned proxy DLL can be quarantined, and the honest response is
/// to name the file and explain it.
/// </remarks>
public static class DisplayShim
{
    public const string ShimFileName = "d3d9.dll";
    public const string ConfigFileName = "gizmo86-d3d9.ini";
    public const string LogFileName = "gizmo86-d3d9.log";

    /// <summary>
    /// What the shim is called inside the application's own output. It ships as a
    /// separate named file so installing is a copy of a known file and not a search.
    /// </summary>
    public const string PackagedShimFileName = "gizmo86-d3d9-shim.dll";

    public static string ShimPath(string gameDirectory) =>
        Path.Combine(gameDirectory, ShimFileName);

    public static string ConfigPath(string gameDirectory) =>
        Path.Combine(gameDirectory, ConfigFileName);

    public static string LogPath(string gameDirectory) =>
        Path.Combine(gameDirectory, LogFileName);

    /// <summary>
    /// Reads the current state without changing anything. Safe to call at any time, and
    /// the page calls it on open so the status is never a guess.
    /// </summary>
    public static DisplayShimStatus Inspect(string gameDirectory)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory))
            return new DisplayShimStatus(DisplayShimState.NoGame, "No game folder was found.", null);

        if (!Directory.Exists(gameDirectory))
            return new DisplayShimStatus(DisplayShimState.NoGame, "The game folder is not there.", null);

        if (!File.Exists(Path.Combine(gameDirectory, GameInstallLocation.ExecutableName)))
        {
            return new DisplayShimStatus(
                DisplayShimState.NoGame,
                "That folder does not contain the game's executable.",
                gameDirectory);
        }

        bool shim = File.Exists(ShimPath(gameDirectory));
        bool config = File.Exists(ConfigPath(gameDirectory));

        if (shim && config)
        {
            var mode = ReadMode(gameDirectory);
            return new DisplayShimStatus(
                DisplayShimState.Installed,
                mode is null ? "Modern graphics are on." : Describe(mode),
                gameDirectory);
        }

        if (config && !shim)
        {
            return new DisplayShimStatus(
                DisplayShimState.Quarantined,
                "The display settings are switched on but d3d9.dll is missing. Your antivirus " +
                "most likely removed it — this file loads beside a game, which is the shape " +
                "antivirus software is trained to block. Re-allow the file, or switch the " +
                "setting off to tidy up.",
                gameDirectory);
        }

        if (shim && !config)
        {
            return new DisplayShimStatus(
                DisplayShimState.Incomplete,
                "d3d9.dll is present but its settings file is missing, so it would do nothing. " +
                "Switch the setting off and on again.",
                gameDirectory);
        }

        return new DisplayShimStatus(
            DisplayShimState.NotInstalled,
            "Windowed mode and extra resolutions are off. The game runs as the 2004 release did.",
            gameDirectory);
    }

    /// <summary>
    /// Installs the shim and writes its settings. Adds two files; touches nothing else.
    /// </summary>
    public static DisplayShimOutcome Install(string gameDirectory, string shimSourcePath, DisplayModeChoice mode,
        VideoScalingMode videoScalingMode = VideoScalingMode.Fit, bool skipIntro = false,
        bool modernHudCorners = false, bool showFpsCounter = false, int frameLimitFps = 0, bool vSync = true,
        bool skipAllCutscenes = false, string? recoveryRoot = null)
    {
        OwnedDisplayPreparation? prepared = null;
        try
        {
            string resolvedRecoveryRoot = string.IsNullOrWhiteSpace(recoveryRoot)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86", "backup")
                : Path.GetFullPath(recoveryRoot);
            prepared = OwnedDisplayPreparation.Prepare(gameDirectory, shimSourcePath, mode, videoScalingMode,
                resolvedRecoveryRoot, skipIntro: skipIntro, modernHudCorners: modernHudCorners,
                showFpsCounter: showFpsCounter, frameLimitFps: frameLimitFps, vSync: vSync,
                skipAllCutscenes: skipAllCutscenes);
            prepared.Commit();
            prepared.Complete();
            return DisplayShimOutcome.Ok($"Modern graphics are on. {Describe(mode)} Start the game to see it.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Text.Json.JsonException)
        {
            DisplayShimOutcome? restored = prepared?.Rollback();
            return DisplayShimOutcome.Failed(ex.Message + (restored?.Success == false ? " " + restored.Message : ""));
        }
    }

    /// <summary>
    /// Removes the shim and its settings, plus the log if one was written. Deletes only
    /// the three files this class creates.
    /// </summary>
    /// <summary>
    /// Removes the shim, its settings and its log, and deletes only files that are provably
    /// this application's own: the DLL must be byte-identical to the packaged helper and the
    /// settings file must carry Gizmo's own header. A foreign or externally changed file is
    /// left alone and reported, because deleting by filename is how someone else's DLL goes
    /// missing.
    /// </summary>
    public static DisplayShimOutcome Remove(string gameDirectory, string shimSourcePath = "")
    {
        string shimPath = ShimPath(gameDirectory), configPath = ConfigPath(gameDirectory);
        if (!File.Exists(shimPath) && !File.Exists(configPath))
            return DisplayShimOutcome.Ok("Nothing to remove.");
        if (File.Exists(shimPath) &&
            (!File.Exists(shimSourcePath) || !File.ReadAllBytes(shimPath).AsSpan().SequenceEqual(File.ReadAllBytes(shimSourcePath))))
            return DisplayShimOutcome.Failed("A different display helper is present. It was preserved; remove it yourself if you want it gone.");
        if (File.Exists(configPath) &&
            !Encoding.UTF8.GetString(File.ReadAllBytes(configPath)).StartsWith("# Written by Gizmo 86.", StringComparison.Ordinal))
            return DisplayShimOutcome.Failed("These display settings were not written by Gizmo 86. They were preserved.");
        File.Delete(shimPath);
        File.Delete(configPath);
        if (File.Exists(LogPath(gameDirectory))) File.Delete(LogPath(gameDirectory));
        return DisplayShimOutcome.Ok("The display helper was removed. The game runs as it did before.");
    }

    /// <summary>
    /// The config the shim reads. No INI parser is needed for four integer keys, and
    /// the shim's own reader is a plain key=value loop, so the two cannot drift apart in
    /// a way a richer format would allow.
    /// </summary>
    public static string RenderConfig(DisplayModeChoice mode) =>
        RenderConfig(mode, VideoScalingMode.Fit);

    public static string RenderConfig(DisplayModeChoice mode, VideoScalingMode videoScalingMode) =>
        RenderConfig(mode, videoScalingMode, PresentationMode.Windowed, 1.0f, false, true);

    // The optional view multiplier the display helper understands. 1.0 keeps the game's own
    // field of view; the range mirrors the helper's own 0.5..2.0 guard. Measured: 1.2 turns the
    // engine's 50 degrees into 58.46 (docs/RUNTIME-ASPECT-FOV.md).
    public const float MinimumFovScale = 0.5f, MaximumFovScale = 2.0f;

    // Windowed mode keeps the accepted bordered window at the chosen size. Borderless
    // fullscreen reuses the same accepted windowed renderer (D3D9 windowed device), but
    // the window covers the monitor with no chrome and the backbuffer follows the
    // monitor, so 0/0 asks the shim to resolve them to its current mode.
    public static string RenderConfig(DisplayModeChoice mode, VideoScalingMode videoScalingMode,
        PresentationMode presentationMode, float fovScale = 1.0f, bool skipIntro = false,
        bool modernHudCorners = true, bool showFpsCounter = false, int frameLimitFps = 0,
        bool vSync = true, bool wireframeMode = false, bool effectorDebugDraw = false,
        bool freeCameraExperiment = false, bool instanceBoundsDebug = false, bool skipAllCutscenes = false, int engineTickRate = 0) =>
        $"""
        # Written by Gizmo 86. Read by gizmo86-d3d9-shim.dll when the game starts.
        # Delete this file, or use the app, to go back to the game's own behaviour.
        windowed=1
        fullscreen={(presentationMode == PresentationMode.BorderlessFullscreen ? "borderless" : "off")}
        width={(presentationMode == PresentationMode.BorderlessFullscreen ? 0 : mode.Width)}
        height={(presentationMode == PresentationMode.BorderlessFullscreen ? 0 : mode.Height)}
        log=1
        engine_display=1
        camera_aspect=1
        fov_scale={fovScale.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}
        ui_scale=1
        hud_position={(modernHudCorners ? "modern" : "original")}
        # Accepted HudRefreshStable profile: scoped direct HUD positioning plus cached replay.
        performance_baseline=0
        hud_cached_replay=1
        hud_cached_replay_list=1
        hud_cached_matrix=1
        hud_matrix_enqueue=1
        hud_matrix_scoped_only=1
        hud_replay_fast=1
        hud_position_version=2
        video_scaling={videoScalingMode.ToString().ToLowerInvariant()}
        skip_intro={(skipIntro ? 1 : 0)}
        skip_all_cutscenes={(skipAllCutscenes ? 1 : 0)}
        fps_counter={(showFpsCounter ? 1 : 0)}
        fps_limit={frameLimitFps}
        engine_tick_rate={engineTickRate}
        vsync={(vSync ? 1 : 0)}
        frame_counter=1
        wireframe_mode={(wireframeMode ? 1 : 0)}
        effector_debug_draw={(effectorDebugDraw ? 1 : 0)}
        free_camera_experiment={(freeCameraExperiment ? 1 : 0)}
        # The candidate instance AABB overlay is not collision geometry and is disabled.
        instance_bounds_debug=0

        """;


    /// <summary>The view multiplier the helper was last given, or 1.0 when it has none.</summary>
    public static float ReadFovScale(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return 1.0f;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2) continue;
            if (pair[0].Equals("fov_scale", StringComparison.OrdinalIgnoreCase) &&
                float.TryParse(pair[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float scale) &&
                scale >= MinimumFovScale && scale <= MaximumFovScale)
                return scale;
        }
        return 1.0f;
    }
    public static PresentationMode ReadPresentationMode(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return PresentationMode.Windowed;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2) continue;
            if (pair[0].Equals("fullscreen", StringComparison.OrdinalIgnoreCase) &&
                pair[1].Equals("borderless", StringComparison.OrdinalIgnoreCase))
                return PresentationMode.BorderlessFullscreen;
        }
        return PresentationMode.Windowed;
    }

    public static VideoScalingMode ReadVideoScalingMode(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return VideoScalingMode.Fit;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2) continue;
            if (pair[0].Equals("video_scaling", StringComparison.OrdinalIgnoreCase) &&
                Enum.TryParse(pair[1], ignoreCase: true, out VideoScalingMode mode)) return mode;
            if (pair[0].Equals("video_crop", StringComparison.OrdinalIgnoreCase) && pair[1] == "1") return VideoScalingMode.Crop;
            if (pair[0].Equals("video_fit", StringComparison.OrdinalIgnoreCase) && pair[1] == "1") return VideoScalingMode.Fit;
        }
        return VideoScalingMode.Fit;
    }

    public static bool ReadSkipIntro(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return false;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("skip_intro", StringComparison.OrdinalIgnoreCase))
                return pair[1] == "1";
        }
        return false;
    }

    public static bool ReadSkipAllCutscenes(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return false;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("skip_all_cutscenes", StringComparison.OrdinalIgnoreCase))
                return pair[1] == "1";
        }
        return false;
    }

    public static bool ReadShowFpsCounter(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return GameSettingsDefaults.ShowFpsCounter;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("fps_counter", StringComparison.OrdinalIgnoreCase))
                return pair[1] == "1";
        }
        return GameSettingsDefaults.ShowFpsCounter;
    }

    public static bool ReadWireframeMode(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return false;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("wireframe_mode", StringComparison.OrdinalIgnoreCase))
                return pair[1] == "1";
        }
        return false;
    }

    public static bool ReadEffectorDebugDraw(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return false;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("effector_debug_draw", StringComparison.OrdinalIgnoreCase))
                return pair[1] == "1";
        }
        return false;
    }

    public static bool ReadInstanceBoundsDebug(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return false;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("instance_bounds_debug", StringComparison.OrdinalIgnoreCase))
                return pair[1] == "1";
        }
        return false;
    }
    public static bool ReadFreeCameraExperiment(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return false;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("free_camera_experiment", StringComparison.OrdinalIgnoreCase))
                return pair[1] == "1";
        }
        return false;
    }

    public static int ReadEngineTickRate(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return 0;
        foreach (string line in File.ReadLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("engine_tick_rate", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(pair[1], out int rate) && rate is >= 0 and <= 500)
                return rate;
        }
        return 0;
    }

    public static int ReadFrameLimitFps(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return 0;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("fps_limit", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(pair[1], out int fps) && fps is >= 1 and <= 240)
                return fps;
        }
        return 0;
    }

    public static bool ReadVSync(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return true;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("vsync", StringComparison.OrdinalIgnoreCase))
                return pair[1] != "0";
        }
        return true;
    }

    public static bool ReadModernHudCorners(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return true;
        string? value = null;
        int version = 0;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("hud_position", StringComparison.OrdinalIgnoreCase))
                value = pair[1];
            else if (pair.Length == 2 && pair[0].Equals("hud_position_version", StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(pair[1], out int parsedVersion))
                version = parsedVersion;
        }
        // Earlier Gizmo builds wrote "original" as their default. Adopt modern placement once,
        // then persist explicit Original/Modern choices with the version marker below.
        if (version < 2) return true;
        return value?.Equals("modern", StringComparison.OrdinalIgnoreCase) == true ||
               value?.Equals("modern_corners", StringComparison.OrdinalIgnoreCase) == true;
    }

    public static bool NeedsHudPositionMigration(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return true;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("hud_position_version", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(pair[1], out int version))
                return version < 2;
        }
        return true;
    }

    public static bool HasWindowedConfiguration(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return false;
        string? configured = null;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2 && pair[0].Equals("windowed", StringComparison.OrdinalIgnoreCase)) configured = pair[1];
        }
        return configured == "1";
    }

    /// <summary>
    /// Reads the mode back out of the installed settings, so the page can show what is
    /// actually configured rather than what was last selected in the UI.
    /// </summary>
    public static DisplayModeChoice? ReadMode(string gameDirectory)
    {
        string path = ConfigPath(gameDirectory);
        if (!File.Exists(path)) return null;

        int width = 0, height = 0;
        foreach (string line in File.ReadAllLines(path))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed[0] == '#') continue;
            int equals = trimmed.IndexOf('=');
            if (equals <= 0) continue;

            string key = trimmed[..equals].Trim();
            string value = trimmed[(equals + 1)..].Trim();
            if (!int.TryParse(value, out int number)) continue;

            switch (key.ToLowerInvariant())
            {
                case "width": width = number; break;
                case "height": height = number; break;
            }
        }

        if (width <= 0 || height <= 0) return DisplayModes.All[0]; // native
        string label = $"{width} x {height}";
        return DisplayModes.All.FirstOrDefault(m => m.Label == label)
            ?? new DisplayModeChoice(label, width, height, "custom", IsNative: false);
    }

    private static string Describe(DisplayModeChoice mode) =>
        mode.IsNative
            ? "The game runs in a window at your display's own resolution."
            : $"The game runs in a {mode.Label} window.";
}

public enum PresentationMode
{
    Windowed,
    BorderlessFullscreen
}

public enum VideoScalingMode
{
    Fit,
    Crop,
    Stretch
}

/// <summary>The states the shim can be in, as a user would understand them.</summary>
public enum DisplayShimState
{
    /// <summary>No game folder, or the folder has no game executable in it.</summary>
    NoGame,
    NotInstalled,
    Installed,

    /// <summary>Settings present but the DLL gone: almost always antivirus.</summary>
    Quarantined,

    /// <summary>DLL present but settings missing, so it would sit there doing nothing.</summary>
    Incomplete,
}

public sealed record DisplayShimStatus(DisplayShimState State, string Message, string? GameDirectory)
{
    public bool IsInstalled => State == DisplayShimState.Installed;
}

public sealed record DisplayShimOutcome(bool Success, string Message)
{
    public static DisplayShimOutcome Ok(string message) => new(true, message);
    public static DisplayShimOutcome Failed(string message) => new(false, message);
}



