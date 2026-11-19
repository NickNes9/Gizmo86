namespace Gizmo86.Core.Gameplay;

/// <summary>
/// Records sampled transitions from positive health to zero. This is a possible death signal,
/// not proof of a death: direct edits can also reach zero and short transitions can be missed.
/// </summary>
public sealed class HealthZeroTransitionTracker
{
    private string? _sessionId;
    private string? _levelArchiveId;
    private int? _levelVisit;
    private int? _previousCurrent;
    private int? _previousMaximum;
    private long _sequence;

    public GameplayEventObservation? Observe(string sessionId, string? levelArchiveId,
        int? levelVisit, int current, int maximum, DateTimeOffset observedAtUtc, long? gameFrame = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        if (levelVisit is <= 0)
            throw new ArgumentOutOfRangeException(nameof(levelVisit), "Level visit numbers start at one.");
        if (maximum is < 1 or > 10 || current < 0 || current > maximum)
            throw new ArgumentOutOfRangeException(nameof(current), "Health values are outside the verified range.");
        if (observedAtUtc == default || observedAtUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Observation timestamps must be non-default UTC values.", nameof(observedAtUtc));
        if (gameFrame is < 0)
            throw new ArgumentOutOfRangeException(nameof(gameFrame), "Game frame cannot be negative.");

        string? normalizedLevel = string.IsNullOrWhiteSpace(levelArchiveId) ? null : levelArchiveId.Trim();
        bool sameContext = string.Equals(_sessionId, sessionId, StringComparison.Ordinal) &&
            string.Equals(_levelArchiveId, normalizedLevel, StringComparison.OrdinalIgnoreCase) &&
            _levelVisit == levelVisit && _previousMaximum == maximum;
        if (!sameContext || _previousCurrent is not int previous)
        {
            _sessionId = sessionId;
            _levelArchiveId = normalizedLevel;
            _levelVisit = levelVisit;
            _previousCurrent = current;
            _previousMaximum = maximum;
            return null;
        }

        _previousCurrent = current;
        if (previous <= 0 || current != 0)
            return null;

        return new GameplayEventObservation(
            ObservationId: $"health-zero:{sessionId}:{checked(++_sequence):D8}",
            Kind: GameplayEventKind.HealthReachedZero,
            LevelArchiveId: normalizedLevel,
            LevelVisit: levelVisit,
            ObservedAtUtc: observedAtUtc,
            GameFrame: gameFrame,
            SubjectId: "sampled-health-zero");
    }

    public void ResetBaseline()
    {
        _sessionId = null;
        _levelArchiveId = null;
        _levelVisit = null;
        _previousCurrent = null;
        _previousMaximum = null;
    }
}
