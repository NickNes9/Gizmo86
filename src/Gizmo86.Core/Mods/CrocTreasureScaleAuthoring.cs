using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Mods;

public sealed record TreasureScale(string Id, float Scale, string OriginalModelSha256)
{
    internal static void ValidateMany(IReadOnlyList<TreasureScale>? scales)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (scales is null || scales.Count is < 1 or > 64 || scales.Any(s =>
                s?.Id is not { Length: 8 } || !s.Id.All(Uri.IsHexDigit) || !ids.Add(s.Id) ||
                !PcLevelPlacementEditor.IsValidScale(new Vector3(s.Scale)) ||
                s.OriginalModelSha256 is not { Length: 64 } || !s.OriginalModelSha256.All(Uri.IsHexDigit)))
            throw new InvalidDataException("Expected 1–64 unique treasure IDs, supported scales and original model SHA-256 hashes.");
    }
}

public static partial class CrocAuthoring
{
    /// <summary>Returns only placements whose actual original model supports native scaling.</summary>
    public static IReadOnlyDictionary<uint, (string LevelSha256, string ModelSha256)> ReadTreasureScaleSources(
        string levelsArchive, string entry, string modelsArchive)
    {
        byte[] level = ReadOriginal(levelsArchive, entry);
        if (File.Exists(modelsArchive + ".gizmo-original") || File.Exists(modelsArchive + ".gizmo-pending"))
            throw new IOException("Exit Pitfall and restore the original model archive first.");
        string levelHash = Convert.ToHexString(SHA256.HashData(level));
        using var source = File.OpenRead(modelsArchive);
        var reader = new ArcArchiveReader(source, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
        var entries = reader.Read().Entries.ToLookup(e => e.StoredCrc);
        var hashes = new Dictionary<uint, string?>();
        var result = new Dictionary<uint, (string, string)>();
        var placements = PcLevelPlacementReader.Read(level).Where(p =>
            p.ModelOffset >= 0 && p.ModelCrc.HasValue &&
            p.Kind is PcPlacementKind.Idol or PcPlacementKind.GoldIdol or PcPlacementKind.Artifact);
        foreach (var placement in placements.GroupBy(p => p.Id).Where(g => g.Count() == 1).Select(g => g.Single()))
        {
            uint key = placement.ModelCrc!.Value;
            if (!hashes.TryGetValue(key, out string? hash))
            {
                hash = null;
                var matches = entries[key].ToArray();
                if (matches.Length == 1 && matches[0].Size is > 0 and <= ArcEntryEditor.MaxBytes)
                {
                    try
                    {
                        using var input = reader.OpenEntry(matches[0]);
                        byte[] model = new byte[(int)matches[0].Size];
                        input.ReadExactly(model);
                        PcTreasureModelClone.ValidateScaleSource(model, key, matches[0].Name);
                        hash = Convert.ToHexString(SHA256.HashData(model));
                    }
                    catch (Exception e) when (e is InvalidDataException or ArgumentException or ArcFormatException) { }
                }
                hashes[key] = hash;
            }
            if (hash != null) result.Add(placement.Id, (levelHash, hash));
        }
        return result;
    }

    /// <summary>Checks the actual pristine level and model bytes without writing either archive.</summary>
    public static bool CanScaleTreasure(string levelsArchive, string entry, string placementId,
        string modelsArchive, out string reason)
    {
        try
        {
            _ = ReadTreasureScaleSource(levelsArchive, entry, placementId, modelsArchive);
            reason = "Native uniform scale supported for this treasure.";
            return true;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or ArcFormatException)
        {
            reason = e.Message;
            return false;
        }
    }

    public static (string LevelSha256, string ModelSha256) ReadTreasureScaleSource(
        string levelsArchive, string entry, string placementId, string modelsArchive)
    {
        if (placementId is not { Length: 8 } || !placementId.All(Uri.IsHexDigit))
            throw new InvalidDataException("Expected an eight-digit treasure ID.");
        byte[] level = ReadOriginal(levelsArchive, entry);
        uint key = PcTreasureModelClone.TreasureModelKey(level, Convert.ToUInt32(placementId, 16));
        if (File.Exists(modelsArchive + ".gizmo-original") || File.Exists(modelsArchive + ".gizmo-pending"))
            throw new IOException("Exit Pitfall and restore the original model archive first.");
        using var source = File.OpenRead(modelsArchive);
        var reader = new ArcArchiveReader(source, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
        var matches = reader.Read().Entries.Where(e => e.StoredCrc == key).ToArray();
        if (matches.Length != 1 || matches[0].Size is <= 0 or > ArcEntryEditor.MaxBytes)
            throw new InvalidDataException("Expected one bounded original treasure model.");
        var entryModel = matches[0];
        using var input = reader.OpenEntry(entryModel);
        byte[] model = new byte[(int)entryModel.Size];
        input.ReadExactly(model);
        PcTreasureModelClone.ValidateScaleSource(model, key, entryModel.Name);
        return (Convert.ToHexString(SHA256.HashData(level)), Convert.ToHexString(SHA256.HashData(model)));
    }
}

public sealed partial class CrocProject
{
    public TreasureScale[] ReadTreasureScales(string id)
    {
        var part = Manifest?.Contributions.SingleOrDefault(c => c.Id == id && c.Type == "treasure-scale")
            ?? throw new InvalidDataException("Treasure-scale contribution not found.");
        return CrocBundle.ParseTreasureScales(ReadContribution(part.Id));
    }

    public void SetTreasureScales(string entry, string originalSha256, IReadOnlyList<TreasureScale> scales)
    {
        if (string.IsNullOrWhiteSpace(entry) || entry is "." or ".." ||
            entry.Any(c => !char.IsLetterOrDigit(c) && c is not ('_' or '-')))
            throw new InvalidDataException("Unsupported level entry name.");
        TreasureScale.ValidateMany(scales);
        if (originalSha256 is not { Length: 64 } || !originalSha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Expected the original level SHA-256.");
        string target = "levels.arc/" + entry;
        var previous = Manifest?.Contributions.SingleOrDefault(c => c.Type == "treasure-scale" && c.Target == target);
        if (previous != null && !string.Equals(previous.OriginalSha256, originalSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Original level hash does not match this contribution.");
        string id = previous?.Id ?? "scale-" + Guid.NewGuid().ToString("N");
        PutLevelPart(new("treasure-scale", id, target, $"levels/{entry}/treasure-scale-{id}.json", null, originalSha256),
            JsonSerializer.SerializeToUtf8Bytes(scales, LevelJson));
    }
}
