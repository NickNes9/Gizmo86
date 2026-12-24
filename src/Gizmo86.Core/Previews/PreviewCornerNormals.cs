using System.Numerics;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Previews;

/// <summary>Builds preview-only normals for meshes without reliable authored normals.</summary>
public static class PreviewCornerNormals
{
    const float CreaseDot = .57357645f; // 55 degrees.
    const int MaxGroupsPerPoint = 12;

    readonly record struct WeldPoint(Vector3 Position, uint Material);
    readonly record struct Group(Vector3 Reference, Vector3 Sum, int Next);

    public static Vector3[][] Build(ModelSurface model, IReadOnlyList<Vector3[]> positions, CancellationToken token = default)
    {
        var result = new Vector3[model.Parts.Length][];
        var groups = new List<Group> { default };
        var headByPoint = new Dictionary<WeldPoint, int>();
        var assignments = new int[model.Parts.Length][];
        for (int p = 0; p < model.Parts.Length; p++)
        {
            token.ThrowIfCancellationRequested();
            SurfacePart part = model.Parts[p];
            if (model.TrustSourceNormalsForPreview && part.Normals?.Length == positions[p].Length)
            {
                result[p] = [];
                assignments[p] = [];
                continue;
            }
            Vector3[] vertices = positions[p];
            int[] triangles = part.Triangles;
            var normals = result[p] = new Vector3[triangles.Length];
            var indices = assignments[p] = new int[triangles.Length];
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                if ((t & 1023) == 0) token.ThrowIfCancellationRequested();
                int ia = triangles[t], ib = triangles[t + 1], ic = triangles[t + 2];
                if ((uint)ia >= (uint)vertices.Length || (uint)ib >= (uint)vertices.Length || (uint)ic >= (uint)vertices.Length)
                    continue;
                Vector3 a = vertices[ia], b = vertices[ib], c = vertices[ic];
                Vector3 cross = Vector3.Cross(b - a, c - a);
                float length = cross.Length();
                if (!float.IsFinite(length) || length <= 1e-8f) continue;
                Vector3 face = cross / length;
                normals[t] = normals[t + 1] = normals[t + 2] = face;
                indices[t] = Add(a, MathF.Atan2(length, Vector3.Dot(b - a, c - a)));
                indices[t + 1] = Add(b, MathF.Atan2(length, Vector3.Dot(a - b, c - b)));
                indices[t + 2] = Add(c, MathF.Atan2(length, Vector3.Dot(a - c, b - c)));

                int Add(Vector3 position, float angle)
                {
                    var key = new WeldPoint(position, part.MaterialId);
                    int first = headByPoint.GetValueOrDefault(key);
                    int best = 0, count = 0;
                    float bestDot = CreaseDot;
                    for (int current = first; current != 0; current = groups[current].Next)
                    {
                        float dot = Vector3.Dot(groups[current].Reference, face);
                        if (dot >= bestDot) { best = current; bestDot = dot; }
                        count++;
                    }
                    if (best != 0)
                    {
                        Group group = groups[best];
                        groups[best] = group with { Sum = group.Sum + face * angle };
                        return best;
                    }
                    if (count >= MaxGroupsPerPoint) return 0;
                    int index = groups.Count;
                    groups.Add(new(face, face * angle, first));
                    headByPoint[key] = index;
                    return index;
                }
            }
        }
        for (int i = 1; i < groups.Count; i++)
        {
            Group group = groups[i];
            groups[i] = group with { Sum = Vector3.Normalize(group.Sum) };
        }
        for (int p = 0; p < result.Length; p++)
        {
            token.ThrowIfCancellationRequested();
            for (int i = 0; i < result[p].Length; i++)
                if (assignments[p][i] is int group && group != 0)
                    result[p][i] = groups[group].Sum;
        }
        return result;
    }
}
