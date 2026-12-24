using Gizmo86.Core.GameProfiles;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.Tests.GameProfiles;

public sealed class ProfileLaunchSettingsReadPolicyTests
{
    [Fact]
    public void DefaultOrLegacyProfileDoesNotReadSharedSettings()
    {
        int reads = 0;
        GameSettingsRead? result = ProfileLaunchSettingsReadPolicy.ReadIfRequired(
            new ProfileNativeLaunchOverrides(false, false),
            () =>
            {
                reads++;
                return GameSettingsRead.Failed("unavailable");
            });

        Assert.Null(result);
        Assert.Equal(0, reads);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ExplicitNativeOverridesRequireAndPropagateSettingsRead(bool display, bool controls)
    {
        int reads = 0;
        GameSettingsRead expected = GameSettingsRead.Failed("unavailable");

        GameSettingsRead? result = ProfileLaunchSettingsReadPolicy.ReadIfRequired(
            new ProfileNativeLaunchOverrides(display, controls),
            () =>
            {
                reads++;
                return expected;
            });

        Assert.Same(expected, result);
        Assert.Equal(1, reads);
    }
}
