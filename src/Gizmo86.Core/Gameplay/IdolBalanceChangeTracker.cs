namespace Gizmo86.Core.Gameplay;

/// <summary>
/// Converts sampled idol balances into signed balance-change observations. It deliberately
/// does not claim that an increase was a pickup or that a decrease was a shop purchase.
/// </summary>
public sealed class IdolBalanceChangeTracker
{
    private string? _sessionId;
    private string? _levelArchiveId;
    private int? _levelVisit;
    private byte? _previousBalance;
    private long _sequence;

    /// <summary>
    /// Observe a balance sample. The first sample in each process/level visit is a baseline;
    /// only later changes within that same context produce observations.
    /// </summary>
    public GameplayEventObservation? Observe(string sessionId, string? levelArchiveId,
        int? levelVisit, byte balance, DateTimeOffset observedAtUtc, long? gameFrame = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        if (levelVisit is <= 0)
            throw new ArgumentOutOfRangeException(nameof(levelVisit), "Level visit numbers start at one.");
        if (observedAtUtc == default || observedAtUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Observation timestamps must be non-default UTC values.", nameof(observedAtUtc));
        if (gameFrame is < 0)
            throw new ArgumentOutOfRangeException(nameof(gameFrame), "Game frame cannot be negative.");

        string? normalizedLevel = string.IsNullOrWhiteSpace(levelArchiveId) ? null : levelArchiveId.Trim();
        bool sameContext = string.Equals(_sessionId, sessionId, StringComparison.Ordinal) &&
            string.Equals(_levelArchiveId, normalizedLevel, StringComparison.OrdinalIgnoreCase) &&
            _levelVisit == levelVisit;

        if (!sameContext || _previousBalance is not byte previous)
        {
            _sessionId = sessionId;
            _levelArchiveId = normalizedLevel;
            _levelVisit = levelVisit;
            _previousBalance = balance;
            return null;
        }

        _previousBalance = balance;
        int delta = balance - previous;
        if (delta == 0)
            return null;

        long sequence = checked(++_sequence);
        return new GameplayEventObservation(
            ObservationId: $"idol-balance:{sessionId}:{sequence:D8}",
            Kind: GameplayEventKind.IdolBalanceChanged,
            LevelArchiveId: normalizedLevel,
            LevelVisit: levelVisit,
            ObservedAtUtc: observedAtUtc,
            GameFrame: gameFrame,
            SubjectId: delta > 0 ? "increase" : "decrease",
            Quantity: Math.Abs(delta));
    }

    /// <summary>Discard the current baseline after a known external edit or uncertain transition.</summary>
    public void ResetBaseline()
    {
        _sessionId = null;
        _levelArchiveId = null;
        _levelVisit = null;
        _previousBalance = null;
    }

    /// <summary>Continue event IDs after observations restored from a saved session.</summary>
    public void ResumeSequenceAfter(long previousSequence)
    {
        if (previousSequence < 0) throw new ArgumentOutOfRangeException(nameof(previousSequence));
        _sequence = Math.Max(_sequence, previousSequence);
    }
}
