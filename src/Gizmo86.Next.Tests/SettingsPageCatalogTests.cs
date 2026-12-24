using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class SettingsPageCatalogTests
{
    [Fact]
    public void SettingsUsesFourTaskGroupsInsteadOfSeparateDiagnosticPages()
    {
        Assert.Equal(
            ["Game and profiles", "Display", "Controls", "Advanced"],
            SettingsPageCatalog.Pages);
    }

    [Fact]
    public void LaunchPlanDistinguishesInheritedSettingsFromLaunchOverrides()
    {
        string inherited = ProfileLaunchPlanPresentation.Describe(
            @"C:\Pitfall\PITFALL The Lost Expedition.exe",
            "No profile save is selected. A new profile requires a clean game folder.",
            applyDisplayDraft: false,
            applyControlDraft: false,
            selectedLaunchCheats: 0);

        Assert.Contains("No profile save is selected", inherited);
        Assert.Contains("Pitfall's shared settings are left untouched", inherited);

        string overrides = ProfileLaunchPlanPresentation.Describe(
            @"C:\Pitfall\PITFALL The Lost Expedition.exe",
            "Profile save ‘Weekend’ will be staged for launch.",
            applyDisplayDraft: true,
            applyControlDraft: true,
            selectedLaunchCheats: 2);

        Assert.Contains("Profile save ‘Weekend’", overrides);
        Assert.Contains("Display: profile settings apply for this launch", overrides);
        Assert.Contains("Controls: profile bindings apply for this launch", overrides);
        Assert.Contains("Startup cheats: 2", overrides);
    }
}
