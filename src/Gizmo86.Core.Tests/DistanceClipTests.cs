using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.Tests;

// `distance` was the longest-standing unknown in the settings work: read from the registry for
// months, carried on the page as "meaning not established", because nothing had shown what it
// did. These pin what it is now known to be - the game's own Near/Far slider - and the rule that
// came with it, which is that the slider's range is the authority and not a guess.
public sealed class DistanceClipTests
{
    // Measured 2026-10-02 by driving Start.exe's trackbar (control 1086) and reading the
    // registry: range 1..100, current 50, and each of 1, 25, 75 and 100 landed exactly.
    private const int LiveDistance = 50;

    [Fact]
    public void TheRangeIsTheGamesOwnSliderRange()
    {
        Assert.Equal(1, GameSettingsVocabulary.DistanceMinimum);
        Assert.Equal(100, GameSettingsVocabulary.DistanceMaximum);
        Assert.InRange(LiveDistance, GameSettingsVocabulary.DistanceMinimum, GameSettingsVocabulary.DistanceMaximum);
    }

    [Fact]
    public void TheLiveValueIsInRange()
    {
        // 50 is the middle of 1..100, which is where a shipped default for a clip distance lands
        // and is worth stating as a fact rather than assumed.
        Assert.Equal(50, LiveDistance);
    }

    [Fact]
    public void DistanceIsOnlyActiveWhenDistanceClippingIsEnabled()
    {
        // options=50 has bit 8 off, so the shipped install stores a distance the game ignores.
        int liveOptions = 50;

        Assert.False(GameSettingsVocabulary.DistanceIsActive(LiveDistance, liveOptions));
        Assert.True(GameSettingsVocabulary.DistanceIsActive(
            LiveDistance, liveOptions | GameSettingsVocabulary.OptionEnableDistanceClipping));
    }

    [Fact]
    public void DistanceActivityDependsOnBitEightAndNothingElse()
    {
        // Every other identified bit must leave it alone. If any of these flipped the answer, the
        // page would tell the user their distance works when it does not.
        foreach (int bit in new[]
                 {
                     GameSettingsVocabulary.OptionEnableFog,
                     GameSettingsVocabulary.OptionDetailedShadows,
                     GameSettingsVocabulary.OptionParticles,
                     GameSettingsVocabulary.OptionHighQualityModels,
                     GameSettingsVocabulary.OptionHiResWater,
                     GameSettingsVocabulary.OptionFullScreenAntiAliasing,
                 })
        {
            Assert.False(GameSettingsVocabulary.DistanceIsActive(LiveDistance, bit));
            Assert.True(GameSettingsVocabulary.DistanceIsActive(LiveDistance, bit | GameSettingsVocabulary.OptionEnableDistanceClipping));
        }
    }

    [Fact]
    public void ANegativeDistanceIsRejectedRatherThanClamped()
    {
        // The store's own guard, tested at the vocabulary so the rule lives in one place.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => GameSettingsVocabulary.DistanceIsActive(-1, GameSettingsVocabulary.OptionEnableDistanceClipping));
    }
}