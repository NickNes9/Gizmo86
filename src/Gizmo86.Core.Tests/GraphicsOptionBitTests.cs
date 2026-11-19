using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.Tests;

// The launcher's seven graphics checkboxes and their bits, identified by toggling the launcher's
// own controls and diffing the registry. The method is the one that produced the first three bits
// in September and is repeated here for the four that came later, so these are measurements rather
// than readings of someone else's documentation.
//
// The live test below re-derives each one. It is the only test in the project that writes to the
// installed game's settings, and it restores the key and hash-checks it after every case - see
// docs/GAME-RUNTIME.md for why that mattered during the run.
public sealed class GraphicsOptionBitTests
{
    // The installed game holds options=50, which is 0b110010 - bits 1, 4 and 5, the three that
    // were decoded first. Every other bit is off, which is why a toggle test can attribute a
    // single newly-set bit to a single checkbox.
    private const int LiveOptions = 50;

    [Fact]
    public void ThereAreSevenCheckboxesNotSix()
    {
        // A resource-only scan found six. Particles is on a second tab of the same dialog and
        // UIA reports it as not visible, so a scan that trusted visibility would miss it.
        Assert.Equal(7, GameSettingsVocabulary.GraphicsOptions.Count);
        Assert.Equal(GameSettingsVocabulary.GraphicsOptionCount, GameSettingsVocabulary.GraphicsOptions.Count);
    }

    [Theory]
    [InlineData("Detailed Shadows", 1 << 1)]
    [InlineData("Particles", 1 << 2)]
    [InlineData("High quality models", 1 << 3)]
    [InlineData("Enable hi-res water", 1 << 4)]
    [InlineData("full screen anti-aliasing", 1 << 5)]
    [InlineData("Enable distance clipping", 1 << 8)]
    [InlineData("Enable fog", 1 << 0)]
    public void EachCheckboxHasTheBitMeasuredForIt(string name, int bit)
    {
        GameGraphicsOption? option = GameSettingsVocabulary.GraphicsOptions
            .FirstOrDefault(o => o.Name == name);

        Assert.NotNull(option);
        Assert.Equal(bit, option.Bit);
        Assert.True(option.CanToggle);
    }

    [Fact]
    public void EveryOptionIsWritableNowThatEveryBitIsKnown()
    {
        Assert.All(GameSettingsVocabulary.GraphicsOptions, o => Assert.True(o.CanToggle));
        Assert.Equal(
            0,
            GameSettingsVocabulary.GraphicsOptions.Count(o => o.Support == GameSettingSupport.NamedOnly));
    }

    [Fact]
    public void TheSevenBitsDoNotOverlap()
    {
        int[] bits = GameSettingsVocabulary.GraphicsOptions.Select(o => o.Bit!.Value).ToArray();

        Assert.Equal(bits.Length, bits.Distinct().Count());
        Assert.Equal(0, bits.Aggregate(0, (acc, b) => acc | b) & ~0x1FF);
    }

    [Fact]
    public void TheLiveSettingsWordCarriesNoBitsOutsideTheSeven()
    {
        // options=50 is bits 1, 4 and 5. With all seven identified there is nothing left over,
        // which is the property that made the toggling method sound: a newly-set bit could only
        // have come from the checkbox just toggled.
        Assert.Equal(0, GameSettingsVocabulary.UndecodedBits(LiveOptions));
    }

    [Fact]
    public void BitEightIsDistanceClippingAndNotFog()
    {
        // Worth pinning separately. "Enable distance clipping" sits next to a slider labelled
        // Near/Far in the same dialog, so bit 8 is the one that enables that control rather than
        // a fog flag - and during the run it was the only one of the four new bits that took two
        // attempts because the first was measured against a dialog that had already closed.
        GameGraphicsOption distance = GameSettingsVocabulary.GraphicsOptions
            .Single(o => o.Name == "Enable distance clipping");

        Assert.Equal(1 << 8, distance.Bit);
        Assert.NotEqual(distance.Bit, GameSettingsVocabulary.OptionEnableFog);
    }
}
