using Gizmo86.Desktop.ViewModels;

namespace Gizmo86.Core.Tests.ViewModels;

public sealed class SpeedrunLevelSplitTests
{
    [Theory]
    [InlineData(0, "00:00:00:000")]
    [InlineData(1, "00:00:00:001")]
    [InlineData(1234, "00:00:01:234")]
    [InlineData(3_723_004, "01:02:03:004")]
    public void FormatsElapsedTimeToMillisecondPrecision(int milliseconds, string expected)
    {
        var split = new SpeedrunLevelSplit(1, 0x12345678, "Test level",
            TimeSpan.FromMilliseconds(milliseconds).Ticks);

        Assert.Equal(expected, split.ElapsedText);
    }
}
