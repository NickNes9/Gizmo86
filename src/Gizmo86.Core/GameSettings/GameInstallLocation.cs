namespace Gizmo86.Core.GameSettings;

/// <summary>
/// Where the game is installed, and which folder inside it the shim belongs in.
/// </summary>
/// <remarks>
/// Discovered from the game's own <c>Install\path</c> registry value, which the game
/// writes. That is what lets a non-technical user be spared a folder picker, and it is
/// why the desktop app needs no game-location setting at all.
/// </remarks>
public sealed record GameInstallLocation(string Root, string GameDirectory, bool IsPlausible)
{
    public const string ExecutableName = "PITFALL The Lost Expedition.exe";

    /// <summary>
    /// Resolves an install root to the folder holding the executable, accepting either
    /// the root or its <c>Game</c> subfolder, matching GameInstallScanner.
    /// </summary>
    public static GameInstallLocation FromRoot(string root)
    {
        var full = Path.GetFullPath(root);
        var gameDirectory = File.Exists(Path.Combine(full, ExecutableName))
            ? full
            : Path.Combine(full, "Game");

        // Plausibility is about the folder we resolved *to*, not the one we were given.
        // Checking the root instead reports "no game" for every normal install, because a
        // normal install's root has no executable in it - the executable is one level down.
        var plausible = File.Exists(Path.Combine(gameDirectory, ExecutableName))
                        && Directory.Exists(gameDirectory);

        return new GameInstallLocation(full, gameDirectory, plausible);
    }
}