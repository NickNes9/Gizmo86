using System.Text.Json;
using System.Numerics;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    Action? refreshMapProgressDisplay;
    MapProgressStore? mapProgressStore;
    string? mapProgressOwnerKey;
    string mapProgressWarning = "";
    static readonly Lazy<LevelMapNode[]> PickupLevels = new(() => MapData.Read().Nodes);

    void EnsureMapProgressStore()
    {
        string profileId = activeProfile?.Id ?? "default-profile";
        string saveId = activeProfile?.SelectedSaveId ?? "profile-level";
        string ownerKey = $"{profileId}|{saveId}";
        if (string.Equals(ownerKey, mapProgressOwnerKey, StringComparison.Ordinal)) return;
        mapProgressOwnerKey = ownerKey;
        mapProgressWarning = "";
        try
        {
            mapProgressStore = new MapProgressStore(ProfileDataRoot, profileId, saveId);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            mapProgressStore = null;
            mapProgressWarning = error.Message;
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
        { mapProgressWarning = error.Message; }
    }

    void RecordMapIdolGain(uint levelCrc, long quantity, Vector3 playerPosition)
    {
        if (levelCrc == 0 || quantity <= 0) return;
        EnsureMapProgressStore();
        if (mapProgressStore is null) return;
        try
        {
            uint? pickup = FindObservedIdolPickup(levelCrc, quantity, playerPosition);
            mapProgressStore.RecordIdolGain(levelCrc, quantity, pickup);
            if (pickup is uint id)
                LogPitfallEvent($"Map idol pickup inferred · {levelCrc:X8}/{id:X8} · matching balance gain and nearby placement.");
            mapProgressWarning = "";
            if (route == "Map") refreshMapProgressDisplay?.Invoke();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        { mapProgressWarning = error.Message; }
    }

    uint? FindObservedIdolPickup(uint levelCrc, long quantity, Vector3 playerPosition)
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
            const float PickupRadius = 2f;
            var matches = placements.Where(placement => placement.Kind == kind && placement.Id != 0 &&
                Vector3.DistanceSquared(placement.Position, playerPosition) <= PickupRadius * PickupRadius)
                .Take(2).ToArray();
            return matches.Length == 1 && placements.Count(p => p.Id == matches[0].Id) == 1
                ? matches[0].Id : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
            ArcFormatException or ArgumentException or OverflowException or JsonException)
        {
            return null;
        }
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
            mapProgressWarning = error.Message;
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

    public void SetCompleted(uint crc, bool complete)
    {
        if (crc == 0) return;
        bool changed = complete
            ? state.CompletedLevelCrcs.Add(crc)
            : state.CompletedLevelCrcs.Remove(crc);
        if (complete) changed |= state.VisitedLevelCrcs.Add(crc);
        if (changed) Save();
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
        string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(state, Options));
            File.Move(temporary, path, overwrite: true);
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
