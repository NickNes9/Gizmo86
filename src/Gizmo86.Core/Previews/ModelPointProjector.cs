using Gizmo86.Core.Models;

namespace Gizmo86.Core.Previews;

// A model's vertices as real 3D points, kept so a view can be re-projected without re-reading.
//
// This exists because rotation cannot be done with a rendered PNG. Dragging to rotate means
// redrawing on every mouse move, from the same vertices, at interactive speed - so the points have
// to survive the read rather than being flattened into pixels once. The PNG renderer is then just
// this projector at yaw 0, pitch 0.
public sealed record ModelPoint3D(float X, float Y, float Z, bool HasUv);

public sealed record ProjectedPoint(int X, int Y, float Depth);

public sealed record ModelProjection(
    IReadOnlyList<ProjectedPoint> Points,
    int Width,
    int Height,
    int VertexCount,
    int ChunkCount,
    int UvChunks,
    bool PointsTruncated);

public static class ModelPointProjector
{
    public const int MaxPoints = 400_000;

    /// <summary>Reads every vertex as a 3D point. Null when the bytes are not a model.</summary>
    public static (ModelPoint3D[] Points, int ChunkCount, int UvChunks, bool Truncated)? Read(
        ReadOnlySpan<byte> entry)
    {
        ModelChunkHeader? header = ModelChunkReader.Read(entry);
        if (header is null || header.Chunks.Count == 0)
        {
            return null;
        }

        int total = 0;
        int uvChunks = 0;
        foreach (ModelGeometryChunk chunk in header.Chunks)
        {
            total += chunk.Vertices.Count;
            if (chunk.HasPlausibleUvs)
            {
                uvChunks++;
            }
        }

        var points = new List<ModelPoint3D>(Math.Min(total, MaxPoints));
        bool truncated = false;
        foreach (ModelGeometryChunk chunk in header.Chunks)
        {
            bool uv = chunk.HasPlausibleUvs;
            foreach (ModelVertex v in chunk.Vertices)
            {
                if (points.Count >= MaxPoints)
                {
                    truncated = true;
                    break;
                }
                if (!float.IsFinite(v.X) || !float.IsFinite(v.Y) || !float.IsFinite(v.Z))
                {
                    continue;
                }
                points.Add(new ModelPoint3D(v.X, v.Y, v.Z, uv));
            }
            if (truncated)
            {
                break;
            }
        }
        return points.Count == 0 ? null : ([.. points], header.Chunks.Count, uvChunks, truncated);
    }

    /// <summary>
    /// Projects points into an image. Yaw turns about the vertical axis and pitch about the
    /// horizontal one; both are radians, so a drag can feed them straight in.
    /// </summary>
    public static ModelProjection? Project(
        IReadOnlyList<ModelPoint3D> source, int edge, float yaw, float pitch)
    {
        if (edge <= 1 || source.Count == 0)
        {
            return null;
        }

        float cosY = MathF.Cos(yaw), sinY = MathF.Sin(yaw);
        float cosP = MathF.Cos(pitch), sinP = MathF.Sin(pitch);

        // Rotate, and measure the bounds of the ROTATED points. Measuring before rotating would
        // scale to the unrotated extents and crop the model as it turns.
        var xs = new float[source.Count];
        var ys = new float[source.Count];
        var zs = new float[source.Count];
        float minX = float.MaxValue, maxX = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < source.Count; i++)
        {
            ModelPoint3D p = source[i];
            float x1 = p.X * cosY + p.Z * sinY;
            float z1 = -p.X * sinY + p.Z * cosY;
            float y1 = p.Y * cosP - z1 * sinP;
            float z2 = p.Y * sinP + z1 * cosP;
            xs[i] = x1;
            ys[i] = y1;
            zs[i] = z2;
            minX = Math.Min(minX, x1);
            maxX = Math.Max(maxX, x1);
            minY = Math.Min(minY, y1);
            maxY = Math.Max(maxY, y1);
        }
        if (!float.IsFinite(minX) || maxX <= minX || maxY <= minY)
        {
            return null;
        }

        int span = Math.Max(1, edge - 2);
        float scale = Math.Min(span / (maxX - minX), span / (maxY - minY));
        int usedWidth = Math.Min(span, (int)MathF.Round((maxX - minX) * scale));
        int usedHeight = Math.Min(span, (int)MathF.Round((maxY - minY) * scale));
        int offsetX = 1 + (span - usedWidth) / 2;
        int offsetY = 1 + (span - usedHeight) / 2;

        var projected = new ProjectedPoint[source.Count];
        for (int i = 0; i < source.Count; i++)
        {
            projected[i] = new ProjectedPoint(
                Math.Clamp(offsetX + (int)MathF.Round((xs[i] - minX) * scale), 1, edge - 1),
                Math.Clamp(offsetY + (int)MathF.Round((maxY - ys[i]) * scale), 1, edge - 1),
                zs[i]);
        }

        int uvChunks = 0;
        foreach (ModelPoint3D p in source)
        {
            if (p.HasUv)
            {
                uvChunks++;
            }
        }
        return new ModelProjection(projected, edge, edge, source.Count, 0, uvChunks, false);
    }
}