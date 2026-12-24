using Gizmo86.Core.Gameplay;

namespace Gizmo86.Core.Tests;

public sealed class GameplayEventLedgerTests
{
    private static readonly DateTimeOffset ObservedAt =
        new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SnapshotCountersAggregatesEachAcceptedObservationIncrementally()
    {
        var ledger = new GameplayEventLedger();
        ledger.TryRecord(Observation("health-1", GameplayEventKind.HealthLost, "A", 1, "hazard", 2));
        var firstSnapshot = ledger.SnapshotCounters();
        ledger.TryRecord(Observation("health-2", GameplayEventKind.HealthLost, " a ", 1, "HAZARD", 3));
        ledger.TryRecord(Observation("health-3", GameplayEventKind.HealthLost, "B", 2, "enemy", 1));

        GameplayEventCounterSummary current = Assert.Single(ledger.SnapshotCounters(),
            counter => counter.Kind == GameplayEventKind.HealthLost);
        Assert.Equal(3L, current.Total);
        Assert.Equal(2L, current.ByLevelVisit["A · visit 1"]);
        Assert.Equal(1L, current.ByLevelVisit["B · visit 2"]);
        Assert.Equal(2L, current.BySubject["hazard"]);
        Assert.Equal(6L, current.QuantityTotal);
        Assert.Equal(5L, current.QuantityBySubject["hazard"]);

        // Previously handed-out summaries remain stable when later observations arrive.
        GameplayEventCounterSummary previous = Assert.Single(firstSnapshot,
            counter => counter.Kind == GameplayEventKind.HealthLost);
        Assert.Equal(1L, previous.Total);
        Assert.Equal(2L, previous.QuantityTotal);
    }

    [Fact]
    public void DuplicateObservationDoesNotIncrementAggregates()
    {
        var ledger = new GameplayEventLedger();
        var observation = Observation("same-event", GameplayEventKind.TntThrown, "A", 3, "tnt");

        Assert.True(ledger.TryRecord(observation));
        Assert.False(ledger.TryRecord(observation with { SubjectId = "changed" }));

        GameplayEventCounterSummary summary = Assert.Single(ledger.SnapshotCounters(),
            counter => counter.Kind == GameplayEventKind.TntThrown);
        Assert.Equal(1L, summary.Total);
        Assert.Equal(1L, summary.BySubject["tnt"]);
        Assert.False(summary.BySubject.ContainsKey("changed"));
    }

    [Fact]
    public void ClearResetsAggregatesAndAllowsNewObservations()
    {
        var ledger = new GameplayEventLedger();
        ledger.TryRecord(Observation("fall-1", GameplayEventKind.FallDistance, "A", 1, quantity: 900));
        ledger.Clear();

        GameplayEventCounterSummary cleared = Assert.Single(ledger.SnapshotCounters(),
            counter => counter.Kind == GameplayEventKind.FallDistance);
        Assert.Equal(0L, cleared.Total);
        Assert.Null(cleared.QuantityTotal);
        Assert.Equal(0L, ledger.LongestFallDistance);

        Assert.True(ledger.TryRecord(Observation("fall-2", GameplayEventKind.FallDistance, "A", 1, quantity: 150)));
        GameplayEventCounterSummary afterNewEvent = Assert.Single(ledger.SnapshotCounters(),
            counter => counter.Kind == GameplayEventKind.FallDistance);
        Assert.Equal(1L, afterNewEvent.Total);
        Assert.Equal(150L, afterNewEvent.QuantityTotal);
        Assert.Equal(150L, ledger.LongestFallDistance);
    }

    private static GameplayEventObservation Observation(string id, GameplayEventKind kind,
        string? level, int? visit, string? subject = null, long? quantity = null) =>
        new(id, kind, level, visit, ObservedAt, null, subject, quantity);
}
