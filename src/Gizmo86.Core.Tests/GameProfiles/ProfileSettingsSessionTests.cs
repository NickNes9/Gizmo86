using Gizmo86.Core.GameProfiles;

namespace Gizmo86.Core.Tests.GameProfiles;

public sealed class ProfileSettingsSessionTests
{
    [Fact]
    public void TestBackendKeepsSettingsSeparateByProfileWithoutRegistryAccess()
    {
        var backend = new MemoryProfileSettingsBackend();
        var settings = new ProfileSettingsSession(backend);

        settings.Save("profile-a", "displayDraft", new DisplaySettings(1280, 720, true));
        settings.Save("profile-b", "displayDraft", new DisplaySettings(1920, 1080, false));

        var reopened = new ProfileSettingsSession(backend);
        Assert.Equal(new DisplaySettings(1280, 720, true), reopened.Load<DisplaySettings>("profile-a", "displayDraft"));
        Assert.Equal(new DisplaySettings(1920, 1080, false), reopened.Load<DisplaySettings>("profile-b", "displayDraft"));
        Assert.Equal(2, backend.WriteCount);
    }

    [Fact]
    public void MissingProfileSettingReturnsNoImplicitSharedValue()
    {
        var settings = new ProfileSettingsSession(new MemoryProfileSettingsBackend());

        Assert.Null(settings.Load<DisplaySettings>("new-profile", "displayDraft"));
    }

    private sealed record DisplaySettings(int Width, int Height, bool VSync);

    private sealed class MemoryProfileSettingsBackend : IProfileSettingsBackend
    {
        private readonly Dictionary<(string Profile, string Key), string> _settings = [];
        public int WriteCount { get; private set; }

        public string? GetSettingJson(string profileId, string key) =>
            _settings.TryGetValue((profileId, key), out string? value) ? value : null;

        public void SetSettingJson(string profileId, string key, string json)
        {
            _settings[(profileId, key)] = json;
            WriteCount++;
        }
    }
}
