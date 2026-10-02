using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.Tests;

// The vocabulary is decoded from the game, so these tests are the ones that would catch a
// future game version renumbering its bits. They are deliberately written against the
// values the installed game was measured holding, not against the decoder's own output.
public sealed class GameSettingsVocabularyTests
{
    // The installed game's live settings on 2026-10-02: resolution=4, options=50, distance=50.
    private const int LiveResolution = 4;
    private const int LiveOptions = 50;

    [Fact]
    public void DecodesTheGameOwnHighestResolution()
    {
        GameResolution resolution = GameSettingsVocabulary.DecodeResolution(LiveResolution, out bool known);

        Assert.True(known);
        Assert.Equal(1600, resolution.Width);
        Assert.Equal(1200, resolution.Height);
        Assert.Equal("Extreme (1600 x 1200)", resolution.Name);
    }

    [Fact]
    public void ResolutionTableHasFiveEntriesAndIsOrdered()
    {
        IReadOnlyList<GameResolution> table = GameSettingsVocabulary.Resolutions;

        Assert.Equal(5, table.Count);
        Assert.Equal(new[] { 640, 800, 1024, 1280, 1600 }, table.Select(r => r.Width));
        Assert.Equal(new[] { 480, 600, 768, 1024, 1200 }, table.Select(r => r.Height));
    }

    [Theory]
    [InlineData(50, true, true, true)]    // the installed game's own value
    [InlineData(18, false, true, true)]   // AA cleared
    [InlineData(48, true, false, true)]   // shadows cleared
    [InlineData(34, true, true, false)]   // water cleared
    [InlineData(0, false, false, false)]  // everything off
    public void DecodesEachToggleFromItsBit(int options, bool aa, bool shadows, bool water)
    {
        GameGraphicsOptions decoded = GameGraphicsOptions.FromBits(options);

        Assert.Equal(aa, decoded.FullScreenAntiAliasing);
        Assert.Equal(shadows, decoded.DetailedShadows);
        Assert.Equal(water, decoded.HiResWater);
    }

    // The three toggles are independent bits, not a mode list. Saying so is the point of
    // the test: a decoder that rebuilt the word from three booleans would break this.
    [Fact]
    public void TogglesAreIndependentBits()
    {
        Assert.Equal(0x02, GameSettingsVocabulary.OptionDetailedShadows);
        Assert.Equal(0x10, GameSettingsVocabulary.OptionHiResWater);
        Assert.Equal(0x20, GameSettingsVocabulary.OptionFullScreenAntiAliasing);

        // AA and hi-res water together are a real combination the game offers, and the
        // measured live value is exactly that.
        Assert.Equal(0x30, GameSettingsVocabulary.OptionHiResWater | GameSettingsVocabulary.OptionFullScreenAntiAliasing);
    }

    // A write path will have to preserve bits nobody has decoded. The decoder has to be
    // able to say which those are, or it would quietly clear them.
    [Fact]
    public void ReportsBitsWithNoDecodedMeaning()
    {
        Assert.Equal(0, GameSettingsVocabulary.UndecodedBits(LiveOptions));

        const int unknownBit7 = 0x80;
        Assert.Equal(unknownBit7, GameSettingsVocabulary.UndecodedBits(LiveOptions | unknownBit7));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(5)]
    [InlineData(6)]
    public void AnUnrecognisedResolutionIsReportedNotClamped(int index)
    {
        GameResolution resolution = GameSettingsVocabulary.DecodeResolution(index, out bool known);

        Assert.False(known);
        Assert.Contains(index.ToString(), resolution.Name, StringComparison.Ordinal);
    }
}

public sealed class DisplayModesTests
{
    [Fact]
    public void NativeResolvesToTheDisplayRatherThanAFixedSize()
    {
        DisplayModeChoice native = DisplayModes.All[0];

        Assert.True(native.IsNative);
        Assert.Equal(0, native.Width);
        Assert.Equal(0, native.Height);
    }

    [Fact]
    public void OffersTheGamesOwnResolutionsAndTheOnesAskedFor()
    {
        string[] labels = DisplayModes.All.Select(m => m.Label).ToArray();

        foreach (string expected in new[]
                 {
                     "640 x 480", "800 x 600", "1024 x 768", "1600 x 1200",
                     "1280 x 720", "1920 x 1080", "2560 x 1440",
                     "1600 x 1000", "2560 x 1600", "3200 x 2000", "3840 x 2160",
                 })
        {
            Assert.Contains(expected, labels);
        }
    }

    [Fact]
    public void NoTwoModesShareALabel()
    {
        List<string> duplicates = DisplayModes.All
            .GroupBy(m => m.Label, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        Assert.Empty(duplicates);
    }

    // A mode listed as verified must be one that was actually run on 2026-10-02. This is
    // the fact that stops the list quietly growing to claim coverage it does not have.
    [Fact]
    public void OnlyMeasuredModesAreMarkedVerified()
    {
        string[] measured =
        [
            "1024 x 768", "1280 x 720", "1280 x 1024", "1366 x 768",
            "1600 x 1200", "1920 x 1080", "2560 x 1440", "2560 x 1600",
        ];

        Assert.Equal(measured.Length, DisplayModes.VerifiedLabels.Count);
        foreach (string label in measured)
            Assert.Contains(label, DisplayModes.VerifiedLabels);
    }

    [Fact]
    public void WidescreenModesAreFlaggedAsPossiblyLetterboxed()
    {
        Assert.False(DisplayModes.MayLetterbox(DisplayModes.All.First(m => m.Label == "1600 x 1200")));
        Assert.True(DisplayModes.MayLetterbox(DisplayModes.All.First(m => m.Label == "1920 x 1080")));
    }

    [Fact]
    public void AModeLargerThanTheDisplayIsFlagged()
    {
        DisplayModeChoice uhd = DisplayModes.All.First(m => m.Label == "3840 x 2160");

        Assert.True(DisplayModes.ExceedsDisplay(uhd, 3200, 2000));
        Assert.False(DisplayModes.ExceedsDisplay(uhd, 3840, 2160));
    }
}