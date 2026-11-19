using Gizmo86.Core.Models;
using System.Numerics;

namespace Gizmo86.Core.Previews;

/// <summary>Shared visibility rules for model-surface rendering and camera framing.</summary>
public static class ModelSurfacePreviewVisibility
{
    public static bool IsPartVisible(ModelSurface surface, uint materialId, bool showHelpers, bool helpersOnly)
    {
        bool isHelper = surface.HiddenMaterialIds.Contains(materialId);
        return helpersOnly ? isHelper : !isHelper || showHelpers;
    }

    /// <summary>
    /// Measures the geometry used by the rendered surface. When a part has triangles, unused
    /// vertices are ignored so stray data does not shrink a model to a speck in the preview.
    /// </summary>
    public static bool TryGetPartBounds(SurfacePart part, Vector3[] positions,
        out Vector3 min, out Vector3 max)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(positions);
        min = new Vector3(float.MaxValue);
        max = new Vector3(float.MinValue);
        bool hasBounds = false;

        if (part.Triangles.Length == 0)
        {
            foreach (Vector3 position in positions)
                Include(position, ref min, ref max, ref hasBounds);
        }
        else
        {
            foreach (int index in part.Triangles)
                if ((uint)index < (uint)positions.Length)
                    Include(positions[index], ref min, ref max, ref hasBounds);
        }

        return hasBounds;
    }

    /// <summary>Gets a framing sphere over visible, triangle-referenced mesh geometry.</summary>
    public static bool TryGetFramingSphere(ModelSurface surface, IReadOnlyList<Vector3[]>? posedPositions,
        bool showHelpers, bool helpersOnly, out Vector3 center, out float radius)
    {
        ArgumentNullException.ThrowIfNull(surface);
        center = default;
        radius = 0;
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        bool hasBounds = false;

        for (int partIndex = 0; partIndex < surface.Parts.Length; partIndex++)
        {
            SurfacePart part = surface.Parts[partIndex];
            if (!IsPartVisible(surface, part.MaterialId, showHelpers, helpersOnly)) continue;
            Vector3[] positions = GetPositions(partIndex, part, posedPositions);
            if (!TryGetPartBounds(part, positions, out Vector3 partMin, out Vector3 partMax)) continue;
            min = Vector3.Min(min, partMin);
            max = Vector3.Max(max, partMax);
            hasBounds = true;
        }

        if (!hasBounds) return false;
        center = (min + max) * .5f;
        float furthestDistanceSquared = 0;
        for (int partIndex = 0; partIndex < surface.Parts.Length; partIndex++)
        {
            SurfacePart part = surface.Parts[partIndex];
            if (!IsPartVisible(surface, part.MaterialId, showHelpers, helpersOnly)) continue;
            Vector3[] positions = GetPositions(partIndex, part, posedPositions);
            if (part.Triangles.Length == 0)
            {
                foreach (Vector3 position in positions)
                    IncludeRadius(position, center, ref furthestDistanceSquared);
            }
            else
            {
                foreach (int index in part.Triangles)
                    if ((uint)index < (uint)positions.Length)
                        IncludeRadius(positions[index], center, ref furthestDistanceSquared);
            }
        }

        radius = MathF.Sqrt(furthestDistanceSquared);
        return radius > 0 && float.IsFinite(radius);
    }

    private static Vector3[] GetPositions(int partIndex, SurfacePart part, IReadOnlyList<Vector3[]>? posedPositions)
        => posedPositions is not null && partIndex < posedPositions.Count
            ? posedPositions[partIndex]
            : part.Positions;

    private static void Include(Vector3 position, ref Vector3 min, ref Vector3 max, ref bool hasBounds)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z)) return;
        min = Vector3.Min(min, position);
        max = Vector3.Max(max, position);
        hasBounds = true;
    }

    private static void IncludeRadius(Vector3 position, Vector3 center, ref float furthestDistanceSquared)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z)) return;
        float distanceSquared = Vector3.DistanceSquared(position, center);
        if (float.IsFinite(distanceSquared)) furthestDistanceSquared = Math.Max(furthestDistanceSquared, distanceSquared);
    }
}
