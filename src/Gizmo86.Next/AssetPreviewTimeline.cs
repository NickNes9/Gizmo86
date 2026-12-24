namespace Gizmo86.Next;

/// <summary>Stable mapping between elapsed preview time and a decoded, uniformly sampled frame strip.</summary>
internal static class AssetPreviewTimeline
{
    public static double TimeAtTrackbar(int value, int maximum, double durationSeconds)
    {
        if (!double.IsFinite(durationSeconds) || durationSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        if (maximum <= 0) return 0;
        int clamped = Math.Clamp(value, 0, maximum);
        return durationSeconds * clamped / maximum;
    }

    public static int FrameIndexAt(double seconds, double framesPerSecond, int frameCount)
    {
        if (frameCount <= 0) return -1;
        if (!double.IsFinite(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (!double.IsFinite(framesPerSecond) || framesPerSecond <= 0)
            throw new ArgumentOutOfRangeException(nameof(framesPerSecond));

        double sample = Math.Floor(Math.Max(0, seconds) * framesPerSecond);
        return sample >= frameCount ? frameCount - 1 : (int)sample;
    }
}
