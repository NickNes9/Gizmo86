namespace Gizmo86.Core.Gameplay;

/// <summary>A recorded level visit that can be selected for ghost-track playback.</summary>
public sealed record PlayerRouteTraceVisit(
    uint LevelCrc,
    string LevelName,
    int VisitNumber,
    long StartElapsedStopwatchTicks,
    long DurationStopwatchTicks,
    int SampleCount);

/// <summary>A sampled pose on a recorded route. This is data for a future renderer, not a game actor.</summary>
public readonly record struct PlayerRouteGhostPose(
    uint LevelCrc,
    string LevelName,
    int VisitNumber,
    long VisitElapsedStopwatchTicks,
    float X,
    float Y,
    float Z,
    float? RotationEulerX = null,
    float? RotationEulerY = null,
    float? RotationEulerZ = null);

/// <summary>
/// Builds level-visit tracks from a recorded run and interpolates a position at a requested
/// time relative to that visit's first recorded sample. It never interpolates across visits.
/// </summary>
public sealed class PlayerRouteTracePlayback
{
    private readonly Dictionary<(uint LevelCrc, int VisitNumber), Segment> _segments;
    private readonly IReadOnlyList<PlayerRouteTraceVisit> _visits;

    private sealed record Segment(
        uint LevelCrc,
        string LevelName,
        int VisitNumber,
        PlayerRouteTraceSample[] Samples)
    {
        public long StartTicks => Samples[0].ElapsedStopwatchTicks;
        public long EndTicks => Samples[^1].ElapsedStopwatchTicks;
    }

    public PlayerRouteTracePlayback(PlayerRouteTraceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.SchemaVersion is < 1 or > 4)
            throw new InvalidDataException($"Route schema {document.SchemaVersion} is not supported.");
        if (document.StopwatchFrequency <= 0)
            throw new InvalidDataException("Route StopwatchFrequency must be positive.");
        if (document.Samples is null)
            throw new InvalidDataException("Route document has no samples.");

        _segments = new();
        foreach (IGrouping<(uint LevelCrc, int VisitNumber), PlayerRouteTraceSample> group
                 in document.Samples.GroupBy(sample => (sample.LevelCrc, sample.VisitNumber)))
        {
            PlayerRouteTraceSample[] ordered = group
                .OrderBy(sample => sample.ElapsedStopwatchTicks)
                .ThenBy(sample => sample.Sequence)
                .ToArray();

            var compact = new List<PlayerRouteTraceSample>(ordered.Length);
            foreach (PlayerRouteTraceSample sample in ordered)
            {
                if (sample.VisitNumber <= 0 || sample.ElapsedStopwatchTicks < 0 ||
                    !float.IsFinite(sample.X) || !float.IsFinite(sample.Y) || !float.IsFinite(sample.Z) ||
                    !IsFiniteOrNull(sample.RotationEulerX) || !IsFiniteOrNull(sample.RotationEulerY) ||
                    !IsFiniteOrNull(sample.RotationEulerZ))
                    throw new InvalidDataException("Route contains an invalid visit, timestamp, or position.");

                if (compact.Count > 0 &&
                    compact[^1].ElapsedStopwatchTicks == sample.ElapsedStopwatchTicks)
                    compact[^1] = sample;
                else
                    compact.Add(sample);
            }

            if (compact.Count == 0)
                continue;

            PlayerRouteTraceSample first = compact[0];
            var segment = new Segment(group.Key.LevelCrc, first.LevelName,
                group.Key.VisitNumber, compact.ToArray());
            _segments.Add(group.Key, segment);
        }

        _visits = Array.AsReadOnly(_segments.Values
            .OrderBy(segment => segment.StartTicks)
            .Select(segment => new PlayerRouteTraceVisit(
                segment.LevelCrc,
                segment.LevelName,
                segment.VisitNumber,
                segment.StartTicks,
                segment.EndTicks - segment.StartTicks,
                segment.Samples.Length))
            .ToArray());
    }

    public IReadOnlyList<PlayerRouteTraceVisit> Visits => _visits;

    /// <summary>Finds the next exact recorded visit for a normal level arrival, in capture order.</summary>
    public int FindNextVisitIndex(uint levelCrc, int afterIndex = -1)
    {
        if (afterIndex < -1) throw new ArgumentOutOfRangeException(nameof(afterIndex));
        if (levelCrc == 0 || afterIndex >= _visits.Count - 1) return -1;
        for (int index = afterIndex + 1; index < _visits.Count; index++)
            if (_visits[index].LevelCrc == levelCrc) return index;
        return -1;
    }

    public IReadOnlyList<PlayerRouteTraceSample> SamplesForVisit(uint levelCrc, int visitNumber) =>
        _segments.TryGetValue((levelCrc, visitNumber), out Segment? segment)
            ? Array.AsReadOnly(segment.Samples)
            : Array.Empty<PlayerRouteTraceSample>();

    /// <summary>
    /// Gets the recorded position for elapsed ticks since the selected visit's first sample.
    /// Returns false before that first sample; after the recording ends, holds the final pose.
    /// </summary>
    public bool TrySample(uint levelCrc, int visitNumber, long visitElapsedStopwatchTicks,
        out PlayerRouteGhostPose pose)
    {
        pose = default;
        if (visitNumber <= 0 || visitElapsedStopwatchTicks < 0 ||
            !_segments.TryGetValue((levelCrc, visitNumber), out Segment? segment))
            return false;

        long absoluteTicks = visitElapsedStopwatchTicks > long.MaxValue - segment.StartTicks
            ? long.MaxValue
            : segment.StartTicks + visitElapsedStopwatchTicks;
        PlayerRouteTraceSample[] samples = segment.Samples;
        if (absoluteTicks < samples[0].ElapsedStopwatchTicks)
            return false;

        int low = 0;
        int high = samples.Length - 1;
        while (low < high)
        {
            int middle = low + (high - low + 1) / 2;
            if (samples[middle].ElapsedStopwatchTicks <= absoluteTicks)
                low = middle;
            else
                high = middle - 1;
        }

        PlayerRouteTraceSample left = samples[low];
        if (low == samples.Length - 1 || left.ElapsedStopwatchTicks == absoluteTicks)
        {
            pose = MakePose(segment, left, visitElapsedStopwatchTicks);
            return true;
        }

        PlayerRouteTraceSample right = samples[low + 1];
        long span = right.ElapsedStopwatchTicks - left.ElapsedStopwatchTicks;
        if (span <= 0)
        {
            pose = MakePose(segment, right, visitElapsedStopwatchTicks);
            return true;
        }

        double amount = (absoluteTicks - left.ElapsedStopwatchTicks) / (double)span;
        pose = new PlayerRouteGhostPose(
            segment.LevelCrc,
            segment.LevelName,
            segment.VisitNumber,
            visitElapsedStopwatchTicks,
            Lerp(left.X, right.X, amount),
            Lerp(left.Y, right.Y, amount),
            Lerp(left.Z, right.Z, amount),
            LerpOptional(left.RotationEulerX, right.RotationEulerX, amount),
            LerpOptional(left.RotationEulerY, right.RotationEulerY, amount),
            LerpOptional(left.RotationEulerZ, right.RotationEulerZ, amount));
        return true;
    }

    private static PlayerRouteGhostPose MakePose(Segment segment, PlayerRouteTraceSample sample,
        long visitElapsedStopwatchTicks) =>
        new(segment.LevelCrc, segment.LevelName, segment.VisitNumber, visitElapsedStopwatchTicks,
            sample.X, sample.Y, sample.Z,
            sample.RotationEulerX, sample.RotationEulerY, sample.RotationEulerZ);

    private static float Lerp(float start, float end, double amount) =>
        (float)(start + ((double)end - start) * amount);

    private static float? LerpOptional(float? start, float? end, double amount) =>
        start is float first && end is float second
            ? Lerp(first, second, amount)
            : amount < 0.5 ? start : end;

    private static bool IsFiniteOrNull(float? value) =>
        value is null || float.IsFinite(value.Value);
}
