using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gizmo86.Core.Mods;

public sealed record LevelPortalDefinition(uint SourceLevel, uint DestinationLevel, uint EntranceSelector,
    float X, float Y, float Z, float Radius, LevelTriggerGraph? Graph = null)
{
    public PositionPortalTrigger MakeTrigger()
    {
        if (Graph is not null && Graph.Compile() != (this with { Graph = null }))
            throw new InvalidDataException("Trigger graph does not match its compiled portal.");
        if (EntranceSelector == 0 || Radius > 100 || !float.IsFinite(X) || Math.Abs(X) > 100000 ||
            !float.IsFinite(Y) || Math.Abs(Y) > 100000 || !float.IsFinite(Z) || Math.Abs(Z) > 100000)
            throw new InvalidDataException("Invalid portal position, radius or entrance selector.");
        return new(new(SourceLevel, SourceLevel, DestinationLevel, X, Y, Z, Radius));
    }
}

public static class PortalModPackage
{
    const string Payload = "portal.json";
    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        MaxDepth = 8
    };

    public static bool IsPortal(CrocModManifest? manifest) =>
        manifest?.SchemaVersion == 2 ? manifest.Contributions.Any(c => c.Type == "level-portal") :
        manifest?.Contributions is [{ Type: "level-portal", File: Payload }];

    public static LevelPortalDefinition Read(string path) =>
        ReadAll(path) is [var one] ? one : throw new InvalidDataException("Expected exactly one portal.");

    public static LevelPortalDefinition[] ReadAll(string path)
    {
        var manifest = CrocModPackage.ReadManifest(path);
        if (!IsPortal(manifest)) throw new InvalidDataException("Expected one portal contribution.");
        using var zip = ZipFile.OpenRead(path);
        return manifest.Contributions.Where(c => c.Type == "level-portal").Select(c =>
            ReadOne(zip, c, manifest.SchemaVersion)).ToArray();
    }

    static LevelPortalDefinition ReadOne(ZipArchive zip, CrocModContribution part, int version)
    {
        var entry = zip.GetEntry(part.File!) ?? throw new InvalidDataException("Missing portal definition.");
        if (entry.Length is <= 0 or > 16384) throw new InvalidDataException("Portal definition exceeds budget.");
        using var input = entry.Open();
        byte[] bytes = new byte[(int)entry.Length];
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Portal definition size mismatch.");
        var portal = JsonSerializer.Deserialize<LevelPortalDefinition>(bytes, Options)
            ?? throw new InvalidDataException("Missing portal definition.");
        _ = portal.MakeTrigger();
        if (part.Target != (version == 1 ? Target(portal) : $"levels/{portal.SourceLevel:X8}"))
            throw new InvalidDataException("Portal target does not match manifest.");
        return portal;
    }

    static string Target(LevelPortalDefinition portal) =>
        FormattableString.Invariant($"levels/{portal.SourceLevel:X8}/portal/{portal.X:R},{portal.Y:R},{portal.Z:R}");

    public static void Create(string path, LevelPortalDefinition portal)
    {
        _ = portal.MakeTrigger();
        if (!path.EndsWith(".croc", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Use .croc.");
        string id = Path.GetFileNameWithoutExtension(path);
        var manifest = new CrocModManifest(CrocModPackage.FormatId, 1, id, id, "1.0", "Local",
            "Position-triggered level transition", "pitfall-pc", 0, null,
            [new("level-portal", "portal", Target(portal), Payload, null)]);
        CrocModPackage.Validate(manifest);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                using (var json = zip.CreateEntry("manifest.json").Open())
                    JsonSerializer.Serialize(json, manifest, Options);
                using var data = zip.CreateEntry(Payload).Open();
                JsonSerializer.Serialize(data, portal, Options);
            }
            File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
