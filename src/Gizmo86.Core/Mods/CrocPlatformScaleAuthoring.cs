using System.IO.Compression;
using System.Text.Json;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Mods;

public sealed record PlatformScale(int GroupOffset, int RowIndex, uint ModelCrc, LevelObjectScale Scale)
{
    internal static void ValidateMany(IReadOnlyList<PlatformScale>? scales)
    {
        var addresses = new HashSet<(int, int)>();
        if (scales is null || scales.Count is < 1 or > 64 || scales.Any(s => s is null ||
            s.GroupOffset < 0 || s.RowIndex < 0 || !addresses.Add((s.GroupOffset, s.RowIndex)) ||
            s.Scale is null || !PcLevelPlacementEditor.IsValidScale(s.Scale.ToVector())))
            throw new InvalidDataException("Expected 1–64 unique platform rows with valid scales.");
    }

    internal static byte[] Apply(byte[] original, IReadOnlyList<PlatformScale> scales)
    {
        ValidateMany(scales);
        return PcCollisionMeshPlacementEditor.Scale(original, scales.Select(s =>
            new PcCollisionMeshPlacementEditor.ScaleEdit(s.GroupOffset, s.RowIndex, s.ModelCrc, s.Scale.ToVector())).ToArray());
    }
}

public sealed partial class CrocProject
{
    public PlatformScale[] ReadPlatformScales(string id)
    {
        var part = Manifest?.Contributions.SingleOrDefault(c => c.Id == id && c.Type == "platform-scale")
            ?? throw new InvalidDataException("Platform scale contribution not found.");
        return CrocBundle.ParsePlatformScales(ReadContribution(part.Id));
    }

    public void SetPlatformScales(string entry, string originalSha256, IReadOnlyList<PlatformScale> scales)
    {
        if (string.IsNullOrWhiteSpace(entry) || entry is "." or ".." ||
            entry.Any(c => !char.IsLetterOrDigit(c) && c is not ('_' or '-')) ||
            originalSha256 is not { Length: 64 } || !originalSha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Expected a level name and original SHA-256.");
        PlatformScale.ValidateMany(scales);
        string target = "levels.arc/" + entry;
        var previous = Manifest?.Contributions.SingleOrDefault(c => c.Type == "platform-scale" && c.Target == target);
        if (previous != null && !string.Equals(previous.OriginalSha256, originalSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Original level hash does not match this contribution.");
        string id = previous?.Id ?? "platform-" + Guid.NewGuid().ToString("N");
        PutLevelPart(new("platform-scale", id, target, $"levels/{entry}/platform-scale-{id}.json", null, originalSha256),
            JsonSerializer.SerializeToUtf8Bytes(scales, LevelJson));
    }
}
