using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.GameProfiles;

/// <summary>Reads shared game settings only for profile launches that apply explicit native overrides.</summary>
public static class ProfileLaunchSettingsReadPolicy
{
    public static GameSettingsRead? ReadIfRequired(ProfileNativeLaunchOverrides overrides,
        Func<GameSettingsRead> readSettings)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        ArgumentNullException.ThrowIfNull(readSettings);
        return overrides.RequiresSettingsSnapshot ? readSettings() : null;
    }
}
