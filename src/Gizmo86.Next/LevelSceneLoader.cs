using System.Numerics;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Models;
using Gizmo86.Core.Textures;

/// <summary>Read-only assembly of measured PC level geometry in native world coordinates.</summary>
internal static class LevelSceneLoader
{
    private const int MaximumModelBytes = 32 * 1024 * 1024;

    public static (ModelSurface Surface, string Summary) Load(string dataDirectory, string levelId,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var notes = new List<string>();
        ModelSurface? level = null;
        byte[]? levelPayload = null;
        CollisionMeshAssetPreviewResult? platforms = null;

        try
        {
            byte[] bytes = ReadNamedEntry(dataDirectory, "models.arc", levelId, MaximumModelBytes, token);
            try
            {
                level = ModelSurfaceReader.Load(bytes, dataDirectory, token);
            }
            catch (Exception error) when (IsDataError(error))
            {
                // A broken or missing material archive should not discard good geometry.
                level = ModelSurfaceReader.Read(bytes, token);
                notes.Add($"Materials unavailable: {error.Message}");
            }
            if (!level.Parts.Any(part => part.Triangles.Length >= 3 &&
                !level.HiddenMaterialIds.Contains(part.MaterialId)))
            {
                level = null;
                notes.Add("Same-named model has no visible triangle geometry");
            }
        }
        catch (Exception error) when (IsDataError(error))
        {
            notes.Add($"Static model unavailable: {error.Message}");
        }

        try
        {
            levelPayload = ReadNamedEntry(dataDirectory, "levels.arc", levelId,
                PcJbspLevelReader.MaximumPayloadBytes, token);
        }
        catch (Exception error) when (IsDataError(error))
        {
            notes.Add($"Level placement resource unavailable: {error.Message}");
        }

        if (levelPayload is not null)
        {
            try
            {
                platforms = CollisionMeshAssetPreview.Read(levelPayload, levelId, dataDirectory, token);
                if (platforms is { ReferencedCount: > 0 })
                {
                    notes.Add($"{platforms.LoadedCount:N0}/{platforms.ReferencedCount:N0} measured collision-purpose platform placements decoded");
                    if (platforms.LoadedCount != platforms.ReferencedCount)
                        notes.Add($"{platforms.MissingGeometryCount} missing geometry, {platforms.MissingArchiveCount} missing resources, {platforms.SkippedCount} skinned models skipped");
                }
            }
            catch (Exception error) when (IsDataError(error))
            {
                notes.Add($"Measured platform placements unavailable: {error.Message}");
            }
        }

        if (level is not null)
        {
            notes.Insert(0, $"Static level model · {level.TriangleCount:N0} triangles · {level.Textures.Count:N0} decoded material textures");
            var parts = level.Parts.ToList();
            var textures = level.Textures.ToDictionary(pair => pair.Key, pair => pair.Value);
            var names = level.MaterialNames.ToDictionary(pair => pair.Key, pair => pair.Value);
            var collision = level.CollisionMaterialIds.ToHashSet();
            var hidden = level.HiddenMaterialIds.ToHashSet();
            var untextured = level.UntexturedMaterialIds.ToHashSet();
            var usedMaterials = parts.Select(part => part.MaterialId).ToHashSet();
            usedMaterials.UnionWith(textures.Keys);
            usedMaterials.UnionWith(names.Keys);
            usedMaterials.UnionWith(collision);
            usedMaterials.UnionWith(hidden);
            usedMaterials.UnionWith(untextured);
            uint nextMaterial = 0;
            uint AllocateMaterial()
            {
                while (!usedMaterials.Add(nextMaterial)) nextMaterial++;
                return nextMaterial++;
            }

            if (platforms?.Surface is { } platformMesh)
            {
                uint material = AllocateMaterial();
                foreach (SurfacePart part in platformMesh.Parts)
                {
                    token.ThrowIfCancellationRequested();
                    if (part.Triangles.Length >= 3) parts.Add(part with { MaterialId = material });
                }
                names.Add(material, "Measured collision-purpose platforms");
                textures.Add(material, new SurfaceTexture("Collision-purpose platform preview", 1, 1, [218, 155, 75, 255]));
                collision.Add(material);
                // Keep collision-purpose resources in the existing helper visibility channel.
                hidden.Add(material);
                notes.Add("Placed platforms are collision-purpose helpers; active Havok use is unverified");
            }

            if (levelPayload is not null)
            {
                try
                {
                    var treasure = PlacedTreasureMeshPreview.Read(levelPayload, dataDirectory, token);
                    if (treasure.Parts.Length > 0)
                    {
                        var materialMap = new Dictionary<uint, uint>();
                        foreach (var part in treasure.Parts)
                        {
                            if (!materialMap.TryGetValue(part.MaterialId, out uint material))
                            {
                                material = AllocateMaterial();
                                materialMap.Add(part.MaterialId, material);
                                if (treasure.Names.TryGetValue(part.MaterialId, out string? name)) names[material] = name;
                                if (treasure.Textures.TryGetValue(part.MaterialId, out var texture)) textures[material] = texture;
                                if (treasure.Untextured.Contains(part.MaterialId)) untextured.Add(material);
                            }
                            parts.Add(part with { MaterialId = material });
                        }
                    }
                    notes.Add($"{treasure.Loaded:N0} placed treasure models · {treasure.Unavailable:N0} unavailable (authored transform)");
                }
                catch (Exception error) when (IsDataError(error))
                {
                    notes.Add($"Placed treasure models unavailable: {error.Message}");
                }
                try
                {
                    IReadOnlyList<PcWaterSurface> water = PcLevelPlacementReader.ReadWaterSurfaces(levelPayload);
                    if (water.Count > 0)
                    {
                        uint material = AllocateMaterial();
                        names.Add(material, "Authored water footprint");
                        textures.Add(material, new SurfaceTexture("Authored water footprint", 1, 1, [48, 127, 180, 255]));
                        foreach (PcWaterSurface patch in water)
                        {
                            token.ThrowIfCancellationRequested();
                            Vector3 center = patch.Center;
                            float halfWidth = patch.Width * .5f, halfLength = patch.Length * .5f;
                            parts.Add(new SurfacePart(material,
                                [new(center.X - halfWidth, center.Y - halfLength, center.Z),
                                 new(center.X + halfWidth, center.Y - halfLength, center.Z),
                                 new(center.X + halfWidth, center.Y + halfLength, center.Z),
                                 new(center.X - halfWidth, center.Y + halfLength, center.Z)],
                                [Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY],
                                [0, 1, 2, 0, 2, 3]) { Normals = [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ] });
                        }
                        notes.Add($"{water.Count:N0} authored water footprints (flat preview surfaces)");
                    }
                    else notes.Add("No decoded authored water patches");
                }
                catch (Exception error) when (IsDataError(error))
                {
                    notes.Add($"Authored water footprints unavailable: {error.Message}");
                }
            }

            token.ThrowIfCancellationRequested();
            notes.Add("Partial static scene; general placed scenery, animation and effects remain undecoded");
            return (level with
            {
                Name = levelId,
                Parts = parts.ToArray(),
                Textures = textures,
                MaterialNames = names,
                CollisionMaterialIds = collision,
                HiddenMaterialIds = hidden,
                UntexturedMaterialIds = untextured,
            }, string.Join(" · ", notes));
        }

        // Keep collision and partition data separate from renderable terrain. Only use them
        // as explicitly labeled alternatives when the same-named rendered model is unavailable.
        if (levelPayload is not null)
        {
            PcHavokWorldPreviewReader.Result? havok = PcHavokWorldPreviewReader.Read(levelPayload, token);
            if (havok?.Surface is { } havokSurface)
            {
                notes.Insert(0, $"Static Havok collision preview · {havokSurface.Parts.Length:N0} placed shapes · {havok.MissingGeometryCount:N0} missing geometries");
                if (!havok.Complete) notes.Add(havok.IncompleteReason ?? "Partial world decode");
                return (havokSurface, string.Join(" · ", notes));
            }
            if (platforms?.Surface is { TriangleCount: > 0 } platformSurface)
            {
                notes.Insert(0, "Collision-purpose platform preview · limited measured placements; active Havok use is unverified");
                return (platformSurface, string.Join(" · ", notes));
            }
            try
            {
                PcJbspPartitionPreview partition = PcJbspLevelReader.ReadPartitionSurface(levelPayload, token);
                notes.Insert(0, $"JBSP spatial-partition preview · {partition.PolygonCount:N0} polygons · partition geometry only");
                return (partition.Surface, string.Join(" · ", notes));
            }
            catch (InvalidDataException error)
            {
                notes.Add(error.Message);
            }
        }

        throw new InvalidDataException(string.Join(" · ", notes));
    }

    private static byte[] ReadNamedEntry(string dataDirectory, string archiveName, string levelId,
        int maximumBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var file = File.OpenRead(Path.Combine(dataDirectory, archiveName));
        var reader = new ArcArchiveReader(file);
        ArcEntry[] matches = reader.Read(archiveName).Entries.Where(entry =>
            string.Equals(entry.Name, levelId, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1)
            throw new InvalidDataException($"No unique same-named resource in {archiveName}.");
        ArcEntry entry = matches[0];
        if (entry.Size <= 0 || entry.Size > maximumBytes)
            throw new InvalidDataException($"Resource in {archiveName} is outside the bounded preview size.");
        using Stream payload = reader.OpenEntry(entry);
        var bytes = new byte[checked((int)entry.Size)];
        payload.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();
        return bytes;
    }

    private static bool IsDataError(Exception error) => error is IOException or UnauthorizedAccessException or
        InvalidDataException or ArcFormatException or TxflException or ArgumentException or OverflowException;
}
