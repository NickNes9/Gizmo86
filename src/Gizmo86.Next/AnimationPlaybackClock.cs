namespace Gizmo86.Next;

/// <summary>
/// Elapsed-time clock for an asset-preview animation. UI/render ticks only sample this clock;
/// they never advance it, so a delayed frame cannot make playback run slow or drift.
/// </summary>
internal sealed class AnimationPlaybackClock
{
    readonly double durationSeconds;
    readonly long frequency;
    double anchorPositionSeconds;
    long anchorTimestamp;
    double rate = 1;

    internal AnimationPlaybackClock(double durationSeconds, long frequency)
    {
        if (!double.IsFinite(durationSeconds) || durationSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        if (frequency <= 0) throw new ArgumentOutOfRangeException(nameof(frequency));
        this.durationSeconds = durationSeconds;
        this.frequency = frequency;
    }

    internal bool IsPlaying { get; private set; }
    internal bool Loop { get; private set; }
    internal double Rate => rate;
    internal double DurationSeconds => durationSeconds;

    internal AnimationPlaybackSample SampleAt(long timestamp)
    {
        double elapsed = IsPlaying && timestamp > anchorTimestamp
            ? (double)(timestamp - anchorTimestamp) / frequency * rate
            : 0;
        double raw = anchorPositionSeconds + elapsed;
        bool completed = !Loop && raw >= durationSeconds;
        double position = Loop
            ? raw % durationSeconds
            : Math.Clamp(raw, 0, durationSeconds);
        return new(position, position / durationSeconds, completed);
    }

    internal AnimationPlaybackSample Pause(long timestamp)
    {
        AnimationPlaybackSample sample = SampleAt(timestamp);
        anchorPositionSeconds = sample.PositionSeconds;
        anchorTimestamp = timestamp;
        IsPlaying = false;
        return sample;
    }

    internal void Play(long timestamp)
    {
        if (SampleAt(timestamp).Completed) anchorPositionSeconds = 0;
        anchorTimestamp = timestamp;
        IsPlaying = true;
    }

    internal void Seek(double positionSeconds, long timestamp)
    {
        if (!double.IsFinite(positionSeconds)) throw new ArgumentOutOfRangeException(nameof(positionSeconds));
        anchorPositionSeconds = Math.Clamp(positionSeconds, 0, durationSeconds);
        anchorTimestamp = timestamp;
        IsPlaying = false;
    }

    internal void SetRate(double value, long timestamp)
    {
        if (!double.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
        Reanchor(timestamp);
        rate = value;
    }

    internal void SetLoop(bool value, long timestamp)
    {
        Reanchor(timestamp);
        Loop = value;
    }

    void Reanchor(long timestamp)
    {
        AnimationPlaybackSample sample = SampleAt(timestamp);
        anchorPositionSeconds = sample.PositionSeconds;
        anchorTimestamp = timestamp;
        if (sample.Completed) IsPlaying = false;
    }
}

internal readonly record struct AnimationPlaybackSample(
    double PositionSeconds,
    double NormalizedPosition,
    bool Completed);
