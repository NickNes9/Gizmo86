namespace Gizmo86.Core.GameSettings;

/// <summary>
/// One of the five resolutions the game's own Configuration Utility offers.
/// </summary>
/// <param name="Name">The game's own label, verbatim.</param>
public sealed record GameResolution(string Name, int Width, int Height)
{
    // Just the name: every name in the table already carries its own dimensions
    // ("Extreme (1600 x 1200)"), so appending them again produced
    // "Extreme (1600 x 1200) (1600 x 1200)" on the page.
    public override string ToString() => Name;
}

/// <summary>
/// The three graphics toggles the game exposes, under the names the Configuration
/// Utility gives them. Each is an independent bit of the <c>options</c> value; they
/// are not a mode list and they do not imply one another.
/// </summary>
public sealed record GameGraphicsOptions(
    bool FullScreenAntiAliasing,
    bool DetailedShadows,
    bool HiResWater)
{
    public static GameGraphicsOptions FromBits(int options) => new(
        FullScreenAntiAliasing: (options & GameSettingsVocabulary.OptionFullScreenAntiAliasing) != 0,
        DetailedShadows: (options & GameSettingsVocabulary.OptionDetailedShadows) != 0,
        HiResWater: (options & GameSettingsVocabulary.OptionHiResWater) != 0);
}

/// <summary>
/// The game's graphics vocabulary, decoded from values rather than guessed.
///
/// Every member here was measured on 2026-10-02 against the installed PC game by
/// driving the Configuration Utility and diffing the registry, restoring the key and
/// proving the restore by export hash after every change. The sources are
/// <c>HKCU\Software\Aspyr Media\PITFALL The Lost Expedition\Settings</c> and the
/// utility at <c>Start.exe</c>; see docs/GAME-RUNTIME.md.
/// </summary>
public static class GameSettingsVocabulary
{
    // options bits. Measured, not inferred: each was toggled in the game's own
    // utility and the resulting registry value diffed.
    public const int OptionDetailedShadows = 1 << 1;           // 0x02
    public const int OptionHiResWater = 1 << 4;                // 0x10
    public const int OptionFullScreenAntiAliasing = 1 << 5;    // 0x20

    /// <summary>
    /// The resolution table, indexed by the <c>resolution</c> value. Five entries, and
    /// five is all there is: <c>resolution=6</c> was tried and the utility still offered
    /// only these. A windowed mode or a custom size cannot come from this setting.
    /// </summary>
    public static readonly IReadOnlyList<GameResolution> Resolutions =
    [
        new GameResolution("Low (640 x 480)", 640, 480),
        new GameResolution("Medium (800 x 600)", 800, 600),
        new GameResolution("High (1024 x 768)", 1024, 768),
        new GameResolution("Very High (1280 x 1024)", 1280, 1024),
        new GameResolution("Extreme (1600 x 1200)", 1600, 1200),
    ];

    public static int KnownResolutionCount => Resolutions.Count;

    /// <summary>
    /// Decodes a <c>resolution</c> value. An index the table does not cover is reported
    /// honestly as unknown rather than clamped or thrown, because the page's job is to
    /// show what the game actually holds.
    /// </summary>
    public static GameResolution DecodeResolution(int index, out bool known)
    {
        if (index >= 0 && index < Resolutions.Count)
        {
            known = true;
            return Resolutions[index];
        }

        known = false;
        return new GameResolution($"Unrecognised ({index})", 0, 0);
    }

    /// <summary>
    /// True when the value carries bits this design has not decoded. The page lists
    /// these rather than pretending the whole word is understood, and a future write
    /// would have to preserve them.
    /// </summary>
    public static int UndecodedBits(int options) =>
        options & ~(OptionDetailedShadows | OptionHiResWater | OptionFullScreenAntiAliasing);
}