namespace Gizmo86.Core.GameProfiles;

/// <summary>Explicit opt-in bits for applying a profile's saved native settings at launch.</summary>
public sealed record ProfileNativeLaunchOverrides(bool DisplaySettings, bool Controls)
{
    /// <summary>Whether launch must read the shared game's current values before applying this profile.</summary>
    public bool RequiresSettingsSnapshot => DisplaySettings || Controls;

    public static ProfileNativeLaunchOverrides Read(IProfileSettingsBackend backend, string profileId) =>
        new ProfileSettingsSession(backend).Load<ProfileNativeLaunchOverrides>(profileId, "nativeLaunchOverrides")
        ?? new ProfileNativeLaunchOverrides(false, false);
}
