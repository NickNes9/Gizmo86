using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Scripts;

namespace Gizmo86.Core.Mods;

public sealed partial class CrocProject
{
    public void SetNativeScriptEdits(string entry, byte[] original, IReadOnlyList<NativeScriptEdit> edits)
    {
        if (string.IsNullOrWhiteSpace(entry) || entry.Contains('/') || entry.Contains('\\') ||
            entry is "." or ".." || entry.Contains(':') || entry.Any(char.IsControl))
            throw new InvalidDataException("Unsupported script entry name.");
        _ = GameScriptDisassembler.ApplyEdits(original, edits);
        string target = "scripts.arc/" + entry;
        var previous = Manifest?.Contributions.SingleOrDefault(c => c.Type == "native-script" && c.Target == target);
        string hash = Convert.ToHexString(SHA256.HashData(original));
        if (previous != null && !string.Equals(previous.OriginalSha256, hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Original script must match the checkout used for this contribution.");
        string id = previous?.Id ?? "script-" + Guid.NewGuid().ToString("N");
        PutLevelPart(new("native-script", id, target, $"scripts/{id}.json", null, hash),
            JsonSerializer.SerializeToUtf8Bytes(edits, LevelJson));
    }

    public IReadOnlyList<NativeScriptEdit> ReadNativeScriptEdits(string id)
    {
        if (Manifest?.Contributions.Any(c => c.Id == id && c.Type == "native-script") != true)
            throw new InvalidDataException("Native script contribution not found.");
        return CrocNativeScript.Read(ReadContribution(id));
    }
}

internal static class CrocNativeScript
{
    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 16
    };

    internal static NativeScriptEdit[] Read(byte[] bytes)
    {
        try
        {
            var edits = JsonSerializer.Deserialize<NativeScriptEdit[]>(bytes, Options)
                ?? throw new InvalidDataException("Missing native script edits.");
            GameScriptDisassembler.ValidateEditList(edits);
            return edits;
        }
        catch (JsonException ex) { throw new InvalidDataException("Invalid native script JSON.", ex); }
    }

    internal static NativeScriptEdit[] Read(System.IO.Compression.ZipArchiveEntry entry)
    {
        if (entry.Length is <= 0 or > 65536) throw new InvalidDataException("Invalid script edit size.");
        using var input = entry.Open();
        byte[] bytes = new byte[(int)entry.Length];
        input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new InvalidDataException("Native script edit size mismatch.");
        return Read(bytes);
    }
}
