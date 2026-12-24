using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Gizmo86.Core.GameSettings;

/// <summary>
/// Reads the game's settings from the registry key the game itself uses:
/// <c>HKCU\Software\Aspyr Media\PITFALL The Lost Expedition</c>.
/// </summary>
/// <remarks>
/// The game keeps its settings in the registry and nowhere else — the install contains
/// no INI, no config file and no user directory. <c>Settings\resolution</c> and
/// <c>Settings\options</c> were decoded by driving the game's own Configuration Utility
/// (<c>Start.exe</c>) and diffing this key; see docs/GAME-RUNTIME.md.
///
/// This store handles reads only. Reversible writes are centralized in
/// <see cref="AspyrGameSettingsWriter"/> and <see cref="GameSettingsApplication"/>,
/// which capture existing values, verify the written state, and restore on failure.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class AspyrGameSettingsStore : IGameSettingsStore
{
    public const string SettingsKeyPath =
        @"Software\Aspyr Media\PITFALL The Lost Expedition\Settings";

    public const string InstallKeyPath =
        @"Software\Aspyr Media\PITFALL The Lost Expedition\Install";

    private const int BindingCount = 20;

    /// <summary>
    /// Reads the game's own key by default. The path is a parameter so the writer's
    /// read-back verification can be tested against a temporary key instead of the user's
    /// real settings - the behaviour that matters most is that a write preserves bits
    /// nobody has decoded, and a fake store would agree with whatever the code did, which
    /// is the thing under test.
    /// </summary>
    public AspyrGameSettingsStore(string? settingsKeyPath = null, string? installKeyPath = null)
    {
        SettingsPath = settingsKeyPath ?? SettingsKeyPath;
        InstallPath = installKeyPath ?? InstallKeyPath;
    }

    public string SettingsPath { get; }
    public string InstallPath { get; }

    public GameSettingsRead Read()
    {
        if (!OperatingSystem.IsWindows())
            return GameSettingsRead.Unsupported("Reading the game's settings needs Windows.");

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsPath);
            if (key is null)
            {
                return GameSettingsRead.Failed(
                    "The game's settings were not found. Start the game once, then reopen this page.");
            }

            int resolution = ReadInt(key, "resolution");
            int options = ReadInt(key, "options");
            int distance = ReadInt(key, "distance");
            string gamepadDevice = ReadString(key, "pad0");

            var keyboard = new int[BindingCount];
            var gamepad = new int[BindingCount];
            for (int i = 0; i < BindingCount; i++)
            {
                keyboard[i] = ReadInt(key, $"k0_{i}");
                gamepad[i] = ReadInt(key, $"gp0_{i}");
            }

            var snapshot = new GameSettingsSnapshot(
                ResolutionIndex: resolution,
                Resolution: GameSettingsVocabulary.DecodeResolution(resolution, out bool known),
                ResolutionIsKnown: known,
                Options: options,
                Graphics: GameGraphicsOptions.FromBits(options),
                UndecodedOptionBits: GameSettingsVocabulary.UndecodedBits(options),
                Distance: distance,
                KeyboardBindings: keyboard,
                GamepadBindings: gamepad,
                GamepadDevice: gamepadDevice);

            return GameSettingsRead.Success(snapshot);
        }
        catch (System.Security.SecurityException)
        {
            return GameSettingsRead.Failed(
                "Windows refused access to the game's settings.");
        }
        catch (System.IO.IOException)
        {
            return GameSettingsRead.Failed("The game's settings could not be read.");
        }
    }

    /// <summary>
    /// The folder the game is installed in, from the game's own <c>Install\path</c>
    /// value. This is how the app finds the game without asking the user to pick it.
    /// </summary>
    public GameInstallLocation? ReadInstallLocation()
    {
        if (!OperatingSystem.IsWindows()) return null;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(InstallPath);
            if (key?.GetValue("path") is not string path || string.IsNullOrWhiteSpace(path))
                return null;

            var root = Environment.ExpandEnvironmentVariables(path.Trim());
            return GameInstallLocation.FromRoot(root);
        }
        catch (System.Security.SecurityException)
        {
            return null;
        }
        catch (System.IO.IOException)
        {
            return null;
        }
    }

    // A missing value reads as 0 rather than throwing: the key holds a fixed set of
    // names, and showing a 0 for one that is absent is more useful than refusing to
    // show the settings at all. Which values were present is recorded in docs.
    private static int ReadInt(RegistryKey key, string name)
    {
        object? value = key.GetValue(name);
        return value switch
        {
            int i => i,
            long l => unchecked((int)l),
            _ => 0,
        };
    }

    private static string ReadString(RegistryKey key, string name) =>
        key.GetValue(name) as string ?? string.Empty;
}
