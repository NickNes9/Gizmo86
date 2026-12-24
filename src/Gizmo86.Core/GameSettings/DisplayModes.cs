namespace Gizmo86.Core.GameSettings;

/// <summary>
/// One selectable display mode.
/// </summary>
/// <param name="Width">0 means the adapter's current mode, resolved by the shim at run time.</param>
public sealed record DisplayModeChoice(
    string Label,
    int Width,
    int Height,
    string AspectLabel,
    bool IsNative)
{
    public int IsNativeWidth => Width;
}

/// <summary>
/// The display modes offered for the game.
/// </summary>
/// <remarks>
/// The game's own settings offer five resolutions and no windowed mode; both are
/// unreachable from there and are supplied by the shim instead. See docs/GAME-RUNTIME.md.
///
/// <see cref="IsVerified(DisplayModeChoice)"/> distinguishes modes that were actually
/// confirmed in the game from modes that are merely offered by the UI.
/// </remarks>
public static class DisplayModes
{
    /// <summary>
    /// The aspect the game's art is built for. Anything wider is rendered into a wider
    /// backbuffer, and the engine may letterbox rather than fill it.
    /// </summary>
    public const string NativeAspectLabel = "4:3";

    public static readonly IReadOnlyList<DisplayModeChoice> All =
    [
        // Resolved by the shim from the adapter's current mode, so this entry is right on
        // any machine rather than on the one it was written on.
        new("Native (this display)", 0, 0, "auto", IsNative: true),

        // 4:3 - the game's own aspect, so nothing is letterboxed.
        new("640 x 480", 640, 480, "4:3", false),
        new("800 x 600", 800, 600, "4:3", false),
        new("1024 x 768", 1024, 768, "4:3", IsNative: false),
        new("1280 x 1024", 1280, 1024, "5:4", false),
        new("1600 x 1200", 1600, 1200, "4:3", false),

        // 16:9
        new("1280 x 720", 1280, 720, "16:9", false),
        new("1366 x 768", 1366, 768, "16:9", false),
        new("1600 x 900", 1600, 900, "16:9", false),
        new("1920 x 1080", 1920, 1080, "16:9", false),
        new("2560 x 1080", 2560, 1080, "21:9", false),
        new("2560 x 1440", 2560, 1440, "16:9", false),
        new("3440 x 1440", 3440, 1440, "21:9", false),
        new("3840 x 1080", 3840, 1080, "32:9", false),
        new("3840 x 2160", 3840, 2160, "16:9", false),
        new("5120 x 2160", 5120, 2160, "32:9", false),

        // 16:10
        new("1280 x 800", 1280, 800, "16:10", false),
        new("1440 x 900", 1440, 900, "16:10", false),
        new("1600 x 1000", 1600, 1000, "16:10", false),
        new("1680 x 1050", 1680, 1050, "16:10", false),
        new("1920 x 1200", 1920, 1200, "16:10", false),
        new("2560 x 1600", 2560, 1600, "16:10", false),
        new("2880 x 1800", 2880, 1800, "16:10", false),

        // A 16:10 laptop panel, kept as an explicit entry as well as being what
        // "Native" resolves to on this machine.
        new("3200 x 2000", 3200, 2000, "16:10", false),
    ];

    /// <summary>Native mode first, then fixed sizes in ascending width and height order.</summary>
    public static IReadOnlyList<DisplayModeChoice> SelectionOrder { get; } =
    [
        All[0],
        .. All.Skip(1).OrderBy(mode => mode.Width).ThenBy(mode => mode.Height),
    ];

    /// <summary>
    /// Modes confirmed by running the game on 2026-10-02 with the shim installed, each
    /// returning a created device (hr=0x00000000) and rendering. This is exactly the set
    /// that was run and nothing more. The rest — including 3840x2160 and 3200x2000 as an
    /// explicit entry — are offered but untested, and listing them here without having run
    /// them would be a promise dressed as a measurement.
    /// </summary>
    public static IReadOnlySet<string> VerifiedLabels { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "1024 x 768", "1280 x 720", "1280 x 1024", "1366 x 768",
        "1600 x 1200", "1920 x 1080", "2560 x 1440", "2560 x 1600",
    };

    public static bool IsVerified(DisplayModeChoice choice) =>
        choice.IsNative || VerifiedLabels.Contains(choice.Label);

    /// <summary>True when the engine's 4:3 art will be letterboxed rather than fill the window.</summary>
    public static bool MayLetterbox(DisplayModeChoice choice) =>
        choice.Width > 0 && choice.AspectLabel != NativeAspectLabel;

    /// <summary>
    /// True when the mode is larger than the display it would open on. The shim does not
    /// stop this: the device is created and the window is genuinely that size, which on a
    /// smaller screen means the window hangs off the edges and has to be dragged back.
    /// Worth a warning rather than a refusal, since a 4K mode on a laptop is a plausible
    /// thing to want to render and capture.
    /// </summary>
    public static bool ExceedsDisplay(DisplayModeChoice choice, int displayWidth, int displayHeight) =>
        choice.Width > displayWidth || choice.Height > displayHeight;
}
