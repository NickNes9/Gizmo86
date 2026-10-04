using System.Text;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Previews;

// A model's vertices, projected to an orthographic front view.
//
// This is the only model preview that can be honest today. Faces are not available: the index block
// sits in 1 chunk in 1,601 and the ordering bound that would tie a block to its chunk fails against
// the installed game, so any triangle drawn here would be invented geometry. These points are not
// invented - each is a vertex the reader read out of the file, in file order, at its real position.
//
// Front view, not a camera. No camera has been found in the format, and choosing one would be a
// guess about what the artist saw. A front projection claims nothing beyond the coordinates.
public sealed record ModelPoint(int X, int Y, bool HasUv);

public sealed record ModelPointCloudData(
    IReadOnlyList<ModelPoint> Points,
    int Width,
    int Height,
    int VertexCount,
    int ChunkCount,
    int UvChunks,
    bool PointsTruncated);

public static class ModelPointCloud
{
    // A large entry holds well over a million vertices. Drawing them all at preview size is slow and
    // unreadable, so the cap is on the render - and PointsTruncated says so, rather than letting a
    // partial picture pass for the whole model.
    public const int MaxPoints = 400_000;

    public static ModelPointCloudData? From(ReadOnlySpan<byte> entry, int edge)
    {
        if (edge <= 1)
        {
            return null;
        }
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
        if (total == 0)
        {
            return null;
        }

        // Bounds over every vertex before any capping, so the scale is the model's own scale.
        float minX = float.MaxValue, maxX = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;
        foreach (ModelGeometryChunk chunk in header.Chunks)
        {
            foreach (ModelVertex v in chunk.Vertices)
            {
                if (!float.IsFinite(v.X) || !float.IsFinite(v.Y))
                {
                    continue;
                }
                minX = Math.Min(minX, v.X);
                maxX = Math.Max(maxX, v.X);
                minY = Math.Min(minY, v.Y);
                maxY = Math.Max(maxY, v.Y);
            }
        }
        if (!float.IsFinite(minX) || maxX <= minX || maxY <= minY)
        {
            return null;
        }

        // One pixel of margin so the outermost vertices are not half off the edge.
        int span = Math.Max(1, edge - 2);
        float scale = Math.Min(span / (maxX - minX), span / (maxY - minY));

        // A model is rarely square, so one axis fits first and the other leaves slack. Without
        // centring on that axis the shape hugs an edge and reads as a broken preview rather than a
        // tall or wide one - which is what quickclaw, 79 chunks of a tall creature, looked like.
        int usedWidth = Math.Min(span, (int)MathF.Round((maxX - minX) * scale));
        int usedHeight = Math.Min(span, (int)MathF.Round((maxY - minY) * scale));
        int offsetX = 1 + (span - usedWidth) / 2;
        int offsetY = 1 + (span - usedHeight) / 2;

        var points = new List<ModelPoint>(Math.Min(total, MaxPoints));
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
                if (!float.IsFinite(v.X) || !float.IsFinite(v.Y))
                {
                    continue;
                }
                // Y is negated: image rows run downward and model Y runs up, so without this the
                // model would be published upside down.
                int px = offsetX + (int)MathF.Round((v.X - minX) * scale);
                int py = offsetY + (int)MathF.Round((maxY - v.Y) * scale);
                points.Add(new ModelPoint(Math.Clamp(px, 1, edge - 1), Math.Clamp(py, 1, edge - 1), uv));
            }
            if (truncated)
            {
                break;
            }
        }

        return new ModelPointCloudData(
            points, edge, edge, total, header.Chunks.Count, uvChunks, truncated);
    }
}