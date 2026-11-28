namespace Gizmo86.Core.Gameplay;

/// <summary>
/// Converts sampled native player-state transitions into observable action starts. Polling can
/// miss short states, so these are explicitly observations rather than authoritative game totals.
/// </summary>
public sealed class PlayerStateEventTracker
{
    static readonly HashSet<int> JumpStarts = [9, 27, 28, 103];
    static readonly HashSet<int> JumpActive = [9, 27, 28, 103, 104, 105];
    static readonly HashSet<int> StrikeStates = [39, 40, 41, 42, 43, 44, 47, 48, 49, 50, 90, 91, 102, 141];
    static readonly HashSet<int> HitReactions = [32, 33, 34, 35, 106, 138, 139, 140];
    const int GenericDyingState = 55;
    static readonly HashSet<int> DeathSequenceStates = [55, 67, 72, 142, 144];

    string? context;
    int? previousState;
    long sequence;

    public IReadOnlyList<GameplayEventObservation> Observe(string sessionId, string? levelArchiveId, int levelVisit,
        string? character, int? stateIndex, string? stateName, DateTimeOffset observedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        if (levelVisit < 1) throw new ArgumentOutOfRangeException(nameof(levelVisit));
        if (stateIndex is < 0 or >= 146) { ResetBaseline(); return []; }
        if (observedAtUtc == default || observedAtUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Observation timestamps must be non-default UTC values.", nameof(observedAtUtc));

        string nextContext = $"{sessionId}|{levelArchiveId}|{levelVisit}|{character}";
        if (!string.Equals(context, nextContext, StringComparison.Ordinal))
        {
            context = nextContext;
            previousState = stateIndex;
            return [];
        }

        int? previous = previousState;
        previousState = stateIndex;
        if (stateIndex is not int current || previous is not int before || current == before) return [];

        var events = new List<GameplayEventObservation>(3);
        if (current == 27)
            events.Add(Create(GameplayEventKind.DoubleJumpTakeoff, "double-jump-state-entry"));
        else if (JumpStarts.Contains(current) && !JumpActive.Contains(before))
            events.Add(Create(GameplayEventKind.JumpTakeoff, "jump-state-entry"));

        if (StrikeStates.Contains(current) && !StrikeStates.Contains(before))
            events.Add(Create(GameplayEventKind.PunchCommitted, "strike-state-entry"));

        if (HitReactions.Contains(current) && !HitReactions.Contains(before))
            events.Add(Create(GameplayEventKind.PlayerHitReaction, "hit-reaction-state-entry"));

        if (DeathSequenceStates.Contains(current) && !DeathSequenceStates.Contains(before))
            events.Add(Create(GameplayEventKind.HarryDeath, $"death-state-entry:{current}:{stateName ?? "unknown"}"));

        return events;

        GameplayEventObservation Create(GameplayEventKind kind, string subject) => new(
            ObservationId: $"player-state:{sessionId}:{checked(++sequence):D8}",
            Kind: kind,
            LevelArchiveId: levelArchiveId,
            LevelVisit: levelVisit,
            ObservedAtUtc: observedAtUtc,
            GameFrame: null,
            SubjectId: $"{subject}:{current}:{stateName ?? "unknown"}");
    }

    public void ResetBaseline()
    {
        context = null;
        previousState = null;
    }

    /// <summary>Continue event IDs after observations restored from a saved session.</summary>
    public void ResumeSequenceAfter(long previousSequence)
    {
        if (previousSequence < 0) throw new ArgumentOutOfRangeException(nameof(previousSequence));
        sequence = Math.Max(sequence, previousSequence);
    }
}
