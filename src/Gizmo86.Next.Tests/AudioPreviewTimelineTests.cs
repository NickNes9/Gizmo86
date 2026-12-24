using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class AudioPreviewTimelineTests
{
    [Theory]
    [InlineData(23.9, 100, "00:23 / 01:40")]
    [InlineData(3661.8, 7200, "01:01:01 / 02:00:00")]
    [InlineData(-5, 100, "00:00 / 01:40")]
    [InlineData(150, 100, "01:40 / 01:40")]
    public void FormatsElapsedAndTotalWithBoundedPosition(double position, double duration, string expected)
    {
        Assert.Equal(expected, AudioPreviewTimeline.FormatLabel(position, duration));
    }

    [Theory]
    [InlineData(double.NaN, 10)]
    [InlineData(0, double.NaN)]
    [InlineData(0, -1)]
    [InlineData(0, double.PositiveInfinity)]
    public void InvalidTimesHaveAnExplicitUnavailableLabel(double position, double duration)
    {
        Assert.Equal("--:-- / --:--", AudioPreviewTimeline.FormatLabel(position, duration));
    }

    [Fact]
    public void PlaybackPauseResumeSeekStopAndClipSwitchShareOneTimeline()
    {
        var timeline = new AudioPreviewTimeline(clockFrequency: 1_000);
        timeline.Load(100);

        Assert.Equal(0, timeline.Play(clockTicks: 10_000));
        Assert.True(timeline.IsPlaying);
        Assert.Equal(23, timeline.PositionAt(clockTicks: 33_000), precision: 8);

        Assert.Equal(23, timeline.Pause(clockTicks: 33_000), precision: 8);
        Assert.False(timeline.IsPlaying);
        Assert.Equal(23, timeline.PositionAt(clockTicks: 90_000), precision: 8);

        timeline.Play(clockTicks: 90_000);
        Assert.Equal(26, timeline.PositionAt(clockTicks: 93_000), precision: 8);
        Assert.Equal(50, timeline.Seek(0.5, clockTicks: 94_000), precision: 8);
        Assert.Equal(51, timeline.PositionAt(clockTicks: 95_000), precision: 8);

        Assert.Equal(0, timeline.Stop());
        Assert.False(timeline.IsPlaying);
        Assert.Equal("00:00 / 01:40", AudioPreviewTimeline.FormatLabel(timeline.PositionAt(99_000), timeline.DurationSeconds));

        timeline.Load(12.5);
        Assert.False(timeline.IsPlaying);
        Assert.Equal(0, timeline.PositionAt(100_000));
        Assert.Equal("00:00 / 00:12", AudioPreviewTimeline.FormatLabel(0, timeline.DurationSeconds));
    }

    [Fact]
    public void PlayAtEndRestartsAndInvalidDurationCannotStart()
    {
        var timeline = new AudioPreviewTimeline(clockFrequency: 1_000);
        timeline.Load(2);
        timeline.Seek(1, clockTicks: 10);
        Assert.Equal(0, timeline.Play(clockTicks: 20));
        Assert.Equal(0.5, timeline.PositionAt(clockTicks: 520), precision: 8);

        timeline.Load(double.PositiveInfinity);
        Assert.Equal(0, timeline.DurationSeconds);
        Assert.Equal(0, timeline.Play(clockTicks: 2_000));
        Assert.False(timeline.IsPlaying);
    }
}
