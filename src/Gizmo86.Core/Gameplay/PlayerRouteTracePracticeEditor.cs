namespace Gizmo86.Core.Gameplay;

/// <summary>Creates a new practice document by replacing one compatible level visit.</summary>
public static class PlayerRouteTracePracticeEditor
{
    public static PlayerRouteTraceDocument ReplaceVisit(
        PlayerRouteTraceDocument original,
        uint targetLevelCrc,
        int targetVisitNumber,
        PlayerRouteTraceDocument replacement,
        int replacementVisitNumber)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(replacement);
        if (targetVisitNumber <= 0 || replacementVisitNumber <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetVisitNumber), "Visit numbers must be positive.");
        EnsureRouteOnly(original);
        EnsureRouteOnly(replacement);

        PlayerRouteTraceSample[] target = SamplesFor(original, targetLevelCrc, targetVisitNumber);
        PlayerRouteTraceSample[] incoming = SamplesFor(replacement, targetLevelCrc, replacementVisitNumber);
        long frequency = original.StopwatchFrequency;
        long oldStart = target[0].ElapsedStopwatchTicks;
        long oldEnd = target[^1].ElapsedStopwatchTicks;
        long newStart = incoming[0].ElapsedStopwatchTicks;
        long newDuration = ScaleTicks(incoming[^1].ElapsedStopwatchTicks - newStart,
            replacement.StopwatchFrequency, frequency);
        long oldDuration = oldEnd - oldStart;
        long delta = newDuration - oldDuration;

        var edited = new List<PlayerRouteTraceSample>(original.Samples.Count - target.Length + incoming.Length);
        foreach (PlayerRouteTraceSample sample in original.Samples)
        {
            if (sample.LevelCrc == targetLevelCrc && sample.VisitNumber == targetVisitNumber) continue;
            long ticks = sample.ElapsedStopwatchTicks;
            bool shift = IsAfter(sample, target[^1]);
            if (shift) ticks = SaturatingAdd(ticks, delta);
            ticks = Math.Max(0, ticks);
            edited.Add(sample with
            {
                ElapsedStopwatchTicks = ticks,
                SampledAtUtc = shift
                    ? original.StartedAtUtc.AddSeconds(ticks / (double)frequency)
                    : sample.SampledAtUtc
            });
        }

        foreach (PlayerRouteTraceSample sample in incoming)
        {
            long relative = ScaleTicks(sample.ElapsedStopwatchTicks - newStart,
                replacement.StopwatchFrequency, frequency);
            long ticks = SaturatingAdd(oldStart, relative);
            DateTimeOffset sampledAt = original.StartedAtUtc.AddSeconds(ticks / (double)frequency);
            edited.Add(sample with
            {
                Sequence = 0,
                ElapsedStopwatchTicks = ticks,
                SampledAtUtc = sampledAt,
                LevelCrc = targetLevelCrc,
                LevelName = target[0].LevelName,
                VisitNumber = targetVisitNumber
            });
        }

        PlayerRouteTraceSample[] ordered = edited
            .OrderBy(sample => sample.ElapsedStopwatchTicks)
            .ThenBy(sample => sample.SampledAtUtc)
            .Select((sample, index) => sample with { Sequence = index + 1 })
            .ToArray();
        if (ordered.Length == 0 || ordered.Length > PlayerRouteTraceJsonCodec.MaximumSamples)
            throw new InvalidOperationException("The edited practice route would be empty or exceed the sample limit.");

        long originalDuration = original.Samples.Max(sample => sample.ElapsedStopwatchTicks);
        long editedDuration = SaturatingAdd(originalDuration, delta);
        DateTimeOffset stopped = original.StartedAtUtc.AddSeconds(Math.Max(0, editedDuration) / (double)frequency);
        var metadata = (original.Metadata ?? new PlayerRouteTraceMetadata()) with { IsPracticeCopy = true };
        var result = original with
        {
            SchemaVersion = 4,
            StoppedAtUtc = stopped < original.StartedAtUtc ? original.StartedAtUtc : stopped,
            Samples = ordered,
            Metadata = metadata
        };
        _ = PlayerRouteTraceJsonCodec.Serialize(result);
        return result;
    }

    public static bool SupportsAnimatedPlayback(PlayerRouteTraceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        // This document schema has no bone-pose payload, even if imported metadata claims otherwise.
        return false;
    }

    public static PlayerRouteTraceDocument AppendCompatibleVisit(
        PlayerRouteTraceDocument original,
        uint targetLevelCrc,
        int targetVisitNumber,
        PlayerRouteTraceDocument addition,
        int additionVisitNumber)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(addition);
        if (targetVisitNumber <= 0 || additionVisitNumber <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetVisitNumber), "Visit numbers must be positive.");
        EnsureRouteOnly(original);
        EnsureRouteOnly(addition);

        PlayerRouteTraceSample[] target = SamplesFor(original, targetLevelCrc, targetVisitNumber);
        PlayerRouteTraceSample[] incoming = SamplesFor(addition, targetLevelCrc, additionVisitNumber);
        long oldEnd = target[^1].ElapsedStopwatchTicks;
        long frequency = original.StopwatchFrequency;
        long incomingDuration = ScaleTicks(incoming[^1].ElapsedStopwatchTicks - incoming[0].ElapsedStopwatchTicks,
            addition.StopwatchFrequency, frequency);
        // Keep the two endpoints distinct. Playback collapses samples with equal ticks,
        // so starting the addition at oldEnd would replace the original endpoint.
        long addedDuration = checked(incomingDuration + 1);
        PlayerRouteTraceSample lastTarget = target[^1];
        var combined = new List<PlayerRouteTraceSample>(original.Samples.Count + incoming.Length);
        foreach (PlayerRouteTraceSample sample in original.Samples)
        {
            bool inTarget = sample.LevelCrc == targetLevelCrc && sample.VisitNumber == targetVisitNumber;
            long ticks = sample.ElapsedStopwatchTicks;
            bool shift = !inTarget && IsAfter(sample, lastTarget);
            if (shift) ticks = SaturatingAdd(ticks, addedDuration);
            combined.Add(sample with
            {
                ElapsedStopwatchTicks = ticks,
                SampledAtUtc = shift ? original.StartedAtUtc.AddSeconds(ticks / (double)frequency) : sample.SampledAtUtc
            });
        }
        long additionStart = checked(oldEnd + 1);
        long incomingStart = incoming[0].ElapsedStopwatchTicks;
        foreach (PlayerRouteTraceSample sample in incoming)
        {
            long relative = ScaleTicks(sample.ElapsedStopwatchTicks - incomingStart, addition.StopwatchFrequency, frequency);
            long ticks = SaturatingAdd(additionStart, relative);
            combined.Add(sample with
            {
                Sequence = 0,
                ElapsedStopwatchTicks = ticks,
                SampledAtUtc = original.StartedAtUtc.AddSeconds(ticks / (double)frequency),
                LevelCrc = targetLevelCrc,
                LevelName = target[0].LevelName,
                VisitNumber = targetVisitNumber
            });
        }
        PlayerRouteTraceSample[] ordered = combined
            .OrderBy(sample => sample.ElapsedStopwatchTicks)
            .ThenBy(sample => sample.SampledAtUtc)
            .Select((sample, index) => sample with { Sequence = index + 1 })
            .ToArray();
        if (ordered.Length > PlayerRouteTraceJsonCodec.MaximumSamples)
            throw new InvalidOperationException("The combined practice route exceeds the sample limit.");
        long duration = SaturatingAdd(original.Samples.Max(sample => sample.ElapsedStopwatchTicks), addedDuration);
        var result = original with
        {
            SchemaVersion = 4,
            StoppedAtUtc = original.StartedAtUtc.AddSeconds(duration / (double)frequency),
            Samples = ordered,
            Metadata = (original.Metadata ?? new PlayerRouteTraceMetadata()) with { IsPracticeCopy = true }
        };
        _ = PlayerRouteTraceJsonCodec.Serialize(result);
        return result;
    }

    private static PlayerRouteTraceSample[] SamplesFor(PlayerRouteTraceDocument document, uint levelCrc, int visitNumber)
    {
        _ = PlayerRouteTraceJsonCodec.Serialize(document);
        PlayerRouteTraceSample[] result = document.Samples
            .Where(sample => sample.LevelCrc == levelCrc && sample.VisitNumber == visitNumber)
            .OrderBy(sample => sample.ElapsedStopwatchTicks)
            .ThenBy(sample => sample.Sequence)
            .ToArray();
        if (result.Length == 0)
            throw new InvalidOperationException($"Recording has no samples for level {levelCrc:X8}, visit {visitNumber}.");
        return result;
    }

    private static long ScaleTicks(long ticks, long sourceFrequency, long targetFrequency)
    {
        if (ticks <= 0) return 0;
        double scaled = ticks * (double)targetFrequency / sourceFrequency;
        return scaled >= long.MaxValue ? long.MaxValue : (long)Math.Round(scaled, MidpointRounding.AwayFromZero);
    }

    private static bool IsAfter(PlayerRouteTraceSample sample, PlayerRouteTraceSample boundary) =>
        sample.ElapsedStopwatchTicks > boundary.ElapsedStopwatchTicks ||
        (sample.ElapsedStopwatchTicks == boundary.ElapsedStopwatchTicks && sample.Sequence > boundary.Sequence);

    private static long SaturatingAdd(long left, long right) =>
        right > 0 && left > long.MaxValue - right ? long.MaxValue :
        right < 0 && left < long.MinValue - right ? long.MinValue : left + right;

    private static void EnsureRouteOnly(PlayerRouteTraceDocument document)
    {
        if (document.Metadata is { } metadata &&
            (metadata.CaptureKind != "position-route" || metadata.PoseKind is not ("none" or "root-transform-only")))
            throw new InvalidOperationException("Only position-route recordings can be edited here; skeletal-pose takes require a rig-aware editor.");
    }
}
