using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Numerics;
using Gizmo86.Core.Gameplay;
using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    const int RouteInterval = 100;
    const int FallbackDeathCorrelationWindowMs = 10_000;
    readonly HealthChangeTracker healthChanges = new();
    readonly IdolBalanceChangeTracker idolBalanceChanges = new();
    readonly PlayerStateEventTracker playerStateChanges = new();
    readonly PlayerMovementEventTracker playerMovementChanges = new();
    readonly Dictionary<string, bool> enemyDeathBaseline = new(StringComparer.Ordinal);
    readonly Dictionary<string, int> enemyDeathGenerations = new(StringComparer.Ordinal);
    readonly HashSet<string> nativeEnemyDeathLifetimes = new(StringComparer.Ordinal);
    readonly Dictionary<string, List<FallbackEnemyDeath>> pendingFallbackEnemyDeaths = new(StringComparer.Ordinal);
    readonly Dictionary<uint, int> levelVisitByCrc = [];
    IReadOnlyDictionary<string, bool?>? abilityObservationBaseline;
    IReadOnlyDictionary<string, bool>? inventoryOwnershipObservationBaseline;
    uint inventoryOwnershipObservationLevelCrc;
    int? inventoryOwnershipObservationLevelVisit;
    long? abilityObservationPlayerAddress;
    uint abilityObservationLevelCrc;
    int? abilityObservationLevelVisit;
    bool abilityObservationInFlight;
    bool inventoryOwnershipObservationInFlight;
    bool inventoryOwnershipAvailable;
    long lastAbilityObservationReadTimestamp;
    long lastInventoryOwnershipObservationReadTimestamp;
    long lastShamanRewardLogReadTimestamp;
    long abilityObservationGeneration;
    long inventoryOwnershipObservationGeneration;
    int shamanRewardLogProcessId;
    uint shamanRewardLogHeaderTick;
    string? shamanRewardLogPath;
    long shamanRewardLogOffset, shamanRewardLineStartOffset, shamanRewardLogGeneration;
    readonly List<byte> shamanRewardLineBytes = [];
    bool shamanRewardLineOverflow, shamanRewardAvailable;
    GameplayEventLedger runLedger = new();
    Guid runId = Guid.Empty;
    DateTimeOffset runStart;
    uint? activeLevel;
    int visit;
    int liveGhostTransparencyPercent = 40;
    int liveGhostDelayTenths = 50;
    bool liveGhostConfigured, liveGhostEnabled;
    string liveGhostControlWarning = "";
    bool healthAvailable, idolBalanceAvailable, playerStateAvailable, enemyDeathAvailable, enemyKillAvailable,
        projectileLaunchAvailable, abilityUnlockAvailable, movementStatsAvailable, enemyDeathScanInFlight;
    string enemyDeathSourceStatus = "Waiting for Pitfall.";
    string latestNativeKillCredit = "No native death observed this session.";
    long lastEnemyDeathScanTimestamp;
    long lastFallbackEnemyDeathPruneTimestamp;
    long fallbackEnemyDeathSequence;
    long lastNativeEnemyDeathSequence;
    long lastNativeProjectileLaunchSequence;
    long nativeProjectileLaunchEpoch;
    long nativeProjectileLaunchEventsOverwritten;
    int nativeProjectileLaunchProcessId;
    long nativeEnemyDeathEventsOverwritten;
    long runStartTickCount;
    int nativeEnemyDeathProcessId;
    bool nativeEnemyDeathChannelSeen;
    bool nativeEnemyDeathChannelAvailable;
    bool nativeEnemyDeathChannelWaitingLogged;
    RouteRecording? recording;
    PlayerRouteTraceDocument? savedRoute;
    Action? displayGhost;
    string observationStorageWarning = "";
    static string ObservationPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86.Next", "last-statistics.json");

    sealed record RouteRecording(int Pid, string Fingerprint, long Start, DateTimeOffset StartUtc,
        List<PlayerRouteTraceSample> Samples);
    sealed record FallbackEnemyDeath(int Visit, int Generation, long ObservedAtStopwatchTicks);

    void ResetRun(int? pid)
    {
        if (recording is not null && recording.Pid != pid) StopRoute();
        if (processId is not null && processId != pid) SaveObservations();
        ResetObservationBaseline();
        ResetAbilityObservationBaseline();
        shamanRewardLogProcessId = 0;
        shamanRewardLogHeaderTick = 0;
        shamanRewardLogPath = null;
        shamanRewardLogOffset = shamanRewardLineStartOffset = 0;
        lastShamanRewardLogReadTimestamp = 0;
        shamanRewardLineBytes.Clear();
        shamanRewardLineOverflow = false;
        shamanRewardAvailable = false;
        activeLevel = null;
        visit = 0;
        lastEnemyDeathScanTimestamp = 0;
        lastFallbackEnemyDeathPruneTimestamp = 0;
        fallbackEnemyDeathSequence = 0;
        lastNativeEnemyDeathSequence = 0;
        lastNativeProjectileLaunchSequence = 0;
        nativeProjectileLaunchEpoch = 0;
        nativeProjectileLaunchEventsOverwritten = 0;
        nativeProjectileLaunchProcessId = 0;
        nativeEnemyDeathEventsOverwritten = 0;
        nativeEnemyDeathProcessId = 0;
        nativeEnemyDeathChannelSeen = false;
        nativeEnemyDeathChannelAvailable = false;
        nativeEnemyDeathChannelWaitingLogged = false;
        enemyDeathSourceStatus = pid is null
            ? "Pitfall is disconnected."
            : "Looking for the native enemy-death observer.";
        levelVisitByCrc.Clear();
        enemyDeathBaseline.Clear();
        enemyDeathGenerations.Clear();
        nativeEnemyDeathLifetimes.Clear();
        pendingFallbackEnemyDeaths.Clear();
        if (pid is null) return;
        latestNativeKillCredit = "No native death observed this session.";
        runLedger = new();
        runId = Guid.NewGuid();
        runStart = DateTimeOffset.UtcNow;
        runStartTickCount = Environment.TickCount64;
        healthAvailable = idolBalanceAvailable = playerStateAvailable = enemyDeathAvailable = enemyKillAvailable =
            projectileLaunchAvailable = abilityUnlockAvailable = movementStatsAvailable = inventoryOwnershipAvailable = false;
    }

    void SaveObservations()
    {
        if (runId == Guid.Empty || (!healthAvailable && !idolBalanceAvailable && !playerStateAvailable && !movementStatsAvailable &&
            !enemyDeathAvailable && !enemyKillAvailable &&
            !projectileLaunchAvailable && !abilityUnlockAvailable && !inventoryOwnershipAvailable &&
            !shamanRewardAvailable)) return;
        try
        {
            GameplayEventRunStore.Save(ObservationPath, runId, runStart, runLedger);
            observationStorageWarning = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        { observationStorageWarning = error.Message; }
    }

    void RestoreObservations()
    {
        try
        {
            if (!File.Exists(ObservationPath)) return;
            var retained = GameplayEventRunStore.Load(ObservationPath);
            runId = retained.RunId;
            runStart = retained.StartedAtUtc;
            // A monotonic tick origin cannot be restored across Gizmo launches. Start
            // native enemy-event filtering when the retained session is reattached.
            runStartTickCount = Environment.TickCount64;
            runLedger = retained.Ledger;
            IReadOnlyList<GameplayEventObservation> restoredObservations = runLedger.SnapshotObservations();
            visit = restoredObservations.Select(observation => observation.LevelVisit ?? 0).DefaultIfEmpty(0).Max();
            healthChanges.ResumeSequenceAfter(MaxObservationSequence(restoredObservations, "health-delta:"));
            idolBalanceChanges.ResumeSequenceAfter(MaxObservationSequence(restoredObservations, "idol-balance:"));
            playerStateChanges.ResumeSequenceAfter(MaxObservationSequence(restoredObservations, "player-state:"));
            playerMovementChanges.ResumeSequenceAfter(MaxObservationSequence(restoredObservations, "player-movement:"));
            // SnapshotCounters intentionally includes every known kind, even when its total is
            // zero. Availability must reflect observations that were actually captured.
            var kinds = runLedger.SnapshotObservations().Select(observation => observation.Kind).ToHashSet();
            healthAvailable = kinds.Contains(GameplayEventKind.HealthLost) || kinds.Contains(GameplayEventKind.HealthRestored);
            idolBalanceAvailable = kinds.Contains(GameplayEventKind.IdolBalanceChanged);
            playerStateAvailable = kinds.Contains(GameplayEventKind.JumpTakeoff) ||
                kinds.Contains(GameplayEventKind.DoubleJumpTakeoff) ||
                kinds.Contains(GameplayEventKind.PunchCommitted) || kinds.Contains(GameplayEventKind.PlayerHitReaction) ||
                kinds.Contains(GameplayEventKind.HarryDeath);
            movementStatsAvailable = kinds.Contains(GameplayEventKind.AirborneDuration) ||
                kinds.Contains(GameplayEventKind.FallDistance) || kinds.Contains(GameplayEventKind.DistanceTravelled);
            enemyDeathAvailable = kinds.Contains(GameplayEventKind.EnemyDefeated);
            enemyKillAvailable = kinds.Contains(GameplayEventKind.EnemyKilledByPlayer);
            projectileLaunchAvailable = kinds.Contains(GameplayEventKind.ProjectileLaunched);
            abilityUnlockAvailable = kinds.Contains(GameplayEventKind.AbilityUnlocked);
            inventoryOwnershipAvailable = kinds.Contains(GameplayEventKind.ItemAcquired) ||
                kinds.Contains(GameplayEventKind.ItemRemoved);
            shamanRewardAvailable = kinds.Contains(GameplayEventKind.ShamanRewardObserved);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        { observationStorageWarning = error.Message; }
    }

    static long MaxObservationSequence(IEnumerable<GameplayEventObservation> observations, string prefix)
    {
        long maximum = 0;
        foreach (GameplayEventObservation observation in observations)
        {
            string id = observation.ObservationId;
            if (!id.StartsWith(prefix, StringComparison.Ordinal)) continue;
            int separator = id.LastIndexOf(':');
            if (separator < 0 || separator == id.Length - 1 ||
                !long.TryParse(id.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out long sequence))
                continue;
            maximum = Math.Max(maximum, sequence);
        }
        return maximum;
    }

    void ResetObservationBaseline()
    {
        healthChanges.ResetBaseline();
        idolBalanceChanges.ResetBaseline();
        playerStateChanges.ResetBaseline();
        playerMovementChanges.ResetBaseline();
        enemyDeathBaseline.Clear();
        ResetInventoryOwnershipObservationBaseline();
    }

    void ResetInventoryOwnershipObservationBaseline()
    {
        inventoryOwnershipObservationGeneration++;
        inventoryOwnershipObservationBaseline = null;
        inventoryOwnershipObservationLevelCrc = 0;
        inventoryOwnershipObservationLevelVisit = null;
        lastInventoryOwnershipObservationReadTimestamp = 0;
    }

    void ObserveInventoryOwnership(IReadOnlyDictionary<string, bool> current, uint levelCrc,
        int? levelVisit, long generation)
    {
        if (generation != inventoryOwnershipObservationGeneration) return;
        inventoryOwnershipAvailable = true;
        IReadOnlyDictionary<string, bool>? previous = inventoryOwnershipObservationBaseline;
        bool sameContext = inventoryOwnershipObservationLevelCrc == levelCrc &&
            inventoryOwnershipObservationLevelVisit == levelVisit;
        if (previous is not null && sameContext)
        {
            foreach (PcLiveInventoryItem item in PcLiveResourceAmountService.InventoryItems)
            {
                // Source candidates can inform diagnostics, but should not become named
                // gameplay statistics until their PC ownership mapping is confirmed.
                if (item.IsCandidate) continue;
                if (!previous.TryGetValue(item.Id, out bool wasOwned) ||
                    !current.TryGetValue(item.Id, out bool isOwned) || wasOwned == isOwned) continue;
                DateTimeOffset observedAt = DateTimeOffset.UtcNow;
                GameplayEventKind kind = isOwned ? GameplayEventKind.ItemAcquired : GameplayEventKind.ItemRemoved;
                string verb = isOwned ? "acquired" : "removed";
                runLedger.TryRecord(new(
                    ObservationId: $"inventory-{verb}:{runId:N}:{levelCrc:X8}:{levelVisit}:{item.Id}:{observedAt.UtcTicks}",
                    Kind: kind,
                    LevelArchiveId: PcLevelNames.Resolve(levelCrc),
                    LevelVisit: levelVisit,
                    ObservedAtUtc: observedAt,
                    GameFrame: null,
                    SubjectId: item.Id,
                    Details: $"{item.Name} ownership changed from {(wasOwned ? "owned" : "not owned")} to {(isOwned ? "owned" : "not owned")} between successful live reads; the source is unknown."));
                LogPitfallEvent($"Inventory ownership changed · {item.Name} {verb} · source unknown · level {levelCrc:X8}");
            }
        }
        inventoryOwnershipObservationBaseline = new Dictionary<string, bool>(current, StringComparer.Ordinal);
        inventoryOwnershipObservationLevelCrc = levelCrc;
        inventoryOwnershipObservationLevelVisit = levelVisit;
    }

    void ObserveRun(PcRuntimeTelemetrySnapshot? current)
    {
        if (current is null || current.CurrentLevelCrc == 0)
        {
            ResetObservationBaseline();
            return;
        }
        if (activeLevel != current.CurrentLevelCrc)
        {
            activeLevel = current.CurrentLevelCrc;
            visit++;
            levelVisitByCrc[current.CurrentLevelCrc] = visit;
            enemyDeathBaseline.Clear();
            enemyDeathGenerations.Clear();
            nativeEnemyDeathLifetimes.Clear();
            playerMovementChanges.ResetBaseline();
            RecordMapLevelEntry(current.CurrentLevelCrc);
        }
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (recording is { } capture && capture.Pid == processId &&
            float.IsFinite(current.HarryX) && float.IsFinite(current.HarryY) && float.IsFinite(current.HarryZ))
        {
            capture.Samples.Add(new(capture.Samples.Count + 1, Stopwatch.GetTimestamp() - capture.Start, null,
                now, current.CurrentLevelCrc, PcLevelNames.Resolve(current.CurrentLevelCrc), visit,
                current.ActiveCharacter, current.HarryX, current.HarryY, current.HarryZ,
                current.RotationEulerX, current.RotationEulerY, current.RotationEulerZ));
            if (capture.Samples.Count >= 100_000) StopRoute();
        }
        if (changingCheats)
        {
            ResetObservationBaseline();
            return;
        }
        string id = runId.ToString("N");
        if (current.Health is { Maximum: >= 1 and <= 10 } hp && hp.Current >= 0 && hp.Current <= hp.Maximum)
        {
            healthAvailable = true;
            if (healthChanges.Observe(id, current.CurrentLevel, visit, hp.Current, hp.Maximum, now) is { } change)
                runLedger.TryRecord(change);
        }
        else healthChanges.ResetBaseline();
        if (current.IdolCount is byte idolCount)
        {
            idolBalanceAvailable = true;
            if (idolBalanceChanges.Observe(id, current.CurrentLevel, visit, idolCount, now) is { } idolChange)
            {
                runLedger.TryRecord(idolChange);
                string direction = idolChange.SubjectId == "increase" ? "increased" : "decreased";
                LogPitfallEvent($"Idol balance {direction} by {idolChange.Quantity} · cause unknown · level {current.CurrentLevelCrc:X8}");
                if (idolChange.SubjectId == "increase")
                    RecordMapIdolGain(current.CurrentLevelCrc, idolChange.Quantity ?? 0,
                        new Vector3(current.HarryX, current.HarryY, current.HarryZ));
            }
        }
        else idolBalanceChanges.ResetBaseline();
        if (current.PlayerStateIndex is not null || current.PlayerStateName is not null)
        {
            playerStateAvailable = true;
            foreach (GameplayEventObservation observation in playerStateChanges.Observe(id, current.CurrentLevel, visit,
                current.ActiveCharacter, current.PlayerStateIndex, current.PlayerStateName, now))
                runLedger.TryRecord(observation);
        }
        else playerStateChanges.ResetBaseline();

        if (current.PlayerStateIndex is int stateIndex &&
            float.IsFinite(current.HarryX) && float.IsFinite(current.HarryY) && float.IsFinite(current.HarryZ))
        {
            movementStatsAvailable = true;
            foreach (GameplayEventObservation observation in playerMovementChanges.Observe(id,
                current.CurrentLevel, visit, current.ActiveCharacter, stateIndex,
                new Vector3(current.HarryX, current.HarryY, current.HarryZ), now))
                runLedger.TryRecord(observation);
        }
        else playerMovementChanges.ResetBaseline();

        // Keep sampled counters visible while the Statistics page is open. Native
        // deaths refresh this page on their own event path; health and player-state
        // observations otherwise only changed the ledger behind a stale display.
        if (route == "Statistics") DisplayStatistics();
    }

    void StartEnemyDeathSample(int pid, string executablePath, uint levelCrc)
    {
        if (levelCrc == 0) return;

        // Keep draining the native event ring while Gizmo is applying a cheat.
        // Kill All publishes its terminal deaths during that window; skipping this
        // poll could leave the counters stale until another unrelated update.

        long monotonicNow = Stopwatch.GetTimestamp();
        if (lastShamanRewardLogReadTimestamp == 0 ||
            Stopwatch.GetElapsedTime(lastShamanRewardLogReadTimestamp, monotonicNow) >= TimeSpan.FromSeconds(1))
        {
            lastShamanRewardLogReadTimestamp = monotonicNow;
            if (install is { IsPlausible: true })
                ObserveShamanRewardLog(pid, DisplayShim.LogPath(install.GameDirectory));
        }
        if (lastFallbackEnemyDeathPruneTimestamp == 0 ||
            Stopwatch.GetElapsedTime(lastFallbackEnemyDeathPruneTimestamp, monotonicNow) >= TimeSpan.FromSeconds(1))
        {
            lastFallbackEnemyDeathPruneTimestamp = monotonicNow;
            PrunePendingFallbackEnemyDeaths(monotonicNow);
        }

        if (nativeProjectileLaunchProcessId != pid)
        {
            nativeProjectileLaunchProcessId = pid;
            lastNativeProjectileLaunchSequence = 0;
            nativeProjectileLaunchEpoch = 0;
            nativeProjectileLaunchEventsOverwritten = 0;
        }
        bool projectileChannelRead = PcLaunchCheatService.TryReadNativeProjectileLaunches(pid,
            lastNativeProjectileLaunchSequence, out long projectileTotalSequence,
            out long projectileConsumedThrough, out long projectileOverwritten,
            out IReadOnlyList<PcNativeProjectileLaunch> projectileLaunches);
        if (projectileChannelRead)
        {
            projectileLaunchAvailable = true;
            if (projectileTotalSequence < lastNativeProjectileLaunchSequence)
            {
                lastNativeProjectileLaunchSequence = 0;
                nativeProjectileLaunchEpoch = nativeProjectileLaunchEpoch == long.MaxValue ? 1 : nativeProjectileLaunchEpoch + 1;
                nativeProjectileLaunchEventsOverwritten = 0;
            }
            else
            {
                nativeProjectileLaunchEventsOverwritten += projectileOverwritten;
                DateTimeOffset launchObservedAt = DateTimeOffset.UtcNow;
                foreach (PcNativeProjectileLaunch launch in projectileLaunches)
                {
                    if (!OccurredDuringRun(launch.TickMs, runStartTickCount)) continue;
                    uint eventLevel = launch.LevelCrc != 0 ? launch.LevelCrc : levelCrc;
                    int? eventVisit = levelVisitByCrc.TryGetValue(eventLevel, out int knownVisit)
                        ? knownVisit
                        : eventLevel == levelCrc ? visit : null;
                    string typeInfoEvidence = launch.TypeInfoResourceCrcCandidate == 0
                        ? "type-info CRC unavailable"
                        : $"candidate type-info resource CRC 0x{launch.TypeInfoResourceCrcCandidate:X8}; classification pending";
                    runLedger.TryRecord(new(
                        ObservationId: $"projectile-launched:{runId:N}:{nativeProjectileLaunchEpoch}:{launch.Sequence}",
                        Kind: GameplayEventKind.ProjectileLaunched,
                        LevelArchiveId: PcLevelNames.Resolve(eventLevel),
                        LevelVisit: eventVisit,
                        ObservedAtUtc: launchObservedAt,
                        GameFrame: null,
                        SubjectId: $"unclassified-vtable-{launch.ProjectileVtableRva:X8}",
                        Details: $"Player-owned projectile launch observed; item type is not yet classified (vtable RVA 0x{launch.ProjectileVtableRva:X8}; {typeInfoEvidence})."));
                    LogPitfallEvent($"Player projectile launched · unclassified · vtable RVA 0x{launch.ProjectileVtableRva:X8} · {typeInfoEvidence} · level {eventLevel:X8}");
                }
                lastNativeProjectileLaunchSequence = projectileConsumedThrough;
            }
        }
        // The native ring is named per Pitfall PID and starts its sequence at
        // zero for every process. Reset the cursor before reading a replacement
        // process; carrying the previous game's sequence can silently skip all
        // deaths until the new ring catches up to that old count.
        if (nativeEnemyDeathProcessId != pid)
        {
            nativeEnemyDeathProcessId = pid;
            lastNativeEnemyDeathSequence = 0;
            nativeEnemyDeathEventsOverwritten = 0;
            nativeEnemyDeathChannelSeen = false;
            nativeEnemyDeathChannelAvailable = false;
            nativeEnemyDeathChannelWaitingLogged = false;
            lastEnemyDeathScanTimestamp = 0;
            lastFallbackEnemyDeathPruneTimestamp = 0;
            fallbackEnemyDeathSequence = 0;
            pendingFallbackEnemyDeaths.Clear();
            enemyDeathBaseline.Clear();
            enemyDeathSourceStatus = "Connecting to this Pitfall session.";
            LogPitfallEvent($"Statistics observer attached to Pitfall PID {pid}; reset the process-scoped native event cursor.");
        }

        bool nativeChannelRead = PcLaunchCheatService.TryReadNativeEnemyDeaths(pid, lastNativeEnemyDeathSequence,
            out long totalSequence, out long consumedThrough, out long overwritten,
            out IReadOnlyList<PcNativeEnemyDeath> nativeDeaths, out string? channelFailure);
        if (nativeChannelRead)
        {
            bool firstChannelRead = !nativeEnemyDeathChannelSeen;
            nativeEnemyDeathChannelSeen = true;
            nativeEnemyDeathChannelAvailable = true;
            enemyKillAvailable = true;
            enemyDeathAvailable = true;
            if (totalSequence < lastNativeEnemyDeathSequence)
            {
                // The ring buffer restarted under the same PID. Re-read it from
                // sequence zero next pulse instead of restoring the old cursor.
                lastNativeEnemyDeathSequence = 0;
                enemyDeathSourceStatus = "Native event channel restarted; resynchronizing.";
                DisplayStatistics();
                return;
            }

            enemyDeathSourceStatus = "Native enemy-death events are connected.";
            if (firstChannelRead)
                LogPitfallEvent($"Enemy-death observer connected · PID {pid} · native records already present {totalSequence:N0}");
            nativeEnemyDeathChannelWaitingLogged = false;
            nativeEnemyDeathEventsOverwritten += overwritten;
            DateTimeOffset observedAt = DateTimeOffset.UtcNow;
            int tickNow = Environment.TickCount;
            foreach (PcNativeEnemyDeath death in nativeDeaths)
            {
                if (!OccurredDuringRun(death.TickMs, runStartTickCount))
                {
                    LogPitfallEvent($"Native enemy death ignored by current statistics run · sequence {death.Sequence} · entity {death.EntityId:X8} · event tick {unchecked((uint)death.TickMs)} precedes run start");
                    continue;
                }
                uint eventLevel = death.LevelCrc != 0 ? death.LevelCrc : levelCrc;
                int? eventVisit = levelVisitByCrc.TryGetValue(eventLevel, out int knownVisit)
                    ? knownVisit
                    : eventLevel == levelCrc ? visit : null;
                string entityKey = $"{eventLevel:X8}:{death.EntityId:X8}";
                bool matchedFallback = TryTakeFallbackEnemyDeath(eventLevel, death, tickNow, monotonicNow,
                    out int generation, out int fallbackVisit);
                if (matchedFallback) eventVisit = fallbackVisit;
                else generation = enemyDeathGenerations.GetValueOrDefault(entityKey);
                string nativeLifetime = $"{eventLevel:X8}:{eventVisit ?? 0}:{death.EnemyType}:{death.EntityId:X8}:{generation:D4}";
                if (!matchedFallback && nativeEnemyDeathLifetimes.Contains(nativeLifetime))
                {
                    // SetDead only publishes a first dead-state transition. Seeing
                    // the same entity ID again on that native path means a later
                    // lifetime; a snapshot alive transition may already have advanced it.
                    generation = checked(generation + 1);
                    enemyDeathGenerations[entityKey] = generation;
                    nativeLifetime = $"{eventLevel:X8}:{eventVisit ?? 0}:{death.EnemyType}:{death.EntityId:X8}:{generation:D4}";
                }
                // Keep the snapshot baseline warm while native events are active. If
                // the observer misses a death, the slower state transition remains a
                // backup; both paths use the same lifetime ID and therefore dedupe.
                if (eventVisit == visit && eventLevel == levelCrc &&
                    generation == enemyDeathGenerations.GetValueOrDefault(entityKey))
                    enemyDeathBaseline[entityKey] = true;
                nativeEnemyDeathLifetimes.Add(nativeLifetime);
                string hitEvidence = DescribeEnemyHitEvidence(death);
                RecordEnemyDeath(eventLevel, eventVisit, death.EntityId, death.EnemyType,
                    generation, observedAt, hitEvidence);
                if (death.LastHitAgeMs == -2)
                {
                    runLedger.TryRecord(new(
                        ObservationId: $"enemy-kill-all:{runId:N}:{eventLevel:X8}:{eventVisit ?? 0}:{death.EnemyType}:{death.EntityId:X8}:{generation:D4}",
                        Kind: GameplayEventKind.KillAllEnemyDefeated,
                        LevelArchiveId: PcLevelNames.Resolve(eventLevel),
                        LevelVisit: eventVisit,
                        ObservedAtUtc: observedAt,
                        GameFrame: null,
                        SubjectId: $"{death.EnemyType}:{death.EntityId:X8}",
                        Quantity: 1,
                        Details: "Terminal enemy death was caused by Gizmo's Kill All action; not a player-attributed kill."));
                    LogPitfallEvent($"Kill All defeat recorded separately · {death.EnemyType} · entity {death.EntityId:X8} · level {eventLevel:X8}");
                }
                LogPitfallEvent($"Enemy death · {death.EnemyType} · entity {death.EntityId:X8} · level {eventLevel:X8} · {hitEvidence}");
                // A native SetDead can occur just after a run starts even though
                // the lethal hit happened before it. Keep the player-kill total
                // scoped to attacks performed during this run, not merely the
                // later terminal-death callback.
                bool hitOccurredDuringRun = OccurredDuringRun(death.LastHitTickMs, runStartTickCount);
                bool creditedToPlayer = IsPlayerCreditedKill(death) && hitOccurredDuringRun;
                string credit;
                if (creditedToPlayer) credit = "player-attributed kill";
                else if (death.LastHitAgeMs == -2) credit = "Gizmo Kill All action (not a player kill)";
                else if (death.LastHitAgeMs < 0) credit = "no matching hit recorded";
                else if (!hitOccurredDuringRun) credit = "latest hit predates this statistics run";
                else credit = DescribeUncreditedKillEvidence(death);
                latestNativeKillCredit = $"{death.EnemyType} · {credit}";
                LogPitfallEvent($"Kill attribution · {death.EnemyType} · {credit} · hitAgeMs={death.LastHitAgeMs} lethal={death.LastHitCrossedHealthZero || death.LastHitCausedDeath} playerPointer={death.LastHitSourceEqualsPlayer} enginePlayer={death.LastHitSourceIsPlayerType == 1} playerProjectile={death.LastHitProjectileFiredByPlayer == 1} hitDuringRun={hitOccurredDuringRun}");
                if (creditedToPlayer)
                    RecordPlayerCreditedKill(eventLevel, eventVisit, death.EntityId, death.EnemyType,
                        generation, observedAt, DescribePlayerKillEvidence(death));
            }
            lastNativeEnemyDeathSequence = consumedThrough;
            enemyDeathAvailable = true;
            if (nativeDeaths.Count > 0)
            {
                SaveObservations();
                if (route == "Statistics") DisplayStatistics();
            }
        }

        else if (nativeEnemyDeathChannelSeen && nativeEnemyDeathProcessId == pid)
        {
            nativeEnemyDeathChannelAvailable = false;
            enemyDeathSourceStatus = "Native event channel is temporarily unavailable; snapshot polling is active.";
        }
        else if (!nativeEnemyDeathChannelWaitingLogged)
        {
            nativeEnemyDeathChannelWaitingLogged = true;
            string reason = channelFailure ?? "The helper event channel is not available yet.";
            enemyDeathSourceStatus = $"Waiting for native observer · {reason}";
            LogPitfallEvent($"Waiting for native enemy-death observer · PID {pid} · {reason} · snapshot polling remains active");
        }

        if (enemyDeathScanInFlight) return;
        long now = Stopwatch.GetTimestamp();
        if (lastEnemyDeathScanTimestamp != 0 &&
            Stopwatch.GetElapsedTime(lastEnemyDeathScanTimestamp, now) < TimeSpan.FromMilliseconds(500)) return;

        lastEnemyDeathScanTimestamp = now;
        enemyDeathScanInFlight = true;
        _ = CompleteEnemyDeathSampleAsync(pid, executablePath, levelCrc, runId, visit);
    }

    static string DescribeEnemyHitEvidence(PcNativeEnemyDeath death)
    {
        if (death.LastHitAgeMs == -2)
            return "Terminal death was issued by Gizmo Kill All; it is counted separately and never attributed to the player.";
        if (death.LastHitAgeMs < 0)
            return "No matching OnHit event was retained in the native 60-second evidence window. This does not rule out player damage.";

        string sourceType = death.LastHitSourceVtableRva == 0
            ? "unresolved source object"
            : $"source vtable RVA 0x{death.LastHitSourceVtableRva:X8}";
        string pointerMatch = death.LastHitSourceEqualsPlayer
            ? "the source pointer matched the current player pointer"
            : "the source pointer did not match the current player pointer";
        string playerTypeMatch = death.LastHitSourceIsPlayerType switch
        {
            1 => "the engine classified the source as EIPlayer",
            0 => "the engine did not classify the source as EIPlayer",
            _ => "the engine EIPlayer type check was unavailable"
        };
        string projectileMatch = death.LastHitProjectileFiredByPlayer == 1
            ? "the latest retained hit was matched to a tracked player-fired projectile"
            : "the latest retained hit was not matched to a tracked player-fired projectile";
        string terminalResult = death.LastHitCausedDeath
            ? "this exact OnHit call synchronously entered the enemy's terminal SetDead transition"
            : death.LastHitCrossedHealthZero
                ? "this hit reduced the observed combat-health value from above zero to zero or below"
                : "the native death record does not expose a reliable lethal-health signal for this hit";
        return $"OnHit observed {death.LastHitAgeMs} ms before death; {sourceType}; flags 0x{death.LastHitFlags:X8}; {pointerMatch}; {playerTypeMatch}; {projectileMatch}; {terminalResult}.";
    }

    static bool IsPlayerCreditedKill(PcNativeEnemyDeath death) =>
        // The terminal death event is the proof the enemy died. Some PC enemy
        // classes do not expose health through the generic combat-health field,
        // and their final hit can transition to death on a later update, so the
        // native observer's health/SetDead flags may both be false even when it
        // retained Harry as the latest attacker. Attribute the death from that
        // recent, run-scoped last-attacker evidence; Kill All uses age -2 and can
        // never pass this predicate.
        death.LastHitAgeMs >= 0 &&
        (death.LastHitSourceEqualsPlayer || death.LastHitSourceIsPlayerType == 1 ||
         death.LastHitProjectileFiredByPlayer == 1);

    static string DescribePlayerKillEvidence(PcNativeEnemyDeath death)
    {
        if (death.LastHitProjectileFiredByPlayer == 1)
            return $"Attributed from a tracked player-fired projectile retained as the latest hit source {death.LastHitAgeMs} ms before the native death transition.";
        if (death.LastHitSourceIsPlayerType == 1)
            return $"Attributed because the engine classified the latest retained hit source as EIPlayer {death.LastHitAgeMs} ms before the native death transition.";
        return $"Attributed because the latest retained hit source pointer matched the current player {death.LastHitAgeMs} ms before the native death transition.";
    }

    static string DescribeUncreditedKillEvidence(PcNativeEnemyDeath death)
    {
        string playerType = death.LastHitSourceIsPlayerType switch
        {
            1 => "yes",
            0 => "no",
            _ => "unavailable"
        };
        string sourceVtable = death.LastHitSourceVtableRva == 0
            ? "unresolved"
            : $"0x{death.LastHitSourceVtableRva:X8}";
        return $"latest hit not attributed: player pointer match={BoolText(death.LastHitSourceEqualsPlayer)}, EIPlayer type={playerType}, tracked player projectile={BoolText(death.LastHitProjectileFiredByPlayer == 1)}, source vtable RVA={sourceVtable}; hit age {death.LastHitAgeMs} ms";
    }

    static string BoolText(bool value) => value ? "yes" : "no";

    void RecordEnemyDeath(uint levelCrc, int? levelVisit, uint entityId, string enemyType,
        int generation, DateTimeOffset observedAt, string? details = null)
    {
        string visitKey = levelVisit?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "0";
        runLedger.TryRecord(new(
            ObservationId: $"enemy-dead:{runId:N}:{levelCrc:X8}:{visitKey}:{enemyType}:{entityId:X8}:{generation:D4}",
            Kind: GameplayEventKind.EnemyDefeated,
            LevelArchiveId: PcLevelNames.Resolve(levelCrc),
            LevelVisit: levelVisit,
            ObservedAtUtc: observedAt,
            GameFrame: null,
            SubjectId: $"{enemyType}:{entityId:X8}",
            Details: details));
    }

    void RecordPlayerCreditedKill(uint levelCrc, int? levelVisit, uint entityId, string enemyType,
        int generation, DateTimeOffset observedAt, string details)
    {
        string visitKey = levelVisit?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "0";
        runLedger.TryRecord(new(
            ObservationId: $"enemy-player-kill:{runId:N}:{levelCrc:X8}:{visitKey}:{enemyType}:{entityId:X8}:{generation:D4}",
            Kind: GameplayEventKind.EnemyKilledByPlayer,
            LevelArchiveId: PcLevelNames.Resolve(levelCrc),
            LevelVisit: levelVisit,
            ObservedAtUtc: observedAt,
            GameFrame: null,
            SubjectId: $"{enemyType}:{entityId:X8}",
            Details: details));
    }

    async Task CompleteEnemyDeathSampleAsync(int pid, string executablePath, uint requestedLevelCrc,
        Guid requestedRunId, int requestedVisit)
    {
        try
        {
            PcEnemyDeathSnapshot? snapshot = await PcLaunchCheatService.ReadEnemyDeathSnapshotAsync(pid, executablePath);
            if (IsDisposed || processId != pid || runId != requestedRunId || activeLevel != requestedLevelCrc ||
                visit != requestedVisit || changingCheats) return;
            if (snapshot is null || snapshot.LevelCrc != requestedLevelCrc)
            {
                enemyDeathAvailable |= nativeEnemyDeathChannelSeen && nativeEnemyDeathProcessId == pid;
                enemyDeathSourceStatus = nativeEnemyDeathChannelAvailable && nativeEnemyDeathProcessId == pid
                    ? "Native events are active; the snapshot cross-check could not read the current enemy list."
                    : nativeEnemyDeathChannelSeen && nativeEnemyDeathProcessId == pid
                        ? "Native channel is temporarily unavailable and the snapshot could not read the current enemy list."
                        : "Could not read the current level's enemy list.";
                return;
            }

            enemyDeathSourceStatus = nativeEnemyDeathChannelAvailable && nativeEnemyDeathProcessId == pid
                ? "Native event and snapshot signals are active."
                : "Snapshot polling is active; very short-lived enemies may be missed.";
            foreach (PcEnemyDeathObservation enemy in snapshot.Enemies)
            {
                string key = $"{snapshot.LevelCrc:X8}:{enemy.EntityId:X8}";
                bool deathStarted = enemy.IsDead || enemy.IsDying;
                if (enemyDeathBaseline.TryGetValue(key, out bool wasDeathStarted))
                {
                    if (!wasDeathStarted && deathStarted)
                    {
                        long deathSequence = checked(++fallbackEnemyDeathSequence);
                        int generation = enemyDeathGenerations.GetValueOrDefault(key);
                        string correlationKey = FallbackEnemyDeathKey(snapshot.LevelCrc, enemy.EnemyType, enemy.EntityId);
                        if (!pendingFallbackEnemyDeaths.TryGetValue(correlationKey, out List<FallbackEnemyDeath>? pending) ||
                            pending is null)
                        {
                            pending = [];
                            pendingFallbackEnemyDeaths[correlationKey] = pending;
                        }
                        pending.Add(new(requestedVisit, generation, Stopwatch.GetTimestamp()));
                        RecordEnemyDeath(snapshot.LevelCrc, requestedVisit, enemy.EntityId,
                            enemy.EnemyType, generation, DateTimeOffset.UtcNow,
                            $"Snapshot observed the first dying/dead state transition (fallback event {deathSequence}).");
                    }
                    else if (wasDeathStarted && !deathStarted)
                    {
                        enemyDeathGenerations[key] = checked(enemyDeathGenerations.GetValueOrDefault(key) + 1);
                    }
                }
                enemyDeathBaseline[key] = deathStarted;
            }
            enemyDeathAvailable = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            if (IsDisposed || processId != pid || runId != requestedRunId || activeLevel != requestedLevelCrc ||
                visit != requestedVisit) return;
            enemyDeathAvailable |= nativeEnemyDeathChannelSeen && nativeEnemyDeathProcessId == pid;
            enemyDeathSourceStatus = nativeEnemyDeathChannelAvailable && nativeEnemyDeathProcessId == pid
                ? "Native events are active; the snapshot cross-check could not read the current enemy list."
                : nativeEnemyDeathChannelSeen && nativeEnemyDeathProcessId == pid
                    ? "Native channel is temporarily unavailable and the snapshot could not read the current enemy list."
                    : "Could not read the current level's enemy list.";
        }
        finally
        {
            enemyDeathScanInFlight = false;
            if (!IsDisposed) DisplayStatistics();
        }
    }

    void ObserveShamanRewardLog(int pid, string logPath)
    {
        try
        {
            using var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            if (!TryReadNativeLogPid(stream, pid, out long headerEndOffset, out uint headerTick))
            {
                shamanRewardAvailable = false;
                return;
            }

            bool newLog = shamanRewardLogProcessId != pid ||
                !string.Equals(shamanRewardLogPath, logPath, StringComparison.OrdinalIgnoreCase) ||
                shamanRewardLogHeaderTick != headerTick ||
                stream.Length < shamanRewardLogOffset;

            if (newLog)
            {
                shamanRewardLogProcessId = pid;
                shamanRewardLogHeaderTick = headerTick;
                shamanRewardLogPath = logPath;
                shamanRewardLogGeneration++;
                shamanRewardLogOffset = headerEndOffset;
                shamanRewardLineStartOffset = shamanRewardLogOffset;
                shamanRewardLineBytes.Clear();
                shamanRewardLineOverflow = false;
                shamanRewardAvailable = true;
                // Read from the start of this process log. Tick filtering below
                // excludes events from before this Gizmo run, while preserving
                // purchases made immediately after Pitfall launch.
            }

            shamanRewardAvailable = true;
            const int maximumReadBytes = 256 * 1024;
            long available = Math.Max(0, stream.Length - shamanRewardLogOffset);
            int requested = (int)Math.Min(available, maximumReadBytes);
            if (requested == 0) return;

            byte[] bytes = new byte[requested];
            stream.Position = shamanRewardLogOffset;
            int readTotal = 0;
            while (readTotal < bytes.Length)
            {
                int read = stream.Read(bytes, readTotal, bytes.Length - readTotal);
                if (read == 0) break;
                readTotal += read;
            }

            long blockStart = shamanRewardLogOffset;
            bool recorded = false;
            for (int index = 0; index < readTotal; index++)
            {
                byte value = bytes[index];
                if (value == (byte)'\n')
                {
                    if (!shamanRewardLineOverflow && shamanRewardLineBytes.Count > 0)
                    {
                        string line = System.Text.Encoding.UTF8.GetString(shamanRewardLineBytes.ToArray())
                            .TrimEnd('\r');
                        recorded |= TryRecordShamanRewardLine(pid, shamanRewardLineStartOffset, line);
                    }
                    shamanRewardLineBytes.Clear();
                    shamanRewardLineOverflow = false;
                    shamanRewardLineStartOffset = blockStart + index + 1;
                    continue;
                }

                if (shamanRewardLineOverflow) continue;
                if (shamanRewardLineBytes.Count < 16 * 1024)
                    shamanRewardLineBytes.Add(value);
                else
                {
                    shamanRewardLineBytes.Clear();
                    shamanRewardLineOverflow = true;
                }
            }

            shamanRewardLogOffset = blockStart + readTotal;
            if (!recorded) return;
            SaveObservations();
            LogPitfallEvent("Shaman reward observation recorded from a matching native helper log; level attribution unknown.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            shamanRewardAvailable = false;
        }
    }

    static bool TryReadNativeLogPid(FileStream stream, int expectedPid, out long headerEndOffset,
        out uint helperStartTick)
    {
        headerEndOffset = 0;
        helperStartTick = 0;
        if (stream.Length < 1) return false;
        long previousPosition = stream.Position;
        stream.Position = 0;
        byte[] header = new byte[512];
        int read = stream.Read(header, 0, header.Length);
        stream.Position = previousPosition;
        if (read <= 0) return false;

        int firstLineEnd = Array.IndexOf(header, (byte)'\n', 0, read);
        int secondLineEnd = firstLineEnd < 0 ? -1 : Array.IndexOf(header, (byte)'\n', firstLineEnd + 1,
            read - firstLineEnd - 1);
        if (firstLineEnd < 0 || secondLineEnd < 0 ||
            !System.Text.Encoding.UTF8.GetString(header, 0, firstLineEnd).TrimEnd('\r')
                .Equals("gizmo86 d3d9 proxy", StringComparison.OrdinalIgnoreCase))
            return false;
        string metadata = System.Text.Encoding.UTF8.GetString(header, firstLineEnd + 1,
            secondLineEnd - firstLineEnd - 1).TrimEnd('\r');
        bool pidFound = false;
        bool tickFound = false;
        foreach (string token in metadata.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.StartsWith("pid=", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(token.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out int parsedPid))
            {
                if (parsedPid != expectedPid) return false;
                pidFound = true;
            }
            else if (token.StartsWith("tick=", StringComparison.OrdinalIgnoreCase) &&
                     uint.TryParse(token.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out uint parsedTick))
            {
                helperStartTick = parsedTick;
                tickFound = true;
            }
        }
        if (!pidFound || !tickFound) return false;
        headerEndOffset = secondLineEnd + 1;
        return true;
    }

    bool TryRecordShamanRewardLine(int pid, long lineOffset, string line)
    {
        if (!line.StartsWith("Shaman message end:", StringComparison.OrdinalIgnoreCase)) return false;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string token in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int separator = token.IndexOf('=');
            if (separator <= 0 || separator == token.Length - 1) continue;
            values[token[..separator]] = token[(separator + 1)..];
        }

        if (!values.TryGetValue("action", out string? action) ||
            !values.TryGetValue("id", out string? messageId) ||
            !values.TryGetValue("tick", out string? tick) ||
            !values.TryGetValue("immediateRewardChange", out string? rewardChanged) || rewardChanged != "1" ||
            !values.TryGetValue("idolDebit", out string? idolDebit) || idolDebit != "1" ||
            !uint.TryParse(tick, NumberStyles.None, CultureInfo.InvariantCulture, out uint parsedTick) ||
            !OccurredDuringRun(unchecked((int)parsedTick), runStartTickCount)) return false;

        string normalizedAction = action.ToLowerInvariant();
        string? expectedMessageId = normalizedAction switch
        {
            "health" => "0x89",
            "canteen" => "0x8a",
            "smash-strike" => "0x8b",
            "super-sling" => "0x8c",
            "breakdance" => "0x8d",
            _ => null
        };
        if (expectedMessageId is null || !string.Equals(messageId, expectedMessageId,
                StringComparison.OrdinalIgnoreCase)) return false;

        return runLedger.TryRecord(new(
            ObservationId: $"shaman:{runId:N}:{pid}:{shamanRewardLogGeneration}:{lineOffset}",
            Kind: GameplayEventKind.ShamanRewardObserved,
            LevelArchiveId: null,
            LevelVisit: null,
            ObservedAtUtc: DateTimeOffset.UtcNow,
            GameFrame: null,
            SubjectId: normalizedAction,
            Quantity: 1,
            Details: $"Native message {messageId}; tick={tick}; expected reward changed and idol debit was observed in the same call; level attribution unknown."));
    }

    void PrunePendingFallbackEnemyDeaths(long monotonicNow)
    {
        foreach (string key in pendingFallbackEnemyDeaths.Keys.ToArray())
        {
            List<FallbackEnemyDeath> pending = pendingFallbackEnemyDeaths[key];
            pending.RemoveAll(candidate => Stopwatch.GetElapsedTime(candidate.ObservedAtStopwatchTicks,
                monotonicNow) > TimeSpan.FromMilliseconds(FallbackDeathCorrelationWindowMs));
            if (pending.Count == 0) pendingFallbackEnemyDeaths.Remove(key);
        }
    }

    bool TryTakeFallbackEnemyDeath(uint levelCrc, PcNativeEnemyDeath death, int tickNow,
        long monotonicNow, out int generation, out int levelVisit)
    {
        generation = 0;
        levelVisit = 0;
        string key = FallbackEnemyDeathKey(levelCrc, death.EnemyType, death.EntityId);
        if (!pendingFallbackEnemyDeaths.TryGetValue(key, out List<FallbackEnemyDeath>? pending) || pending is null)
            return false;

        uint eventAgeMs = unchecked((uint)tickNow - (uint)death.TickMs);
        if (eventAgeMs > FallbackDeathCorrelationWindowMs) return false;
        long eventTimestamp = monotonicNow - (long)(eventAgeMs * (double)Stopwatch.Frequency / 1000.0);
        int bestIndex = -1;
        long bestDistance = long.MaxValue;
        for (int index = 0; index < pending.Count; index++)
        {
            long distance = Math.Abs(pending[index].ObservedAtStopwatchTicks - eventTimestamp);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = index;
            }
        }
        if (bestIndex < 0 || bestDistance > Stopwatch.Frequency * FallbackDeathCorrelationWindowMs / 1000L) return false;

        FallbackEnemyDeath match = pending[bestIndex];
        pending.RemoveAt(bestIndex);
        if (pending.Count == 0) pendingFallbackEnemyDeaths.Remove(key);
        generation = match.Generation;
        levelVisit = match.Visit;
        return true;
    }

    static string FallbackEnemyDeathKey(uint levelCrc, string enemyType, uint entityId) =>
        $"{levelCrc:X8}:{enemyType}:{entityId:X8}";

    static bool OccurredDuringRun(int eventTickMs, long startTickCount)
    {
        // The native helper records GetTickCount() (low 32 bits). Signed modular
        // subtraction handles its wraparound for sessions shorter than 24.8 days.
        int elapsed = unchecked((int)(unchecked((uint)eventTickMs) - unchecked((uint)startTickCount)));
        return elapsed >= 0;
    }

    void OpenStatistics(TableLayoutPanel table)
    {
        Row(table, "Capture");
        Row(table, "Jumps observed");
        Row(table, "Double jumps observed");
        Row(table, "Jump state entries observed");
        Row(table, "Airtime (sampled)");
        Row(table, "Longest fall (sampled)");
        Row(table, "Distance travelled (estimated XY)");
        Row(table, "Committed attacks (sampled)");
        Row(table, "Punch / strike sequences");
        Row(table, "Strike state entries observed");
        Row(table, "Landed hits");
        Row(table, "Missed attacks");
        Row(table, "Damage dealt");
        Row(table, "Hits taken (observed reactions)");
        Row(table, "Harry death-sequence entries observed");
        Row(table, "Player-attributed kills");
        Row(table, "Kill All defeats (included above; not player kills)");
        Row(table, "Player projectile launches (unclassified)");
        Row(table, "Sling shots fired");
        Row(table, "TNT throws");
        Row(table, "Ability unlocks observed");
        Row(table, "Shaman reward / idol-debit pairs");
        Row(table, "Inventory items acquired (source unknown)");
        Row(table, "Inventory items removed (source unknown)");
        Row(table, "Known enemy defeats (all causes)");
        Row(table, "Unclassified beast deaths (not included)");
        Row(table, "Enemy signal");
        Row(table, "Latest native enemy death");
        Row(table, "Health lost (sampled)");
        Row(table, "Damage taken (sampled)");
        Row(table, "Health restored (sampled)");
        Row(table, "Healing points gained (sampled)");
        Row(table, "Idol balance increases (sampled)");
        Row(table, "Idol balance decreases (sampled)");
        Row(table, "Export status");
        if (observationStorageWarning.Length > 0) Set("Export status", observationStorageWarning);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        actions.Controls.Add(ButtonFor("Export CSV", () =>
        {
            if (runId == Guid.Empty) { Set("Export status", "No session to export."); return; }
            using var picker = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "Gizmo86-observations.csv" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(picker.FileName, GameplayEventCsvExporter.Build(
                    new GameplayEventRun(runId, runStart, DateTimeOffset.UtcNow, runLedger)));
                Set("Export status", "Observations exported.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Set("Export status", error.Message); }
        }, Dips(135)));
        actions.Controls.Add(ButtonFor("Clear statistics", () =>
        {
            if (MessageBox.Show(this, "Clear the captured statistics for this Gizmo session?", "Statistics",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK)
                ClearGameplayStatistics();
        }, Dips(150)));
        table.Controls.Add(actions, 0, table.RowCount++);
        table.SetColumnSpan(actions, 2);
        DisplayStatistics();
    }

    void ClearGameplayStatistics()
    {
        runLedger.Clear();
        healthAvailable = idolBalanceAvailable = playerStateAvailable = enemyDeathAvailable = enemyKillAvailable =
            projectileLaunchAvailable = abilityUnlockAvailable = movementStatsAvailable = inventoryOwnershipAvailable = shamanRewardAvailable = false;
        visit = 0;
        latestNativeKillCredit = "No native death observed this session.";
        ResetObservationBaseline();
        ResetAbilityObservationBaseline();
        runStart = DateTimeOffset.UtcNow;
        runStartTickCount = Environment.TickCount64;
        observationStorageWarning = "";
        if (processId is null)
        {
            runId = Guid.Empty;
            try { if (File.Exists(ObservationPath)) File.Delete(ObservationPath); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { observationStorageWarning = error.Message; }
        }
        else
        {
            runId = Guid.NewGuid();
            try
            {
                GameplayEventRunStore.Save(ObservationPath, runId, runStart, runLedger);
                observationStorageWarning = "";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            { observationStorageWarning = error.Message; }
        }
        DisplayStatistics();
        Set("Export status", observationStorageWarning.Length == 0 ? "Statistics cleared." : observationStorageWarning);
    }

    void DisplayStatistics()
    {
        var counters = runLedger.SnapshotCounters().ToDictionary(counter => counter.Kind);
        Set("Capture", processId is null ? runId == Guid.Empty ? "Waiting for Pitfall." : "Last connected session." :
            "Sampling player actions, health, idol balance, inventory ownership, enemy defeats, and ability changes.");
        Set("Jumps observed", ShowCount(playerStateAvailable, GameplayEventKind.JumpTakeoff));
        Set("Double jumps observed", ShowCount(playerStateAvailable, GameplayEventKind.DoubleJumpTakeoff));
        Set("Jump state entries observed", ShowStateBreakdown(GameplayEventKind.JumpTakeoff, "jump-state-entry:"));
        Set("Airtime (sampled)", ShowDuration(GameplayEventKind.AirborneDuration));
        Set("Longest fall (sampled)", ShowLongestFall());
        Set("Distance travelled (estimated XY)", ShowDistanceTravelled());
        Set("Committed attacks (sampled)", ShowCount(playerStateAvailable, GameplayEventKind.PunchCommitted));
        Set("Punch / strike sequences", ShowCount(playerStateAvailable, GameplayEventKind.PunchCommitted));
        Set("Strike state entries observed", ShowStateBreakdown(GameplayEventKind.PunchCommitted, "strike-state-entry:"));
        Set("Landed hits", "Unavailable · no reliable all-hit signal is exposed yet");
        Set("Missed attacks", "Unavailable · attack-to-hit correlation is not reliable yet");
        Set("Damage dealt", "Unavailable · enemy health deltas are not exposed as a complete signal yet");
        Set("Hits taken (observed reactions)", ShowCount(playerStateAvailable, GameplayEventKind.PlayerHitReaction));
        Set("Harry death-sequence entries observed", ShowCount(playerStateAvailable, GameplayEventKind.HarryDeath));
        Set("Player-attributed kills", ShowCount(enemyKillAvailable, GameplayEventKind.EnemyKilledByPlayer));
        Set("Kill All defeats (included above; not player kills)", ShowCount(enemyDeathAvailable, GameplayEventKind.KillAllEnemyDefeated));
        string projectileCount = ShowCount(projectileLaunchAvailable, GameplayEventKind.ProjectileLaunched);
        if (projectileLaunchAvailable && nativeProjectileLaunchEventsOverwritten > 0)
            projectileCount += $" · {nativeProjectileLaunchEventsOverwritten:N0} projectile events overwritten";
        Set("Player projectile launches (unclassified)", projectileCount);
        Set("Sling shots fired", "Not classified yet · shown in unclassified projectile launches");
        Set("TNT throws", "Not classified yet · shown in unclassified projectile launches");
        Set("Ability unlocks observed", ShowCount(abilityUnlockAvailable, GameplayEventKind.AbilityUnlocked));
        Set("Shaman reward / idol-debit pairs", ShowShamanRewardSummary());
        Set("Inventory items acquired (source unknown)", ShowCount(inventoryOwnershipAvailable, GameplayEventKind.ItemAcquired));
        Set("Inventory items removed (source unknown)", ShowCount(inventoryOwnershipAvailable, GameplayEventKind.ItemRemoved));
        string enemyCount = ShowCount(enemyDeathAvailable, GameplayEventKind.EnemyDefeated);
        if (enemyDeathAvailable && nativeEnemyDeathEventsOverwritten > 0)
            enemyCount += $" · {nativeEnemyDeathEventsOverwritten:N0} native events overwritten";
        Set("Known enemy defeats (all causes)", enemyCount);
        Set("Unclassified beast deaths (not included)", ShowCount(enemyDeathAvailable,
            GameplayEventKind.UnmappedBeastDeathObserved));
        Set("Enemy signal", processId is null ? "Pitfall is disconnected." : enemyDeathSourceStatus);
        Set("Latest native enemy death", latestNativeKillCredit);
        Set("Health lost (sampled)", ShowQuantity(healthAvailable, GameplayEventKind.HealthLost));
        Set("Damage taken (sampled)", ShowQuantity(healthAvailable, GameplayEventKind.HealthLost));
        Set("Health restored (sampled)", ShowQuantity(healthAvailable, GameplayEventKind.HealthRestored));
        Set("Healing points gained (sampled)", ShowQuantity(healthAvailable, GameplayEventKind.HealthRestored));
        Set("Idol balance increases (sampled)", ShowIdolBalance("increase"));
        Set("Idol balance decreases (sampled)", ShowIdolBalance("decrease"));
        string ShowCount(bool available, GameplayEventKind kind)
        {
            if (!available) return "Waiting for a valid sample";
            var counter = counters.GetValueOrDefault(kind);
            return $"{counter?.Total ?? 0:N0}";
        }
        string ShowQuantity(bool available, GameplayEventKind kind)
        {
            if (!available) return "Waiting for a valid sample";
            var counter = counters.GetValueOrDefault(kind);
            return $"{counter?.QuantityTotal ?? 0:N0} HP";
        }
        string ShowDuration(GameplayEventKind kind)
        {
            if (!movementStatsAvailable) return "Waiting for valid player position and state samples";
            long milliseconds = counters.GetValueOrDefault(kind)?.QuantityTotal ?? 0;
            double seconds = milliseconds / 1000d;
            return $"{seconds / 60d:0}:{seconds % 60d:00.0} total";
        }
        string ShowLongestFall()
        {
            if (!movementStatsAvailable) return "Waiting for valid player position and state samples";
            long? max = runLedger.SnapshotObservations().Where(item => item.Kind == GameplayEventKind.FallDistance)
                .Select(item => item.Quantity).Where(quantity => quantity.HasValue).Select(quantity => quantity!.Value)
                .DefaultIfEmpty().Max();
            return max is null or <= 0 ? "No completed falling segment yet" : $"{max.Value / 1000d:0.00} game units";
        }
        string ShowDistanceTravelled()
        {
            if (!movementStatsAvailable) return "Waiting for valid player position and state samples";
            long millimeters = counters.GetValueOrDefault(GameplayEventKind.DistanceTravelled)?.QuantityTotal ?? 0;
            return $"{millimeters / 1000d:0.00} game units";
        }
        string ShowIdolBalance(string direction)
        {
            if (!idolBalanceAvailable) return "Waiting for a valid sample";
            var balanceCounter = counters.GetValueOrDefault(GameplayEventKind.IdolBalanceChanged);
            long quantity = balanceCounter is null ? 0 : balanceCounter.QuantityBySubject.GetValueOrDefault(direction);
            return $"{quantity:N0} idols · cause unknown";
        }
        string ShowShamanRewardSummary()
        {
            if (!shamanRewardAvailable) return "Waiting for a matching Pitfall helper log";
            var counter = counters.GetValueOrDefault(GameplayEventKind.ShamanRewardObserved);
            if (counter is null || counter.Total == 0) return "0 reward/debit pairs observed";
            string[] actions = ["health", "canteen", "smash-strike", "super-sling", "breakdance"];
            string breakdown = string.Join(" · ", actions.Select(action =>
                $"{action}: {counter.BySubject.GetValueOrDefault(action):N0}"));
            return $"{counter.Total:N0} pairs · {breakdown}";
        }
        string ShowStateBreakdown(GameplayEventKind kind, string subjectPrefix)
        {
            if (!playerStateAvailable) return "Waiting for a valid sample";
            var bySubject = counters.GetValueOrDefault(kind)?.BySubject;
            if (bySubject is null || bySubject.Count == 0) return "No sampled state entries yet";

            var entries = new List<(string Label, long Count)>();
            foreach (var entry in bySubject)
            {
                if (!entry.Key.StartsWith(subjectPrefix, StringComparison.Ordinal)) continue;
                string state = entry.Key[subjectPrefix.Length..];
                int split = state.IndexOf(':');
                if (split < 0) continue;
                string stateId = state[..split];
                string stateName = state[(split + 1)..];
                string label = string.IsNullOrWhiteSpace(stateName) || stateName == "unknown"
                    ? $"state {stateId}"
                    : $"{stateName} ({stateId})";
                entries.Add((label, entry.Value));
            }

            if (entries.Count == 0) return "No sampled state entries yet";
            var ordered = entries.OrderByDescending(entry => entry.Count)
                .ThenBy(entry => entry.Label, StringComparer.OrdinalIgnoreCase).ToArray();
            string summary = string.Join(" · ", ordered.Take(6)
                .Select(entry => $"{entry.Label}: {entry.Count:N0}"));
            if (ordered.Length > 6) summary += $" · +{ordered.Length - 6} more";
            return summary;
        }
    }

    void StopRoute()
    {
        if (recording is not { } capture) return;
        recording = null;
        pulse.Interval = processId is null ? 750 : RouteInterval;
        if (capture.Samples.Count > 0)
            savedRoute = new(3, capture.StartUtc, DateTimeOffset.UtcNow, Stopwatch.Frequency,
                capture.Fingerprint, RouteInterval, capture.Samples.ToArray());
        displayGhost?.Invoke();
    }

    void PublishLiveGhostControl(int? processOverride = null, bool? enabledOverride = null)
    {
        if (!liveGhostConfigured || install?.IsPlausible != true) return;
        int? targetPid = processOverride ?? processId;
        if (targetPid is not int pid) return;
        bool enabled = enabledOverride ?? (processId == pid && liveGhostEnabled);
        string path = Path.Combine(install.GameDirectory, $"gizmo86-live-ghost-{pid}.control");
        string temporary = path + ".tmp";
        try
        {
            string packet = $"GIZMO86GHOST2\n{(enabled ? 1 : 0)}\n{liveGhostDelayTenths * 100}\n{liveGhostTransparencyPercent}\n{DateTime.UtcNow.ToFileTimeUtc()}\n";
            File.WriteAllText(temporary, packet, System.Text.Encoding.ASCII);
            File.Move(temporary, path, overwrite: true);
            liveGhostControlWarning = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            liveGhostControlWarning = error.Message;
        }
    }

    void StopLiveGhostControl()
    {
        if (!liveGhostConfigured) return;
        PublishLiveGhostControl(processId, false);
        liveGhostEnabled = false;
    }

    string LiveGhostStatus()
    {
        double delaySeconds = liveGhostDelayTenths / 10.0;
        if (!liveGhostEnabled) return "Off";
        if (liveGhostControlWarning.Length > 0) return $"Could not send live control: {liveGhostControlWarning}";
        if (processId is not int pid || install?.IsPlausible != true)
            return $"Enabled · waiting for Pitfall · {delaySeconds:0.0} s delay";
        string path = Path.Combine(install.GameDirectory, $"gizmo86-live-ghost-{pid}.status");
        try
        {
            if (!File.Exists(path)) return $"Enabled · waiting for the game helper · {delaySeconds:0.0} s delay";
            string[] lines = File.ReadAllLines(path);
            if (lines.Length < 2 || lines[0] != "GIZMO86GHOST2")
                return "Game helper returned an unreadable ghost status.";
            return lines[1] switch
            {
                "WAITING" => $"Waiting for the player model in gameplay · {delaySeconds:0.0} s delay",
                "BUFFERING" => $"Recording the first {delaySeconds:0.0} seconds of poses",
                "LIVE" => $"Following the player {delaySeconds:0.0} seconds behind · clone transparency is incomplete",
                "HOOK_REFUSED" => "The game helper refused the verified model-draw hook. See the game log.",
                "BLEND_HOOK_REFUSED" => "Could not enable clone transparency on this D3D device. See the game log.",
                "MEMORY_LIMIT" => "Could not allocate the bounded pose history.",
                "INVALID_CONTROL" => "The game helper rejected the live settings packet.",
                _ => $"Waiting for the game helper · {delaySeconds:0.0} s delay"
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return $"Could not read game status: {error.Message}";
        }
    }
    void OpenGhost(TableLayoutPanel table)
    {
        Row(table, "Position-only trace");
        Row(table, "File status");
        var traceNote = new Label
        {
            Text = "This legacy capture stores sampled positions only. It cannot recreate a portable, animated character run.",
            ForeColor = Muted, AutoSize = true, MaximumSize = new Size(Dips(760), 0), Margin = new(0, 2, 8, 8)
        };
        table.Controls.Add(traceNote, 0, table.RowCount++);
        table.SetColumnSpan(traceNote, 2);
        var liveGhostToggle = new CheckBox
        {
            Text = "Show a delayed copy of the character in Pitfall",
            AutoSize = true, Checked = liveGhostEnabled, Enabled = processId is not null,
            ForeColor = Ink, Margin = new(0, 8, 0, 8), AccessibleName = "Live delayed character ghost"
        };
        Wide(liveGhostToggle);
        Row(table, "Live character");
        Row(table, "Delay");
        int delayRow = table.RowCount - 1;
        if (values.TryGetValue("Delay", out var delayPlaceholder))
        {
            table.Controls.Remove(delayPlaceholder);
            delayPlaceholder.Dispose();
            values.Remove("Delay");
        }
        var liveGhostDelay = new TrackBar
        {
            Minimum = 5, Maximum = 80, Value = Math.Clamp(liveGhostDelayTenths, 5, 80),
            TickStyle = TickStyle.None, AutoSize = false, Height = Dips(28), Width = Dips(245),
            AccessibleName = "Live character delay in tenths of a second"
        };
        var liveGhostDelayValue = new Label
        {
            Text = $"{liveGhostDelayTenths / 10.0:0.0} s", ForeColor = Ink, AutoSize = true,
            Margin = new(4, 7, 0, 0)
        };
        var delayCell = new FlowLayoutPanel
        {
            AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new(0)
        };
        delayCell.Controls.Add(liveGhostDelay);
        delayCell.Controls.Add(liveGhostDelayValue);
        table.Controls.Add(delayCell, 1, delayRow);
        var visits = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(252), AccessibleName = "Level visit" };
        var seek = new TrackBar { Minimum = 0, Maximum = 1000, TickStyle = TickStyle.None,
            Width = Dips(280), AccessibleName = "Position trace sample" };
        var ghostTransparencySlider = new TrackBar
        {
            Minimum = 0, Maximum = 100, Value = liveGhostTransparencyPercent, Enabled = false,
            TickStyle = TickStyle.None, AutoSize = false, Height = Dips(28), Width = Dips(245),
            AccessibleName = "In-game character clone transparency (incomplete)",
            AccessibleDescription = "Controls transparency of the live in-game character clone. Zero is opaque; one hundred is invisible."
        };
        var ghostTransparencyValue = new Label
        {
            Text = liveGhostTransparencyPercent.ToString() + "%", ForeColor = Ink, AutoSize = true,
            Margin = new(4, 7, 0, 0)
        };
        var transparencyRow = table.RowCount++;
        var transparencyLabel = new Label
        {
            Text = "Clone transparency · incomplete", ForeColor = Muted, AutoSize = true, Margin = new(0, 7, 8, 7)
        };
        var transparencyCell = new FlowLayoutPanel
        {
            AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new(0)
        };
        transparencyCell.Controls.Add(ghostTransparencySlider);
        transparencyCell.Controls.Add(ghostTransparencyValue);
        table.Controls.Add(transparencyLabel, 0, transparencyRow);
        table.Controls.Add(transparencyCell, 1, transparencyRow);
        Row(table, "Ghost limitation");
        Set("Ghost limitation", "A character change resets pose capture; persistent mixed-character ghost playback is incomplete.");
        var player = new System.Windows.Forms.Timer { Interval = 33 };
        var clock = new Stopwatch();
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        PlayerRouteTraceDocument? showed = null;
        PlayerRouteTracePlayback? playback = null;
        PlayerRouteTraceVisit? selectedVisit = null;
        double playStart = 0;
        bool preparingRecord = false;
        var record = ButtonFor("Record positions", async () =>
        {
            if (recording is not null || preparingRecord) return;
            if (install?.IsPlausible != true || processId is not int pid)
            { Set("File status", "Load into Pitfall first."); return; }
            preparingRecord = true;
            string path = PitfallExecutablePath;
            try
            {
                string hash = await Task.Run(() =>
                {
                    using var stream = File.OpenRead(path);
                    return Convert.ToHexString(SHA256.HashData(stream));
                });
                if (table.IsDisposed || processId != pid) return;
                player.Stop();
                recording = new(pid, hash, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, []);
                pulse.Interval = RouteInterval;
                displayGhost?.Invoke();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { if (!table.IsDisposed) Set("File status", error.Message); }
            finally { preparingRecord = false; }
        }, Dips(90));
        var stop = ButtonFor("Stop", StopRoute, Dips(82));
        var save = ButtonFor("Save position trace", async () =>
        {
            if (savedRoute is not { } document) return;
            using var picker = new SaveFileDialog { Filter = "Gizmo86 position trace (*.json)|*.json", FileName = "Gizmo86-position-trace.json" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                byte[] data = await Task.Run(() => PlayerRouteTraceJsonCodec.Serialize(document));
                await File.WriteAllBytesAsync(picker.FileName, data);
                Set("File status", "Position trace saved.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Set("File status", error.Message); }
        }, Dips(82));
        var load = ButtonFor("Load position trace", async () =>
        {
            using var picker = new OpenFileDialog { Filter = "Gizmo86 position trace (*.json)|*.json" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var document = await Task.Run(() =>
                {
                    if (new FileInfo(picker.FileName).Length > PlayerRouteTraceJsonCodec.MaximumDocumentBytes)
                        throw new InvalidDataException("Position trace file is too large.");
                    return PlayerRouteTraceJsonCodec.Deserialize(File.ReadAllBytes(picker.FileName));
                });
                if (recording is not null) return;
                savedRoute = document;
                displayGhost?.Invoke();
                if (!table.IsDisposed) Set("File status", "Position trace loaded.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            { if (!table.IsDisposed) Set("File status", error.Message); }
        }, Dips(82));
        var play = ButtonFor("Play / pause", () =>
        {
            if (player.Enabled) { player.Stop(); return; }
            if (selectedVisit is not { DurationStopwatchTicks: > 0 }) return;
            if (seek.Value == seek.Maximum) seek.Value = 0;
            playStart = seek.Value;
            clock.Restart();
            player.Start();
        }, Dips(125));
        actions.Controls.AddRange([record, stop, save, load, play]);
        Wide(actions);
        Wide(visits);
        Wide(seek);
        liveGhostToggle.CheckedChanged += (_, _) =>
        {
            liveGhostEnabled = liveGhostToggle.Checked;
            liveGhostConfigured = true;
            PublishLiveGhostControl();
            Set("Live character", LiveGhostStatus());
        };
        liveGhostDelay.ValueChanged += (_, _) =>
        {
            liveGhostDelayTenths = liveGhostDelay.Value;
            liveGhostDelayValue.Text = $"{liveGhostDelayTenths / 10.0:0.0} s";
            liveGhostConfigured = true;
            PublishLiveGhostControl();
            Set("Live character", LiveGhostStatus());
        };
        Row(table, "Playback");
        Row(table, "Live position");
        player.Tick += (_, _) =>
        {
            if (selectedVisit is not { DurationStopwatchTicks: > 0 } track || showed is null)
            { player.Stop(); return; }
            double elapsed = clock.Elapsed.TotalSeconds * showed.StopwatchFrequency / track.DurationStopwatchTicks;
            seek.Value = Math.Clamp((int)(playStart + elapsed * seek.Maximum), 0, seek.Maximum);
            if (seek.Value == seek.Maximum) player.Stop();
        };
        seek.Scroll += (_, _) => player.Stop();
        seek.ValueChanged += (_, _) => UpdatePose();
        visits.SelectedIndexChanged += (_, _) =>
        {
            player.Stop();
            selectedVisit = visits.SelectedIndex < 0 ? null : playback?.Visits[visits.SelectedIndex];
            seek.Value = 0;
            UpdatePose();
            UpdateLivePosition();
        };
        displayGhost = () =>
        {
            liveGhostToggle.Enabled = processId is not null;
            ghostTransparencySlider.Enabled = false;
            ghostTransparencyValue.Text = "Not working";
            Set("Live character", LiveGhostStatus());
            record.Enabled = recording is null && processId is not null;
            stop.Enabled = recording is not null;
            save.Enabled = savedRoute is not null && recording is null;
            load.Enabled = recording is null;
            if (!ReferenceEquals(showed, savedRoute))
            {
                showed = savedRoute;
                playback = showed is null ? null : new(showed);
                visits.Items.Clear();
                if (playback is not null)
                    visits.Items.AddRange(playback.Visits.Select(track => (object)$"{track.LevelName} - visit {track.VisitNumber}").ToArray());
                if (visits.Items.Count > 0) visits.SelectedIndex = 0;
            }
            Set("Position-only trace", recording is { } live ? $"Recording: {live.Samples.Count:N0} position samples" :
                showed is { } document
                    ? $"{document.Samples.Count:N0} position samples across {playback?.Visits.Count ?? 0} level visits"
                    : "Record or load a position trace.");
            Set("File status", savedRoute is null ? "No position trace loaded." : "Position trace is available.");
            UpdateLivePosition();
        };
        table.Disposed += (_, _) => { player.Dispose(); displayGhost = null; };
        displayGhost();

        void Wide(Control control)
        {
            table.Controls.Add(control, 0, table.RowCount++);
            table.SetColumnSpan(control, 2);
        }
        bool TryPose(out PlayerRouteGhostPose pose)
        {
            pose = default;
            return selectedVisit is { } track && playback is not null &&
                playback.TrySample(track.LevelCrc, track.VisitNumber,
                    (long)(track.DurationStopwatchTicks * ((double)seek.Value / seek.Maximum)), out pose);
        }
        bool TryLivePosition(out PcRuntimeTelemetrySnapshot live)
        {
            live = null!;
            if (processId is null || selectedVisit is not { } track || track.LevelCrc == 0 ||
                telemetrySnapshot is not { } current || current.CurrentLevelCrc != track.LevelCrc ||
                !float.IsFinite(current.HarryX) || !float.IsFinite(current.HarryY) || !float.IsFinite(current.HarryZ))
                return false;
            live = current;
            return true;
        }
        void UpdateLivePosition()
        {
            Set("Live position", TryLivePosition(out var live)
                ? $"Current level · X {live.HarryX:0.00}   Y {live.HarryY:0.00}   Z {live.HarryZ:0.00}"
                : "Waiting for Pitfall in the selected level.");
        }
        void UpdatePose()
        {
            if (TryPose(out var pose) && showed is not null)
                Set("Playback", $"{TimeSpan.FromSeconds((double)pose.VisitElapsedStopwatchTicks / showed.StopwatchFrequency):hh\\:mm\\:ss\\.fff}   X {pose.X:0.00}   Y {pose.Y:0.00}   Z {pose.Z:0.00}");
            else Set("Playback", "-");
        }
    }
}
