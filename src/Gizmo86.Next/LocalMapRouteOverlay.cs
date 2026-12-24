using System.Drawing;
using System.Numerics;
using Gizmo86.Core.Gameplay;

internal readonly record struct LocalMapRoutePoint(long Ticks, Vector2 Position);

internal static class LocalMapRouteProjection
{
    internal static PointF Project(Vector2 point, Vector2 center, PointF viewportCenter, float pixelsPerUnit) =>
        new(viewportCenter.X + (point.X - center.X) * pixelsPerUnit,
            viewportCenter.Y - (point.Y - center.Y) * pixelsPerUnit);

    internal static Vector2 CenteredPan(Vector2 point, Vector2 center, float pixelsPerUnit) =>
        new((center.X - point.X) * pixelsPerUnit, (point.Y - center.Y) * pixelsPerUnit);

    internal static long ToMapTicks(long ticks, long frequency) =>
        ticks < 0 ? -1 : (long)Math.Min(long.MaxValue - 4096d,
            ticks * (double)TimeSpan.TicksPerSecond / frequency);
}

/// <summary>Recorded XY geometry plus an independent, bounded-cost marker lookup. Ticks are 100 ns.</summary>
internal sealed class LocalMapRouteTrack(uint levelCrc, int visitNumber, LocalMapRoutePoint[] points)
{
    internal uint LevelCrc { get; } = levelCrc;
    internal int VisitNumber { get; } = visitNumber;
    internal IReadOnlyList<Vector2> Path { get; } = BuildPath(points);

    internal Vector2? Sample(long ticks)
    {
        if (points.Length == 0 || ticks < points[0].Ticks) return null;
        int lo = 0, hi = points.Length - 1;
        while (lo < hi)
        {
            int mid = lo + (hi - lo + 1) / 2;
            if (points[mid].Ticks <= ticks) lo = mid;
            else hi = mid - 1;
        }
        LocalMapRoutePoint a = points[lo];
        if (lo == points.Length - 1 || a.Ticks == ticks) return CanDraw(a.Position) ? a.Position : null;
        LocalMapRoutePoint b = points[lo + 1];
        if (BreaksPath(a.Position, b.Position)) return null;
        float progress = (float)((double)(ticks - a.Ticks) / (b.Ticks - a.Ticks));
        return Vector2.Lerp(a.Position, b.Position, progress);
    }

    internal static LocalMapRouteTrack[] FromTrace(PlayerRouteTraceDocument document)
    {
        var playback = new PlayerRouteTracePlayback(document);
        return playback.Visits.Select(visit => new LocalMapRouteTrack(visit.LevelCrc, visit.VisitNumber,
            playback.SamplesForVisit(visit.LevelCrc, visit.VisitNumber).Select(sample => new LocalMapRoutePoint(
                LocalMapRouteProjection.ToMapTicks(sample.ElapsedStopwatchTicks - visit.StartElapsedStopwatchTicks,
                    document.StopwatchFrequency),
                new Vector2(sample.X, sample.Y))).ToArray())).ToArray();
    }

    internal static LocalMapRouteTrack[] FromAnimated(AnimatedGhostRun run) =>
        run.Visits.Select(visit => new LocalMapRouteTrack(visit.LevelCrc, visit.VisitNumber,
            visit.Frames.Select(frame => new LocalMapRoutePoint(frame.ElapsedTicks,
                new Vector2(frame.RootTransform.M41, frame.RootTransform.M42))).ToArray())).ToArray();

    private static bool CanDraw(Vector2 point) => float.IsFinite(point.X) && float.IsFinite(point.Y) &&
        MathF.Abs(point.X) <= 1_000_000 && MathF.Abs(point.Y) <= 1_000_000;

    private static bool BreaksPath(Vector2 a, Vector2 b) =>
        !CanDraw(a) || !CanDraw(b) || Vector2.DistanceSquared(a, b) > 25f * 25f;

    private static Vector2[] BuildPath(LocalMapRoutePoint[] samples)
    {
        if (samples.Length == 0) return [];
        const int drawBudget = 2048;
        int stride = Math.Max(1, (samples.Length + drawBudget - 1) / drawBudget);
        Vector2 gapMarker = new(float.NaN, float.NaN);
        Vector2 DrawPoint(LocalMapRoutePoint sample) => CanDraw(sample.Position) ? sample.Position : gapMarker;
        var path = new List<Vector2>(Math.Min(samples.Length, drawBudget * 2 + 1)) { DrawPoint(samples[0]) };
        bool gap = false;
        for (int i = 1; i < samples.Length; i++)
        {
            gap |= BreaksPath(samples[i - 1].Position, samples[i].Position);
            if (i % stride != 0 && i != samples.Length - 1) continue;
            if (gap) path.Add(gapMarker);
            path.Add(DrawPoint(samples[i]));
            gap = false;
        }
        return path.ToArray();
    }
}

/// <summary>Tracks actual level entries without letting offline browsing advance the run.</summary>
internal sealed class LocalMapRouteSession
{
    private int? _process;
    private uint _level;
    private int _visit;
    private int _matchedIndex = -1;
    private LocalMapRouteTrack? _active;

    internal void Reset()
    {
        _process = null;
        _level = 0;
        _visit = -1;
        _matchedIndex = -1;
        _active = null;
    }

    internal LocalMapRouteTrack? Observe(int? process, uint level, int visit, IReadOnlyList<LocalMapRouteTrack> tracks)
    {
        if (_process != process) { Reset(); _process = process; }
        if (process is null || level == 0)
        {
            _level = 0;
            _active = null;
            return null;
        }
        if (_level == level && _visit == visit) return _active;
        _active = null;
        _level = level;
        _visit = visit;
        for (int i = _matchedIndex + 1; i < tracks.Count; i++)
        {
            if (tracks[i].LevelCrc != level) continue;
            _matchedIndex = i;
            _active = tracks[i];
            break;
        }
        return _active;
    }

    internal static LocalMapRouteTrack[] Browse(uint level, IReadOnlyList<LocalMapRouteTrack> tracks) =>
        level == 0 ? [] : tracks.Where(track => track.LevelCrc == level).ToArray();

    internal static LocalMapRouteTrack? SelectForDisplay(bool browsing, LocalMapRouteTrack? liveTrack,
        IReadOnlyList<LocalMapRouteTrack> browseTracks, int browseIndex, uint selectedLevel, int? manualVisit)
    {
        if (!browsing) return liveTrack?.LevelCrc == selectedLevel ? liveTrack : null;
        if (manualVisit is int visit && browseTracks.FirstOrDefault(track =>
            track.LevelCrc == selectedLevel && track.VisitNumber == visit) is { } manualTrack)
            return manualTrack;
        return browseTracks.ElementAtOrDefault(browseIndex);
    }
}
