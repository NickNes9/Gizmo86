using System.Numerics;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Models;

/// <summary>Preview only the decoded treasure placements whose serialized model key resolves uniquely.</summary>
internal static class PlacedTreasureMeshPreview
{
    internal sealed record Result(SurfacePart[] Parts, int Loaded, int Unavailable,
        IReadOnlyDictionary<uint, SurfaceTexture> Textures, IReadOnlyDictionary<uint, string> Names,
        IReadOnlySet<uint> Untextured);

    internal static Result Read(byte[] level, string directory, CancellationToken token)
    {
        var placements = PcLevelPlacementReader.Read(level)
            .Where(p => p.Kind is PcPlacementKind.Idol or PcPlacementKind.GoldIdol or PcPlacementKind.Artifact)
            .ToArray();
        var textures = new Dictionary<uint, SurfaceTexture>();
        var names = new Dictionary<uint, string>();
        var untextured = new HashSet<uint>();
        if (placements.Length == 0) return new([], 0, 0, textures, names, untextured);
        using var file = File.OpenRead(Path.Combine(directory, "models.arc"));
        var reader = new ArcArchiveReader(file);
        var entries = reader.Read("models.arc").Entries.GroupBy(e => e.StoredCrc)
            .ToDictionary(g => g.Key, g => g.ToArray());
        var cache = new Dictionary<uint, ModelSurface?>();
        var parts = new List<SurfacePart>();
        int loaded = 0, unavailable = 0;
        long vertices = 0;
        foreach (var placement in placements)
        {
            token.ThrowIfCancellationRequested();
            // The placement reader validates the native model key and authored quaternion.
            // Reward references are excluded by the treasure-kind filter.
            if (placement.ModelCrc is not uint key || placement.Rotation is not Quaternion authoredRotation)
            {
                unavailable++;
                continue;
            }
            Quaternion rotation = Quaternion.Normalize(authoredRotation);
            if (!cache.TryGetValue(key, out ModelSurface? source))
            {
                source = null;
                if (entries.TryGetValue(key, out var matches) && matches.Length == 1 &&
                    matches[0].Size is > 0 and <= 32 * 1024 * 1024)
                {
                    using Stream stream = reader.OpenEntry(matches[0]);
                    byte[] bytes = new byte[checked((int)matches[0].Size)];
                    stream.ReadExactly(bytes);
                    try
                    {
                        ModelSurface decoded;
                        try { decoded = ModelSurfaceReader.Load(bytes, directory, token); }
                        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or Gizmo86.Core.Textures.TxflException)
                        {
                            decoded = ModelSurfaceReader.Read(bytes, token);
                        }
                        if (decoded.Parts.All(p => p.Skinning is null)) source = decoded;
                    }
                    catch (InvalidDataException) { }
                }
                cache.Add(key, source);
            }
            if (source is null) { unavailable++; continue; }
            foreach (var pair in source.Textures) textures.TryAdd(pair.Key, pair.Value);
            foreach (var pair in source.MaterialNames) names.TryAdd(pair.Key, pair.Value);
            untextured.UnionWith(source.UntexturedMaterialIds);
            // Stored XYZW rotation and XYZ position; class-specific runtime offsets are not applied.
            foreach (var part in source.Parts.Where(p => p.Triangles.Length >= 3 &&
                         !source.HiddenMaterialIds.Contains(p.MaterialId) && !source.CollisionMaterialIds.Contains(p.MaterialId)))
            {
                vertices += part.Positions.Length;
                if (parts.Count >= 10_000 || vertices > 2_000_000)
                    throw new InvalidDataException("Placed treasure preview exceeds the geometry limit.");
                parts.Add(part with
                {
                    PlacementId = placement.Id,
                    Positions = part.Positions.Select(p => Vector3.Transform(p, rotation) + placement.Position).ToArray(),
                    Normals = part.Normals?.Select(n => Vector3.Transform(n, rotation)).ToArray(),
                });
            }
            loaded++;
        }
        return new(parts.ToArray(), loaded, unavailable, textures, names, untextured);
    }
}
