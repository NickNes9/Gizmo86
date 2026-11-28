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
    public const int MaximumEdge = 2048;
    public sealed class PreparedModel
    {
        internal ModelSurface Source { get; }
        public ModelSurface SourceModel => Source;
        internal Vector3[][] Positions { get; }
        internal Vector3[][] CornerNormals { get; }
        internal Dictionary<uint, byte> UniformAlpha { get; } = [];
        readonly (Vector3 Center, float Radius) visible, withHelpers, helpersOnly;

        internal PreparedModel(ModelSurface model, CancellationToken token)
        {
            Source = model;
            Positions = PreparePositions(model, null, token);
            CornerNormals = PreviewCornerNormals.Build(model, Positions, token);
            visible = Frame(false, false);
            withHelpers = Frame(true, false);
            helpersOnly = Frame(true, true);
            foreach (var (material, texture) in model.Textures)
            {
                token.ThrowIfCancellationRequested();
                if (TryGetUniformIntermediateAlpha(texture, out byte alpha)) UniformAlpha.Add(material, alpha);
            }

            (Vector3, float) Frame(bool showHelpers, bool only) =>
                ModelSurfacePreviewVisibility.TryGetFramingSphere(model, Positions, showHelpers, only, out var c, out float r)
                    ? (c, r) : default;
        }

        internal (Vector3 Center, float Radius) GetFrame(bool showHelpers, bool only) =>
            only ? helpersOnly : showHelpers ? withHelpers : visible;

        public float Radius(bool showHelpers) => GetFrame(showHelpers, false).Radius;
    }

    public static PreparedModel Prepare(ModelSurface model, CancellationToken token = default) => new(model, token);

    static Vector3[][] PreparePositions(ModelSurface model, IReadOnlyList<Matrix4x4>? boneMatrices, CancellationToken token)
    {
        IReadOnlyList<Matrix4x4>? skinTransforms = boneMatrices ?? model.PoseSkinningMatrices;
        if (skinTransforms is null && model.SourceSkeleton is { } sourceRig && model.Skeleton is { } targetRig &&
            ModelSkinning.FindMissingPaletteBone(model.Parts, sourceRig) is null)
            skinTransforms = ModelSkinning.BuildReferencePoseTransfer(sourceRig, targetRig);
        var posed = new Vector3[model.Parts.Length][];
        for (int i = 0; i < posed.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            posed[i] = ModelSkinning.Apply(model.Parts[i], skinTransforms);
        }
        return posed;
    }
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
        CancellationToken token = default, IReadOnlyList<Matrix4x4>? boneMatrices = null, bool showPartBounds = false,
        PreparedModel? prepared = null, IReadOnlyList<Matrix4x4>? previewBoneTransforms = null, int? highlightedBone = null,
        Action<Vector3[]>? skeletonProjected = null)
    {
        if (edge is < 16 or > MaximumEdge) throw new ArgumentOutOfRangeException(nameof(edge));
        var rgba = new byte[edge * edge * 4];
        for (int i = 0; i < rgba.Length; i += 4) { rgba[i] = 35; rgba[i + 1] = 38; rgba[i + 2] = 44; rgba[i + 3] = 255; }
        var depth = new float[edge * edge]; Array.Fill(depth, float.NegativeInfinity);
        if (!ReferenceEquals(prepared?.Source, model) || boneMatrices is not null) prepared = null;
        Vector3[][] posedPositions = prepared?.Positions ?? PreparePositions(model, boneMatrices, token);
        Vector3 center;
        float radius;
        if (prepared is not null) (center, radius) = prepared.GetFrame(showHelpers, helpersOnly);
        else if (!ModelSurfacePreviewVisibility.TryGetFramingSphere(model, posedPositions, showHelpers, helpersOnly, out center, out radius))
            return rgba;
        if (radius <= 0)
            return rgba;
        float baseScale = (edge - 8) / (2 * radius);
        float scale = baseScale * Math.Clamp(zoom, 0.1f, 10.0f);
        Matrix4x4 rotation = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateRotationX(pitch);
        // Normals below are calculated after camera rotation in camera space, so this upper-left
        // key light stays fixed in the preview while the model orbits beneath it.
        Vector3 light = Vector3.Normalize(new Vector3(-.55f, .72f, .62f));
        Vector3 fillLight = Vector3.Normalize(new Vector3(.62f, .22f, .75f));
        Vector3 upperFillLight = Vector3.Normalize(new Vector3(-.12f, .95f, .3f));
        if (mode != PreviewRenderMode.Wireframe)
        for (int partIndex = 0; partIndex < model.Parts.Length; partIndex++)
        {
            SurfacePart part = model.Parts[partIndex];
            Vector3[] partPositions = posedPositions[partIndex];
            Vector3[]? smooth = prepared?.CornerNormals[partIndex];
            if (!ModelSurfacePreviewVisibility.IsPartVisible(model, part.MaterialId, showHelpers, helpersOnly))
                continue;
            token.ThrowIfCancellationRequested();
            byte uniformAlpha = 255;
            bool blendUniformAlpha = prepared is not null
                ? prepared.UniformAlpha.TryGetValue(part.MaterialId, out uniformAlpha)
                : model.Textures.TryGetValue(part.MaterialId, out SurfaceTexture? alphaTexture) &&
                    alphaTexture is not null && TryGetUniformIntermediateAlpha(alphaTexture, out uniformAlpha);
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
                Vector3 normal = Vector3.Cross(
                    cameraPositions[ib] - cameraPositions[ia], cameraPositions[ic] - cameraPositions[ia]);
                float normalLengthSquared = normal.LengthSquared();
                if (normalLengthSquared < 1e-12f) continue;
                normal /= MathF.Sqrt(normalLengthSquared);
                Vector3 geometricNormal = normal;
                // The preview is double-sided. Orient each visible face toward the camera before
                // applying a directional light, preserving the old two-sided display while giving
                // the upper-left source a clear direction.
                bool trustSourceNormals = model.TrustSourceNormalsForPreview &&
                    part.Normals is { } sourceNormals && sourceNormals.Length == projected.Length;
                bool flipForBackFace = normal.Z < 0;
                if (trustSourceNormals)
                {
                    Vector3 sourceA = CameraVertexNormal(part, ia, rotation, geometricNormal, false, false);
                    Vector3 sourceB = CameraVertexNormal(part, ib, rotation, geometricNormal, false, false);
                    Vector3 sourceC = CameraVertexNormal(part, ic, rotation, geometricNormal, false, false);
                    Vector3 averageSourceNormal = sourceA + sourceB + sourceC;
                    if (averageSourceNormal.LengthSquared() > 1e-12f && Math.Abs(averageSourceNormal.Z) > 1e-5f)
                        flipForBackFace = averageSourceNormal.Z < 0;
                }
                if (flipForBackFace) normal = -normal;
                Vector3 normalA = CameraVertexNormal(part, ia, rotation, geometricNormal, flipForBackFace, !trustSourceNormals);
                Vector3 normalB = CameraVertexNormal(part, ib, rotation, geometricNormal, flipForBackFace, !trustSourceNormals);
                Vector3 normalC = CameraVertexNormal(part, ic, rotation, geometricNormal, flipForBackFace, !trustSourceNormals);
                if (smooth is { Length: > 0 })
                {
                    normalA = RotateCorner(smooth[t], rotation, flipForBackFace);
                    normalB = RotateCorner(smooth[t + 1], rotation, flipForBackFace);
                    normalC = RotateCorner(smooth[t + 2], rotation, flipForBackFace);
                }
                bool useLighting = mode == PreviewRenderMode.Shaded || texturedLightingEnabled;
                Vector4[]? vertexColors = part.VertexColors;
                bool hasVertexColors = vertexColors?.Length == projected.Length;
                bool textured = texture is not null && part.Uvs.Length == projected.Length;
                Vector2 uvA = textured ? part.Uvs[ia] : default;
                Vector2 uvB = textured ? part.Uvs[ib] : default;
                Vector2 uvC = textured ? part.Uvs[ic] : default;
                Vector4 colorA = hasVertexColors ? vertexColors![ia] : Vector4.One;
                Vector4 colorB = hasVertexColors ? vertexColors![ib] : Vector4.One;
                Vector4 colorC = hasVertexColors ? vertexColors![ic] : Vector4.One;
                bool flatNormal = normalA == normalB && normalB == normalC;
                float flatShade = 1f;
                if (useLighting && flatNormal)
                {
                    if (hasVertexColors)
                    {
                        float key = Math.Max(0, Vector3.Dot(normalA, light));
                        float fill = Math.Max(0, Vector3.Dot(normalA, fillLight));
                        float upperFill = Math.Max(0, Vector3.Dot(normalA, upperFillLight));
                        flatShade = .35f + 1.05f * key + .65f * fill + .45f * upperFill;
                    }
                    else flatShade = .3f + .7f * Math.Max(0, Vector3.Dot(normalA, light));
                }

                float waStepX = (b.Y - c.Y) / area;
                float waStepY = (c.X - b.X) / area;
                float wbStepX = (c.Y - a.Y) / area;
                float wbStepY = (a.X - c.X) / area;
                float wcStepX = -waStepX - wbStepX;
                float wcStepY = -waStepY - wbStepY;
                float firstX = x0 + .5f, firstY = y0 + .5f;
                float waRow = Cross(b.X - firstX, b.Y - firstY, c.X - firstX, c.Y - firstY) / area;
                float wbRow = Cross(c.X - firstX, c.Y - firstY, a.X - firstX, a.Y - firstY) / area;
                float wcRow = 1 - waRow - wbRow;
                float zStepX = waStepX * a.Z + wbStepX * b.Z + wcStepX * c.Z;
                float zStepY = waStepY * a.Z + wbStepY * b.Z + wcStepY * c.Z;
                float zRow = waRow * a.Z + wbRow * b.Z + wcRow * c.Z;
                float uStepX = waStepX * uvA.X + wbStepX * uvB.X + wcStepX * uvC.X;
                float vStepX = waStepX * uvA.Y + wbStepX * uvB.Y + wcStepX * uvC.Y;
                float uStepY = waStepY * uvA.X + wbStepY * uvB.X + wcStepY * uvC.X;
                float vStepY = waStepY * uvA.Y + wbStepY * uvB.Y + wcStepY * uvC.Y;
                float uRow = waRow * uvA.X + wbRow * uvB.X + wcRow * uvC.X;
                float vRow = waRow * uvA.Y + wbRow * uvB.Y + wcRow * uvC.Y;
                float tintRStepX = waStepX * colorA.X + wbStepX * colorB.X + wcStepX * colorC.X;
                float tintGStepX = waStepX * colorA.Y + wbStepX * colorB.Y + wcStepX * colorC.Y;
                float tintBStepX = waStepX * colorA.Z + wbStepX * colorB.Z + wcStepX * colorC.Z;
                float tintRStepY = waStepY * colorA.X + wbStepY * colorB.X + wcStepY * colorC.X;
                float tintGStepY = waStepY * colorA.Y + wbStepY * colorB.Y + wcStepY * colorC.Y;
                float tintBStepY = waStepY * colorA.Z + wbStepY * colorB.Z + wcStepY * colorC.Z;
                float tintRRow = waRow * colorA.X + wbRow * colorB.X + wcRow * colorC.X;
                float tintGRow = waRow * colorA.Y + wbRow * colorB.Y + wcRow * colorC.Y;
                float tintBRow = waRow * colorA.Z + wbRow * colorB.Z + wcRow * colorC.Z;

                for (int y = y0; y <= y1; y++)
                {
                    if ((y & 31) == 0) token.ThrowIfCancellationRequested();
                    float wa = waRow, wb = wbRow, wc = wcRow;
                    float z = zRow, u = uRow, v = vRow;
                    float tintR = tintRRow, tintG = tintGRow, tintB = tintBRow;
                    int pixel = y * edge + x0;
                    for (int x = x0; x <= x1; x++, pixel++)
                    {
                        if (wa >= 0 && wb >= 0 && wc >= 0 && z > depth[pixel])
                        {
                            int r = 170, g = 178, bl = 190;
                            bool visible = true;
                            if (mode == PreviewRenderMode.Textured && textured)
                            {
                                if (!float.IsFinite(u) || !float.IsFinite(v)) visible = false;
                                else
                                {
                                    int tx = Math.Clamp((int)((u - MathF.Floor(u)) * texture!.Width), 0, texture.Width - 1);
                                    int ty = Math.Clamp((int)((v - MathF.Floor(v)) * texture.Height), 0, texture.Height - 1);
                                    int source = (ty * texture.Width + tx) * 4;
                                    byte textureAlpha = texture.Rgba[source + 3];
                                    if (blendUniformAlpha ? textureAlpha == 0 : textureAlpha < 128) visible = false;
                                    else
                                    {
                                        r = texture.Rgba[source]; g = texture.Rgba[source + 1]; bl = texture.Rgba[source + 2];
                                        if (hasVertexColors)
                                        {
                                            r = Math.Clamp((int)MathF.Round(r * Math.Clamp(tintR, 0, 1)), 0, 255);
                                            g = Math.Clamp((int)MathF.Round(g * Math.Clamp(tintG, 0, 1)), 0, 255);
                                            bl = Math.Clamp((int)MathF.Round(bl * Math.Clamp(tintB, 0, 1)), 0, 255);
                                        }
                                    }
                                }
                            }
                            else if (mode == PreviewRenderMode.Shaded) r = g = bl = 180;

                            if (visible)
                            {
                                float shade = 1f;
                                if (useLighting)
                                {
                                    if (flatNormal) shade = flatShade;
                                    else
                                    {
                                        Vector3 pixelNormal = wa * normalA + wb * normalB + wc * normalC;
                                        float pixelNormalLengthSquared = pixelNormal.LengthSquared();
                                        if (pixelNormalLengthSquared > 1e-12f)
                                            pixelNormal /= MathF.Sqrt(pixelNormalLengthSquared);
                                        else
                                            pixelNormal = normal;
                                        if (hasVertexColors)
                                        {
                                            float key = Math.Max(0, Vector3.Dot(pixelNormal, light));
                                            float fill = Math.Max(0, Vector3.Dot(pixelNormal, fillLight));
                                            float upperFill = Math.Max(0, Vector3.Dot(pixelNormal, upperFillLight));
                                            shade = .35f + 1.05f * key + .65f * fill + .45f * upperFill;
                                        }
                                        else shade = .3f + .7f * Math.Max(0, Vector3.Dot(pixelNormal, light));
                                    }
                                }
                                depth[pixel] = z;
                                int dest = pixel * 4;
                                int sourceR = Math.Clamp((int)MathF.Round(r * shade), 0, 255);
                                int sourceG = Math.Clamp((int)MathF.Round(g * shade), 0, 255);
                                int sourceB = Math.Clamp((int)MathF.Round(bl * shade), 0, 255);
                                if (blendUniformAlpha && mode == PreviewRenderMode.Textured)
                                {
                                    int alpha = uniformAlpha;
                                    int inverseAlpha = 255 - alpha;
                                    rgba[dest] = (byte)((sourceR * alpha + rgba[dest] * inverseAlpha + 127) / 255);
                                    rgba[dest + 1] = (byte)((sourceG * alpha + rgba[dest + 1] * inverseAlpha + 127) / 255);
                                    rgba[dest + 2] = (byte)((sourceB * alpha + rgba[dest + 2] * inverseAlpha + 127) / 255);
                                }
                                else
                                {
                                    rgba[dest] = (byte)sourceR;
                                    rgba[dest + 1] = (byte)sourceG;
                                    rgba[dest + 2] = (byte)sourceB;
                                }
                            }
                        }
                        wa += waStepX; wb += wbStepX; wc += wcStepX; z += zStepX;
                        u += uStepX; v += vStepX;
                        tintR += tintRStepX; tintG += tintGStepX; tintB += tintBStepX;
                    }
                    waRow += waStepY; wbRow += wbStepY; wcRow += wcStepY; zRow += zStepY;
                    uRow += uStepY; vRow += vStepY;
                    tintRRow += tintRStepY; tintGRow += tintGStepY; tintBRow += tintBStepY;
                }
            }
        }
        if (mode == PreviewRenderMode.Wireframe)
        {
            for (int partIndex = 0; partIndex < model.Parts.Length; partIndex++)
            {
                SurfacePart part = model.Parts[partIndex];
                Vector3[] partPositions = posedPositions[partIndex];
                if (!ModelSurfacePreviewVisibility.IsPartVisible(model, part.MaterialId, showHelpers, helpersOnly))
                    continue;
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
        if (showPartBounds)
            DrawPartBounds(rgba, edge, model, posedPositions, center, rotation, scale, offsetX, offsetY,
                showHelpers, helpersOnly, token);
        if (showSkeleton && model.Skeleton is { } skeleton)
        {
            var joints = DrawSkeleton(rgba, edge, skeleton, center, rotation, scale, offsetX, offsetY, token,
                previewBoneTransforms, highlightedBone);
            skeletonProjected?.Invoke(joints);
        }
        return rgba;
    }

    private static void DrawPartBounds(byte[] rgba, int edge, ModelSurface model, Vector3[][] posedPositions,
        Vector3 center, Matrix4x4 rotation, float scale, float offsetX, float offsetY,
        bool showHelpers, bool helpersOnly, CancellationToken token)
    {
        // These are per-part mesh AABBs in asset space. They help inspect model and helper geometry;
        // they are not the game's runtime collision volumes.
        ReadOnlySpan<(int A, int B)> edges =
        [
            (0, 1), (0, 2), (1, 3), (2, 3),
            (4, 5), (4, 6), (5, 7), (6, 7),
            (0, 4), (1, 5), (2, 6), (3, 7)
        ];
        Span<Vector3> projected = stackalloc Vector3[8];

        for (int partIndex = 0; partIndex < model.Parts.Length; partIndex++)
        {
            SurfacePart part = model.Parts[partIndex];
            if (!ModelSurfacePreviewVisibility.IsPartVisible(model, part.MaterialId, showHelpers, helpersOnly))
                continue;

            Vector3[] positions = posedPositions[partIndex];
            if (!ModelSurfacePreviewVisibility.TryGetPartBounds(part, positions, out Vector3 min, out Vector3 max))
                continue;
            token.ThrowIfCancellationRequested();

            for (int index = 0; index < projected.Length; index++)
            {
                Vector3 corner = new(
                    (index & 1) == 0 ? min.X : max.X,
                    (index & 2) == 0 ? min.Y : max.Y,
                    (index & 4) == 0 ? min.Z : max.Z);
                Vector3 p = Vector3.Transform(new Vector3(corner.X - center.X, corner.Z - center.Z,
                    -(corner.Y - center.Y)), rotation);
                projected[index] = new(edge / 2f + p.X * scale + offsetX * scale,
                    edge / 2f - p.Y * scale - offsetY * scale, p.Z);
            }

            foreach ((int a, int b) in edges)
                DrawLine(rgba, edge, projected[a], projected[b], 255, 72, 56, thick: true);
        }
    }

    private static Vector3[] DrawSkeleton(byte[] rgba, int edge, CharacterRig rig, Vector3 center, Matrix4x4 rotation,
        float scale, float offsetX, float offsetY, CancellationToken token, IReadOnlyList<Matrix4x4>? pose, int? highlightedBone)
    {
        var projected = new Vector3[rig.Bones.Count];
        for (int i = 0; i < projected.Length; i++)
        {
            Vector3 position = pose?.Count == projected.Length ? pose[i].Translation : rig.Bones[i].RestPosition;
            Vector3 p = position - center;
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

        if (highlightedBone is int selected && (uint)selected < (uint)projected.Length)
        {
            int parent = rig.Bones[selected].ParentIndex;
            if ((uint)parent < (uint)projected.Length)
                DrawLine(rgba, edge, projected[parent], projected[selected], 255, 255, 255, thick: true);
            DrawPoint(rgba, edge, projected[selected], 255, 255, 255);
        }
        return projected;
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

    // Some simple material textures encode opacity as one constant intermediate alpha value.
    // Treat that uniform alpha as material transparency rather than discarding every fragment
    // below the cutout threshold. Per-pixel alpha masks retain the existing cutout behavior,
    // since the model format does not expose the engine shader's blend mode.
    public static bool TryGetUniformIntermediateAlpha(SurfaceTexture texture, out byte alpha)
    {
        alpha = 255;
        long pixelCount = (long)texture.Width * texture.Height;
        if (pixelCount is < 1 or > 16_384 || texture.Rgba.Length != pixelCount * 4)
            return false;

        byte candidate = texture.Rgba[3];
        if (candidate is 0 or 255) return false;
        for (int offset = 7; offset < texture.Rgba.Length; offset += 4)
            if (texture.Rgba[offset] != candidate) return false;

        alpha = candidate;
        return true;
    }

    private static Vector3 RotateCorner(Vector3 normal, Matrix4x4 rotation, bool flip)
    {
        Vector3 camera = Vector3.TransformNormal(new Vector3(normal.X, normal.Z, -normal.Y), rotation);
        return flip ? -camera : camera;
    }

    private static Vector3 CameraVertexNormal(SurfacePart part, int index, Matrix4x4 rotation,
        Vector3 geometricNormal, bool flipForBackFace, bool alignWithGeometry = true)
    {
        Vector3 faceNormalTowardCamera = flipForBackFace ? -geometricNormal : geometricNormal;
        if (part.Normals is not { } normals || normals.Length != part.Positions.Length)
            return faceNormalTowardCamera;
        Vector3 source = normals[index];
        Vector3 camera = Vector3.TransformNormal(new Vector3(source.X, source.Z, -source.Y), rotation);
        float lengthSquared = camera.LengthSquared();
        if (!float.IsFinite(lengthSquared) || lengthSquared < 1e-12f)
            return faceNormalTowardCamera;
        camera /= MathF.Sqrt(lengthSquared);
        // Some triangle lists contain reversed faces. Keep parsed smooth normals consistent with
        // the face winding, then flip both together when showing the back side.
        if (alignWithGeometry && Vector3.Dot(camera, geometricNormal) < 0) camera = -camera;
        if (flipForBackFace) camera = -camera;
        return camera;
    }
}
