namespace Gizmo86.Core.GameSettings;

/// <summary>
/// Values Restore defaults may stage, each with its provenance. Only values measured
/// through the game's own Configuration Utility (or named as Gizmo-owned) belong here;
/// anything else must stay untouched and must not be guessed.
/// </summary>
public static class GameSettingsDefaults
{
    /// <summary>
    /// The value the launcher's own <c>Revert to Defaults</c> writes for the far clip
    /// distance: 50. Measured 2026-10-07 by driving the real dialog and diffing
    /// <c>HKCU\...\Settings\distance</c> (probe: docs/RUNTIME-REVERT-DEFAULTS.md).
    /// </summary>
    public const int Distance = 50;

    /// <summary>
    /// The registry resolution index <c>Revert to Defaults</c> writes: 0, which is the
    /// launcher's <c>Low (640 x 480)</c> entry. Same 2026-10-07 probe.
    /// </summary>
    public const int ResolutionIndex = 0;

    /// <summary>
    /// The video scaling the accepted display helper defaults to. This is a Gizmo-owned
    /// choice, not a value the original game exposes: keep the two labels distinct.
    /// </summary>
    public const VideoScalingMode VideoScaling = VideoScalingMode.Fit;

    /// <summary>Gizmo's default keeps the HUD toward the screen corners on widescreen displays.</summary>
    public const bool ModernHudCorners = true;

    /// <summary>Keep the experimental FPS overlay off by default after a runtime crash.</summary>
    public const bool ShowFpsCounter = false;

    /// <summary>
    /// No proven original default exists for the graphics <c>options</c> word. The
    /// 2026-10-07 probe observed <c>Revert to Defaults</c> preserving the current
    /// checkbox state (options=318 stayed 318), so this word is deliberately absent
    /// from the restore scope. Restore defaults must report that boundary.
    /// </summary>
    public static string GraphicsBoundaryText =>
        "Graphics checkboxes and distance-clipping are unchanged: the game's Revert does not reset them, so no original default is proven.";
}
