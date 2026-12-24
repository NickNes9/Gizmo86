using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Mods;

public static class CrocBundle
{
    internal static void Validate(CrocModManifest manifest)
    {
        if (manifest.Contributions.Count > 64 || (manifest.Contributions.Count == 0 && (manifest.ProjectFiles?.Count ?? 0) == 0))
            throw new CrocModPackageException("Expected contributions or project files.");
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in manifest.Contributions)
        {
            if (c?.Target is not string target || c.File is not string file || c.RuntimeProfile != null ||
                !files.Add(file) || target.Split('/') is not [string root, string key] ||
                string.IsNullOrWhiteSpace(key) || key is "." or ".." || key.Contains((char)92))
                throw new CrocModPackageException("Expected unique files and explicit targets without runtime profiles.");
            bool direct = c.Type is "model-obj" or "texture-png" or "native-script";
            bool pinned = direct || c.Type is "treasure-scale" or "platform-scale";
            if (pinned && (c.OriginalSha256 is not { Length: 64 } || !c.OriginalSha256.All(Uri.IsHexDigit)))
                throw new CrocModPackageException($"Contribution {c.Id} requires the original entry SHA-256 from checkout.");
            if (!pinned && c.OriginalSha256 != null)
                throw new CrocModPackageException($"Unexpected originalSha256 for {c.Id}.");
            bool valid = c.Type switch
            {
                "arc-delta" => root is "models.arc" or "textures.arc" or "levels.arc" &&
                    file.StartsWith(root[..^4] + "/", StringComparison.Ordinal) && file.EndsWith(".bin", StringComparison.Ordinal),
                "model-obj" => root == "models.arc" && file.StartsWith("models/", StringComparison.Ordinal) &&
                    file.EndsWith(".obj", StringComparison.OrdinalIgnoreCase),
                "texture-png" => root == "textures.arc" && file.StartsWith("textures/", StringComparison.Ordinal) &&
                    file.EndsWith(".png", StringComparison.OrdinalIgnoreCase),
                "placements" => root == "levels.arc" && file.StartsWith($"levels/{key}/", StringComparison.Ordinal) &&
                    file.EndsWith(".json", StringComparison.Ordinal),
                "treasure-scale" => root == "levels.arc" && file.StartsWith($"levels/{key}/treasure-scale-", StringComparison.Ordinal) &&
                    file.EndsWith(".json", StringComparison.Ordinal),
                "platform-scale" => root == "levels.arc" && file.StartsWith($"levels/{key}/platform-scale-", StringComparison.Ordinal) &&
                    file.EndsWith(".json", StringComparison.Ordinal),
                "level-portal" => root == "levels" && key.Length == 8 && key.All(Uri.IsHexDigit) &&
                    file.StartsWith("levels/", StringComparison.Ordinal) && file.EndsWith(".json", StringComparison.Ordinal),
                "native-script" => root == "scripts.arc" && file.StartsWith("scripts/", StringComparison.Ordinal) &&
                    file.EndsWith(".json", StringComparison.Ordinal),
                _ => false
            };
            if (!valid) throw new CrocModPackageException($"Unsupported type, target or file for {c.Id}.");
        }
    }

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false
    };

    static LevelObjectMove[] ReadMoves(ZipArchiveEntry entry)
    {
        if (entry.Length is <= 0 or > 65536) throw new InvalidDataException("Invalid placements size.");
        using var input = entry.Open();
        byte[] bytes = new byte[(int)entry.Length];
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Placements size mismatch.");
        try
        {
            var moves = JsonSerializer.Deserialize<LevelObjectMove[]>(bytes, Options);
            LevelObjectMove.ValidateMany(moves);
            return moves!;
        }
        catch (JsonException e) { throw new InvalidDataException($"Invalid {entry.FullName}: {e.Message}", e); }
    }

    internal static TreasureScale[] ReadTreasureScales(ZipArchiveEntry entry)
    {
        if (entry.Length is <= 0 or > 65536) throw new InvalidDataException("Invalid treasure-scale size.");
        using var input = entry.Open();
        byte[] bytes = new byte[(int)entry.Length];
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Treasure-scale size mismatch.");
        return ParseTreasureScales(bytes);
    }

    internal static TreasureScale[] ParseTreasureScales(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var scales = JsonSerializer.Deserialize<TreasureScale[]>(bytes, Options);
            TreasureScale.ValidateMany(scales);
            return scales!;
        }
        catch (JsonException e) { throw new InvalidDataException("Invalid treasure-scale JSON: " + e.Message, e); }
    }

    internal static byte[] Move(ZipArchiveEntry entry, byte[] original)
    {
        var data = original;
        foreach (var m in ReadMoves(entry))
            data = PcLevelPlacementEditor.Transform(data, Convert.ToUInt32(m.Id, 16), new(m.X, m.Y, m.Z),
                m.Rotation?.ToQuaternion(), m.Scale?.ToVector());
        return data;
    }

    internal static PlatformScale[] ParsePlatformScales(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is <= 0 or > 65536) throw new InvalidDataException("Invalid platform scale size.");
        try
        {
            var scales = JsonSerializer.Deserialize<PlatformScale[]>(bytes, Options);
            PlatformScale.ValidateMany(scales);
            return scales!;
        }
        catch (JsonException e) { throw new InvalidDataException("Invalid platform-scale JSON: " + e.Message, e); }
    }

    internal static PlatformScale[] ReadPlatformScales(ZipArchiveEntry entry)
    {
        if (entry.Length is <= 0 or > 65536) throw new InvalidDataException("Invalid platform scale size.");
        using var input = entry.Open();
        byte[] bytes = new byte[(int)entry.Length];
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Platform scale size mismatch.");
        return ParsePlatformScales(bytes);
    }

    internal static byte[] ScalePlatforms(ZipArchiveEntry entry, byte[] original) =>
        PlatformScale.Apply(original, ReadPlatformScales(entry));

    public static void Pack(string folder, string output)
    {
        if (!Directory.Exists(folder) || !output.EndsWith(".croc", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected a mod folder and a new .croc path.");
        var manifest = CrocModPackage.ReadManifest(folder);
        if (manifest.SchemaVersion != 2) throw new InvalidDataException("Pack expects a v2 manifest.");
        string temp = output + "." + Guid.NewGuid().ToString("N") + ".croc";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                long total = 0;
                foreach (var name in manifest.Contributions.Select(c => c.File!).Concat(manifest.ProjectFiles ?? []).Prepend("README.md").Prepend("manifest.json"))
                {
                    using var input = File.OpenRead(Path.Combine(folder, name));
                    if ((total += input.Length) > 256L * 1024 * 1024) throw new InvalidDataException("Package exceeds 256 MiB.");
                    using var dest = zip.CreateEntry(name).Open();
                    input.CopyTo(dest);
                }
            }
            var packed = CrocModPackage.ReadManifest(temp);
            if (PortalModPackage.IsPortal(packed)) _ = PortalModPackage.ReadAll(temp);
            using (var zip = ZipFile.OpenRead(temp))
                foreach (var c in packed.Contributions)
                {
                    if (c.Type == "placements") ReadMoves(zip.GetEntry(c.File!)!);
                    else if (c.Type == "treasure-scale") ReadTreasureScales(zip.GetEntry(c.File!)!);
                    else if (c.Type == "platform-scale") ReadPlatformScales(zip.GetEntry(c.File!)!);
                    else if (c.Type == "native-script") CrocNativeScript.Read(zip.GetEntry(c.File!)!);
                }
            File.Move(temp, output);
        }
        catch (JsonException e) { throw new InvalidDataException(e.Message, e); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

