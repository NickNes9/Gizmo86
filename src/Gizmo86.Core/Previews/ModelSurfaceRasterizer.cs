using System.Numerics;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Previews;

public enum PreviewRenderMode
{
    Textured,
    Shaded,
    Wireframe
}

// Orthographic orbit camera: the bounding sphere remains in front of the camera at every angle.
// No perspective divide or near-plane singularity. Rasterization clips to the viewport and uses
// a depth buffer. Draw both sides until the engine's material culling flags are understood.
public static class ModelSurfaceRasterizer
{
    public static byte[] Render(ModelSurface model, int edge, float yaw, float pitch, CancellationToken token = default)
        => Render(model, edge, yaw, pitch, 0, 0, 1.0f, PreviewRenderMode.Textured, false, false, token);

    public static byte[] Render(ModelSurface model, int edge, float yaw, float pitch, float offsetX, float offsetY, float zoom, CancellationToken token = default)
        => Render(model, edge, yaw, pitch, offsetX, offsetY, zoom, PreviewRenderMode.Textured, false, false, token);

    public static byte[] Render(ModelSurface model, int edge, float yaw, float pitch, float offsetX, float offsetY, float zoom, PreviewRenderMode mode, CancellationToken token = default)
        => Render(model, edge, yaw, pitch, offsetX, offsetY, zoom, mode, false, false, token);

    public static byte[] Render(ModelSurface model, int edge, float yaw, float pitch, float offsetX, float offsetY, float zoom, PreviewRenderMode mode, bool showHelpers = false, bool helpersOnly = false, CancellationToken token = default)
        => Render(model, edge, yaw, pitch, offsetX, offsetY, zoom, mode, showHelpers, helpersOnly, false, token);

    public static byte[] Render(ModelSurface model, int edge, float yaw, float pitch, float offsetX, float offsetY, float zoom, PreviewRenderMode mode, bool showHelpers, bool helpersOnly, bool showSkeleton, CancellationToken token = default, IReadOnlyList<Matrix4x4>? boneMatrices = null)
        => Render(model, edge, yaw, pitch, offsetX, offsetY, zoom, mode, showHelpers, helpersOnly,
            showSkeleton, true, token, boneMatrices);

    public static byte[] Render(ModelSurface model, int edge, float yaw, float pitch, float offsetX, float offsetY, float zoom,
        PreviewRenderMode mode, bool showHelpers, bool helpersOnly, bool showSkeleton, bool texturedLightingEnabled,
        CancellationToken token = default, IReadOnlyList<Matrix4x4>? boneMatrices = null)
    {
        if (edge is < 16 or > 1024) throw new ArgumentOutOfRangeException(nameof(edge));
        var rgba = new byte[edge * edge * 4];
        for (int i = 0; i < rgba.Length; i += 4) { rgba[i] = 35; rgba[i + 1] = 38; rgba[i + 2] = 44; rgba[i + 3] = 255; }
        var depth = new float[edge * edge]; Array.Fill(depth, float.NegativeInfinity);
        IReadOnlyList<Matrix4x4>? skinTransforms = boneMatrices ?? model.PoseSkinningMatrices;
        if (skinTransforms is null && model.SourceSkeleton is { } sourceRig && model.Skeleton is { } targetRig &&
            ModelSkinning.FindMissingPaletteBone(model.Parts, sourceRig) is null)
            skinTransforms = ModelSkinning.BuildReferencePoseTransfer(sourceRig, targetRig);
        Vector3[][] posedPositions = model.Parts.Select(part => ModelSkinning.Apply(part, skinTransforms)).ToArray();
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (Vector3[] partPositions in posedPositions) foreach (var p in partPositions) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
        Vector3 center = (min + max) * .5f;
        float radius = 0;
        foreach (Vector3[] partPositions in posedPositions) foreach (var p in partPositions) radius = Math.Max(radius, Vector3.Distance(p, center));
        if (radius <= 0 || !float.IsFinite(radius)) return rgba;
        float baseScale = (edge - 8) / (2 * radius);
        float scale = baseScale * Math.Clamp(zoom, 0.1f, 10.0f);
        Matrix4x4 rotation = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateRotationX(pitch);
        // Normals below are calculated after camera rotation in camera space, so this upper-left
        // key light stays fixed in the preview while the model orbits beneath it.
        Vector3 light = Vector3.Normalize(new Vector3(-.55f, .72f, .62f));
        if (mode != PreviewRenderMode.Wireframe)
        for (int partIndex = 0; partIndex < model.Parts.Length; partIndex++)
        {
            SurfacePart part = model.Parts[partIndex];
            Vector3[] partPositions = posedPositions[partIndex];
            bool isHidden = model.HiddenMaterialIds.Contains(part.MaterialId);
            if (helpersOnly && !isHidden) continue;
            if (!helpersOnly && isHidden && !showHelpers) continue;
            token.ThrowIfCancellationRequested();
            var cameraPositions = new Vector3[partPositions.Length];
            var projected = new Vector3[partPositions.Length];
            for (int i = 0; i < projected.Length; i++)
            {
                Vector3 p = partPositions[i] - center;
                p = Vector3.Transform(new Vector3(p.X, p.Z, -p.Y), rotation);
                cameraPositions[i] = p;
                projected[i] = new(edge / 2f + p.X * scale + offsetX * scale, edge / 2f - p.Y * scale - offsetY * scale, p.Z);
            }
            model.Textures.TryGetValue(part.MaterialId, out SurfaceTexture? texture);
            for (int t = 0; t < part.Triangles.Length; t += 3)
            {
                if ((t & 1023) == 0) token.ThrowIfCancellationRequested();
                int ia = part.Triangles[t], ib = part.Triangles[t + 1], ic = part.Triangles[t + 2];
                Vector3 a = projected[ia], b = projected[ib], c = projected[ic];
                float area = Cross(b.X - a.X, b.Y - a.Y, c.X - a.X, c.Y - a.Y);
                if (Math.Abs(area) < 1e-5f) continue;
                int x0 = Math.Clamp((int)MathF.Floor(Math.Min(a.X, Math.Min(b.X, c.X))), 0, edge - 1);
                int x1 = Math.Clamp((int)MathF.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))), 0, edge - 1);
                int y0 = Math.Clamp((int)MathF.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))), 0, edge - 1);
                int y1 = Math.Clamp((int)MathF.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))), 0, edge - 1);
                Vector3 normal = Vector3.Normalize(Vector3.Cross(
                    cameraPositions[ib] - cameraPositions[ia], cameraPositions[ic] - cameraPositions[ia]));
                // The preview is double-sided. Orient each visible face toward the camera before
                // applying a directional light, preserving the old two-sided display while giving
                // the upper-left source a clear direction.
                if (normal.Z < 0) normal = -normal;
                float diffuse = Math.Max(0, Vector3.Dot(normal, light));
                float shade = mode == PreviewRenderMode.Shaded || texturedLightingEnabled
                    ? .3f + .7f * diffuse
                    : 1f;
                bool textured = texture is not null && part.Uvs.Length == projected.Length;
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                {
                    float wa = Cross(b.X - x - .5f, b.Y - y - .5f, c.X - x - .5f, c.Y - y - .5f) / area;
                    float wb = Cross(c.X - x - .5f, c.Y - y - .5f, a.X - x - .5f, a.Y - y - .5f) / area;
                    float wc = 1 - wa - wb;
                    if (wa < 0 || wb < 0 || wc < 0) continue;
                    float z = wa * a.Z + wb * b.Z + wc * c.Z;
                    int pixel = y * edge + x;
                    if (z <= depth[pixel]) continue;
                    int r = 170, g = 178, bl = 190;
                    if (mode == PreviewRenderMode.Textured && textured)
                    {
                        Vector2 uv = wa * part.Uvs[ia] + wb * part.Uvs[ib] + wc * part.Uvs[ic];
                        if (!float.IsFinite(uv.X) || !float.IsFinite(uv.Y)) continue;
                        int tx = Math.Clamp((int)((uv.X - MathF.Floor(uv.X)) * texture!.Width), 0, texture.Width - 1);
                        int ty = Math.Clamp((int)((uv.Y - MathF.Floor(uv.Y)) * texture.Height), 0, texture.Height - 1);
                        int source = (ty * texture.Width + tx) * 4;
                        if (texture.Rgba[source + 3] < 128) continue;
                        r = texture.Rgba[source]; g = texture.Rgba[source + 1]; bl = texture.Rgba[source + 2];
                    }
                    else if (mode == PreviewRenderMode.Shaded)
                    {
                        r = g = bl = 180;
                    }
                    depth[pixel] = z;
                    int dest = pixel * 4;
                    rgba[dest] = (byte)(r * shade); rgba[dest + 1] = (byte)(g * shade); rgba[dest + 2] = (byte)(bl * shade);
                }
            }
        }
        if (mode == PreviewRenderMode.Wireframe)
        {
            for (int partIndex = 0; partIndex < model.Parts.Length; partIndex++)
            {
                SurfacePart part = model.Parts[partIndex];
                Vector3[] partPositions = posedPositions[partIndex];
                bool isHidden = model.HiddenMaterialIds.Contains(part.MaterialId);
                if (helpersOnly && !isHidden) continue;
                if (!helpersOnly && isHidden && !showHelpers) continue;
                token.ThrowIfCancellationRequested();
                var projected2 = new Vector3[partPositions.Length];
                for (int i = 0; i < projected2.Length; i++)
                {
                    Vector3 p = partPositions[i] - center;
                    p = Vector3.Transform(new Vector3(p.X, p.Z, -p.Y), rotation);
                    projected2[i] = new(edge / 2f + p.X * scale + offsetX * scale, edge / 2f - p.Y * scale - offsetY * scale, p.Z);
                }
                DrawWireframe(rgba, edge, projected2, part.Triangles, token);
            }
        }
        if (showSkeleton && model.Skeleton is { } skeleton)
            DrawSkeleton(rgba, edge, skeleton, center, rotation, scale, offsetX, offsetY, token);
        return rgba;
    }

    private static void DrawSkeleton(byte[] rgba, int edge, CharacterRig rig, Vector3 center, Matrix4x4 rotation,
        float scale, float offsetX, float offsetY, CancellationToken token)
    {
        var projected = new Vector3[rig.Bones.Count];
        for (int i = 0; i < projected.Length; i++)
        {
            Vector3 p = rig.Bones[i].RestPosition - center;
            p = Vector3.Transform(new Vector3(p.X, p.Z, -p.Y), rotation);
            projected[i] = new(edge / 2f + p.X * scale + offsetX * scale,
                edge / 2f - p.Y * scale - offsetY * scale, p.Z);
        }

        // Keep the complete hierarchy visible over the opaque mesh; this view is for inspecting
        // joint positions and proportions, not for simulating occlusion.
        foreach (CharacterBone bone in rig.Bones)
        {
            token.ThrowIfCancellationRequested();
            if (bone.ParentIndex < 0 || bone.ParentIndex >= projected.Length) continue;
            Vector3 from = projected[bone.ParentIndex], to = projected[bone.Index];
            if (Vector3.DistanceSquared(from, to) < 1e-8f) continue;
            DrawLine(rgba, edge, from, to, 255, 132, 0, thick: true);
        }

        foreach (Vector3 point in projected)
            DrawPoint(rgba, edge, point, 255, 178, 32);
    }

    private static void DrawWireframe(byte[] rgba, int edge, Vector3[] projected, int[] triangles, CancellationToken token)
    {
        for (int t = 0; t < triangles.Length; t += 3)
        {
            if ((t & 511) == 0) token.ThrowIfCancellationRequested();
            int ia = triangles[t], ib = triangles[t + 1], ic = triangles[t + 2];
            DrawLine(rgba, edge, projected[ia], projected[ib]);
            DrawLine(rgba, edge, projected[ib], projected[ic]);
            DrawLine(rgba, edge, projected[ic], projected[ia]);
        }
    }

    private static void DrawLine(byte[] rgba, int edge, Vector3 a, Vector3 b,
        byte red = 240, byte green = 240, byte blue = 240, bool thick = false)
    {
        // Clip before stepping: zoomed or panned vertices can be far outside the pane.
        Vector3 delta = b - a;
        float enter = 0, leave = 1;
        bool Clip(float p, float q)
        {
            if (Math.Abs(p) < 1e-8f) return q >= 0;
            float t = q / p;
            if (p < 0) { if (t > leave) return false; enter = Math.Max(enter, t); }
            else { if (t < enter) return false; leave = Math.Min(leave, t); }
            return true;
        }
        if (!Clip(-delta.X, a.X) || !Clip(delta.X, edge - 1 - a.X) ||
            !Clip(-delta.Y, a.Y) || !Clip(delta.Y, edge - 1 - a.Y)) return;
        b = a + delta * leave;
        a += delta * enter;
        int x0 = (int)MathF.Round(a.X);
        int y0 = (int)MathF.Round(a.Y);
        int x1 = (int)MathF.Round(b.X);
        int y1 = (int)MathF.Round(b.Y);
        int dx = Math.Abs(x1 - x0);
        int dy = Math.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1;
        int sy = y0 < y1 ? 1 : -1;
        int err = dx - dy;
        int step = 0, steps = Math.Max(dx, dy);
        while (true)
        {
            if (x0 >= 0 && x0 < edge && y0 >= 0 && y0 < edge)
            {
                int radius = thick ? 1 : 0;
                for (int oy = -radius; oy <= radius; oy++)
                for (int ox = -radius; ox <= radius; ox++)
                {
                    if (Math.Abs(ox) + Math.Abs(oy) > radius || x0 + ox < 0 || x0 + ox >= edge || y0 + oy < 0 || y0 + oy >= edge) continue;
                    int dest = ((y0 + oy) * edge + x0 + ox) * 4;
                    rgba[dest] = red; rgba[dest + 1] = green; rgba[dest + 2] = blue; rgba[dest + 3] = 255;
                }
            }
            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err;
            if (e2 > -dy) { err -= dy; x0 += sx; }
            if (e2 < dx) { err += dx; y0 += sy; }
            step++;
        }
    }

    private static void DrawPoint(byte[] rgba, int edge, Vector3 point, byte red, byte green, byte blue)
    {
        int x = (int)MathF.Round(point.X), y = (int)MathF.Round(point.Y);
        for (int oy = -2; oy <= 2; oy++)
        for (int ox = -2; ox <= 2; ox++)
        {
            if (ox * ox + oy * oy > 4 || x + ox < 0 || x + ox >= edge || y + oy < 0 || y + oy >= edge) continue;
            int dest = ((y + oy) * edge + x + ox) * 4;
            rgba[dest] = red; rgba[dest + 1] = green; rgba[dest + 2] = blue; rgba[dest + 3] = 255;
        }
    }

    private static float Cross(float ax, float ay, float bx, float by) => ax * by - ay * bx;
}
