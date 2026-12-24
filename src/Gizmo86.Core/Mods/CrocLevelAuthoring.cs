using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Mods;

public sealed record LevelObjectRotation(float X, float Y, float Z, float W)
{
    public Quaternion ToQuaternion() => new(X, Y, Z, W);
}

public sealed record LevelObjectScale(float X, float Y, float Z)
{
    public Vector3 ToVector() => new(X, Y, Z);
}

public sealed record LevelObjectMove(string Id, float X, float Y, float Z)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LevelObjectRotation? Rotation { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LevelObjectScale? Scale { get; init; }

    internal static void ValidateMany(IReadOnlyList<LevelObjectMove>? moves)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (moves is null || moves.Count is < 1 or > 64 || moves.Any(m =>
                m?.Id is not { Length: 8 } || !m.Id.All(Uri.IsHexDigit) || !ids.Add(m.Id) ||
                !float.IsFinite(m.X) || !float.IsFinite(m.Y) || !float.IsFinite(m.Z) ||
                Math.Abs(m.X) > 100000 || Math.Abs(m.Y) > 100000 || Math.Abs(m.Z) > 100000 ||
                m.Rotation is not null && !PcLevelPlacementEditor.IsValidRotation(m.Rotation.ToQuaternion()) ||
                m.Scale is not null && !PcLevelPlacementEditor.IsValidScale(m.Scale.ToVector())))
            throw new InvalidDataException("Expected 1–64 unique object IDs, valid positions and supported finite rotation/scale values.");
    }
}

public sealed partial class CrocProject
{
    static readonly JsonSerializerOptions LevelJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false, MaxDepth = 16
    };

    public byte[] ReadContribution(string id, int limit = 65536)
    {
        var part = Manifest?.Contributions.SingleOrDefault(c => c.Id == id)
            ?? throw new InvalidDataException("Contribution not found.");
        string path = Path.Combine(workspace, part.File!);
        using var input = File.OpenRead(path);
        if (input.Length <= 0 || input.Length > limit) throw new InvalidDataException("File exceeds preview budget.");
        byte[] bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        return bytes;
    }

    public void SetLevelMoves(string entry, IReadOnlyList<LevelObjectMove> moves)
    {
        if (string.IsNullOrWhiteSpace(entry) || entry.Contains('/') || entry.Contains((char)92) ||
            entry is "." or ".." || entry.Any(c => !char.IsLetterOrDigit(c) && c is not ('_' or '-')))
            throw new InvalidDataException("Unsupported level entry name.");
        LevelObjectMove.ValidateMany(moves);
        string target = "levels.arc/" + entry;
        var previous = Manifest?.Contributions.SingleOrDefault(c => c.Type == "placements" && c.Target == target);
        string id = previous?.Id ?? "moves-" + Guid.NewGuid().ToString("N");
        PutLevelPart(new("placements", id, target, $"levels/{entry}/placements-{id}.json", null),
            JsonSerializer.SerializeToUtf8Bytes(moves, LevelJson));
    }

    public string SetTriggerGraph(LevelTriggerGraph graph, string? existingId = null)
    {
        var portal = graph.Compile() with { Graph = graph };
        _ = portal.MakeTrigger();
        string id = existingId ?? "portal-" + Guid.NewGuid().ToString("N");
        if (existingId != null && Manifest?.Contributions.Any(c => c.Id == id && c.Type == "level-portal") != true)
            throw new InvalidDataException("Portal contribution not found.");
        PutLevelPart(new("level-portal", id, $"levels/{graph.SourceLevel:X8}", $"levels/portals/{id}.json", null),
            JsonSerializer.SerializeToUtf8Bytes(portal, LevelJson));
        return id;
    }

    void PutLevelPart(CrocModContribution part, byte[] bytes)
    {
        var manifest = Manifest ?? new CrocModManifest(CrocModPackage.FormatId, 2,
            "mod-" + Guid.NewGuid().ToString("N"), "Level edits", "1.0", "Local", "Level edits", "pitfall-pc", 0, null, []);
        var parts = manifest.Contributions.Where(c => c.Id != part.Id).Append(part).ToArray();
        var updated = manifest with { Contributions = parts };
        CrocModPackage.Validate(updated);
        string path = Path.Combine(workspace, part.File!);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
            WriteManifest(updated);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        projectId = updated.Id;
        rows.RemoveAll(r => r.ContributionId == part.Id);
        rows.Add(new(part.File!, part.Target!, part.Type == "treasure-scale"
            ? "Native scale - playtest required" : "Ready", part.Id, null));
    }

    // Text editing is limited to the supported structured formats. Recompile
    // graph-backed portals before accepting an edit.
    public void UpdateStructured(string id, string json)
    {
        var part = Manifest?.Contributions.SingleOrDefault(c => c.Id == id)
            ?? throw new InvalidDataException("Contribution not found.");
        if (json.Length > 65536) throw new InvalidDataException("JSON exceeds edit budget.");
        if (part.Type == "level-portal")
        {
            var portal = JsonSerializer.Deserialize<LevelPortalDefinition>(json, LevelJson)
                ?? throw new InvalidDataException("Missing portal.");
            _ = portal.MakeTrigger();
            if (part.Target != $"levels/{portal.SourceLevel:X8}")
                throw new InvalidDataException("The source level cannot change here.");
        }
        else if (part.Type == "placements")
        {
            var moves = JsonSerializer.Deserialize<LevelObjectMove[]>(json, LevelJson);
            LevelObjectMove.ValidateMany(moves);
        }
        else if (part.Type == "treasure-scale")
        {
            _ = CrocBundle.ParseTreasureScales(System.Text.Encoding.UTF8.GetBytes(json));
        }
        else if (part.Type == "platform-scale")
        {
            _ = CrocBundle.ParsePlatformScales(System.Text.Encoding.UTF8.GetBytes(json));
        }
        else throw new InvalidDataException("This contribution cannot be edited as JSON.");
        PutLevelPart(part, System.Text.Encoding.UTF8.GetBytes(json));
    }

    public void SaveLevelProject(string output, string dataDirectory, string name, string author,
        string description, bool replaceExisting)
        => Save(output, dataDirectory, name, author, description, "1.0", replaceExisting);
}
