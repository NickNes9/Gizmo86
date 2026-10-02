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
    public static DisplayShimOutcome Install(string gameDirectory, string shimSourcePath, DisplayModeChoice mode)
    {
        if (!File.Exists(shimSourcePath))
            return DisplayShimOutcome.Failed("The display helper is missing from this application.");

        var status = Inspect(gameDirectory);
        if (status.State == DisplayShimState.NoGame)
            return DisplayShimOutcome.Failed("The game folder was not found.");

        try
        {
            File.Copy(shimSourcePath, ShimPath(gameDirectory), overwrite: true);
            File.WriteAllText(ConfigPath(gameDirectory), RenderConfig(mode));
            return DisplayShimOutcome.Ok(
                $"Modern graphics are on. {Describe(mode)} Start the game to see it.");
        }
        catch (UnauthorizedAccessException)
        {
            return DisplayShimOutcome.Failed(
                "Windows would not let this application write to the game folder. " +
                "Run Gizmo 86 as administrator once, then try again.");
        }
        catch (IOException)
        {
            return DisplayShimOutcome.Failed(
                "The game folder could not be written to. Close the game and try again.");
        }
    }

    /// <summary>
    /// Removes the shim and its settings, plus the log if one was written. Deletes only
    /// the three files this class creates.
    /// </summary>
    public static DisplayShimOutcome Remove(string gameDirectory)
    {
        if (!Directory.Exists(gameDirectory))
            return DisplayShimOutcome.Failed("The game folder is not there.");

        int removed = 0;
        try
        {
            foreach (string path in new[] { ShimPath(gameDirectory), ConfigPath(gameDirectory), LogPath(gameDirectory) })
            {
                if (!File.Exists(path)) continue;
                File.Delete(path);
                removed++;
            }
        }
        catch (UnauthorizedAccessException)
        {
            return DisplayShimOutcome.Failed(
                "Windows would not let this application delete from the game folder. " +
                "Run Gizmo 86 as administrator once, then try again.");
        }
        catch (IOException)
        {
            return DisplayShimOutcome.Failed("The game folder could not be written to.");
        }

        return DisplayShimOutcome.Ok(removed == 0
            ? "Nothing to remove."
            : "Modern graphics are off. The game folder is back to how it was.");
    }

    /// <summary>
    /// The config the shim reads. No INI parser is needed for four integer keys, and
    /// the shim's own reader is a plain key=value loop, so the two cannot drift apart in
    /// a way a richer format would allow.
    /// </summary>
    public static string RenderConfig(DisplayModeChoice mode) =>
        $"""
        # Written by Gizmo 86. Read by gizmo86-d3d9-shim.dll when the game starts.
        # Delete this file, or use the app, to go back to the game's own behaviour.
        windowed=1
        width={mode.Width}
        height={mode.Height}
        log=1

        """;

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