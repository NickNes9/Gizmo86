using System.Numerics;

namespace Gizmo86.Core.Gameplay;

/// <summary>
/// Derives approximate movement measurements from Gizmo's 100 ms telemetry samples.
/// These are estimates: short states and motion between reads can be missed.
/// </summary>
public sealed class PlayerMovementEventTracker
{
    static readonly HashSet<int> AirborneStates = [9, 11, 27, 28, 103, 104, 105];
    const int FallingState = 11;
    const double MaximumSampleStep = 15.0;
    static readonly TimeSpan DistanceReportInterval = TimeSpan.FromSeconds(1);

    string? context;
    int? previousState;
    Vector3? previousPosition;
    long? airborneStartedUtcTicks;
    bool falling;
    float fallHighestZ;
    float fallLowestZ;
    double unreportedDistance;
    DateTimeOffset lastDistanceReportUtc;
    long sequence;

    public IReadOnlyList<GameplayEventObservation> Observe(string sessionId, string? levelArchiveId,
        int levelVisit, string? character, int? stateIndex, Vector3 position, DateTimeOffset observedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        if (levelVisit < 1) throw new ArgumentOutOfRangeException(nameof(levelVisit));
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z) ||
            stateIndex is < 0 or >= 146) { ResetBaseline(); return []; }
        if (observedAtUtc == default || observedAtUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Observation timestamps must be non-default UTC values.", nameof(observedAtUtc));

        string nextContext = $"{sessionId}|{levelArchiveId}|{levelVisit}|{character}";
        if (!string.Equals(context, nextContext, StringComparison.Ordinal))
        {
            ResetBaseline();
            context = nextContext;
            previousState = stateIndex;
            previousPosition = position;
            lastDistanceReportUtc = observedAtUtc;
            if (stateIndex is int initial && AirborneStates.Contains(initial))
                airborneStartedUtcTicks = observedAtUtc.UtcTicks;
            if (stateIndex == FallingState)
            {
                falling = true;
                fallHighestZ = fallLowestZ = position.Z;
            }
            return [];
        }

        int? before = previousState;
        Vector3? previous = previousPosition;
        previousState = stateIndex;
        previousPosition = position;
        if (stateIndex is not int current || before is not int prior) return [];

        var events = new List<GameplayEventObservation>(3);
        if (previous is Vector3 lastPosition)
        {
            double dx = position.X - lastPosition.X;
            double dy = position.Y - lastPosition.Y;
            double step = Math.Sqrt(dx * dx + dy * dy);
            // Manual level switches, map teleport and save warps must not inflate travel.
            if (double.IsFinite(step) && step <= MaximumSampleStep) unreportedDistance += step;
            if (observedAtUtc - lastDistanceReportUtc >= DistanceReportInterval)
            {
                long millimeters = (long)Math.Round(unreportedDistance * 1000.0);
                if (millimeters > 0)
                    events.Add(Create(GameplayEventKind.DistanceTravelled, "horizontal-path", millimeters,
                        "Estimated XY path length from same-level samples; jumps in coordinates are discarded."));
                unreportedDistance = 0;
                lastDistanceReportUtc = observedAtUtc;
            }
        }

        bool wasAirborne = AirborneStates.Contains(prior);
        bool isAirborne = AirborneStates.Contains(current);
        if (!wasAirborne && isAirborne)
            airborneStartedUtcTicks = observedAtUtc.UtcTicks;
        else if (wasAirborne && !isAirborne && airborneStartedUtcTicks is long started)
        {
            long milliseconds = Math.Max(0, (observedAtUtc.UtcTicks - started) / TimeSpan.TicksPerMillisecond);
            if (milliseconds > 0)
                events.Add(Create(GameplayEventKind.AirborneDuration, "airborne", milliseconds,
                    "Time between sampled airborne and grounded states."));
            airborneStartedUtcTicks = null;
        }

        if (current == FallingState && prior != FallingState)
        {
            falling = true;
            fallHighestZ = Math.Max(position.Z, previous?.Z ?? position.Z);
            fallLowestZ = Math.Min(position.Z, previous?.Z ?? position.Z);
        }
        else if (current == FallingState && falling)
        {
            fallHighestZ = Math.Max(fallHighestZ, position.Z);
            fallLowestZ = Math.Min(fallLowestZ, position.Z);
        }
        if (prior == FallingState && current != FallingState && falling)
        {
            long millimeters = (long)Math.Round(Math.Max(0, fallHighestZ - fallLowestZ) * 1000.0);
            if (millimeters >= 250)
                events.Add(Create(GameplayEventKind.FallDistance, "fall-drop", millimeters,
                    "Estimated vertical drop from the sampled falling state; uses Pitfall world Z."));
            falling = false;
        }
        return events;

        GameplayEventObservation Create(GameplayEventKind kind, string subject, long quantity, string details) => new(
            ObservationId: $"player-movement:{sessionId}:{checked(++sequence):D8}",
            Kind: kind,
            LevelArchiveId: levelArchiveId,
            LevelVisit: levelVisit,
            ObservedAtUtc: observedAtUtc,
            GameFrame: null,
            SubjectId: subject,
            Quantity: quantity,
            Details: details);
    }

    public void ResetBaseline()
    {
        context = null;
        previousState = null;
        previousPosition = null;
        airborneStartedUtcTicks = null;
        falling = false;
        unreportedDistance = 0;
        lastDistanceReportUtc = default;
    }

    public void ResumeSequenceAfter(long previousSequence)
    {
        if (previousSequence < 0) throw new ArgumentOutOfRangeException(nameof(previousSequence));
        sequence = Math.Max(sequence, previousSequence);
    }
}
