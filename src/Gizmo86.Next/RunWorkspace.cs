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
    const uint HarryTntProjectileType = 0xBBCAC492;
    const uint StClairTntProjectileType = 0x2304CA96;
    const uint SlingRockProjectileType = 0x90D2CD5D;
    const uint SuperSlingRockProjectileType = 0x3255C06F;
    readonly HealthChangeTracker healthChanges = new();
    readonly IdolBalanceChangeTracker idolBalanceChanges = new();
    readonly PlayerStateEventTracker playerStateChanges = new();
    readonly PlayerMovementEventTracker playerMovementChanges = new();
    readonly Dictionary<string, bool> enemyDeathBaseline = new(StringComparer.Ordinal);
    readonly Dictionary<string, int> enemyDeathGenerations = new(StringComparer.Ordinal);
    readonly HashSet<string> nativeEnemyDeathLifetimes = new(StringComparer.Ordinal);
    readonly HashSet<long> reportedPuscaImpactLaunches = [];
    readonly Dictionary<string, List<FallbackEnemyDeath>> pendingFallbackEnemyDeaths = new(StringComparer.Ordinal);
    readonly Dictionary<uint, int> levelVisitByCrc = [];
    readonly List<Vector2> localMapPathTrail = [];
    uint localMapPathTrailLevel;
    int localMapPathTrailProcessId;
    long localMapPathTrailLastTick;
    Vector2? localMapPathTrailLastPoint;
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
    PlayerRouteTracePlayback? savedRoutePlayback;
    PlayerRouteTraceVisit? selectedRouteVisit;
    long selectedRouteElapsedTicks;
    int selectedRouteOffsetMilliseconds;
    bool routePlaybackManuallyControlled;
    string routeProfileStatus = "Profile route storage is ready.";
    Action? displayGhost;
    string observationStorageWarning = "";
    static string LegacyObservationPath => GizmoUserDataPaths.NextFile("last-statistics.json");
    string ObservationPath => activeProfile is { } profile
        ? profileStore.GetGameplayStatisticsPath(profile.Id, profile.SelectedSaveId)
        : LegacyObservationPath;

    sealed record RouteRecording(int Pid, string Fingerprint, long Start, DateTimeOffset StartUtc,
        List<PlayerRouteTraceSample> Samples);
    sealed record FallbackEnemyDeath(int Visit, int Generation, long ObservedAtStopwatchTicks);

    void ResetRun(int? pid)
    {
        if (recording is not null && recording.Pid != pid) StopRoute();
        if (processId is not null && processId != pid) SaveObservations();
        if (localMapPathTrailProcessId != pid)
        {
            localMapPathTrail.Clear();
            localMapPathTrailProcessId = pid ?? 0;
            localMapPathTrailLevel = 0;
            localMapPathTrailLastTick = 0;
            localMapPathTrailLastPoint = null;
        }
        ResetObservationBaseline();
        ResetAbilityObservationBaseline();
        shamanRewardLogProcessId = 0;
        shamanRewardLogHeaderTick = 0;
        shamanRewardLogPath = null;
        shamanRewardLogOffset = shamanRewardLineStartOffset = 0;
        lastShamanRewardLogReadTimestamp = 0;
        shamanRewardLineBytes.Clear();
        shamanRewardLineOverflow = false;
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
        if (runId == Guid.Empty)
        {
            runLedger = new();
            runId = Guid.NewGuid();
            runStart = DateTimeOffset.UtcNow;
            healthAvailable = idolBalanceAvailable = playerStateAvailable = enemyDeathAvailable = enemyKillAvailable =
                projectileLaunchAvailable = abilityUnlockAvailable = movementStatsAvailable = inventoryOwnershipAvailable =
                shamanRewardAvailable = false;
        }
        runStartTickCount = Environment.TickCount64;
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
            if (!File.Exists(ObservationPath))
            {
                if (File.Exists(LegacyObservationPath))
                    observationStorageWarning = "Older statistics have no profile/save owner and were left separate.";
                return;
            }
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
            enemyDeathAvailable = kinds.Contains(GameplayEventKind.EnemyDefeated) ||
                kinds.Contains(GameplayEventKind.KillAllEnemyDefeated) ||
                kinds.Contains(GameplayEventKind.KillAllCommandCompleted);
            enemyKillAvailable = kinds.Contains(GameplayEventKind.EnemyKilledByPlayer);
            projectileLaunchAvailable = kinds.Contains(GameplayEventKind.ProjectileLaunched) ||
                kinds.Contains(GameplayEventKind.SlingShotFired) || kinds.Contains(GameplayEventKind.TntThrown) ||
                kinds.Contains(GameplayEventKind.MagicCrystalThrown);
            abilityUnlockAvailable = kinds.Contains(GameplayEventKind.AbilityUnlocked);
            inventoryOwnershipAvailable = kinds.Contains(GameplayEventKind.ItemAcquired) ||
                kinds.Contains(GameplayEventKind.ItemRemoved);
            shamanRewardAvailable = kinds.Contains(GameplayEventKind.ShamanRewardObserved);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        { observationStorageWarning = error.Message; }
    }

    void ReloadProfileObservationScope()
    {
        runLedger = new();
        runId = Guid.Empty;
        runStart = default;
        runStartTickCount = 0;
        activeLevel = null;
        visit = 0;
        healthAvailable = idolBalanceAvailable = playerStateAvailable = enemyDeathAvailable = enemyKillAvailable =
            projectileLaunchAvailable = abilityUnlockAvailable = movementStatsAvailable = inventoryOwnershipAvailable =
            shamanRewardAvailable = false;
        latestNativeKillCredit = "No native death observed this session.";
        ResetObservationBaseline();
        ResetAbilityObservationBaseline();
        observationStorageWarning = "";
        RestoreObservations();
        if (route == "Statistics") DisplayStatistics();
    }

    void CarryProfileObservationsForward(string profileId, string? previousSaveId, string? nextSaveId)
    {
        if (string.Equals(previousSaveId, nextSaveId, StringComparison.Ordinal)) return;
        try
        {
            string previousPath = profileStore.GetGameplayStatisticsPath(profileId, previousSaveId);
            if (!File.Exists(previousPath)) return;
            GameplayEventRun retained = GameplayEventRunStore.Load(previousPath);
            string nextPath = profileStore.GetGameplayStatisticsPath(profileId, nextSaveId);
            GameplayEventRunStore.Save(nextPath, retained.RunId, retained.StartedAtUtc, retained.Ledger);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
            System.Text.Json.JsonException or InvalidOperationException)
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
            ResetLocalMapPathTrail();
            ResetMapPickupPosition();
            ResetObservationBaseline();
            return;
        }
        if (activeLevel != current.CurrentLevelCrc)
        {
            ResetMapPickupPosition();
            activeLevel = current.CurrentLevelCrc;
            localMapPathTrail.Clear();
            localMapPathTrailLevel = current.CurrentLevelCrc;
            localMapPathTrailLastTick = 0;
            localMapPathTrailLastPoint = null;
            visit++;
            levelVisitByCrc[current.CurrentLevelCrc] = visit;
            enemyDeathBaseline.Clear();
            enemyDeathGenerations.Clear();
            nativeEnemyDeathLifetimes.Clear();
            playerMovementChanges.ResetBaseline();
            RecordMapLevelEntry(current.CurrentLevelCrc);
        }
        DateTimeOffset now = DateTimeOffset.UtcNow;
        long monotonicNow = Stopwatch.GetTimestamp();
        if (mapFrontEnd) ResetLocalMapPathTrail();
        else CaptureLocalMapPathPoint(current, monotonicNow);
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
            RememberMapPickupPosition(current.CurrentLevelCrc,
                new Vector3(current.HarryX, current.HarryY, current.HarryZ), monotonicNow);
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
                        new Vector3(current.HarryX, current.HarryY, current.HarryZ), monotonicNow);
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

        RememberMapPickupPosition(current.CurrentLevelCrc,
            new Vector3(current.HarryX, current.HarryY, current.HarryZ), monotonicNow);

        // Keep sampled counters visible while the Statistics page is open. Native
        // deaths refresh this page on their own event path; health and player-state
        // observations otherwise only changed the ledger behind a stale display.
        if (route == "Statistics") DisplayStatistics();
    }

    IReadOnlyList<Vector2> LocalMapPathTrail(uint levelCrc) =>
        levelCrc != 0 && localMapPathTrailLevel == levelCrc ? localMapPathTrail : [];

    void ResetLocalMapPathTrail()
    {
        localMapPathTrail.Clear();
        localMapPathTrailLevel = 0;
        localMapPathTrailLastTick = 0;
        localMapPathTrailLastPoint = null;
    }

    void CaptureLocalMapPathPoint(PcRuntimeTelemetrySnapshot current, long monotonicNow)
    {
        if (processId is not int pid || current.CurrentLevelCrc == 0 ||
            !float.IsFinite(current.HarryX) || !float.IsFinite(current.HarryY) ||
            MathF.Abs(current.HarryX) > 1_000_000 || MathF.Abs(current.HarryY) > 1_000_000) return;
        if (localMapPathTrailProcessId != pid || localMapPathTrailLevel != current.CurrentLevelCrc)
        {
            localMapPathTrail.Clear();
            localMapPathTrailProcessId = pid;
            localMapPathTrailLevel = current.CurrentLevelCrc;
            localMapPathTrailLastTick = 0;
            localMapPathTrailLastPoint = null;
        }

        Vector2 point = new(current.HarryX, current.HarryY);
        if (localMapPathTrailLastPoint is { } previous)
        {
            float distanceSquared = Vector2.DistanceSquared(previous, point);
            double elapsed = localMapPathTrailLastTick == 0 ? 0 :
                Stopwatch.GetElapsedTime(localMapPathTrailLastTick, monotonicNow).TotalSeconds;
            // Capture meaningful movement, plus sparse slow movement. A later map
            // render treats large jumps as a segment break rather than drawing a
            // misleading line across the level after a teleport.
            if (distanceSquared < 0.35f * 0.35f && (elapsed < 0.5 || distanceSquared < 0.03f * 0.03f)) return;
        }

        localMapPathTrail.Add(point);
        if (localMapPathTrail.Count > 2048) localMapPathTrail.RemoveRange(0, 512);
        localMapPathTrailLastPoint = point;
        localMapPathTrailLastTick = monotonicNow;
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
            reportedPuscaImpactLaunches.Clear();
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
                    if (launch.Sequence > lastNativeProjectileLaunchSequence &&
                        OccurredDuringRun(launch.TickMs, runStartTickCount))
                    {
                        uint eventLevel = launch.LevelCrc != 0 ? launch.LevelCrc : levelCrc;
                        int? eventVisit = levelVisitByCrc.TryGetValue(eventLevel, out int knownVisit)
                            ? knownVisit
                            : eventLevel == levelCrc ? visit : null;
                        string typeInfoEvidence = launch.ProjectileTypeIdCandidate == 0
                            ? "type-info projectile ID unavailable"
                            : launch.FactoryTypeId == 0
                                ? $"candidate type-info projectile ID 0x{launch.ProjectileTypeIdCandidate:X8}; diagnostic only"
                                : launch.ProjectileTypeIdCandidate == launch.FactoryTypeId
                                    ? $"type-info projectile ID 0x{launch.ProjectileTypeIdCandidate:X8} matches factory argument"
                                    : $"type-info projectile ID candidate 0x{launch.ProjectileTypeIdCandidate:X8} differs from factory argument 0x{launch.FactoryTypeId:X8}; diagnostic only";
                        (GameplayEventKind launchKind, string launchLabel, string subjectId) = launch.IsMagicCrystal
                            ? (GameplayEventKind.MagicCrystalThrown, "Magic Crystal", "magic-crystal")
                            : launch.FactoryTypeId switch
                            {
                                HarryTntProjectileType or StClairTntProjectileType =>
                                    (GameplayEventKind.TntThrown, "TNT", "tnt"),
                                SlingRockProjectileType or SuperSlingRockProjectileType =>
                                    (GameplayEventKind.SlingShotFired, "Sling", "sling"),
                                _ when PuscaAttackCatalog.FindByProjectileType(launch.FactoryTypeId) is { } attack =>
                                    (GameplayEventKind.ProjectileLaunched, $"{attack.DisplayName} profile", attack.Id),
                                _ => (GameplayEventKind.ProjectileLaunched, "unclassified projectile",
                                    $"unclassified-vtable-{launch.ProjectileVtableRva:X8}")
                            };
                        string factoryEvidence = launch.FactoryTypeId == 0
                            ? "factory type unavailable"
                            : $"verified factory argument 0x{launch.FactoryTypeId:X8}";
                        string projectileClassEvidence = launch.ProjectileVtableRva == 0
                            ? "projectile class unavailable"
                            : $"projectile 0x{launch.ProjectileAddress:X8}, vtable RVA 0x{launch.ProjectileVtableRva:X8}";
                        string profileEvidence = launch.LaunchProfileRead
                            ? $"launch damage={launch.LaunchDamage:0.###}, hit flags=0x{launch.LaunchHitFlags:X8}"
                            : "launch damage profile unavailable";
                        string details = $"Player-owned {launchLabel} launch observed ({factoryEvidence}; {typeInfoEvidence}; {projectileClassEvidence}; {profileEvidence}).";
                        runLedger.TryRecord(new(
                            ObservationId: $"projectile-launched:{runId:N}:{nativeProjectileLaunchEpoch}:{launch.Sequence}",
                            Kind: launchKind,
                            LevelArchiveId: PcLevelNames.Resolve(eventLevel),
                            LevelVisit: eventVisit,
                            ObservedAtUtc: launchObservedAt,
                            GameFrame: null,
                            SubjectId: subjectId,
                            Details: details));
                        LogPitfallEvent($"Player projectile launched · {launchLabel} · {factoryEvidence} · {typeInfoEvidence} · {projectileClassEvidence} · {profileEvidence} · level {eventLevel:X8}");
                    }

                    if (launch.FirstHitState == 2 &&
                        PuscaAttackCatalog.FindByProjectileType(launch.FactoryTypeId) is { } hitAttack &&
                        reportedPuscaImpactLaunches.Add(launch.Sequence))
                    {
                        string health = launch.FirstHitHealthBeforeValid && launch.FirstHitHealthAfterValid
                            ? $"health {launch.FirstHitHealthBefore:0.###} → {launch.FirstHitHealthAfter:0.###}"
                            : "target health unavailable";
                        uint impactLevel = launch.FirstHitLevelCrc != 0 ? launch.FirstHitLevelCrc : launch.LevelCrc;
                        LogPitfallEvent($"Pusca first-hit trace · {hitAttack.DisplayName} · target 0x{launch.FirstHitTargetAddress:X8} id 0x{launch.FirstHitTargetId:X8} · {health} · hit flags 0x{launch.FirstHitFlags:X8} · result 0x{launch.FirstHitResult:X8} · level {impactLevel:X8}");
                    }
                }
                lastNativeProjectileLaunchSequence = projectileConsumedThrough;
                if (reportedPuscaImpactLaunches.Count > 256)
                {
                    long oldestRetained = Math.Max(0, projectileTotalSequence - 128);
                    reportedPuscaImpactLaunches.RemoveWhere(sequence => sequence < oldestRetained);
                }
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

    void QueueKillAllCommandObservation(Guid expectedRun, Guid commandId, uint levelCrc,
        int? levelVisit, int affected)
    {
        if (affected <= 0 || expectedRun == Guid.Empty || IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke((Action)(() =>
            {
                if (IsDisposed || runId != expectedRun) return;
                bool recorded = runLedger.TryRecord(new(
                    ObservationId: $"kill-all-command:{expectedRun:N}:{commandId:N}:{levelCrc:X8}",
                    Kind: GameplayEventKind.KillAllCommandCompleted,
                    LevelArchiveId: PcLevelNames.Resolve(levelCrc),
                    LevelVisit: levelVisit,
                    ObservedAtUtc: DateTimeOffset.UtcNow,
                    GameFrame: null,
                    SubjectId: "kill-all",
                    Quantity: affected,
                    Details: "Pitfall's Kill All command reported this many enemies confirmed dead."));
                if (!recorded) return;
                enemyDeathAvailable = true;
                SaveObservations();
                LogPitfallEvent($"Kill All confirmed by command result · {affected:N0} enemies · level {levelCrc:X8}");
                DisplayStatistics();
            }));
        }
        catch (InvalidOperationException)
        {
            // The form may close between the worker-thread result and UI dispatch.
        }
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
                // IsDying also covers non-terminal hit reactions on enemies
                // that need multiple hits. Only the terminal dead flag is a
                // valid fallback defeat signal; the native SetDead observer
                // remains the preferred source when it is available.
                bool deathStarted = enemy.IsDead;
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
                            $"Snapshot observed the terminal dead-state transition (fallback event {deathSequence}).");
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

    void SettingsSection(TableLayoutPanel table, string title)
    {
        var header = CreateV3SectionHeader(title);
        header.AccessibleName = title;
        header.Margin = new Padding(0, Dips(18), 0, Dips(9));
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(header, 0, row);
        table.SetColumnSpan(header, 2);
    }
    void OpenStatistics(TableLayoutPanel table)
    {
        // This page is rebuilt on navigation. Defer the outer layout until all
        // sections and their value labels have been attached, avoiding a full
        // table measurement after every individual row.
        table.SuspendLayout();

        var grid = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top,
            BackColor = V3UiTheme.Surface, Margin = new Padding(0, Dips(4), 0, 0),
            AccessibleName = "Gameplay statistics"
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var movement = CreateStatisticsCard("Movement", ["Jumps", "Double jumps", "Jump types", "Airtime", "Longest fall", "Distance travelled · XY estimate"]);
        var combat = CreateStatisticsCard("Combat", ["Attacks committed", "Strike types", "Landed hits", "Missed attacks", "Damage dealt", "Hits taken (observed reactions)", "Harry death-sequence entries observed", "Player-attributed kills", "Kill All confirmed defeats (command result)", "Kill All enemy events observed (not player kills)", "Player projectile launches (observed)", "Sling shots fired", "TNT throws", "Magic Crystal throws", "Unclassified projectile launches", "Known enemy defeats (all causes)", "Unclassified beast deaths (not included)", "Enemy signal", "Latest native enemy death"]);
        var survival = CreateStatisticsCard("Survival", ["Health lost (sampled)", "Damage taken (sampled)", "Health restored (sampled)", "Healing points gained (sampled)"]);
        var progression = CreateStatisticsCard("Items", ["Idol balance increases (sampled)", "Idol balance decreases (sampled)", "Ability unlocks observed", "Shaman reward / idol-debit pairs", "Inventory items acquired (source unknown)", "Inventory items removed (source unknown)"]);
        var sections = new[] { movement, combat, survival, progression };
        grid.SuspendLayout();
        foreach (Panel section in sections) grid.Controls.Add(section);
        void ArrangeStats()
        {
            bool compact = table.ClientSize.Width < Dips(660);
            int columns = compact ? 1 : 2;
            int rows = compact ? sections.Length : 2;
            if (grid.ColumnCount == columns && grid.RowCount == rows) return;
            grid.SuspendLayout();
            grid.ColumnStyles.Clear();
            grid.RowStyles.Clear();
            grid.ColumnCount = columns;
            grid.RowCount = rows;
            for (int column = 0; column < columns; column++)
                grid.ColumnStyles.Add(new(SizeType.Percent, 100f / columns));
            for (int row = 0; row < rows; row++)
                grid.RowStyles.Add(new(SizeType.AutoSize));
            for (int index = 0; index < sections.Length; index++)
            {
                int column = compact ? 0 : index % 2;
                int row = compact ? index : index / 2;
                grid.SetCellPosition(sections[index], new TableLayoutPanelCellPosition(column, row));
            }
            grid.ResumeLayout(true);
        }
        table.SizeChanged += (_, _) => ArrangeStats();
        ArrangeStats();
        table.Controls.Add(grid, 0, table.RowCount++);
        table.SetColumnSpan(grid, 2);
        if (observationStorageWarning.Length > 0) Set("Status", observationStorageWarning);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        actions.Controls.Add(ButtonFor("Export CSV", () =>
        {
            if (runId == Guid.Empty) { Set("Status", "No session to export."); return; }
            using var picker = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "Gizmo86-observations.csv" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(picker.FileName, GameplayEventCsvExporter.Build(
                    new GameplayEventRun(runId, runStart, DateTimeOffset.UtcNow, runLedger)));
                Set("Status", "Observations exported.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Set("Status", error.Message); }
        }, Dips(135)));
        actions.Controls.Add(ButtonFor("Clear statistics", async () =>
        {
            if (await ConfirmInlineAsync("Clear captured statistics for this profile and selected save?", "Clear statistics"))
                ClearGameplayStatistics();
            DismissInlineStatus();
        }, Dips(150)));
        table.Controls.Add(actions, 0, table.RowCount++);
        table.SetColumnSpan(actions, 2);
        DisplayStatistics();
        grid.ResumeLayout(true);
        table.ResumeLayout(true);

        Panel CreateStatisticsCard(string title, string[] keys)
        {
            var card = new Panel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top, BackColor = Surface, Margin = new Padding(Dips(5)), Padding = new Padding(Dips(4)),
                AccessibleRole = AccessibleRole.Grouping, AccessibleName = title
            };
            card.SuspendLayout();
            var content = new TableLayoutPanel
            {
                AutoSize = false, Height = keys.Length * Dips(37),
                Dock = DockStyle.Top, ColumnCount = 2, RowCount = 0,
                BackColor = Surface, Margin = Padding.Empty
            };
            content.SuspendLayout();
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
            var heading = CreateV3SectionHeader(title, DockStyle.Top);
            card.Controls.Add(content);
            card.Controls.Add(heading);
            foreach (string key in keys)
            {
                int row = content.RowCount++;
                content.RowStyles.Add(new RowStyle(SizeType.Absolute, Dips(37)));
                string displayName = key switch
                {
                    "Distance travelled · XY estimate" => "Distance travelled",
                    "Health lost (sampled)" => "Health lost",
                    "Damage taken (sampled)" => "Damage taken",
                    "Health restored (sampled)" => "Health restored",
                    "Healing points gained (sampled)" => "Healing points gained",
                    "Hits taken (observed reactions)" => "Hits taken",
                    "Harry death-sequence entries observed" => "Deaths observed",
                    "Kill All confirmed defeats (command result)" => "Kill All defeats",
                    "Kill All enemy events observed (not player kills)" => "Kill All events",
                    "Player projectile launches (observed)" => "Projectile launches",
                    "Unclassified projectile launches" => "Other projectiles",
                    "Known enemy defeats (all causes)" => "Enemy defeats",
                    "Unclassified beast deaths (not included)" => "Unknown beast deaths",
                    "Enemy signal" => "Enemy observer",
                    "Latest native enemy death" => "Latest enemy death",
                    "Idol balance increases (sampled)" => "Idols gained",
                    "Idol balance decreases (sampled)" => "Idols spent",
                    "Ability unlocks observed" => "Abilities unlocked",
                    "Shaman reward / idol-debit pairs" => "Shaman rewards",
                    "Inventory items acquired (source unknown)" => "Items acquired",
                    "Inventory items removed (source unknown)" => "Items removed",
                    _ => key
                };
                var name = new Label
                {
                    Text = displayName, ForeColor = Ink, TextAlign = ContentAlignment.MiddleLeft, AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill,
                    Font = V3UiTheme.CreateFont(10.5f, clean: true), Margin = new Padding(0, Dips(4), Dips(8), Dips(4)),
                    AccessibleName = key,
                    AccessibleDescription = key
                };
                var value = new Label
                {
                    Text = "—", ForeColor = Accent, TextAlign = ContentAlignment.MiddleRight, AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill,
                    Font = V3UiTheme.CreateFont(12, clean: true), Margin = new Padding(0, Dips(4), 0, Dips(4)),
                    AccessibleName = $"{key} value"
                };
                content.Controls.Add(name, 0, row);
                content.Controls.Add(value, 1, row);
                values[key] = value;
            }
            content.ResumeLayout(false);
            card.ResumeLayout(false);
            return card;
        }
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
        Set("Status", observationStorageWarning.Length == 0 ? "Statistics cleared." : observationStorageWarning);
    }

    void DisplayStatistics()
    {
        var counters = runLedger.SnapshotCounters().ToDictionary(counter => counter.Kind);
        SetStatisticsValue("Capture", processId is null ? runId == Guid.Empty ? "Waiting for Pitfall." : "Saved profile/save observations." :
            "Sampling player actions, health, idol balance, inventory ownership, enemy defeats, and ability changes.");
        SetStatisticsValue("Jumps", ShowCount(playerStateAvailable, GameplayEventKind.JumpTakeoff));
        SetStatisticsValue("Double jumps", ShowCount(playerStateAvailable, GameplayEventKind.DoubleJumpTakeoff));
        SetStatisticsValue("Jump types", ShowStateBreakdown(GameplayEventKind.JumpTakeoff, "jump-state-entry:"));
        SetStatisticsValue("Airtime", ShowDuration(GameplayEventKind.AirborneDuration));
        SetStatisticsValue("Longest fall", ShowLongestFall());
        SetStatisticsValue("Distance travelled · XY estimate", ShowDistanceTravelled());
        SetStatisticsValue("Attacks committed", ShowCount(playerStateAvailable, GameplayEventKind.PunchCommitted));
        SetStatisticsValue("Strike types", ShowStateBreakdown(GameplayEventKind.PunchCommitted, "strike-state-entry:"));
        SetStatisticsValue("Landed hits", "Unavailable · no reliable all-hit signal is exposed yet");
        SetStatisticsValue("Missed attacks", "Unavailable · attack-to-hit correlation is not reliable yet");
        SetStatisticsValue("Damage dealt", "Unavailable · enemy health deltas are not exposed as a complete signal yet");
        SetStatisticsValue("Hits taken (observed reactions)", ShowCount(playerStateAvailable, GameplayEventKind.PlayerHitReaction));
        SetStatisticsValue("Harry death-sequence entries observed", ShowCount(playerStateAvailable, GameplayEventKind.HarryDeath));
        SetStatisticsValue("Player-attributed kills", ShowCount(enemyKillAvailable, GameplayEventKind.EnemyKilledByPlayer));
        SetStatisticsValue("Kill All confirmed defeats (command result)",
            $"{counters.GetValueOrDefault(GameplayEventKind.KillAllCommandCompleted)?.QuantityTotal ?? 0:N0}");
        SetStatisticsValue("Kill All enemy events observed (not player kills)",
            ShowCount(enemyDeathAvailable, GameplayEventKind.KillAllEnemyDefeated));
        long slingShots = counters.GetValueOrDefault(GameplayEventKind.SlingShotFired)?.Total ?? 0;
        long tntThrows = counters.GetValueOrDefault(GameplayEventKind.TntThrown)?.Total ?? 0;
        long crystalThrows = counters.GetValueOrDefault(GameplayEventKind.MagicCrystalThrown)?.Total ?? 0;
        long unknownProjectiles = counters.GetValueOrDefault(GameplayEventKind.ProjectileLaunched)?.Total ?? 0;
        SetStatisticsValue("Player projectile launches (observed)", projectileLaunchAvailable
            ? (slingShots + tntThrows + crystalThrows + unknownProjectiles).ToString("N0", CultureInfo.InvariantCulture)
            : "Waiting for native launch signal.");
        SetStatisticsValue("Sling shots fired", ShowCount(projectileLaunchAvailable, GameplayEventKind.SlingShotFired));
        SetStatisticsValue("TNT throws", ShowCount(projectileLaunchAvailable, GameplayEventKind.TntThrown));
        SetStatisticsValue("Magic Crystal throws", ShowCount(projectileLaunchAvailable, GameplayEventKind.MagicCrystalThrown));
        string projectileCount = ShowCount(projectileLaunchAvailable, GameplayEventKind.ProjectileLaunched);
        if (projectileLaunchAvailable && nativeProjectileLaunchEventsOverwritten > 0)
            projectileCount += $" · {nativeProjectileLaunchEventsOverwritten:N0} events overwritten";
        SetStatisticsValue("Unclassified projectile launches", projectileCount);
        SetStatisticsValue("Ability unlocks observed", ShowCount(abilityUnlockAvailable, GameplayEventKind.AbilityUnlocked));
        SetStatisticsValue("Shaman reward / idol-debit pairs", ShowShamanRewardSummary());
        SetStatisticsValue("Inventory items acquired (source unknown)", ShowCount(inventoryOwnershipAvailable, GameplayEventKind.ItemAcquired));
        SetStatisticsValue("Inventory items removed (source unknown)", ShowCount(inventoryOwnershipAvailable, GameplayEventKind.ItemRemoved));
        string enemyCount = ShowCount(enemyDeathAvailable, GameplayEventKind.EnemyDefeated);
        if (enemyDeathAvailable && nativeEnemyDeathEventsOverwritten > 0)
            enemyCount += $" · {nativeEnemyDeathEventsOverwritten:N0} native events overwritten";
        SetStatisticsValue("Known enemy defeats (all causes)", enemyCount);
        SetStatisticsValue("Unclassified beast deaths (not included)", ShowCount(enemyDeathAvailable,
            GameplayEventKind.UnmappedBeastDeathObserved));
        SetStatisticsValue("Enemy signal", processId is null ? "Pitfall is disconnected." : enemyDeathSourceStatus);
        SetStatisticsValue("Latest native enemy death", latestNativeKillCredit);
        SetStatisticsValue("Health lost (sampled)", ShowQuantity(healthAvailable, GameplayEventKind.HealthLost));
        SetStatisticsValue("Damage taken (sampled)", ShowQuantity(healthAvailable, GameplayEventKind.HealthLost));
        SetStatisticsValue("Health restored (sampled)", ShowQuantity(healthAvailable, GameplayEventKind.HealthRestored));
        SetStatisticsValue("Healing points gained (sampled)", ShowQuantity(healthAvailable, GameplayEventKind.HealthRestored));
        SetStatisticsValue("Idol balance increases (sampled)", ShowIdolBalance("increase"));
        SetStatisticsValue("Idol balance decreases (sampled)", ShowIdolBalance("decrease"));

        void SetStatisticsValue(string key, string text)
        {
            if (!values.TryGetValue(key, out var label)) return;
            bool waiting = processId is null && text.StartsWith("Waiting", StringComparison.Ordinal);
            bool unavailable = processId is null && text.StartsWith("Unavailable", StringComparison.Ordinal);
            string visibleText = waiting || unavailable ? "—" : text;
            if (label.Text != visibleText) label.Text = visibleText;
            label.AccessibleDescription = waiting || unavailable ? text : "";
        }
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
            long? max = runLedger.LongestFallDistance;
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
        {
            savedRoute = new(4, capture.StartUtc, DateTimeOffset.UtcNow, Stopwatch.Frequency,
                capture.Fingerprint, RouteInterval, capture.Samples.ToArray(),
                new PlayerRouteTraceMetadata("position-route", "root-transform-only"));
            savedRoutePlayback = new PlayerRouteTracePlayback(savedRoute);
            selectedRouteVisit = savedRoutePlayback.Visits.FirstOrDefault();
            selectedRouteElapsedTicks = 0;
            routePlaybackManuallyControlled = false;
            SaveProfileRouteTrace();
        }
        displayGhost?.Invoke();
        displayMap?.Invoke();
    }

    void LoadProfileRouteTrace()
    {
        if (activeProfile is null)
        {
            savedRoute = null;
            savedRoutePlayback = null;
            selectedRouteVisit = null;
            routePlaybackManuallyControlled = false;
            routeProfileStatus = "No active profile.";
            displayGhost?.Invoke();
            displayMap?.Invoke();
            return;
        }
        try
        {
            savedRoute = PlayerRouteTraceProfileStore.Load(ProfileDataRoot, activeProfile.Id);
            savedRoutePlayback = savedRoute is null ? null : new PlayerRouteTracePlayback(savedRoute);
            selectedRouteVisit = savedRoutePlayback?.Visits.FirstOrDefault();
            selectedRouteElapsedTicks = 0;
            routePlaybackManuallyControlled = false;
            routeProfileStatus = savedRoute is null
                ? "No route recording is saved for this profile."
                : $"Loaded {savedRoute.Samples.Count:N0} route samples for profile {activeProfile.Name}.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            savedRoute = null;
            savedRoutePlayback = null;
            selectedRouteVisit = null;
            routePlaybackManuallyControlled = false;
            routeProfileStatus = $"Profile route could not be loaded: {error.Message}";
        }
        displayGhost?.Invoke();
        displayMap?.Invoke();
    }

    void SaveProfileRouteTrace()
    {
        if (activeProfile is null || savedRoute is null) return;
        try
        {
            PlayerRouteTraceProfileStore.Save(ProfileDataRoot, activeProfile.Id, savedRoute);
            routeProfileStatus = $"Saved route to profile {activeProfile.Name}.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            routeProfileStatus = $"Profile route could not be saved: {error.Message}";
        }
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
        if (liveGhostControlWarning.Length > 0) return $"Could not send live control: {liveGhostControlWarning}";
        if (!liveGhostEnabled) return "Off";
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
                "WAITING_DRAW" => "Waiting for a matching player model draw.",
                "WAITING_POSE" => "Player draw found, but its pose could not be captured.",
                "BUFFERING" => $"Recording the first {delaySeconds:0.0} seconds of poses",
                "LIVE" => "Older helper selected a delayed pose · draw and visibility unconfirmed.",
                "MODEL_ONLY" => "Delayed model draw called, but no immediate D3D primitives were observed.",
                "PRIMITIVES" => $"Ghost D3D primitives observed · {delaySeconds:0.0} s delay · visibility unconfirmed",
                "TRANSPARENT" => "Clone transparency is 100% · no second draw submitted.",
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
        // Ghost is a control and telemetry workspace, so keep its key/value columns
        // inside the page width instead of sizing the first column to the longest label.
        table.ColumnStyles[0].SizeType = SizeType.Percent;
        table.ColumnStyles[0].Width = 36;
        table.ColumnStyles[1].SizeType = SizeType.Percent;
        table.ColumnStyles[1].Width = 64;
        var liveGhostToggle = new V3CheckBox
        {
            Text = "Show the delayed character in Pitfall",
            AutoSize = true, Checked = liveGhostEnabled, Enabled = processId is not null,
            ForeColor = Ink, BackColor = Surface, FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false, Margin = new(0, 8, 0, 8),
            AccessibleName = "In-game delayed character ghost"
        };
        var liveGhostDelay = new V3Slider
        {
            Minimum = 5, Maximum = 80, Value = Math.Clamp(liveGhostDelayTenths, 5, 80),
            AutoSize = false, Height = Dips(28), Width = Dips(245),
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
        SettingsSection(table, "Map Replay · position route");
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, Dips(6)), AccessibleName = "Position trace recording and playback controls" };
        Wide(actions);
        Row(table, "Position-only trace");
        if (values.TryGetValue("Position-only trace", out var traceSummary))
            traceSummary.AccessibleDescription = "Portable recordings contain XY position samples and observed character names/root facing when available. They do not contain skeletal animation; unknown model or rig identities remain route-only.";
        Row(table, "File status");
        var visits = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(252), AccessibleName = "Level visit" };
        var seek = new V3Slider { Minimum = 0, Maximum = 1000,
            Width = Dips(280), AccessibleName = "Position trace sample" };
        var offset = new V3Slider { Minimum = -60_000, Maximum = 60_000,
            SmallChange = 100, LargeChange = 1_000, Value = Math.Clamp(selectedRouteOffsetMilliseconds, -60_000, 60_000),
            Width = Dips(280), Height = Dips(34), AccessibleName = "Signed route playback offset in milliseconds" };
        var offsetValue = new Label { AutoSize = false, Width = Dips(78), Height = Dips(34),
            Text = $"{selectedRouteOffsetMilliseconds / 1000d:0.0} s", ForeColor = Ink,
            TextAlign = ContentAlignment.MiddleRight, Margin = new Padding(Dips(8), 0, 0, 0) };
        var offsetCell = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0) };
        offsetCell.Controls.Add(offset);
        offsetCell.Controls.Add(offsetValue);
        var player = new System.Windows.Forms.Timer { Interval = 33 };
        var clock = new Stopwatch();
        var playbackTime = new Label
        {
            AutoSize = false, Width = Dips(150), Height = Dips(40),
            MinimumSize = new Size(Dips(150), Dips(40)), Text = "— / —", ForeColor = Ink,
            Font = V3UiTheme.CreateFont(12, clean: true),
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(Dips(6), 0, Dips(4), 0),
            AccessibleName = "Route playback elapsed time and duration"
        };
        var routePreview = new GhostRoutePreviewCanvas
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = Dips(250),
            MinimumSize = new Size(0, Dips(190)),
            Margin = new Padding(0, Dips(8), 0, Dips(8)),
            Font = Font
        };
        PlayerRouteTraceDocument? showed = null;
        PlayerRouteTracePlayback? playback = null;
        PlayerRouteTraceVisit? selectedVisit = null;
        LocalMapRouteTrack[] routeTracks = [];
        MapData? mapCatalog = null;
        try { mapCatalog = MapData.Read(); }
        catch (Exception error) when (error is IOException or InvalidDataException or System.Text.Json.JsonException or
            ArgumentException or InvalidOperationException) { }
        double playStart = 0;
        bool preparingRecord = false;
        Button play = null!;
        var record = ButtonFor("Record route", async () =>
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
                StopRoutePlayback();
                recording = new(pid, hash, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, []);
                pulse.Interval = RouteInterval;
                displayGhost?.Invoke();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { if (!table.IsDisposed) Set("File status", error.Message); }
            finally { preparingRecord = false; }
        }, Dips(142));
        var stop = ButtonFor("Stop", StopRoute, Dips(82));
        var save = ButtonFor("Save route", async () =>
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
        }, Dips(150));
        var load = ButtonFor("Open route", async () =>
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
                savedRoutePlayback = new PlayerRouteTracePlayback(document);
                selectedRouteVisit = savedRoutePlayback.Visits.FirstOrDefault();
                selectedRouteElapsedTicks = 0;
                routePlaybackManuallyControlled = false;
                SaveProfileRouteTrace();
                displayGhost?.Invoke();
                displayMap?.Invoke();
                if (!table.IsDisposed) Set("File status", "Position trace loaded.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            { if (!table.IsDisposed) Set("File status", error.Message); }
        }, Dips(150));
        play = ButtonFor("▶ Play", () =>
        {
            if (selectedVisit is not { DurationStopwatchTicks: > 0 }) return;
            routePlaybackManuallyControlled = true;
            if (player.Enabled)
            {
                StopRoutePlayback();
                UpdatePose();
                return;
            }
            if (seek.Value == seek.Maximum) seek.Value = 0;
            playStart = seek.Value;
            clock.Restart();
            player.Start();
            play.Text = "Ⅱ Pause";
            play.AccessibleName = "Pause route";
            UpdatePose();
        }, Dips(125));
        void StopRoutePlayback()
        {
            player.Stop();
            play.Text = "▶ Play";
            play.AccessibleName = "Play route";
        }
        record.Text = "●  Record";
        stop.Text = "■  Stop";
        save.Text = "Save copy";
        load.Text = "Open recording";
        foreach (Button control in new[] { record, stop, save, load, play })
        {
            control.AccessibleName = control.Text.TrimStart('●', '■', ' ');
            control.AutoEllipsis = false;
            control.MinimumSize = new Size(Dips(86), Dips(40));
            int labelWidth = TextRenderer.MeasureText(control.Text, control.Font).Width;
            if (ReferenceEquals(control, play))
                labelWidth = Math.Max(labelWidth, TextRenderer.MeasureText("Ⅱ  Pause", control.Font).Width);
            control.Width = Math.Max(Dips(86), labelWidth + Dips(40));
        }
        play.AccessibleName = "Play route";
        actions.Controls.AddRange([record, load, play, stop, save, playbackTime]);
        Wide(visits);
        Wide(routePreview);
        Wide(seek);
        Row(table, "Signed offset");
        table.Controls.Add(offsetCell, 1, table.RowCount - 1);
        SettingsSection(table, "Practice copy");
        var practiceMode = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(235),
            AccessibleName = "Practice copy edit mode" };
        practiceMode.Items.AddRange(["Replace selected visit", "Append compatible take"]);
        practiceMode.SelectedIndex = 0;
        Row(table, "Practice edit mode");
        table.Controls.Add(practiceMode, 1, table.RowCount - 1);
        Row(table, "Practice edit");
        var practiceEdit = ButtonFor("Replace visit in a practice copy…", async () =>
        {
            if (showed is null || selectedVisit is null)
            { Set("File status", "Load a route and choose the visit to replace first."); return; }
            using var sourcePicker = new OpenFileDialog { Filter = "Gizmo86 position route (*.json)|*.json", Title = "Choose a compatible route take" };
            if (sourcePicker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                PlayerRouteTraceDocument replacement = await Task.Run(() =>
                {
                    var info = new FileInfo(sourcePicker.FileName);
                    if (info.Length > PlayerRouteTraceJsonCodec.MaximumDocumentBytes)
                        throw new InvalidDataException("Replacement route exceeds the size limit.");
                    return PlayerRouteTraceJsonCodec.Deserialize(File.ReadAllBytes(sourcePicker.FileName));
                });
                PlayerRouteTraceVisit? replacementVisit = new PlayerRouteTracePlayback(replacement).Visits
                    .FirstOrDefault(candidate => candidate.LevelCrc == selectedVisit.LevelCrc);
                if (replacementVisit is null)
                { Set("File status", "The selected file has no visit for this level; the original was left unchanged."); return; }
                PlayerRouteTraceDocument edited = practiceMode.SelectedIndex == 1
                    ? PlayerRouteTracePracticeEditor.AppendCompatibleVisit(showed, selectedVisit.LevelCrc,
                        selectedVisit.VisitNumber, replacement, replacementVisit.VisitNumber)
                    : PlayerRouteTracePracticeEditor.ReplaceVisit(showed, selectedVisit.LevelCrc,
                        selectedVisit.VisitNumber, replacement, replacementVisit.VisitNumber);
                using var destination = new SaveFileDialog
                {
                    Filter = "Gizmo86 practice route (*.json)|*.json",
                    FileName = "Gizmo86-practice-route-edited.json",
                    OverwritePrompt = false,
                    Title = "Save a new edited practice copy"
                };
                if (destination.ShowDialog(this) != DialogResult.OK) return;
                byte[] bytes = await Task.Run(() => PlayerRouteTraceJsonCodec.Serialize(edited));
                await using (var stream = new FileStream(destination.FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    await stream.WriteAsync(bytes);
                string profileCopy = activeProfile is { } profile
                    ? PlayerRouteTraceProfileStore.SavePracticeCopy(ProfileDataRoot, profile.Id, edited)
                    : "No active profile; only the selected shareable file was saved.";
                Set("File status", $"Edited practice copy saved. Sources unchanged. Profile copy: {profileCopy}");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                InvalidOperationException or ArgumentException or System.Text.Json.JsonException)
            { if (!table.IsDisposed) Set("File status", error.Message); }
        }, Dips(225));
        table.Controls.Add(practiceEdit, 1, table.RowCount - 1);
        Wide(new AnimatedGhostRecordingsPanel());
        SettingsSection(table, "In-game Ghost · delayed character");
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
        table.Controls.Add(delayCell, 1, delayRow);
        Row(table, "Clone transparency");
        Set("Clone transparency", $"{liveGhostTransparencyPercent}% requested · depends on the game draw path");
        bool changingLiveGhostToggle = false;
        liveGhostToggle.CheckedChanged += (_, _) =>
        {
            if (changingLiveGhostToggle) return;
            if (liveGhostToggle.Checked)
            {
                string? helperError = null;
                try
                {
                    if (processId is not int pid || install?.IsPlausible != true)
                        helperError = "Pitfall is not connected.";
                    else
                    {
                        using var game = Process.GetProcessById(pid);
                        if (!PcLaunchCheatService.TryVerifyLiveCharacterHelper(game, PitfallExecutablePath,
                                ShimSource, out helperError))
                            helperError ??= "The game helper could not be verified.";
                    }
                }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or
                    System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
                { helperError = error.Message; }
                if (helperError is not null)
                {
                    liveGhostControlWarning = helperError;
                    changingLiveGhostToggle = true;
                    try { liveGhostToggle.Checked = false; }
                    finally { changingLiveGhostToggle = false; }
                    Set("Live character", LiveGhostStatus());
                    return;
                }
            }
            liveGhostControlWarning = "";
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
        offset.ValueChanged += (_, _) =>
        {
            selectedRouteOffsetMilliseconds = offset.Value;
            offsetValue.Text = $"{selectedRouteOffsetMilliseconds / 1000d:0.0} s";
            UpdatePose();
        };
        Row(table, "Playback");
        Row(table, "Live position");
        player.Tick += (_, _) =>
        {
            if (selectedVisit is not { DurationStopwatchTicks: > 0 } track || showed is null)
            { StopRoutePlayback(); return; }
            double elapsed = clock.Elapsed.TotalSeconds * showed.StopwatchFrequency / track.DurationStopwatchTicks;
            seek.Value = Math.Clamp((int)(playStart + elapsed * seek.Maximum), 0, seek.Maximum);
            if (seek.Value == seek.Maximum) StopRoutePlayback();
        };
        seek.Scroll += (_, _) =>
        {
            routePlaybackManuallyControlled = true;
            StopRoutePlayback();
            UpdatePose();
        };
        seek.ValueChanged += (_, _) => UpdatePose();
        visits.SelectionChangeCommitted += (_, _) =>
        {
            routePlaybackManuallyControlled = true;
            UpdatePose();
        };
        visits.SelectedIndexChanged += (_, _) =>
        {
            StopRoutePlayback();
            selectedVisit = visits.SelectedIndex < 0 ? null : playback?.Visits[visits.SelectedIndex];
            selectedRouteVisit = selectedVisit;
            seek.Value = 0;
            play.Enabled = seek.Enabled = selectedVisit is { DurationStopwatchTicks: > 0 };
            UpdatePose();
            UpdateLivePosition();
        };
        displayGhost = () =>
        {
            liveGhostToggle.Enabled = processId is not null;
            Set("Live character", LiveGhostStatus());
            record.Enabled = recording is null && processId is not null;
            stop.Enabled = recording is not null;
            save.Enabled = savedRoute is not null && recording is null;
            load.Enabled = recording is null;
            if (!ReferenceEquals(showed, savedRoute))
            {
                showed = savedRoute;
                playback = showed is null ? null : new(showed);
                routeTracks = showed is null ? [] : LocalMapRouteTrack.FromTrace(showed);
                savedRoutePlayback = playback;
                selectedRouteVisit = playback?.Visits.FirstOrDefault();
                selectedRouteElapsedTicks = 0;
                routePlaybackManuallyControlled = false;
                visits.Items.Clear();
                if (playback is not null)
                    visits.Items.AddRange(playback.Visits.Select(track => (object)$"{track.LevelName} - visit {track.VisitNumber}").ToArray());
                if (visits.Items.Count > 0) visits.SelectedIndex = 0;
            }
            visits.Enabled = visits.Items.Count != 0;
            play.Enabled = seek.Enabled = selectedVisit is { DurationStopwatchTicks: > 0 };
            practiceEdit.Enabled = savedRoute is not null && recording is null && selectedVisit is not null;
            Set("Position-only trace", recording is { } live ? $"Recording: {live.Samples.Count:N0} position samples" :
                showed is { } document
                    ? $"{document.Samples.Count:N0} position samples across {playback?.Visits.Count ?? 0} level visits"
                    : "Record or load a position trace.");
            Set("File status", routeProfileStatus);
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
            if (selectedVisit is not { } track || playback is null || showed is null) return false;
            long baseTicks = (long)(track.DurationStopwatchTicks * ((double)seek.Value / seek.Maximum));
            long offsetTicks = (long)Math.Round(selectedRouteOffsetMilliseconds * (double)showed.StopwatchFrequency / 1000d);
            long elapsed = offsetTicks < 0 && baseTicks < -offsetTicks ? -1 : baseTicks + offsetTicks;
            selectedRouteElapsedTicks = elapsed;
            return elapsed >= 0 && playback.TrySample(track.LevelCrc, track.VisitNumber, elapsed, out pose);
        }
        void UpdateRoutePreview()
        {
            if (showed is null || selectedVisit is not { } visit)
            {
                routePreview.SetRoute("No route loaded", 0, [], null,
                    "Recorded X/Y route only · terrain and animated playback are not shown here.");
                return;
            }
            LocalMapRouteTrack? track = routeTracks.FirstOrDefault(candidate =>
                candidate.LevelCrc == visit.LevelCrc && candidate.VisitNumber == visit.VisitNumber);
            string levelName = mapCatalog?.Nodes.FirstOrDefault(node => node.IsLevel && node.Crc == visit.LevelCrc)?.Name
                ?? visit.LevelName;
            Vector2? position = TryPose(out var pose) ? new Vector2(pose.X, pose.Y) : null;
            routePreview.SetRoute(levelName, visit.VisitNumber, track?.Path ?? [], position,
                "Recorded X/Y route only · terrain and animated playback are not shown here.");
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
            {
                selectedRouteVisit = selectedVisit;
                TimeSpan elapsed = TimeSpan.FromSeconds((double)pose.VisitElapsedStopwatchTicks / showed.StopwatchFrequency);
                TimeSpan duration = TimeSpan.FromSeconds((double)selectedVisit!.DurationStopwatchTicks / showed.StopwatchFrequency);
                playbackTime.Text = $"{FormatPlaybackTime(elapsed)} / {FormatPlaybackTime(duration)}";
                Set("Playback", $"{elapsed:hh\\:mm\\:ss\\.fff} / {duration:hh\\:mm\\:ss\\.fff}   X {pose.X:0.00}   Y {pose.Y:0.00}   Z {pose.Z:0.00}");
            }
            else
            {
                selectedRouteVisit = selectedVisit;
                playbackTime.Text = selectedVisit is { DurationStopwatchTicks: > 0 } track && showed is { } document
                    ? $"00:00.000 / {FormatPlaybackTime(TimeSpan.FromSeconds((double)track.DurationStopwatchTicks / document.StopwatchFrequency))}"
                    : "— / —";
                Set("Playback", "-");
            }
            UpdateRoutePreview();
            displayMap?.Invoke();
        }

        static string FormatPlaybackTime(TimeSpan value) => value.TotalHours >= 1
            ? value.ToString(@"h\:mm\:ss\.fff")
            : value.ToString(@"mm\:ss\.fff");
    }
}

/// <summary>Route-only schematic for a position trace; it deliberately contains no terrain or character rendering.</summary>
sealed class GhostRoutePreviewCanvas : Control
{
    string levelName = "No route loaded";
    string routeNote = "Recorded X/Y route only · terrain and animated playback are not shown here.";
    int visitNumber;
    IReadOnlyList<Vector2> points = [];
    Vector2? position;

    public GhostRoutePreviewCanvas()
    {
        BackColor = V3UiTheme.Input;
        ForeColor = V3UiTheme.Text;
        AccessibleName = "Route-only position trace preview";
        AccessibleDescription = "Schematic XY positions from the selected visit. It does not show level terrain or animated character playback.";
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint, true);
    }

    internal void SetRoute(string name, int visit, IReadOnlyList<Vector2> route, Vector2? current,
        string note)
    {
        levelName = string.IsNullOrWhiteSpace(name) ? "Unknown level" : name;
        visitNumber = visit;
        points = route;
        position = current is { } point && float.IsFinite(point.X) && float.IsFinite(point.Y) ? point : null;
        routeNote = note;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        V3UiTheme.DrawMapDots(this, e);
        Graphics g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using var border = new Pen(V3UiTheme.Border, 1);
        using var titleBrush = new SolidBrush(V3UiTheme.Text);
        using var mutedBrush = new SolidBrush(V3UiTheme.Muted);
        using var routePen = new Pen(V3UiTheme.AccentWarm, 3)
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Round,
            LineJoin = System.Drawing.Drawing2D.LineJoin.Round
        };
        using var markerBrush = new SolidBrush(V3UiTheme.AccentWarm);
        using var markerOutline = new Pen(V3UiTheme.White, 2);
        g.DrawRectangle(border, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));

        using var titleFont = new Font(Font.FontFamily, Math.Max(14, Font.Size + 2), FontStyle.Bold, GraphicsUnit.Point);
        using var noteFont = new Font(Font.FontFamily, Math.Max(8, Font.Size - 1), FontStyle.Regular, GraphicsUnit.Point);
        g.DrawString(visitNumber > 0 ? $"{levelName} · Visit {visitNumber}" : levelName,
            titleFont, titleBrush, new RectangleF(16, 12, Math.Max(1, Width - 32), 30));
        g.DrawString(routeNote, noteFont, mutedBrush,
            new RectangleF(16, 43, Math.Max(1, Width - 32), 28));

        RectangleF area = new(20, 78, Math.Max(1, Width - 40), Math.Max(1, Height - 96));
        Vector2[] valid = points.Where(point => float.IsFinite(point.X) && float.IsFinite(point.Y)).ToArray();
        if (valid.Length == 0)
        {
            string message = visitNumber > 0 ? "No usable X/Y samples for this visit." : "Open a position trace to preview its route.";
            g.DrawString(message, noteFont, mutedBrush, area.Left + 8, area.Top + 8);
            return;
        }

        float minX = valid.Min(point => point.X), maxX = valid.Max(point => point.X);
        float minY = valid.Min(point => point.Y), maxY = valid.Max(point => point.Y);
        float spanX = Math.Max(1, maxX - minX), spanY = Math.Max(1, maxY - minY);
        float scale = Math.Min(area.Width / spanX, area.Height / spanY);
        float centerX = area.Left + area.Width / 2;
        float centerY = area.Top + area.Height / 2;
        Vector2 center = new((minX + maxX) / 2, (minY + maxY) / 2);
        PointF Project(Vector2 point) => new(centerX + (point.X - center.X) * scale,
            centerY - (point.Y - center.Y) * scale);

        System.Drawing.Drawing2D.GraphicsState saved = g.Save();
        g.SetClip(area);
        PointF? previous = null;
        foreach (Vector2 point in points)
        {
            if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
            { previous = null; continue; }
            PointF projected = Project(point);
            if (previous is { } prior) g.DrawLine(routePen, prior, projected);
            previous = projected;
        }
        PointF start = Project(valid[0]);
        g.FillEllipse(markerBrush, start.X - 4, start.Y - 4, 8, 8);
        if (position is { } current)
        {
            PointF marker = Project(current);
            using var markerHalo = new SolidBrush(Color.FromArgb(30, V3UiTheme.AccentWarm));
            g.FillEllipse(markerHalo, marker.X - 11, marker.Y - 11, 22, 22);
            g.FillEllipse(markerBrush, marker.X - 6, marker.Y - 6, 12, 12);
            g.DrawEllipse(markerOutline, marker.X - 6, marker.Y - 6, 12, 12);
        }
        g.Restore(saved);
    }
}
