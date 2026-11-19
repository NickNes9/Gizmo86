using Gizmo86.Core.Fonts;

namespace Gizmo86.Core.Tests;

public sealed class PcGameFontPairTests
{
    [Fact]
    public void ExposesPrintableAsciiHalfLabelsWithoutChangingRawPairValues()
    {
        var pair = new PcGameFontPair(0x00400053, 83, 64, -1);

        Assert.Equal(0x00400053u, pair.PackedKey);
        Assert.Equal((ushort)83, pair.KeyLow16);
        Assert.Equal((ushort)64, pair.KeyHigh16);
        Assert.Equal("S", pair.KeyLow16PrintableAsciiCandidate);
        Assert.Equal("@", pair.KeyHigh16PrintableAsciiCandidate);
        Assert.Equal((ushort)64, pair.CurrentCharacterCode);
        Assert.Equal((ushort)83, pair.NextCharacterCode);
        Assert.Equal("@", pair.CurrentPrintableAsciiCandidate);
        Assert.Equal("S", pair.NextPrintableAsciiCandidate);
    }

    [Theory]
    [InlineData(31)]
    [InlineData(127)]
    [InlineData(195)]
    public void LeavesNonPrintablePairHalvesUnlabeled(ushort value)
    {
        var pair = new PcGameFontPair(value, value, value, -1);

        Assert.Null(pair.KeyLow16PrintableAsciiCandidate);
        Assert.Null(pair.KeyHigh16PrintableAsciiCandidate);
    }

    [Fact]
    public void LabelsSpaceAsSpaceRatherThanAnInvisibleCharacter()
    {
        var pair = new PcGameFontPair(0x00200020, 32, 32, 0);

        Assert.Equal("SPACE", pair.KeyLow16PrintableAsciiCandidate);
        Assert.Equal("SPACE", pair.KeyHigh16PrintableAsciiCandidate);
    }
}
