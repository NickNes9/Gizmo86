using System.Text.Json;
using Gizmo86.Core.GameProfiles;
using Gizmo86.Core.GameSettings;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class ControllerProfileDraftTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gizmo86-controller-profiles-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void ScreenshotLayoutBindingsRoundTripWithoutChangingActionSlotsOrOtherProfiles()
    {
        using JsonDocument fixture = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "controller-layout-from-user-screenshot.json")));
        JsonElement savedBindings = fixture.RootElement.GetProperty("settings").GetProperty("gamepadBindings");
        int[] gamepad = new int[GameSettingsVocabulary.BindingSlotCount];
        foreach (JsonProperty property in savedBindings.EnumerateObject())
            gamepad[int.Parse(property.Name, System.Globalization.CultureInfo.InvariantCulture)] = property.Value.GetInt32();

        Assert.Equal("up", GameInputBindings.ActionLabelsFor(gamepad: true)[0]);
        Assert.Equal("turn left", GameInputBindings.ActionLabelsFor(gamepad: true)[2]);
        Assert.Equal("look", GameInputBindings.ActionLabelsFor(gamepad: true)[12]);
        Assert.Equal("look left", GameInputBindings.ActionLabelsFor(gamepad: true)[14]);
        Assert.Equal("look right", GameInputBindings.ActionLabelsFor(gamepad: true)[15]);
        Assert.Equal(2, gamepad[0]); // Movement keeps its own axis slots.
        Assert.Equal(2, gamepad[1]);
        Assert.Equal(1, gamepad[2]);
        Assert.Equal(1, gamepad[3]);
        Assert.Equal(GameInputBindings.GamepadNone, gamepad[12]); // The fixture leaves Look disabled.

        var profileStore = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var fixtureProfile = profileStore.CreateProfile("Screenshot fixture", launcherPath: null);
        var customProfile = profileStore.CreateProfile("Existing custom profile", launcherPath: null);
        var settings = new ProfileSettingsSession(profileStore);
        var draft = new ProfileControlsDraft(GameInputBindings.KeyboardDefaults.ToArray(), gamepad, "",
            DetectionDeadzonePercent: 20,
            AxisDirections: new Dictionary<int, string> { [0] = "Up", [1] = "Down", [2] = "Left", [3] = "Right" },
            GamepadInstanceId: null, PreviewDeadzonePercent: 20);
        int[] otherProfileBindings = Enumerable.Repeat(GameInputBindings.GamepadNone,
            GameSettingsVocabulary.BindingSlotCount).ToArray();
        otherProfileBindings[8] = 11;
        var customDraft = draft with { GamepadBindings = otherProfileBindings };
        settings.Save(fixtureProfile.Id, "controlsDraft", draft);
        settings.Save(customProfile.Id, "controlsDraft", customDraft);

        var reopenedStore = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var reopenedSettings = new ProfileSettingsSession(reopenedStore);
        ProfileControlsDraft restored = Assert.IsType<ProfileControlsDraft>(
            reopenedSettings.Load<ProfileControlsDraft>(fixtureProfile.Id, "controlsDraft"));
        ProfileControlsDraft restoredCustom = Assert.IsType<ProfileControlsDraft>(
            reopenedSettings.Load<ProfileControlsDraft>(customProfile.Id, "controlsDraft"));

        Assert.Equal(draft.GamepadBindings, restored.GamepadBindings);
        Assert.Equal(draft.AxisDirections, restored.AxisDirections);
        Assert.Equal(draft.GamepadDevice, restored.GamepadDevice);
        Assert.Equal(draft.GamepadInstanceId, restored.GamepadInstanceId);
        Assert.Equal(draft.DetectionDeadzonePercent, restored.DetectionDeadzonePercent);
        Assert.Equal(draft.PreviewDeadzonePercent, restored.PreviewDeadzonePercent);
        Assert.Equal(customDraft.GamepadBindings, restoredCustom.GamepadBindings);
        Assert.Equal("Left", ControllerInputPreview.RecognizeDirection("− Left"));

        // Raw button codes stay numbered as captured; no hardware-specific meaning is guessed.
        foreach (int code in new[] { 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 30 })
        {
            var button = new ControllerPreviewInput($"button-{code}", "Button", $"Button {code - 10}",
                "Pressed", true, code, null, null);
            Assert.True(ControllerInputPreview.TryGetAssignment(button, out int assignedCode, out _, out _));
            Assert.Equal(code, assignedCode);
        }
    }
}
