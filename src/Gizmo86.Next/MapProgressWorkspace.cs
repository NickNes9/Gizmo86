using System.Diagnostics;
using System.Text.Json;
using System.Numerics;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    Action? refreshMapProgressDisplay;
    MapProgressStore? mapProgressStore;
    readonly Dictionary<string, MapProgressStore> pendingMapProgressStores = new(StringComparer.Ordinal);
    readonly Dictionary<string, long> pendingMapProgressRetryAfterTicks = new(StringComparer.Ordinal);
    string? mapProgressOwnerKey;
    string mapProgressWarning = "";
    long mapProgressRetryAfterTick;
    uint lastMapPickupLevelCrc;
    readonly List<(Vector3 Position, long Tick)> recentMapPickupSamples = [];
    static readonly Lazy<LevelMapNode[]> PickupLevels = new(() => MapData.Read().Nodes);

    void EnsureMapProgressStore()
    {
        string profileId = activeProfile?.Id ?? "default-profile";
        string saveId = activeProfile?.SelectedSaveId ?? "profile-level";
        string ownerKey = $"{profileId}|{saveId}";
        bool sameOwner = string.Equals(ownerKey, mapProgressOwnerKey, StringComparison.Ordinal);
        long now = Environment.TickCount64;
        if (sameOwner && mapProgressStore is { } currentStore)
        {
            if (mapProgressRetryAfterTick == 0 || now < mapProgressRetryAfterTick) return;
            try
            {
                currentStore.RetryPendingSave();
                pendingMapProgressStores.Remove(ownerKey);
                pendingMapProgressRetryAfterTicks.Remove(ownerKey);
                mapProgressRetryAfterTick = 0;
                mapProgressWarning = "";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                mapProgressWarning = error.Message;
                mapProgressRetryAfterTick = now + 5000;
            }
            return;
        }
        if (sameOwner && now < mapProgressRetryAfterTick) return;

        if (!sameOwner) ResetMapPickupPosition();

        // Never retain the previous profile/save's store if opening the new
        // owner's file fails. Otherwise a transient read error could expose or
        // overwrite progress belonging to the prior save.
        if (mapProgressOwnerKey is not null && mapProgressStore?.HasPendingSave == true)
        {
            pendingMapProgressStores[mapProgressOwnerKey] = mapProgressStore;
            pendingMapProgressRetryAfterTicks[mapProgressOwnerKey] = now + 5000;
        }
        mapProgressStore = null;
        mapProgressOwnerKey = ownerKey;
        mapProgressWarning = "";
        mapProgressRetryAfterTick = 0;
        try
        {
            if (pendingMapProgressStores.TryGetValue(ownerKey, out MapProgressStore? pendingStore) && pendingStore is not null)
            {
                mapProgressStore = pendingStore;
                pendingStore.RetryPendingSave();
                pendingMapProgressStores.Remove(ownerKey);
                pendingMapProgressRetryAfterTicks.Remove(ownerKey);
            }
            else
            {
                mapProgressStore = new MapProgressStore(ProfileDataRoot, profileId, saveId);
            }
            mapProgressRetryAfterTick = 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            mapProgressStore = null;
            mapProgressWarning = error.Message;
            mapProgressRetryAfterTick = now + 5000;
            if (pendingMapProgressStores.ContainsKey(ownerKey))
                pendingMapProgressRetryAfterTicks[ownerKey] = mapProgressRetryAfterTick;
        }
    }

    void ScheduleMapProgressSaveRetry(Exception error)
    {
        mapProgressWarning = error.Message;
        mapProgressRetryAfterTick = Environment.TickCount64 + 5000;
    }

    void CarryMapProgressForward(string profileId, string? previousSaveId, string? nextSaveId)
    {
        if (string.Equals(previousSaveId, nextSaveId, StringComparison.Ordinal)) return;
        string sourceSaveId = previousSaveId ?? "profile-level";
        string sourceOwnerKey = $"{profileId}|{sourceSaveId}";
        EnsureMapProgressStore();
        if (!string.Equals(mapProgressOwnerKey, sourceOwnerKey, StringComparison.Ordinal) || mapProgressStore is null)
            return;
        try
        {
            mapProgressStore.RetryPendingSave();
            if (!mapProgressStore.HasSavedFile) return;
            mapProgressStore.CarryForwardTo(ProfileDataRoot, profileId, sourceSaveId, nextSaveId ?? "profile-level");
            mapProgressWarning = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        { ScheduleMapProgressSaveRetry(error); }
    }

    void RetryPendingMapProgressSaveIfDue()
    {
        long now = Environment.TickCount64;
        if (mapProgressRetryAfterTick != 0 && now >= mapProgressRetryAfterTick &&
            (mapProgressStore is null || mapProgressStore.HasPendingSave))
            EnsureMapProgressStore();

        foreach ((string ownerKey, MapProgressStore pendingStore) in pendingMapProgressStores.ToArray())
        {
            if (ownerKey == mapProgressOwnerKey && ReferenceEquals(pendingStore, mapProgressStore)) continue;
            if (now < pendingMapProgressRetryAfterTicks.GetValueOrDefault(ownerKey)) continue;
            try
            {
                pendingStore.RetryPendingSave();
                pendingMapProgressStores.Remove(ownerKey);
                pendingMapProgressRetryAfterTicks.Remove(ownerKey);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                pendingMapProgressRetryAfterTicks[ownerKey] = now + 5000;
                if (ownerKey == mapProgressOwnerKey) mapProgressWarning = error.Message;
            }
        }
    }

    void RecordMapLevelEntry(uint levelCrc)
    {
        if (levelCrc == 0) return;
        EnsureMapProgressStore();
        if (mapProgressStore is null) return;
        try
        {
            if (mapProgressStore.MarkEntered(levelCrc))
            {
                LogPitfallEvent($"Map progress · first entry for {PcLevelNames.Resolve(levelCrc)} in the active profile/save.");
                if (route == "Map")
                {
                    refreshMapProgressDisplay?.Invoke();
                    displayMap?.Invoke();
                }
            }
            mapProgressWarning = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        { ScheduleMapProgressSaveRetry(error); }
    }

    void RecordMapIdolGain(uint levelCrc, long quantity, Vector3 playerPosition, long observedTick)
    {
        if (levelCrc == 0 || quantity <= 0) return;
        EnsureMapProgressStore();
        if (mapProgressStore is null) return;
        try
        {
            uint? pickup = FindObservedIdolPickup(levelCrc, quantity, playerPosition, observedTick);
            mapProgressStore.RecordIdolGain(levelCrc, quantity, pickup);
            if (pickup is uint id)
                LogPitfallEvent($"Map idol pickup inferred · {levelCrc:X8}/{id:X8} · matching balance gain and nearby placement.");
            else if (quantity is 1 or 5)
                LogPitfallEvent($"Map idol pin unchanged · {levelCrc:X8} · +{quantity} without a unique nearby uncollected placement.");
            mapProgressWarning = "";
            if (route == "Map") refreshMapProgressDisplay?.Invoke();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        { ScheduleMapProgressSaveRetry(error); }
    }

    uint? FindObservedIdolPickup(uint levelCrc, long quantity, Vector3 playerPosition, long observedTick)
    {
        if (install is not { IsPlausible: true } location ||
            !float.IsFinite(playerPosition.X) || !float.IsFinite(playerPosition.Y) ||
            !float.IsFinite(playerPosition.Z)) return null;
        PcPlacementKind? kind = quantity switch
        {
            1 => PcPlacementKind.Idol,
            5 => PcPlacementKind.GoldIdol,
            _ => null
        };
        if (kind is null) return null;
        try
        {
            var levels = PickupLevels.Value.Where(node => node.IsLevel && node.Crc == levelCrc).ToArray();
            if (levels.Length != 1) return null;
            var placements = ReadLevelPlacements(Path.Combine(location.GameDirectory, "data"),
                levels[0].Id, CancellationToken.None);
            // Idol balance and player position are sampled on separate reads. When
            // Harry crosses a pickup between samples, checking only the later
            // position can miss the placed idol entirely. Match the sampled path
            // segment, but require exactly one nearby placement before marking it.
            var path = new List<Vector3> { playerPosition };
            if (lastMapPickupLevelCrc == levelCrc)
            {
                for (int index = recentMapPickupSamples.Count - 1; index >= 0; --index)
                {
                    var sample = recentMapPickupSamples[index];
                    if (sample.Tick > observedTick ||
                        Stopwatch.GetElapsedTime(sample.Tick, observedTick) > TimeSpan.FromMilliseconds(850) ||
                        Vector3.DistanceSquared(path[^1], sample.Position) > 225f) break;
                    path.Add(sample.Position);
                }
            }
            const float PickupRadius = 2f;
            var nearest = placements.Where(placement => placement.Kind == kind && placement.Id != 0 &&
                mapProgressStore?.IsIdolCollected(levelCrc, placement.Id) != true)
                .Select(placement => (placement.Id, Distance: DistanceToPathSquared(placement.Position, path)))
                .OrderBy(candidate => candidate.Distance)
                .Take(2).ToArray();
            float radiusSquared = PickupRadius * PickupRadius;
            if (nearest.Length > 0 && nearest[0].Distance <= radiusSquared &&
                (nearest.Length < 2 || nearest[1].Distance > radiusSquared) &&
                placements.Count(p => p.Id == nearest[0].Id) == 1)
                return nearest[0].Id;

            string distances = string.Join(", ", nearest.Select(candidate =>
                $"{candidate.Id:X8} at {MathF.Sqrt(candidate.Distance):F2} units"));
            LogPitfallEvent($"Map idol match · level={levelCrc:X8} · nearby trail samples={path.Count} · nearest: {distances}");
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
            ArcFormatException or ArgumentException or OverflowException or JsonException)
        {
            return null;
        }
    }

    void RememberMapPickupPosition(uint levelCrc, Vector3 position, long observedTick)
    {
        if (levelCrc == 0 || !float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
        {
            ResetMapPickupPosition();
            return;
        }
        if (lastMapPickupLevelCrc != levelCrc) recentMapPickupSamples.Clear();
        lastMapPickupLevelCrc = levelCrc;
        if (recentMapPickupSamples.Count >= 16) recentMapPickupSamples.RemoveAt(0);
        recentMapPickupSamples.Add((position, observedTick));
    }

    void ResetMapPickupPosition()
    {
        lastMapPickupLevelCrc = 0;
        recentMapPickupSamples.Clear();
    }

    static float DistanceToPathSquared(Vector3 point, List<Vector3> path)
    {
        float best = Vector3.DistanceSquared(point, path[0]);
        for (int i = 1; i < path.Count; ++i)
            best = Math.Min(best, DistanceSquaredToSegment(point, path[i - 1], path[i]));
        return best;
    }

    static float DistanceSquaredToSegment(Vector3 point, Vector3 start, Vector3 end)
    {
        Vector3 delta = end - start;
        float lengthSquared = delta.LengthSquared();
        if (lengthSquared <= 1e-6f) return Vector3.DistanceSquared(point, start);
        float amount = Math.Clamp(Vector3.Dot(point - start, delta) / lengthSquared, 0f, 1f);
        return Vector3.DistanceSquared(point, start + delta * amount);
    }

    bool SetMapLevelComplete(uint levelCrc, bool complete)
    {
        if (levelCrc == 0) return false;
        EnsureMapProgressStore();
        if (mapProgressStore is null) return false;
        try
        {
            mapProgressStore.SetCompleted(levelCrc, complete);
            mapProgressWarning = "";
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            ScheduleMapProgressSaveRetry(error);
            return false;
        }
    }

    MapProgressSnapshot ReadMapProgress()
    {
        EnsureMapProgressStore();
        MapProgressSnapshot snapshot = mapProgressStore?.Snapshot() ??
            new([], [], new Dictionary<uint, long>(), mapProgressWarning);
        return snapshot with { Warning = mapProgressWarning };
    }
}

sealed class MapProgressStore
{
    const int CurrentSchema = 1;
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    readonly string path;
    readonly MapProgressState state;
    bool dirty;

    public bool HasPendingSave => dirty;
    public bool HasSavedFile => File.Exists(path);

    public MapProgressStore(string root, string profileId, string saveId)
    {
        string safeProfile = SafeKey(profileId);
        string safeSave = SafeKey(saveId);
        string directory = Path.Combine(root, safeProfile, "map-progress");
        Directory.CreateDirectory(directory);
        path = Path.Combine(directory, safeSave + ".json");
        if (File.Exists(path))
        {
            state = JsonSerializer.Deserialize<MapProgressState>(File.ReadAllText(path))
                ?? throw new InvalidDataException("The profile map progress file is empty.");
            if (state.SchemaVersion != CurrentSchema || state.ProfileId != profileId || state.SaveId != saveId)
                throw new InvalidDataException("The profile map progress file has an unsupported version or owner.");
            state.VisitedLevelCrcs ??= [];
            state.CompletedLevelCrcs ??= [];
            state.ObservedIdolValueByLevel ??= new(StringComparer.OrdinalIgnoreCase);
            state.CollectedIdolsByLevel ??= [];
        }
        else
        {
            state = new MapProgressState(CurrentSchema, profileId, saveId, [], new(StringComparer.OrdinalIgnoreCase));
        }
    }

    public bool MarkEntered(uint crc)
    {
        if (crc == 0 || !state.VisitedLevelCrcs.Add(crc)) return false;
        Save();
        return true;
    }

    public void RecordIdolGain(uint crc, long quantity, uint? pickup)
    {
        if (crc == 0 || quantity <= 0) return;
        string key = crc.ToString("X8");
        state.ObservedIdolValueByLevel[key] = checked(state.ObservedIdolValueByLevel.GetValueOrDefault(key) + quantity);
        if (pickup is uint id)
        {
            if (!state.CollectedIdolsByLevel.TryGetValue(crc, out HashSet<uint>? ids))
                state.CollectedIdolsByLevel[crc] = ids = [];
            ids.Add(id);
        }
        Save();
    }

    public bool IsIdolCollected(uint crc, uint id) =>
        state.CollectedIdolsByLevel.TryGetValue(crc, out HashSet<uint>? ids) && ids.Contains(id);

    /// <summary>
    /// Carries observed map progress onto a newly captured revision of the same
    /// profile save. Any progress already associated with the destination is
    /// merged, and the source file is retained unchanged.
    /// </summary>
    public void CarryForwardTo(string root, string profileId, string sourceSaveId, string saveId)
    {
        if (state.ProfileId != profileId || state.SaveId != sourceSaveId)
            throw new InvalidDataException("The source map-progress file belongs to a different profile or save.");
        string safeProfile = SafeKey(profileId);
        _ = SafeKey(sourceSaveId);
        string safeSave = SafeKey(saveId);
        string directory = Path.Combine(root, safeProfile, "map-progress");
        Directory.CreateDirectory(directory);
        string destinationPath = Path.Combine(directory, safeSave + ".json");
        MapProgressState destination;
        if (File.Exists(destinationPath))
        {
            destination = JsonSerializer.Deserialize<MapProgressState>(File.ReadAllText(destinationPath))
                ?? throw new InvalidDataException("The destination map-progress file is empty.");
            if (destination.SchemaVersion != CurrentSchema || destination.ProfileId != profileId || destination.SaveId != saveId)
                throw new InvalidDataException("The destination map-progress file has an unsupported version or owner.");
            destination.VisitedLevelCrcs ??= [];
            destination.CompletedLevelCrcs ??= [];
            destination.ObservedIdolValueByLevel ??= new(StringComparer.OrdinalIgnoreCase);
            destination.CollectedIdolsByLevel ??= [];
        }
        else
        {
            destination = new MapProgressState(CurrentSchema, profileId, saveId, [], new(StringComparer.OrdinalIgnoreCase));
        }

        destination.VisitedLevelCrcs.UnionWith(state.VisitedLevelCrcs);
        destination.CompletedLevelCrcs.UnionWith(state.CompletedLevelCrcs);
        foreach ((string key, long value) in state.ObservedIdolValueByLevel)
            destination.ObservedIdolValueByLevel[key] = Math.Max(destination.ObservedIdolValueByLevel.GetValueOrDefault(key), value);
        foreach ((uint level, HashSet<uint> sourceIds) in state.CollectedIdolsByLevel)
        {
            if (!destination.CollectedIdolsByLevel.TryGetValue(level, out HashSet<uint>? destinationIds))
                destination.CollectedIdolsByLevel[level] = destinationIds = [];
            destinationIds.UnionWith(sourceIds);
        }
        destination.UpdatedUtc = DateTimeOffset.UtcNow;

        string temporary = destinationPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(destination, Options));
            File.Move(temporary, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public void SetCompleted(uint crc, bool complete)
    {
        if (crc == 0) return;
        bool changed = complete
            ? state.CompletedLevelCrcs.Add(crc)
            : state.CompletedLevelCrcs.Remove(crc);
        if (complete) changed |= state.VisitedLevelCrcs.Add(crc);
        if (changed) Save();
    }

    public void RetryPendingSave()
    {
        if (dirty) Save();
    }

    public MapProgressSnapshot Snapshot()
    {
        var values = new Dictionary<uint, long>();
        foreach ((string key, long value) in state.ObservedIdolValueByLevel)
            if (uint.TryParse(key, System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out uint crc) && crc != 0)
                values[crc] = value;
        return new(state.VisitedLevelCrcs.ToArray(), state.CompletedLevelCrcs.ToArray(), values, "",
            state.CollectedIdolsByLevel.ToDictionary(pair => pair.Key,
                pair => (IReadOnlyCollection<uint>)pair.Value.ToArray()));
    }

    void Save()
    {
        state.UpdatedUtc = DateTimeOffset.UtcNow;
        dirty = true;
        string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(state, Options));
            File.Move(temporary, path, overwrite: true);
            dirty = false;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    static string SafeKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_'))
            throw new InvalidDataException("Profile and save identifiers must be simple local IDs.");
        return value;
    }
}

sealed class MapProgressState(int schemaVersion, string profileId, string saveId,
    HashSet<uint> visitedLevelCrcs, Dictionary<string, long> observedIdolValueByLevel)
{
    public int SchemaVersion { get; set; } = schemaVersion;
    public string ProfileId { get; set; } = profileId;
    public string SaveId { get; set; } = saveId;
    public HashSet<uint> VisitedLevelCrcs { get; set; } = visitedLevelCrcs;
    public HashSet<uint> CompletedLevelCrcs { get; set; } = [];
    public Dictionary<string, long> ObservedIdolValueByLevel { get; set; } = observedIdolValueByLevel;
    public Dictionary<uint, HashSet<uint>> CollectedIdolsByLevel { get; set; } = [];
    public DateTimeOffset UpdatedUtc { get; set; }
}

sealed record MapProgressSnapshot(IReadOnlyCollection<uint> VisitedLevelCrcs,
    IReadOnlyCollection<uint> CompletedLevelCrcs,
    IReadOnlyDictionary<uint, long> ObservedIdolValueByLevel, string Warning,
    IReadOnlyDictionary<uint, IReadOnlyCollection<uint>>? CollectedIdolsByLevel = null)
{
    public bool HasVisited(uint crc) => VisitedLevelCrcs.Contains(crc);
    public bool IsComplete(uint crc) => CompletedLevelCrcs.Contains(crc);
    public long ObservedIdolValue(uint crc) => ObservedIdolValueByLevel.GetValueOrDefault(crc);
    public IReadOnlyCollection<uint> CollectedIdols(uint crc) => CollectedIdolsByLevel?.GetValueOrDefault(crc) ?? [];
}
