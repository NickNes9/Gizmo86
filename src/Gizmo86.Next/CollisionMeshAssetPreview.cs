using System.Numerics;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Models;

internal sealed record CollisionMeshAssetPreviewResult(ModelSurface? Surface, int ReferencedCount,
    int LoadedCount, int MissingGeometryCount, int MissingArchiveCount, int SkippedCount);

/// <summary>
/// Builds a Files-only preview of the measured collision-purpose platform meshes. It intentionally
/// does not call these active Havok shapes: that render/physics relationship is not yet proven.
/// </summary>
internal static class CollisionMeshAssetPreview
{
    private const long MaximumModelBytes = 32L * 1024 * 1024;
    private const int MaximumParts = 10_000;
    private const long MaximumVertices = 2_000_000;

    public static CollisionMeshAssetPreviewResult? Read(byte[] levelPayload, string levelName,
        string dataDirectory, CancellationToken cancellationToken)
    {
        IReadOnlyList<PcCollisionMeshPlacementReader.Placement> placements =
            PcCollisionMeshPlacementReader.Read(levelPayload, cancellationToken);
        if (placements.Count == 0) return null;

        string modelArchivePath = Path.Combine(dataDirectory, "models.arc");
        if (!File.Exists(modelArchivePath))
            return new(null, placements.Count, 0, 0, placements.Count, 0);

        using var archiveFile = File.OpenRead(modelArchivePath);
        var archiveReader = new ArcArchiveReader(archiveFile);
        ArcArchive archive = archiveReader.Read("models.arc");
        var entriesById = archive.Entries.GroupBy(entry => entry.StoredCrc)
            .ToDictionary(group => group.Key, group => group.ToArray());

        var parts = new List<SurfacePart>();
        var collisionMaterials = new HashSet<uint>();
        var hiddenMaterials = new HashSet<uint>();
        var untexturedMaterials = new HashSet<uint>();
        int loadedCount = 0;
        int missingGeometryCount = 0;
        int missingArchiveCount = 0;
        int skippedCount = 0;
        long previewVertices = 0;
        uint nextMaterialId = 1;

        foreach (PcCollisionMeshPlacementReader.Placement placement in placements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!placement.HasDecodedGeometry)
            {
                missingGeometryCount++;
                continue;
            }
            if (!entriesById.TryGetValue(placement.ModelCrc, out ArcEntry[]? candidates))
            {
                missingArchiveCount++;
                continue;
            }

            ArcEntry? entry = candidates.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, placement.ModelName, StringComparison.OrdinalIgnoreCase));
            if (entry is null && candidates.Length == 1) entry = candidates[0];
            if (entry is null || entry.Size is <= 0 or > MaximumModelBytes)
            {
                missingArchiveCount++;
                continue;
            }

            using Stream modelStream = archiveReader.OpenEntry(entry);
            using var modelMemory = new MemoryStream(checked((int)entry.Size));
            modelStream.CopyTo(modelMemory);
            cancellationToken.ThrowIfCancellationRequested();

            // Collision-purpose resources use solid debug materials. Read geometry only so
            // browsing one level does not decode unrelated shader/texture assets.
            ModelSurface source = ModelSurfaceReader.Read(modelMemory.ToArray(), cancellationToken);
            if (source.Parts.Any(part => part.Skinning is not null))
            {
                skippedCount++;
                continue;
            }

            Matrix4x4 transform = Matrix4x4.CreateScale(placement.Scale) *
                Matrix4x4.CreateFromQuaternion(placement.Rotation) *
                Matrix4x4.CreateTranslation(placement.Position);
            Matrix4x4 normalTransform = Matrix4x4.CreateFromQuaternion(placement.Rotation);
            foreach (SurfacePart sourcePart in source.Parts)
            {
                if (parts.Count >= MaximumParts)
                    throw new InvalidDataException("Collision-purpose mesh preview exceeds the part limit.");
                previewVertices += sourcePart.Positions.Length;
                if (previewVertices > MaximumVertices)
                    throw new InvalidDataException("Collision-purpose mesh preview exceeds the vertex limit.");

                uint materialId = checked(nextMaterialId++);
                Vector3[] positions = sourcePart.Positions
                    .Select(position => Vector3.Transform(position, transform)).ToArray();
                Vector3[]? normals = sourcePart.Normals?.Select(normal =>
                {
                    Vector3 rotated = Vector3.TransformNormal(normal, normalTransform);
                    float lengthSquared = rotated.LengthSquared();
                    return lengthSquared > 1e-12f ? Vector3.Normalize(rotated) : Vector3.Zero;
                }).ToArray();
                parts.Add(sourcePart with
                {
                    MaterialId = materialId,
                    Positions = positions,
                    Normals = normals,
                    Skinning = null,
                });

                if (source.CollisionMaterialIds.Contains(sourcePart.MaterialId)) collisionMaterials.Add(materialId);
                if (source.HiddenMaterialIds.Contains(sourcePart.MaterialId)) hiddenMaterials.Add(materialId);
                // ModelSurfaceReader.Read does not bind archived materials; these preview
                // parts intentionally use a plain debug fill suitable for wireframe mode.
                untexturedMaterials.Add(materialId);
            }
            loadedCount++;
        }

        ModelSurface? surface = parts.Count == 0 ? null : new ModelSurface(
            $"{levelName} · collision-purpose platform meshes", parts.ToArray(),
            new Dictionary<uint, SurfaceTexture>())
        {
            CollisionMaterialIds = collisionMaterials,
            HiddenMaterialIds = hiddenMaterials,
            UntexturedMaterialIds = untexturedMaterials,
            TrustSourceNormalsForPreview = true,
            PreferredPreviewYaw = -0.25f,
            PreferredPreviewPitch = 0.12f,
        };

        return new(surface, placements.Count, loadedCount, missingGeometryCount,
            missingArchiveCount, skippedCount);
    }
}
