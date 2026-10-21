namespace Gizmo86.Core.GameSettings;

public sealed record GameSettingsDraft(GameGraphicsOptions Graphics, int Distance,
    DisplayModeChoice Resolution, VideoScalingMode VideoScaling,
    PresentationMode Presentation = PresentationMode.Windowed,
    float FovScale = 1.0f,
    bool SkipIntro = false,
    IReadOnlyList<int>? KeyboardBindings = null,
    bool ModernHudCorners = true,
    bool ShowFpsCounter = false,
    IReadOnlyList<int>? GamepadBindings = null);

/// <summary>One explicit Apply with rollback scoped to the state captured for that Apply.</summary>
public static class GameSettingsApplication
{
    public static GameSettingsWriteResult Apply(IGameSettingsWriter writer, GameSettingsDraft draft,
        string gameDirectory, string shimSource, string recoveryRoot)
    {
        if (!writer.SupportsCapturedRestore)
            return GameSettingsWriteResult.Failed("This settings writer does not support safe combined application.");
        if (draft.Distance < GameSettingsVocabulary.DistanceMinimum ||
            draft.Distance > GameSettingsVocabulary.DistanceMaximum)
            return GameSettingsWriteResult.Failed("Distance must be between 1 and 100.");
        if (!draft.Resolution.IsNative && (draft.Resolution.Width < 320 || draft.Resolution.Height < 240 ||
            draft.Resolution.Width > 16384 || draft.Resolution.Height > 16384))
            return GameSettingsWriteResult.Failed("Custom resolution must be between 320 × 240 and 16384 × 16384.");
        if (!Enum.IsDefined(draft.VideoScaling))
            return GameSettingsWriteResult.Failed("Choose a supported video scaling mode.");
        if (draft.KeyboardBindings is { } bindings)
        {
            if (bindings.Count != GameSettingsVocabulary.BindingSlotCount)
                return GameSettingsWriteResult.Failed("The keyboard binding list is incomplete.");

            var duplicate = bindings.Select((value, slot) => (value, slot))
                .Where(x => GameInputBindings.ActionLabels[x.slot] is not null &&
                    x.value is not (GameInputBindings.Unbound or GameInputBindings.NeverAssigned))
                .GroupBy(x => x.value)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicate is not null)
                return GameSettingsWriteResult.Failed(
                    $"{GameInputBindings.KeyboardKeyName(duplicate.Key)} is assigned to more than one action.");
        }
        if (draft.GamepadBindings is { } gamepadBindings)
        {
            if (gamepadBindings.Count != GameSettingsVocabulary.BindingSlotCount)
                return GameSettingsWriteResult.Failed("The gamepad binding list is incomplete.");
        }

        OwnedDisplayPreparation? files = null;
        GameRegistryCapture? capture = null;
        bool registryAttempted = false;
        try
        {
            capture = writer.Capture();
            files = OwnedDisplayPreparation.Prepare(gameDirectory, shimSource, draft.Resolution,
                draft.VideoScaling, recoveryRoot, draft.Presentation, draft.FovScale, draft.SkipIntro,
                draft.ModernHudCorners, draft.ShowFpsCounter);
            files.RecordRegistryCapture(capture);
            files.Commit();
            registryAttempted = true;
            RequireSuccess(writer.SetGraphicsOptions(draft.Graphics));
            RequireSuccess(writer.SetDistance(draft.Distance));
            if (draft.KeyboardBindings is not null)
                RequireSuccess(writer.SetKeyboardBindings(draft.KeyboardBindings));
            if (draft.GamepadBindings is not null)
                RequireSuccess(writer.SetGamepadBindings(draft.GamepadBindings));
            // A custom/display-size selection belongs to the helper, never to a made-up registry index.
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

    private static void RequireSuccess(GameSettingsWriteResult result)
    {
        if (!result.Success) throw new IOException(result.Message);
    }
}
