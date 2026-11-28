namespace Gizmo86.Core.Gameplay;

/// <summary>
/// Converts sampled current-health changes into neutral point-delta observations. It does not
/// infer damage causes or deaths, and resets its baseline when the level visit or max health changes.
/// </summary>
public sealed class HealthChangeTracker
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
        int delta = current - previous;
        if (delta == 0)
            return null;

        return new GameplayEventObservation(
            ObservationId: $"health-delta:{sessionId}:{checked(++_sequence):D8}",
            Kind: delta < 0 ? GameplayEventKind.HealthLost : GameplayEventKind.HealthRestored,
            LevelArchiveId: normalizedLevel,
            LevelVisit: levelVisit,
            ObservedAtUtc: observedAtUtc,
            GameFrame: gameFrame,
            SubjectId: "sampled-health-points",
            Quantity: Math.Abs(delta));
    }

    public void ResetBaseline()
    {
        _sessionId = null;
        _levelArchiveId = null;
        _levelVisit = null;
        _previousCurrent = null;
        _previousMaximum = null;
    }

    /// <summary>Continue event IDs after observations restored from a saved session.</summary>
    public void ResumeSequenceAfter(long previousSequence)
    {
        if (previousSequence < 0) throw new ArgumentOutOfRangeException(nameof(previousSequence));
        _sequence = Math.Max(_sequence, previousSequence);
    }
}
