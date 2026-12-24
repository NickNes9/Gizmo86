using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class ManualSpeedrunReferenceTests
{
    [Theory]
    [InlineData("01:23:45.67", 50_256_700_000)]
    [InlineData("123:00:00", 4_428_000_000_000)]
    public void ParsesInvariantClockAndFraction(string input, long expectedTicks)
    {
        Assert.True(ManualSpeedrunReference.TryParse(input, precisionMode: true, out var reference));
        Assert.Equal(expectedTicks, reference!.ElapsedTicks);
        Assert.True(reference.PrecisionMode);
        Assert.Equal(input.Contains('.') ? input[..^2] + input[^2..].PadRight(7, '0') : input + ".0000000",
            ManualSpeedrunReference.Format(expectedTicks));
    }

    [Theory]
    [InlineData("")]
    [InlineData("00:00:00")]
    [InlineData("-01:00:00")]
    [InlineData("01:60:00")]
    [InlineData("01:00:60")]
    [InlineData("1,5:00:00")]
    [InlineData("01:00:01,5")]
    [InlineData("168:00:00.0000001")]
    [InlineData("999:00:00")]
    public void RejectsInvalidOrOutOfRangeClock(string input) =>
        Assert.False(ManualSpeedrunReference.TryParse(input, precisionMode: false, out _));
}
