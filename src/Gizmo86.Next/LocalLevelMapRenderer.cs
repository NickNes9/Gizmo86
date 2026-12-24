using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

internal readonly record struct LocalMapBounds(Vector3 Minimum, Vector3 Maximum)
{
    public Vector3 Center => (Minimum + Maximum) * .5f;
    public float Radius => MathF.Max(1, MathF.Max(Maximum.X - Minimum.X, Maximum.Y - Minimum.Y) * .55f);
}

internal sealed record LocalMapSurfaceInfo(LocalMapBounds FullBounds, LocalMapBounds PlayableBounds,
    float MinimumZ, float MaximumZ, bool HasCollisionBounds);

internal static class LocalLevelMapRenderer
{
    const int MaximumClippedTriangles = 500_000;

    readonly record struct ClipVertex(Vector3 Position, Vector2 Uv, Vector3 Normal, Vector4 Color);

    struct BoundsAccumulator
    {
        public bool HasValue;
        public Vector3 Minimum;
        public Vector3 Maximum;

        public void Include(Vector3 position)
        {
            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z)) return;
            if (!HasValue)
            {
                Minimum = Maximum = position;
                HasValue = true;
                return;
            }
            Minimum = Vector3.Min(Minimum, position);
            Maximum = Vector3.Max(Maximum, position);
        }

        public LocalMapBounds ToBounds() => new(Minimum, Maximum);
    }

    public static LocalMapSurfaceInfo Analyze(ModelSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        var all = new BoundsAccumulator();
        var collision = new BoundsAccumulator();
        float minimumZ = float.MaxValue;
        float maximumZ = float.MinValue;
        float minimumCollisionZ = float.MaxValue;
        float maximumCollisionZ = float.MinValue;

        foreach (SurfacePart part in surface.Parts)
        {
            if (part.Triangles.Length < 3) continue;
            bool isCollision = surface.CollisionMaterialIds.Contains(part.MaterialId);
            bool visible = !surface.HiddenMaterialIds.Contains(part.MaterialId);
            for (int offset = 0; offset + 2 < part.Triangles.Length; offset += 3)
            {
                for (int vertex = 0; vertex < 3; vertex++)
                {
                    int index = part.Triangles[offset + vertex];
                    if ((uint)index >= (uint)part.Positions.Length) continue;
                    Vector3 position = part.Positions[index];
                    if (visible)
                    {
                        all.Include(position);
                        if (float.IsFinite(position.Z))
                        {
                            minimumZ = MathF.Min(minimumZ, position.Z);
                            maximumZ = MathF.Max(maximumZ, position.Z);
                        }
                    }
                    if (isCollision)
                    {
                        collision.Include(position);
                        if (float.IsFinite(position.Z))
                        {
                            minimumCollisionZ = MathF.Min(minimumCollisionZ, position.Z);
                            maximumCollisionZ = MathF.Max(maximumCollisionZ, position.Z);
                        }
                    }
                }
            }
        }

        if (!all.HasValue)
            throw new InvalidDataException("The level model has no visible triangle geometry.");
        if (minimumZ == float.MaxValue || maximumZ == float.MinValue)
            throw new InvalidDataException("The level model has no finite height range.");

        LocalMapBounds full = all.ToBounds();
        bool usefulCollision = collision.HasValue && IsUsefulCollisionBounds(full, collision.ToBounds());
        if (usefulCollision && minimumCollisionZ != float.MaxValue && maximumCollisionZ != float.MinValue)
        {
            minimumZ = minimumCollisionZ;
            maximumZ = maximumCollisionZ;
        }
        return new(full, usefulCollision ? collision.ToBounds() : full, minimumZ, maximumZ, usefulCollision);
    }

    static bool IsUsefulCollisionBounds(LocalMapBounds full, LocalMapBounds collision)
    {
        float fullArea = MathF.Max(1, (full.Maximum.X - full.Minimum.X) * (full.Maximum.Y - full.Minimum.Y));
        float collisionArea = MathF.Max(0, (collision.Maximum.X - collision.Minimum.X) *
            (collision.Maximum.Y - collision.Minimum.Y));
        return collisionArea >= fullArea * .025f && collisionArea <= fullArea * 1.1f;
    }

    public static byte[] Render(ModelSurface surface, LocalMapSurfaceInfo info, float heightCut,
        bool cropToPlayableArea, int edge, CancellationToken token, Vector2? detailCenter = null,
        float detailRadius = 0, bool flatMaterialColors = false)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (edge is < 64 or > 2048) throw new ArgumentOutOfRangeException(nameof(edge));
        LocalMapBounds viewBounds = cropToPlayableArea ? info.PlayableBounds : info.FullBounds;
        Vector3 mapCenter = viewBounds.Center;
        float mapRadius = viewBounds.Radius;
        Vector3 center = detailCenter is { } point ? new(point, mapCenter.Z) : mapCenter;
        float radius = detailCenter.HasValue ? detailRadius : mapRadius;
        Vector2 halfMap = new(mapRadius);
        Vector2 halfView = new(radius);
        Vector2 mapXY = new(mapCenter.X, mapCenter.Y);
        Vector2 viewXY = new(center.X, center.Y);
        Vector2 minimum = Vector2.Max(mapXY - halfMap, viewXY - halfView);
        Vector2 maximum = Vector2.Min(mapXY + halfMap, viewXY + halfView);
        ModelSurface clipped = ClipSurface(surface, minimum, maximum,
            Math.Clamp(heightCut, info.MinimumZ, info.MaximumZ), token);
        if (flatMaterialColors)
            clipped = clipped with { Parts = clipped.Parts.Select(part => part with { VertexColors = null }).ToArray() };
        if (clipped.TriangleCount == 0 && detailCenter is null)
            throw new InvalidDataException("Nothing in the level is below the selected Z cut.");

        ModelSurfacePreviewVisibility.TryGetFramingSphere(clipped, null, false, false,
            out Vector3 renderCenter, out _);
        float offsetX = renderCenter.X - center.X;
        float offsetY = renderCenter.Y - center.Y;
        token.ThrowIfCancellationRequested();
        return ModelSurfaceRasterizer.Render(clipped, edge, edge, 0, MathF.PI / 2, offsetX, offsetY,
            1, PreviewRenderMode.Textured, false, false, false, !flatMaterialColors, token,
            orthographicScale: edge / (2 * radius));
    }

    static ModelSurface ClipSurface(ModelSurface surface, Vector2 minimum, Vector2 maximum, float maximumZ,
        CancellationToken token)
    {
        float minimumX = minimum.X, maximumX = maximum.X;
        float minimumY = minimum.Y, maximumY = maximum.Y;
        var parts = new List<SurfacePart>(surface.Parts.Length);
        int totalTriangles = 0;
        Span<ClipVertex> input = stackalloc ClipVertex[3];
        Span<ClipVertex> first = stackalloc ClipVertex[12];
        Span<ClipVertex> second = stackalloc ClipVertex[12];
        foreach (SurfacePart part in surface.Parts)
        {
            if (surface.HiddenMaterialIds.Contains(part.MaterialId) || part.Triangles.Length < 3) continue;
            bool hasUvs = part.Uvs.Length == part.Positions.Length;
            bool hasNormals = part.Normals is { } normals && normals.Length == part.Positions.Length;
            bool hasColors = part.VertexColors is { } colors && colors.Length == part.Positions.Length;
            var positions = new List<Vector3>();
            var uvs = new List<Vector2>();
            List<Vector3>? clippedNormals = hasNormals ? [] : null;
            List<Vector4>? clippedColors = hasColors ? [] : null;
            var triangles = new List<int>();

            for (int offset = 0; offset + 2 < part.Triangles.Length; offset += 3)
            {
                if ((offset % 3072) == 0) token.ThrowIfCancellationRequested();
                int ia = part.Triangles[offset], ib = part.Triangles[offset + 1], ic = part.Triangles[offset + 2];
                if ((uint)ia >= (uint)part.Positions.Length || (uint)ib >= (uint)part.Positions.Length ||
                    (uint)ic >= (uint)part.Positions.Length) continue;
                input[0] = MakeVertex(part, ia, hasUvs, hasNormals, hasColors);
                input[1] = MakeVertex(part, ib, hasUvs, hasNormals, hasColors);
                input[2] = MakeVertex(part, ic, hasUvs, hasNormals, hasColors);
                int count = 3;
                count = ClipPlane(input[..count], first, count, 0, minimumX, keepGreater: true);
                count = ClipPlane(first[..count], second, count, 0, maximumX, keepGreater: false);
                count = ClipPlane(second[..count], first, count, 1, minimumY, keepGreater: true);
                count = ClipPlane(first[..count], second, count, 1, maximumY, keepGreater: false);
                count = ClipPlane(second[..count], first, count, 2, maximumZ, keepGreater: false);
                if (count < 3) continue;
                for (int fan = 1; fan < count - 1; fan++)
                {
                    if (++totalTriangles > MaximumClippedTriangles)
                        throw new InvalidDataException("This level is too complex for the bounded map preview.");
                    Append(first[0]);
                    Append(first[fan]);
                    Append(first[fan + 1]);
                }
            }

            if (triangles.Count > 0)
                parts.Add(new SurfacePart(part.MaterialId, positions.ToArray(), uvs.ToArray(), triangles.ToArray())
                {
                    Normals = clippedNormals?.ToArray(),
                    VertexColors = clippedColors?.ToArray()
                });

            void Append(ClipVertex vertex)
            {
                int index = positions.Count;
                positions.Add(vertex.Position);
                if (hasUvs) uvs.Add(vertex.Uv);
                clippedNormals?.Add(vertex.Normal);
                clippedColors?.Add(vertex.Color);
                triangles.Add(index);
            }
        }

        return surface with { Parts = parts.ToArray() };
    }

    static ClipVertex MakeVertex(SurfacePart part, int index, bool hasUvs, bool hasNormals, bool hasColors)
        => new(part.Positions[index], hasUvs ? part.Uvs[index] : default,
            hasNormals ? part.Normals![index] : default,
            hasColors ? part.VertexColors![index] : Vector4.One);

    static int ClipPlane(ReadOnlySpan<ClipVertex> input, Span<ClipVertex> output, int count,
        int axis, float bound, bool keepGreater)
    {
        if (count == 0) return 0;
        int outputCount = 0;
        ClipVertex previous = input[count - 1];
        float previousValue = Coordinate(previous.Position, axis);
        bool previousInside = keepGreater ? previousValue >= bound : previousValue <= bound;
        for (int index = 0; index < count; index++)
        {
            ClipVertex current = input[index];
            float currentValue = Coordinate(current.Position, axis);
            bool currentInside = keepGreater ? currentValue >= bound : currentValue <= bound;
            if (currentInside != previousInside)
            {
                float denominator = currentValue - previousValue;
                float amount = MathF.Abs(denominator) < 1e-8f ? 0 : Math.Clamp((bound - previousValue) / denominator, 0, 1);
                output[outputCount++] = Interpolate(previous, current, amount);
            }
            if (currentInside) output[outputCount++] = current;
            previous = current;
            previousValue = currentValue;
            previousInside = currentInside;
        }
        return outputCount;
    }

    static float Coordinate(Vector3 position, int axis) => axis switch
    {
        0 => position.X,
        1 => position.Y,
        _ => position.Z
    };

    static ClipVertex Interpolate(ClipVertex a, ClipVertex b, float amount)
        => new(Vector3.Lerp(a.Position, b.Position, amount), Vector2.Lerp(a.Uv, b.Uv, amount),
            Vector3.Lerp(a.Normal, b.Normal, amount), Vector4.Lerp(a.Color, b.Color, amount));
}
