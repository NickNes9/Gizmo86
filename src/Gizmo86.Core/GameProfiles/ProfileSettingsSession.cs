using System.Text.Json;

namespace Gizmo86.Core.GameProfiles;

/// <summary>Profile-owned JSON settings storage; it is separate from Pitfall's shared Windows registry.</summary>
public interface IProfileSettingsBackend
{
    string? GetSettingJson(string profileId, string key);
    void SetSettingJson(string profileId, string key, string json);
}

/// <summary>Typed settings facade over a profile backend. It never reads or writes Pitfall's native settings.</summary>
public sealed class ProfileSettingsSession(IProfileSettingsBackend backend)
{
    private readonly IProfileSettingsBackend _backend = backend ?? throw new ArgumentNullException(nameof(backend));

    public T? Load<T>(string profileId, string key)
    {
        string? json = _backend.GetSettingJson(profileId, key);
        return string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json);
    }

    public void Save<T>(string profileId, string key, T value) =>
        _backend.SetSettingJson(profileId, key, JsonSerializer.Serialize(value));
}
