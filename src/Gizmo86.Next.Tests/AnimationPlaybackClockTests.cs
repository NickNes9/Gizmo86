using Gizmo86.Next;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class AnimationPlaybackClockTests
{
    [Fact]
    public void ElapsedPositionDoesNotDependOnHowOftenTheUiSamplesIt()
    {
        var frequent = NewClock(duration: 12);
        var sparse = NewClock(duration: 12);
        frequent.Play(100);
        sparse.Play(100);

        for (long tick = 101; tick < 5_100; tick += 7)
            _ = frequent.SampleAt(tick);

        AnimationPlaybackSample highCadence = frequent.SampleAt(5_100);
        AnimationPlaybackSample lowCadence = sparse.SampleAt(5_100);
        Assert.Equal(5, highCadence.PositionSeconds, 12);
        Assert.Equal(highCadence, lowCadence);
    }

    [Fact]
    public void SpeedChangeReanchorsWithoutJumpAndUsesElapsedTimeAtNewRate()
    {
        var clock = NewClock(duration: 10);
        clock.Play(1_000);
        Assert.Equal(2, clock.SampleAt(3_000).PositionSeconds, 12);

        clock.SetRate(2, 3_000);
        Assert.Equal(2, clock.SampleAt(3_000).PositionSeconds, 12);
        Assert.Equal(3, clock.SampleAt(3_500).PositionSeconds, 12);
    }

    [Fact]
    public void LoopWrapsAndDisablingLoopCompletesAtTheClipEnd()
    {
        var clock = NewClock(duration: 2);
        clock.SetRate(2, 0);
        clock.SetLoop(true, 0);
        clock.Play(0);

        AnimationPlaybackSample wrapped = clock.SampleAt(1_250);
        Assert.Equal(.5, wrapped.PositionSeconds, 12);
        Assert.False(wrapped.Completed);

        clock.SetLoop(false, 1_250);
        AnimationPlaybackSample finished = clock.SampleAt(2_250);
        Assert.Equal(2, finished.PositionSeconds, 12);
        Assert.True(finished.Completed);
        Assert.Equal(2, clock.Pause(2_250).PositionSeconds, 12);
        Assert.False(clock.IsPlaying);
    }

    [Fact]
    public void SeekIsRepeatableAndPauseResumePreservesTheExactPosition()
    {
        var clock = NewClock(duration: 8);
        clock.Seek(3.125, 5_000);
        Assert.Equal(3.125, clock.SampleAt(5_000).PositionSeconds, 12);
        clock.Seek(3.125, 5_000);
        Assert.Equal(3.125, clock.SampleAt(5_000).PositionSeconds, 12);

        clock.Play(5_000);
        AnimationPlaybackSample paused = clock.Pause(6_250);
        Assert.Equal(4.375, paused.PositionSeconds, 12);
        clock.Play(100_000);
        Assert.Equal(4.375, clock.SampleAt(100_000).PositionSeconds, 12);
        Assert.Equal(4.875, clock.SampleAt(100_500).PositionSeconds, 12);
    }

    [Fact]
    public void NonLoopingPlaybackStopsAtDurationAndReplayStartsAtZero()
    {
        var clock = NewClock(duration: 1);
        clock.Play(0);
        Assert.True(clock.SampleAt(1_100).Completed);

        AnimationPlaybackSample end = clock.Pause(1_100);
        Assert.Equal(1, end.NormalizedPosition, 12);
        clock.Play(1_100);
        Assert.Equal(0, clock.SampleAt(1_100).PositionSeconds, 12);
    }

    [Fact]
    public void NewClipLoadFallsBackToStaticModelAndRejectsStaleCompletion()
    {
        var session = new AnimationPreviewSession<object, object>();
        object firstClip = new();
        object firstChannels = new();
        long firstRevision = session.BeginClipLoad(0);
        Assert.True(session.TryInstallClip(firstRevision, firstClip, firstChannels, 2, 121));
        Assert.Same(firstClip, session.Clip);

        var oldClock = new AnimationPlaybackClock(2, 1_000);
        oldClock.Play(0);
        Assert.True(session.TrySetPlaybackClock(firstRevision, oldClock));
        long replacementRevision = session.BeginClipLoad(500);
        Assert.False(oldClock.IsPlaying);
        Assert.Null(session.PlaybackClock);
        Assert.Null(session.Clip);
        Assert.Null(session.Channels);
        Assert.Equal(0, session.DurationSeconds);
        Assert.Equal(0, session.FrameCount);
        Assert.False(session.IsCurrent(firstRevision, firstClip));
        Assert.False(session.TryInstallClip(firstRevision, firstClip, firstChannels, 2, 121));
        Assert.Null(session.Clip); // Null pose input keeps the base model at its static pose.
        Assert.False(session.TryInstallClip(replacementRevision, new object(), new object(), 0, 1));
        Assert.Null(session.Clip); // A failed/invalid load cannot restore the previous clip.
    }

    [Fact]
    public void ModelChangeAndLeavingPreviewReleaseTheClipAndInvalidatePendingWork()
    {
        var session = new AnimationPreviewSession<object, object>();
        long pending = session.BeginClipLoad(0);
        long pendingModelClockRevision = pending;
        Assert.True(session.TryInstallClip(pendingModelClockRevision, new object(), new object(), 1, 2));
        var modelClock = new AnimationPlaybackClock(1, 1_000);
        modelClock.Play(0);
        Assert.True(session.TrySetPlaybackClock(pendingModelClockRevision, modelClock));
        session.BeginModelChange(250);
        Assert.Null(session.Clip);
        Assert.False(modelClock.IsPlaying);
        Assert.Null(session.PlaybackClock);
        Assert.False(session.TryInstallClip(pending, new object(), new object(), 1, 2));

        long next = session.BeginClipLoad(300);
        object clip = new();
        Assert.True(session.TryInstallClip(next, clip, new object(), 1, 2));
        var leaveClock = new AnimationPlaybackClock(1, 1_000);
        leaveClock.Play(300);
        Assert.True(session.TrySetPlaybackClock(next, leaveClock));
        session.LeavePreview(700);
        Assert.False(leaveClock.IsPlaying);
        Assert.True(session.IsClosed);
        Assert.Null(session.Clip);
        Assert.Null(session.Channels);
        Assert.Null(session.PlaybackClock);
        Assert.False(session.IsCurrent(next, clip));
        Assert.False(session.TryInstallClip(next, clip, new object(), 1, 2));
        Assert.Throws<ObjectDisposedException>(() => session.BeginClipLoad(800));
    }

    private static AnimationPlaybackClock NewClock(double duration) =>
        new(duration, frequency: 1_000);
}
