namespace Gizmo86.Core.GameSettings;

/// <summary>Applies a profile's display-helper files only when display overrides are opted in.</summary>
public static class ProfileDisplayLaunchPreparation
{
    public sealed record Result(bool Success, OwnedDisplayPreparation? Files, string Message);

    /// <summary>
    /// Apply-now still requires an ownership preflight. A launch needs it only if this profile
    /// explicitly opts into display settings; default and controls-only launches do not inspect,
    /// install, or rewrite files beside the game executable.
    /// </summary>
    public static bool RequiresOwnershipPreflight(bool isLaunch, bool displayOverridesEnabled) =>
        !isLaunch || displayOverridesEnabled;

    /// <summary>
    /// Stages and verifies the helper transaction before native display settings are applied.
    /// A fresh game folder is supported; foreign or externally changed files are rejected intact.
    /// </summary>
    public static Result PrepareForLaunch(bool displayOverridesEnabled, GameSettingsDraft draft,
        string gameDirectory, string shimSource, string recoveryRoot)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (!displayOverridesEnabled)
            return new(true, null, "No display override is selected; the game's display files were left alone.");

        OwnedDisplayPreparation? files = null;
        try
        {
            files = OwnedDisplayPreparation.Prepare(gameDirectory, shimSource, draft.Resolution,
                draft.VideoScaling, recoveryRoot, draft.Presentation, draft.FovScale, draft.SkipIntro,
                draft.ModernHudCorners, draft.ShowFpsCounter, draft.FrameLimitFps, draft.VSync,
                draft.WireframeMode, draft.EffectorDebugDraw, draft.FreeCameraExperiment,
                draft.InstanceBoundsDebug, draft.SkipAllCutscenes, draft.EngineTickRate);
            files.Commit();

            if (!DisplayShim.Inspect(gameDirectory).IsInstalled ||
                !DisplayShim.HasWindowedConfiguration(gameDirectory))
                throw new IOException("The staged display helper could not be verified.");

            return new(true, files, "The profile display helper is staged and verified.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or InvalidOperationException or ArgumentException or
            System.Text.Json.JsonException)
        {
            DisplayShimOutcome? rollback = files?.Rollback();
            string rollbackMessage = rollback is null || rollback.Success
                ? " Previous display files were preserved or restored."
                : $" Display-file rollback needs attention: {rollback.Message}";
            return new(false, null, $"Could not prepare profile display settings: {error.Message}{rollbackMessage}");
        }
    }
}
