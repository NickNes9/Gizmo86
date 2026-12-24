using System.Diagnostics;

/// <summary>Elapsed-time playback position shared by waveform, playback controls, and readout.</summary>
internal sealed class AudioPreviewTimeline(long clockFrequency = 0)
{
    readonly long frequency = clockFrequency > 0 ? clockFrequency : Stopwatch.Frequency;
    double durationSeconds;
    double positionSeconds;
    long anchorTicks;

    public bool IsPlaying { get; private set; }
    public double DurationSeconds => durationSeconds;

    public void Load(double duration)
    {
        durationSeconds = IsValidSeconds(duration) ? duration : 0;
        positionSeconds = 0;
        anchorTicks = 0;
        IsPlaying = false;
    }

    public double PositionAt(long clockTicks)
    {
        if (!IsPlaying || clockTicks <= anchorTicks || durationSeconds <= 0)
            return positionSeconds;

        double elapsed = ((double)clockTicks - anchorTicks) / frequency;
        return ClampPosition(positionSeconds + elapsed, durationSeconds);
    }

    public double Play(long clockTicks)
    {
        if (durationSeconds <= 0) return positionSeconds;
        if (positionSeconds >= durationSeconds) positionSeconds = 0;
        anchorTicks = clockTicks;
        IsPlaying = true;
        return positionSeconds;
    }

    public double Pause(long clockTicks)
    {
        if (IsPlaying) positionSeconds = PositionAt(clockTicks);
        IsPlaying = false;
        return positionSeconds;
    }

    public double Seek(double fraction, long clockTicks)
    {
        if (IsPlaying) positionSeconds = PositionAt(clockTicks);
        double normalized = double.IsFinite(fraction) ? Math.Clamp(fraction, 0, 1) : 0;
        positionSeconds = durationSeconds * normalized;
        if (IsPlaying) anchorTicks = clockTicks;
        return positionSeconds;
    }

    public double Stop()
    {
        IsPlaying = false;
        positionSeconds = 0;
        anchorTicks = 0;
        return positionSeconds;
    }

    public static string FormatLabel(double position, double duration)
    {
        if (!IsValidSeconds(duration) || !double.IsFinite(position)) return "--:-- / --:--";
        double boundedPosition = ClampPosition(position, duration);
        return $"{FormatClock(boundedPosition)} / {FormatClock(duration)}";
    }

    public static string FormatClock(double seconds)
    {
        if (!IsValidSeconds(seconds)) return "--:--";
        long wholeSeconds = (long)Math.Floor(seconds);
        long hours = wholeSeconds / 3600;
        int minutes = (int)(wholeSeconds / 60 % 60);
        int remainingSeconds = (int)(wholeSeconds % 60);
        return hours > 0
            ? $"{hours:00}:{minutes:00}:{remainingSeconds:00}"
            : $"{wholeSeconds / 60:00}:{remainingSeconds:00}";
    }

    static bool IsValidSeconds(double seconds) =>
        double.IsFinite(seconds) && seconds >= 0 && seconds <= TimeSpan.MaxValue.TotalSeconds;

    static double ClampPosition(double position, double duration) =>
        !double.IsFinite(position) ? 0 : Math.Clamp(position, 0, duration);
}
