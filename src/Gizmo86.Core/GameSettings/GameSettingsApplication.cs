namespace Gizmo86.Core.GameSettings;

public sealed record GameSettingsDraft(GameGraphicsOptions Graphics, int Distance,
    DisplayModeChoice Resolution, VideoScalingMode VideoScaling,
    PresentationMode Presentation = PresentationMode.Windowed,
    float FovScale = 1.0f,
    bool SkipIntro = false,
    IReadOnlyList<int>? KeyboardBindings = null,
    bool ModernHudCorners = true,
    bool ShowFpsCounter = false,
    IReadOnlyList<int>? GamepadBindings = null,
    string? GamepadDevice = null,
    int FrameLimitFps = 0,
    bool VSync = true,
    bool WireframeMode = false,
    bool EffectorDebugDraw = false,
    bool FreeCameraExperiment = false,
    bool InstanceBoundsDebug = false,
    bool SkipAllCutscenes = false, int EngineTickRate = 0);

/// <summary>One explicit Apply with rollback scoped to the state captured for that Apply.</summary>
public static class GameSettingsApplication
{
    public static GameSettingsWriteResult Apply(IGameSettingsWriter writer, GameSettingsDraft draft,
        string gameDirectory, string shimSource, string recoveryRoot)
    {
        if (!writer.SupportsCapturedRestore)
            return GameSettingsWriteResult.Failed("This settings writer does not support safe combined application.");
        GameSettingsWriteResult? validation = ValidateDraft(draft);
        if (validation is not null) return validation;

        OwnedDisplayPreparation? files = null;
        GameRegistryCapture? capture = null;
        bool registryAttempted = false;
        try
        {
            capture = writer.Capture();
            files = OwnedDisplayPreparation.Prepare(gameDirectory, shimSource, draft.Resolution,
                draft.VideoScaling, recoveryRoot, draft.Presentation, draft.FovScale, draft.SkipIntro,
                draft.ModernHudCorners, draft.ShowFpsCounter, draft.FrameLimitFps, draft.VSync,
                draft.WireframeMode, draft.EffectorDebugDraw, draft.FreeCameraExperiment, draft.InstanceBoundsDebug,
                draft.SkipAllCutscenes, draft.EngineTickRate);
            files.RecordRegistryCapture(capture);
            files.Commit();
            registryAttempted = true;
            RequireSuccess(writer.SetGraphicsOptions(draft.Graphics));
            RequireSuccess(writer.SetDistance(draft.Distance));
            if (draft.KeyboardBindings is not null)
                RequireSuccess(writer.SetKeyboardBindings(draft.KeyboardBindings));
            if (draft.GamepadDevice is not null)
                RequireSuccess(writer.SetGamepadDevice(draft.GamepadDevice));
            if (draft.GamepadBindings is not null)
                RequireSuccess(writer.SetGamepadBindings(draft.GamepadBindings));
            int index = Enumerable.Range(0, GameSettingsVocabulary.KnownResolutionCount)
                .FirstOrDefault(i => GameSettingsVocabulary.Resolutions[i].Width == draft.Resolution.Width &&
                    GameSettingsVocabulary.Resolutions[i].Height == draft.Resolution.Height, -1);
            if (!draft.Resolution.IsNative && index >= 0) RequireSuccess(writer.SetResolution(index));
            files.Complete();
            return GameSettingsWriteResult.Ok("Settings applied. Display and video changes take effect on the next launch.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException)
        {
            var recoveryErrors = new List<string>();
            if (registryAttempted && capture is not null)
            {
                try
                {
                    GameSettingsWriteResult restored = writer.RestoreCaptured(capture);
                    if (!restored.Success) recoveryErrors.Add(restored.Message);
                }
                catch (Exception rollbackEx) when (rollbackEx is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or InvalidOperationException)
                {
                    recoveryErrors.Add(rollbackEx.Message);
                }
            }
            if (files is not null)
            {
                DisplayShimOutcome restored = files.Rollback();
                if (!restored.Success) recoveryErrors.Add(restored.Message);
            }
            string state = recoveryErrors.Count == 0 ? "Previous settings were preserved or restored."
                : "Some changes could not be restored: " + string.Join(" ", recoveryErrors);
            return GameSettingsWriteResult.Failed($"Apply failed: {ex.Message} {state}");
        }
    }

    /// <summary>Validates the complete persisted draft before it can affect a game launch.</summary>
    public static GameSettingsWriteResult? ValidateDraft(GameSettingsDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Distance < GameSettingsVocabulary.DistanceMinimum ||
            draft.Distance > GameSettingsVocabulary.DistanceMaximum)
            return GameSettingsWriteResult.Failed("Distance must be between 1 and 100.");
        if (!draft.Resolution.IsNative && (draft.Resolution.Width < 320 || draft.Resolution.Height < 240 ||
            draft.Resolution.Width > 16384 || draft.Resolution.Height > 16384))
            return GameSettingsWriteResult.Failed("Custom resolution must be between 320 × 240 and 16384 × 16384.");
        if (!Enum.IsDefined(draft.VideoScaling))
            return GameSettingsWriteResult.Failed("Choose a supported video scaling mode.");
        if (!Enum.IsDefined(draft.Presentation))
            return GameSettingsWriteResult.Failed("Choose a supported presentation mode.");
        if (!float.IsFinite(draft.FovScale) || draft.FovScale < DisplayShim.MinimumFovScale ||
            draft.FovScale > DisplayShim.MaximumFovScale)
            return GameSettingsWriteResult.Failed(
                $"FOV scale must be between {DisplayShim.MinimumFovScale:0.0} and {DisplayShim.MaximumFovScale:0.0}.");
        if (draft.FrameLimitFps is < 0 or > 240)
            return GameSettingsWriteResult.Failed("FPS limit must be off (0) or between 1 and 240.");
        if (draft.EngineTickRate is < 0 or > 500)
            return GameSettingsWriteResult.Failed("Engine rate must be Automatic or between 1 and 500 Hz.");
        return ValidateControls(draft);
    }

    /// <summary>
    /// Writes only the selected native settings groups. Launch transactions call this after
    /// their durable before-image has been saved, so this method deliberately performs no
    /// broad, transient rollback capture of its own.
    /// </summary>
    public static GameSettingsWriteResult ApplyNativeSettings(IGameSettingsWriter writer,
        GameSettingsDraft draft, bool applyDisplaySettings, bool applyControls)
    {
        if (!writer.SupportsCapturedRestore)
            return GameSettingsWriteResult.Failed("This settings writer cannot safely apply launch settings.");
        if (!applyDisplaySettings && !applyControls)
            return GameSettingsWriteResult.Failed("No native profile settings were selected for launch.");
        GameSettingsWriteResult? validation = ValidateDraft(draft);
        if (validation is not null) return validation;
        try
        {
            if (applyDisplaySettings)
            {
                RequireSuccess(writer.SetGraphicsOptions(draft.Graphics));
                RequireSuccess(writer.SetDistance(draft.Distance));
                int index = Enumerable.Range(0, GameSettingsVocabulary.KnownResolutionCount)
                    .FirstOrDefault(i => GameSettingsVocabulary.Resolutions[i].Width == draft.Resolution.Width &&
                        GameSettingsVocabulary.Resolutions[i].Height == draft.Resolution.Height, -1);
                if (!draft.Resolution.IsNative && index >= 0) RequireSuccess(writer.SetResolution(index));
            }
            if (applyControls)
            {
                if (draft.KeyboardBindings is not null) RequireSuccess(writer.SetKeyboardBindings(draft.KeyboardBindings));
                if (draft.GamepadDevice is not null) RequireSuccess(writer.SetGamepadDevice(draft.GamepadDevice));
                if (draft.GamepadBindings is not null) RequireSuccess(writer.SetGamepadBindings(draft.GamepadBindings));
            }
            return GameSettingsWriteResult.Ok("Selected profile settings applied and verified for launch.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or InvalidOperationException or ArgumentException)
        {
            return GameSettingsWriteResult.Failed($"Could not apply profile settings: {ex.Message}");
        }
    }

    private static GameSettingsWriteResult? ValidateControls(GameSettingsDraft draft)
    {
        if (draft.KeyboardBindings is { } bindings)
        {
            if (bindings.Count != GameSettingsVocabulary.BindingSlotCount)
                return GameSettingsWriteResult.Failed("The keyboard binding list is incomplete.");
            for (int slot = 0; slot < bindings.Count; slot++)
            {
                int value = bindings[slot];
                if (!GameInputBindings.IsSupportedKeyboardValue(value))
                {
                    string action = GameInputBindings.KeyboardActionLabels[slot] ?? $"slot {slot}";
                    return GameSettingsWriteResult.Failed(
                        $"Keyboard binding for {action} uses an unsupported key ({GameInputBindings.KeyboardKeyName(value)}).");
                }
            }
        }
        if (draft.GamepadBindings is { } gamepadBindings)
        {
            if (gamepadBindings.Count != GameSettingsVocabulary.BindingSlotCount)
                return GameSettingsWriteResult.Failed("The gamepad binding list is incomplete.");
            for (int slot = 0; slot < gamepadBindings.Count; slot++)
            {
                int value = gamepadBindings[slot];
                if (!GameInputBindings.IsSupportedGamepadValue(value))
                {
                    string action = GameInputBindings.ActionLabels[slot] ?? $"slot {slot}";
                    return GameSettingsWriteResult.Failed(
                        $"Gamepad binding for {action} uses an unsupported input ({GameInputBindings.GamepadInputName(value)}).");
                }
            }
        }
        if (draft.GamepadDevice is { Length: > 259 })
            return GameSettingsWriteResult.Failed("The selected gamepad identifier cannot exceed 259 characters.");

        return null;
    }

    public static GameSettingsWriteResult ApplyControls(IGameSettingsWriter writer, GameSettingsDraft draft)
    {
        if (!writer.SupportsCapturedRestore)
            return GameSettingsWriteResult.Failed("This settings writer does not support safe control application.");
        GameSettingsWriteResult? failure = ValidateControls(draft);
        if (failure is not null) return failure;
        GameRegistryCapture? capture = null;
        try
        {
            capture = writer.Capture();
            if (draft.KeyboardBindings is not null)
                RequireSuccess(writer.SetKeyboardBindings(draft.KeyboardBindings));
            if (draft.GamepadDevice is not null)
                RequireSuccess(writer.SetGamepadDevice(draft.GamepadDevice));
            if (draft.GamepadBindings is not null)
                RequireSuccess(writer.SetGamepadBindings(draft.GamepadBindings));
            return GameSettingsWriteResult.Ok("Controls saved and verified. Restart Pitfall to use the new bindings.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException)
        {
            var recoveryErrors = new List<string>();
            if (capture is not null)
            {
                try
                {
                    GameSettingsWriteResult restored = writer.RestoreCaptured(capture);
                    if (!restored.Success) recoveryErrors.Add(restored.Message);
                }
                catch (Exception rollbackEx) when (rollbackEx is IOException or UnauthorizedAccessException or
                    System.Security.SecurityException or ArgumentException or InvalidOperationException)
                {
                    recoveryErrors.Add(rollbackEx.Message);
                }
            }
            string state = recoveryErrors.Count == 0 ? "Previous settings were preserved or restored."
                : "Some changes could not be restored: " + string.Join(" ", recoveryErrors);
            return GameSettingsWriteResult.Failed($"Apply failed: {ex.Message} {state}");
        }
    }

    private static void RequireSuccess(GameSettingsWriteResult result)
    {
        if (!result.Success) throw new IOException(result.Message);
    }
}


