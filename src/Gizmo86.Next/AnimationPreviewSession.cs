namespace Gizmo86.Next;

/// <summary>
/// Owns the current clip selection and invalidates asynchronous work whenever a load starts,
/// the model changes, or the preview closes. An empty session means render the base static model.
/// </summary>
internal sealed class AnimationPreviewSession<TClip, TChannels>
    where TClip : class
    where TChannels : class
{
    long revision;
    bool closed;

    internal TClip? Clip { get; private set; }
    internal TChannels? Channels { get; private set; }
    internal double DurationSeconds { get; private set; }
    internal long FrameCount { get; private set; }
    internal AnimationPlaybackClock? PlaybackClock { get; private set; }
    internal long Revision => revision;
    internal bool IsClosed => closed;

    internal long BeginClipLoad(long timestamp)
    {
        if (closed) throw new ObjectDisposedException(nameof(AnimationPreviewSession<TClip, TChannels>));
        Clear(timestamp);
        return ++revision;
    }

    internal bool TryInstallClip(long expectedRevision, TClip clip, TChannels channels,
        double durationSeconds, long frameCount)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(channels);
        if (closed || revision != expectedRevision || !double.IsFinite(durationSeconds) ||
            durationSeconds <= 0 || frameCount <= 0)
            return false;
        (Clip, Channels, DurationSeconds, FrameCount) = (clip, channels, durationSeconds, frameCount);
        return true;
    }

    internal bool IsCurrent(long expectedRevision, TClip? expectedClip) =>
        !closed && revision == expectedRevision && ReferenceEquals(Clip, expectedClip);

    internal bool TrySetPlaybackClock(long expectedRevision, AnimationPlaybackClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (closed || revision != expectedRevision || Clip is null ||
            clock.DurationSeconds != DurationSeconds)
            return false;
        PlaybackClock = clock;
        return true;
    }

    internal void BeginModelChange(long timestamp)
    {
        if (closed) return;
        Clear(timestamp);
        revision++;
    }

    internal void LeavePreview(long timestamp)
    {
        if (closed) return;
        Clear(timestamp);
        revision++;
        closed = true;
    }

    void Clear(long timestamp)
    {
        PlaybackClock?.Pause(timestamp);
        PlaybackClock = null;
        (Clip, Channels, DurationSeconds, FrameCount) = (null, null, 0, 0);
    }
}
