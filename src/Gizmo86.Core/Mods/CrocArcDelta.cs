using Gizmo86.Core.Models;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Mods;

/// <summary>Data-only, entry-relative byte edits. Every contributor targets the same pristine base.</summary>
public static class CrocArcDelta
{
    internal sealed record TreasureSelection(string Entry, uint PlacementId, float Scale, string LevelSha256, string ModelSha256);

    // The first package wins for a placement, consistent with launch layer priority.
    internal static IReadOnlyList<TreasureSelection> ReadTreasureSelections(IReadOnlyList<string> paths)
    {
        if (paths.Count is 0 or > 256) throw new InvalidDataException("Supply 1–256 .croc files.");
        var selected = new Dictionary<(string Entry, uint Id), TreasureSelection>();
        foreach (string path in paths)
        {
            var manifest = CrocModPackage.ReadManifest(path);
            if (manifest.SchemaVersion != 2) continue;
            using var zip = ZipFile.OpenRead(path);
            foreach (var part in manifest.Contributions.Where(c => c.Type == "treasure-scale"))
            {
                var payload = zip.GetEntry(part.File!) ?? throw new InvalidDataException("Missing treasure scale payload.");
                foreach (var scale in CrocBundle.ReadTreasureScales(payload))
                {
                    var next = new TreasureSelection(part.Target!["levels.arc/".Length..],
                        Convert.ToUInt32(scale.Id, 16), scale.Scale, part.OriginalSha256!, scale.OriginalModelSha256);
                    var key = (next.Entry.ToUpperInvariant(), next.PlacementId);
                    if (selected.TryGetValue(key, out var prior))
                    {
                        if (!prior.LevelSha256.Equals(next.LevelSha256, StringComparison.OrdinalIgnoreCase) ||
                            !prior.ModelSha256.Equals(next.ModelSha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Conflicting treasure scales require the same pristine base.");
                    }
                    else selected.Add(key, next);
                }
            }
        }
        if (selected.Count is 0 or > 64) throw new InvalidDataException("Expected 1–64 distinct treasure placements.");
        return selected.Values.ToArray();
    }
    const string Payload = "changes.bin";
    const int MaxRuns = 500_000;
    public static void Create(string path, string archive, string entry, byte[] original, byte[] edited, string format = "raw")
    {
        if (!path.EndsWith(".croc", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Use a .croc file.");
        if (edited.Length != original.Length || original.Length is 0 or > ArcEntryEditor.MaxBytes)
            throw new InvalidDataException("ARC deltas require equal, nonzero sizes up to 128 MiB.");
        string id = Path.GetFileNameWithoutExtension(path);
        var manifest = new CrocModManifest(CrocModPackage.FormatId, 1, id, id, "1.0", "Local",
            "Fixed-size PC ARC edits", "pitfall-pc", 0, null,
            [new("arc-delta", "edit", Path.GetFileName(archive) + "/" + entry, Payload, null)]);
        CrocModPackage.Validate(manifest);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                created = true;
                using (var json = zip.CreateEntry("manifest.json").Open())
                    JsonSerializer.Serialize(json, manifest, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
                using var writer = new BinaryWriter(zip.CreateEntry(Payload).Open());
                writer.Write("GZAD1"u8);
                writer.Write(SHA256.HashData(original));
                int runs = 0;
                foreach (var (start, length) in Changes(original, edited, format))
                {
                    if (++runs > MaxRuns) throw new InvalidDataException("Too many changed ranges.");
                    writer.Write(start);
                    writer.Write(length);
                    writer.Write(edited, start, length);
                }
                if (runs == 0) throw new InvalidDataException("No bytes changed.");
                writer.Write(-1);
            }
            File.Move(temp, path);
            created = false;
        }
        finally { if (created) File.Delete(temp); }
    }

    static IEnumerable<(int, int)> Changes(byte[] original, byte[] edited, string format)
    {
        // Treat one coordinate and one compressed block as indivisible edits.
        if (format == "obj")
        {
            foreach (var (offset, size) in Models.ModelPositionEditor.Components(original))
                if (!original.AsSpan(offset, size).SequenceEqual(edited.AsSpan(offset, size)))
                    yield return (offset, size);
        }
        else if (format == "platform-scale")
        {
            foreach (var range in Assets.PcCollisionMeshPlacementEditor.ChangedScales(original, edited))
                yield return range;
        }
        else if (format == "placement")
        {
            foreach (var range in Assets.PcLevelPlacementEditor.ChangedComponents(original, edited))
                yield return range;
        }
        else if (format == "native-script")
        {
            foreach (var range in Scripts.GameScriptDisassembler.ChangedEditComponents(original, edited))
                yield return range;
        }
        else if (format == "rgba")
        {
            var (header, start) = Textures.TxflHeader.Parse(original);
            for (int i = start; i < start + header.PixelCount / 2; i += 8)
                if (!original.AsSpan(i, 8).SequenceEqual(edited.AsSpan(i, 8)))
                    yield return (i, 8);
        }
        else if (format == "raw")
        {
            for (int i = 0; i < original.Length;)
            {
                if (original[i] == edited[i]) { i++; continue; }
                int start = i++;
                while (i < original.Length && original[i] != edited[i]) i++;
                yield return (start, i - start);
            }
        }
        else throw new InvalidDataException("Unknown delta format.");
    }

    public static void Compose(string archive, string output, IReadOnlyList<string> paths, Action<string>? report = null)
    {
        using var source = File.OpenRead(archive);
        var edits = Resolve(source, archive, paths, report);
        ArcEntryEditor.Stage(source, output, edits);
    }

    internal static void ValidateForLaunch(string archive, string path)
    {
        using var source = File.OpenRead(archive);
        _ = Resolve(source, archive, [path], null, launch: true);
    }

    internal static IReadOnlyList<ArcAssetReplacement> ComposeForLaunch(
        string archive, string output, string[] paths, Action<string>? report)
    {
        using var source = File.OpenRead(archive);
        var edits = Resolve(source, archive, paths, report, launch: true);
        var replacements = new List<ArcAssetReplacement>();
        string section = Path.GetFileName(archive) switch
        {
            "models.arc" => "Models", "textures.arc" => "Textures", "levels.arc" => "Levels", "scripts.arc" => "Scripts",
            _ => throw new InvalidDataException("Unsupported archive.")
        };
        foreach (var (entry, modified) in edits)
        {
            byte[] original = new byte[modified.Length];
            source.Position = entry.Offset;
            source.ReadExactly(original);
            replacements.Add(new(section, entry, original, modified));
        }
        ArcEntryEditor.Stage(source, output, edits);
        return replacements;
    }

    // The preview/loader can consume the resolved entry directly without emitting an ARC.
    public static byte[] ReadMergedEntry(string archive, string name, IReadOnlyList<string> paths, Action<string>? report = null)
    {
        using var source = File.OpenRead(archive);
        var edits = Resolve(source, archive, paths, report);
        return edits.SingleOrDefault(x => x.Key.Name == name).Value
            ?? throw new InvalidDataException("No supplied mod targets this entry.");
    }

    static Dictionary<ArcEntry, byte[]> Resolve(FileStream source, string archive, IReadOnlyList<string> paths, Action<string>? report, bool launch = false)
    {
        if (paths.Count is 0 or > 256) throw new InvalidDataException("Supply 1–256 .croc files.");
        var entries = new ArcArchiveReader(source, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads)
            .Read().Entries.ToDictionary(e => Path.GetFileName(archive) + "/" + e.Name, StringComparer.Ordinal);
        var layers = paths.SelectMany(path =>
        {
            var manifest = CrocModPackage.ReadManifest(path);
            if (manifest.SchemaVersion == 1 && manifest.Contributions is not [{ Type: "arc-delta", File: Payload, Target: string }])
                throw new InvalidDataException("Expected one ARC delta per legacy package.");
            var parts = manifest.Contributions.Where(c => c.Type != "treasure-scale" &&
                c.Target!.StartsWith(Path.GetFileName(archive) + "/", StringComparison.Ordinal)).ToArray();
            if (parts.Length == 0) throw new InvalidDataException("No edits for " + Path.GetFileName(archive));
            if (Path.GetFileName(archive) == "scripts.arc" && parts.Any(p => p.Type != "native-script"))
                throw new InvalidDataException("Scripts require typed native operand edits.");
            return parts.Select(part => (path, manifest, part));
        }).OrderByDescending(x => launch ? 0 : x.manifest.Priority).ToArray();
        var edits = new Dictionary<ArcEntry, byte[]>();
        long budget = 0, decoded = 0;
        foreach (var group in layers.GroupBy(x => x.part.Target!))
        {
            if (!entries.TryGetValue(group.Key, out var entry) || entry.Size <= 0 || (budget += entry.Size) > ArcEntryEditor.MaxBytes)
                throw new InvalidDataException("Wrong target or edit budget exceeded: " + group.Key);
            source.Position = entry.Offset;
            byte[] data = new byte[(int)entry.Size];
            source.ReadExactly(data);
            var hash = SHA256.HashData(data);
            var used = new System.Collections.BitArray(data.Length);
            var pristine = group.Any(x => x.part.Type is "placements" or "platform-scale" or "model-obj" or "texture-png" or "native-script") ? data.ToArray() : null;
            foreach (var (path, manifest, part) in group)
            {
                using var zip = ZipFile.OpenRead(path);
                var payload = zip.GetEntry(part.File!) ?? throw new InvalidDataException("Missing delta.");
                if ((decoded += payload.Length) > 256L * 1024 * 1024) throw new InvalidDataException("Delta budget exceeded.");
                if (part.Type is "placements" or "platform-scale" or "model-obj" or "texture-png" or "native-script")
                {
                    byte[] edited;
                    string format;
                    if (part.Type == "placements")
                    {
                        edited = CrocBundle.Move(payload, pristine!);
                        format = "placement";
                    }
                    else if (part.Type == "platform-scale")
                    {
                        if (!Convert.ToHexString(hash).Equals(part.OriginalSha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"Original entry SHA256 mismatch: {manifest.Id}/{part.Id}");
                        edited = CrocBundle.ScalePlatforms(payload, pristine!);
                        format = "platform-scale";
                    }
                    else if (part.Type == "native-script")
                    {
                        if (!Convert.ToHexString(hash).Equals(part.OriginalSha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"Original entry SHA256 mismatch: {manifest.Id}/{part.Id}");
                        edited = Scripts.GameScriptDisassembler.ApplyEdits(pristine!, CrocNativeScript.Read(payload));
                        format = "native-script";
                    }
                    else
                    {
                        if (!Convert.ToHexString(hash).Equals(part.OriginalSha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"Original entry SHA256 mismatch: {manifest.Id}/{part.Id}");
                        if (payload.Length is <= 0 or > ArcEntryEditor.MaxBytes)
                            throw new InvalidDataException("Asset file exceeds edit budget.");
                        using var input = payload.Open();
                        try
                        {
                            if (part.Type == "model-obj")
                            {
                                edited = ModelObjEdit.Import(pristine!, input);
                                format = "obj";
                            }
                            else
                            {
                                edited = Textures.TexturePngEdit.Import(pristine!, input);
                                format = "rgba";
                            }
                        }
                        catch (FormatException ex) { throw new InvalidDataException($"Invalid {part.File}: {ex.Message}", ex); }
                    }
                    int selected = 0, shadowed = 0;
                    foreach (var (offset, length) in Changes(pristine!, edited, format))
                    {
                        if (format is "placement" or "platform-scale" && Enumerable.Range(offset, length).Any(i => used[i]))
                        {
                            shadowed += length;
                            continue;
                        }
                        for (int i = offset; i < offset + length; i++)
                        {
                            if (used[i]) { shadowed++; continue; }
                            used[i] = true;
                            data[i] = edited[i];
                            selected++;
                        }
                    }
                    report?.Invoke($"{manifest.Id} on {group.Key}: {selected} bytes selected, {shadowed} shadowed.");
                    continue;
                }
                using var reader = new BinaryReader(payload.Open());
                if (!reader.ReadBytes(5).AsSpan().SequenceEqual("GZAD1"u8) || !reader.ReadBytes(32).AsSpan().SequenceEqual(hash))
                    throw new InvalidDataException("Invalid delta or original entry SHA256 mismatch: " + manifest.Id);
                int last = 0, overlaps = 0, applied = 0, runs = 0;
                while (true)
                {
                    int start = reader.ReadInt32();
                    if (start == -1) break;
                    int n = reader.ReadInt32();
                    if (++runs > MaxRuns || start < last || n <= 0 || n > data.Length - start)
                        throw new InvalidDataException("Invalid or overlapping delta range.");
                    last = start + n;
                    for (int i = start; i < last; i++)
                    {
                        byte value = reader.ReadByte();
                        if (used[i]) { overlaps++; continue; }
                        used[i] = true;
                        data[i] = value;
                        applied++;
                    }
                }
                if (runs == 0 || reader.BaseStream.ReadByte() != -1) throw new InvalidDataException("Empty or trailing delta data.");
                report?.Invoke($"{manifest.Id} on {group.Key}: {applied} bytes selected, {overlaps} shadowed by earlier mods.");
            }
            if (launch)
            {
                source.Position = entry.Offset;
                var original = new byte[data.Length];
                source.ReadExactly(original);
                if (Path.GetFileName(archive) == "models.arc")
                {
                    var allowed = ModelPositionEditor.Components(original);
                    foreach (var (offset, size) in allowed)
                        data.AsSpan(offset, size).CopyTo(original.AsSpan(offset));
                    if (!original.AsSpan().SequenceEqual(data)) throw new InvalidDataException("Only model coordinates can change.");
                    _ = ModelPositionEditor.Patch(data, ModelPositionEditor.Read(data));
                    _ = ModelSurfaceReader.Read(data);
                }
                else if (Path.GetFileName(archive) == "levels.arc")
                {
                    if (group.Any(x => x.part.Type == "platform-scale"))
                        Assets.PcCollisionMeshPlacementEditor.ValidateWithPlacements(original, data);
                    else Assets.PcLevelPlacementEditor.Validate(original, data);
                }
                else if (Path.GetFileName(archive) == "scripts.arc")
                    _ = Scripts.GameScriptDisassembler.ChangedEditComponents(original, data);
                else
                {
                    var (h, start) = Textures.TxflHeader.Parse(original);
                    if (h.Format != Textures.TxflPixelFormat.Dxt1 || h.HasMipmaps || h.Mipmaps > 1 ||
                        h.Width % 4 != 0 || h.Height % 4 != 0 || h.PixelCount > ArcEntryEditor.MaxBytes / 4 ||
                        start + h.PixelCount / 2 > data.Length) throw new InvalidDataException("Unsupported texture layout.");
                    data.AsSpan(start, (int)h.PixelCount / 2).CopyTo(original.AsSpan(start));
                    if (!original.AsSpan().SequenceEqual(data)) throw new InvalidDataException("Only DXT1 blocks can change.");
                }
            }
            edits.Add(entry, data);
        }
        return edits;
    }
}
