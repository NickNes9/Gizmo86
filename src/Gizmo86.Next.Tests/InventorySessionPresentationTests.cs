using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class InventorySessionPresentationTests
{
    [Fact]
    public void AbilityPresentationRequiresVerifiedSuccessfulPerMoveReadback()
    {
        var moves = new Dictionary<string, bool?> { ["locked"] = false, ["unlocked"] = true, ["partial"] = null };
        Assert.Equal("Locked", InventorySessionPresentation.AbilityText(
            InventorySessionPresentation.AbilityState(InventorySessionAvailability.Verified, true, moves, "locked")));
        Assert.Equal("Unlocked", InventorySessionPresentation.AbilityText(
            InventorySessionPresentation.AbilityState(InventorySessionAvailability.Verified, true, moves, "unlocked")));
        Assert.Null(InventorySessionPresentation.AbilityState(InventorySessionAvailability.Verified, true, moves, "partial"));
        Assert.Null(InventorySessionPresentation.AbilityState(InventorySessionAvailability.Verified, true, moves, "missing"));
        Assert.Null(InventorySessionPresentation.AbilityState(InventorySessionAvailability.Verified, false, moves, "unlocked"));
        Assert.Null(InventorySessionPresentation.AbilityState(InventorySessionAvailability.Unknown, true, moves, "unlocked"));
        Assert.Equal("Unknown", InventorySessionPresentation.AbilityText(null));
    }

    [Fact]
    public void AVerifiedOldInstallBecomesUnknownWhenSelectionChanges()
    {
        Assert.Equal(InventorySessionAvailability.Unknown,
            InventorySessionPresentation.ForSelectedInstall(InventorySessionAvailability.Verified,
                @"D:\Pitfall-A\Game\Pitfall.exe", @"D:\Pitfall-B\Game\Pitfall.exe"));
    }

    [Fact]
    public void SameSelectedInstallKeepsVerifiedReadback()
    {
        Assert.Equal(InventorySessionAvailability.Verified,
            InventorySessionPresentation.ForSelectedInstall(InventorySessionAvailability.Verified,
                @"D:\Pitfall\Game\Pitfall.exe", @"d:\pitfall\game\pitfall.exe"));
    }

    [Theory]
    [InlineData("Checking")]
    [InlineData("Offline")]
    [InlineData("Unknown")]
    public void UnverifiedSessionHidesStaleOwnershipAndDisablesEdits(string availabilityName)
    {
        var availability = Enum.Parse<InventorySessionAvailability>(availabilityName);
        Assert.Equal("Unknown", InventorySessionPresentation.OwnershipText(availability, owned: true));
        Assert.Equal("Unknown", InventorySessionPresentation.OwnershipText(availability, owned: false));
        Assert.False(InventorySessionPresentation.CanEdit(availability, ownershipReadbackAvailable: true,
            busy: false, preparingLaunch: false));
        Assert.NotEmpty(InventorySessionPresentation.UnavailableMessage(availability));
    }

    [Fact]
    public void UnknownSessionMessageDoesNotSuggestOwnedStateOrLaunch()
    {
        string message = InventorySessionPresentation.UnavailableMessage(InventorySessionAvailability.Unknown);

        Assert.Contains("could not be matched", message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("edits are disabled", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("launch", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("owned", message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OfflineAndCheckingMessagesDescribeTheirDistinctStates()
    {
        string offline = InventorySessionPresentation.UnavailableMessage(InventorySessionAvailability.Offline);
        string checking = InventorySessionPresentation.UnavailableMessage(InventorySessionAvailability.Checking);

        Assert.Contains("not running from the selected game folder", offline, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Launch it", offline, StringComparison.Ordinal);
        Assert.Contains("Checking whether", checking, StringComparison.Ordinal);
        Assert.DoesNotContain("Launch", checking, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void VerifiedReadbackUsesOwnershipAndBusyStateForEditing()
    {
        Assert.Equal("Owned", InventorySessionPresentation.OwnershipText(InventorySessionAvailability.Verified, true));
        Assert.Equal("Not owned", InventorySessionPresentation.OwnershipText(InventorySessionAvailability.Verified, false));
        Assert.Equal("Unknown", InventorySessionPresentation.OwnershipText(InventorySessionAvailability.Verified, null));
        Assert.True(InventorySessionPresentation.CanEdit(InventorySessionAvailability.Verified, true, false, false));
        Assert.False(InventorySessionPresentation.CanEdit(InventorySessionAvailability.Verified, true, true, false));
        Assert.False(InventorySessionPresentation.CanEdit(InventorySessionAvailability.Verified, true, false, true));
        Assert.False(InventorySessionPresentation.CanEdit(InventorySessionAvailability.Verified, false, false, false));
    }
}
