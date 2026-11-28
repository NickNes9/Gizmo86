namespace Gizmo86.Core.Gameplay;

/// <summary>Committed gameplay outcomes that can be counted after a reliable signal is identified.</summary>
public enum GameplayEventKind
{
    JumpTakeoff,
    DoubleJumpTakeoff,
    PunchCommitted,
    SlingShotFired,
    TntThrown,
    EnemyDefeated,
    HarryDeath,
    // Legacy serialized kind; TryRecord normalizes this to HarryDeath with subjectId crocodile.
    CrocodileDeath,
    // Legacy serialized kind; TryRecord normalizes this to HarryDeath with subjectId pitfall.
    PitfallDeath,
    IdolBalanceChanged,
    IdolGained,
    IdolSpent,
    ItemAcquired,
    ItemRemoved,
    ItemUsed,
    HealthLost,
    HealthRestored,
    HealthReachedZero,
    CheckpointActivated,
    PlayerHitReaction,
    AirborneDuration,
    FallDistance,
    DistanceTravelled,
    // Credited when the native death event retains a recent, run-scoped latest-hit
    // source matching Harry or a tracked player-fired projectile.
    EnemyKilledByPlayer,
    // A player-owned projectile launch was observed, but its item type is not yet classified.
    ProjectileLaunched,
    // Ownership changed from locked to unlocked between two valid live reads.
    AbilityUnlocked,
    // Native Shaman message changed the expected reward and spent idols in one call.
    ShamanRewardObserved,
    // A native SetDead record with a beast class not yet mapped by Gizmo; diagnostic only.
    UnmappedBeastDeathObserved,
    // Gizmo's Kill All action caused the terminal death. This remains separate from
    // player-attributed kills while the ordinary EnemyDefeated event still counts it.
    KillAllEnemyDefeated
}

/// <summary>
/// One observed outcome. ObservationId must be stable for repeated observations of the same
/// engine event so polling cannot increment a counter more than once. SubjectId identifies an
/// event-specific item, enemy, idol class, or death cause. Quantity is a non-negative amount
/// associated with the event, when the source can report one.
/// </summary>
public sealed record GameplayEventObservation(
    string ObservationId,
    GameplayEventKind Kind,
    string? LevelArchiveId,
    int? LevelVisit,
    DateTimeOffset ObservedAtUtc,
    long? GameFrame,
    string? SubjectId = null,
    long? Quantity = null,
    string? Details = null);

public sealed record GameplayEventCounterSummary(
    GameplayEventKind Kind,
    long Total,
    IReadOnlyDictionary<string, long> ByLevelVisit,
    IReadOnlyDictionary<string, long> BySubject,
    long? QuantityTotal,
    IReadOnlyDictionary<string, long> QuantityByLevelVisit,
    IReadOnlyDictionary<string, long> QuantityBySubject);

/// <summary>
/// In-memory aggregation foundation for gameplay statistics. The caller must supply verified
/// committed events; this class does not infer events from memory addresses or script names.
/// </summary>
public sealed class GameplayEventLedger
{
    private readonly object _gate = new();
    private readonly HashSet<string> _observationIds = new(StringComparer.Ordinal);
    private readonly List<GameplayEventObservation> _observations = [];

    public bool TryRecord(GameplayEventObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if (string.IsNullOrWhiteSpace(observation.ObservationId))
            throw new ArgumentException("An observation needs a stable, non-empty ID.", nameof(observation));
        if (!Enum.IsDefined(observation.Kind))
            throw new ArgumentOutOfRangeException(nameof(observation), "Event kind is not defined.");
        observation = observation.Kind switch
        {
            GameplayEventKind.CrocodileDeath => observation with
            {
                Kind = GameplayEventKind.HarryDeath,
                SubjectId = "crocodile"
            },
            GameplayEventKind.PitfallDeath => observation with
            {
                Kind = GameplayEventKind.HarryDeath,
                SubjectId = "pitfall"
            },
            _ => observation
        };
        if (observation.LevelVisit is <= 0)
            throw new ArgumentOutOfRangeException(nameof(observation), "Level visit numbers start at one.");
        if (observation.GameFrame is < 0)
            throw new ArgumentOutOfRangeException(nameof(observation), "Game frame cannot be negative.");
        if (observation.ObservedAtUtc == default)
            throw new ArgumentException("An observation needs a non-default timestamp.", nameof(observation));
        if (observation.ObservedAtUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Observation timestamps must be UTC.", nameof(observation));
        if (observation.Quantity is < 0)
            throw new ArgumentOutOfRangeException(nameof(observation), "Event quantity cannot be negative.");

        lock (_gate)
        {
            if (!_observationIds.Add(observation.ObservationId)) return false;
            _observations.Add(observation with
            {
                LevelArchiveId = Normalize(observation.LevelArchiveId),
                SubjectId = Normalize(observation.SubjectId)
            });
            return true;
        }
    }

    public IReadOnlyList<GameplayEventObservation> SnapshotObservations()
    {
        lock (_gate) return Array.AsReadOnly(_observations.ToArray());
    }

    public IReadOnlyList<GameplayEventCounterSummary> SnapshotCounters()
    {
        lock (_gate)
        {
            return Enum.GetValues<GameplayEventKind>()
                .Where(kind => kind is not GameplayEventKind.CrocodileDeath and not GameplayEventKind.PitfallDeath)
                .Select(kind =>
                {
                    GameplayEventObservation[] matches = _observations.Where(item => item.Kind == kind).ToArray();
                    IReadOnlyDictionary<string, long> visits = matches
                        .GroupBy(LevelVisitKey, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(group => group.Key, group => (long)group.Count(), StringComparer.OrdinalIgnoreCase);
                    IReadOnlyDictionary<string, long> subjects = matches
                        .Where(item => item.SubjectId is not null)
                        .GroupBy(item => item.SubjectId!, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(group => group.Key, group => (long)group.Count(), StringComparer.OrdinalIgnoreCase);
                    GameplayEventObservation[] quantities = matches.Where(item => item.Quantity.HasValue).ToArray();
                    long? quantityTotal = quantities.Length > 0
                        ? quantities.Sum(item => item.Quantity!.Value)
                        : null;
                    IReadOnlyDictionary<string, long> quantityByVisit = quantities
                        .GroupBy(LevelVisitKey, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity!.Value), StringComparer.OrdinalIgnoreCase);
                    IReadOnlyDictionary<string, long> quantityBySubject = quantities
                        .Where(item => item.SubjectId is not null)
                        .GroupBy(item => item.SubjectId!, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity!.Value), StringComparer.OrdinalIgnoreCase);
                    return new GameplayEventCounterSummary(kind, matches.LongLength, visits, subjects,
                        quantityTotal, quantityByVisit, quantityBySubject);
                })
                .ToArray();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _observationIds.Clear();
            _observations.Clear();
        }
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string LevelVisitKey(GameplayEventObservation observation)
    {
        string level = string.IsNullOrWhiteSpace(observation.LevelArchiveId)
            ? "(unknown level)"
            : observation.LevelArchiveId;
        return observation.LevelVisit is int visit ? $"{level} · visit {visit}" : level;
    }
}
