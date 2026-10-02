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
        var withExe = File.Exists(Path.Combine(full, ExecutableName));
        var gameDirectory = withExe ? full : Path.Combine(full, "Game");
        return new GameInstallLocation(full, gameDirectory, withExe && Directory.Exists(gameDirectory));
    }
}