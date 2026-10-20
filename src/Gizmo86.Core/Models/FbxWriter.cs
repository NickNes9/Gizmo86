using System.Globalization;
using System.Numerics;
using System.Text;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Models;

/// <summary>How the game's own axes are presented to the importer.</summary>
public enum FbxAxisMode
{
    /// <summary>Positions and normals as the file stores them.</summary>
    AsStored,

    /// <summary>The game's Y-up axes turned into Blender's Z-up ones, in the direction the user
    /// asked for: game -Y becomes Blender +Z, so game +Y becomes Blender -Z and game +Z
    /// becomes Blender +Y. This is a proper rotation, so triangle winding does not need
    /// flipping.
    /// </summary>
    YupToZup
}

/// <summary>The presentation choices an FBX export offers, both of them user-visible.</summary>
/// <param name="Scale">
/// Multiplier applied to positions. The game's models are authored around one unit; FBX
/// treats a unit as one centimetre, so an unexported model arrives tiny. Ten is the default
/// because that is what the importer needs to sit at a usable size.
/// </param>
public sealed record FbxExportOptions(double Scale = 10.0, FbxAxisMode Axis = FbxAxisMode.YupToZup,
    bool FlipTextureV = true, bool OrientBonesForBlender = false)
{
    /// <summary>A texture coordinate as the importer expects it.</summary>
    /// <remarks>
    /// The game's UVs put V=0 at the top of the texture, which is what the in-app preview
    /// renders, while FBX has the origin at the bottom. Passing them through unchanged
    /// arrives upside down, so V is mirrored here. Flipping is the default because that
    /// is what an imported model needs; the switch exists for a pipeline that does its own.
    /// </remarks>
    public Vector2 Uv(Vector2 uv) => FlipTextureV ? new Vector2(uv.X, 1 - uv.Y) : uv;

    public Vector3 Position(Vector3 p) => Axis == FbxAxisMode.AsStored
        ? p * (float)Scale
        : new(p.X * (float)Scale, p.Z * (float)Scale, -p.Y * (float)Scale);

    public Vector3 Direction(Vector3 d) => Axis == FbxAxisMode.AsStored
        ? d
        : new(d.X, d.Z, -d.Y);
}
public sealed record FbxAnimationSource(AnimationClip Clip, AnimationClipChannelData Channels,
    CharacterRig SourceRig);

// FBX 7.4 ASCII writer. Meshes retain per-part skin bindings and may include native rig
// hierarchies and baked animation stacks. Textures remain PNG sidecars because binary FBX
// media embedding is not implemented.
public static class FbxWriter
{
    private const long FbxTicksPerSecond = 46_186_158_000;
    private const long RigRootId = 1_000_000_000;
    private const long RigBoneIdBase = 1_000_001_000;
    private const long RigAttributeIdBase = 1_000_002_000;
    private const long SkinObjectIdBase = 2_000_000_000;
    private const long AnimationObjectIdBase = 3_000_000_000;

    public static void Write(ModelSurface surface, string fbxPath, string texturesDirectory,
        FbxExportOptions? options = null, CharacterRig? rig = null,
        IReadOnlyList<FbxAnimationSource>? animations = null, Action<string>? note = null)
    {
        ArgumentNullException.ThrowIfNull(surface);
        options ??= new FbxExportOptions();
        if (options.Scale is <= 0 or > 1000) throw new ArgumentOutOfRangeException(nameof(options), "Scale must be between 0 and 1000.");
        if (surface.Parts.Length == 0) throw new InvalidDataException("A model export needs at least one part.");
        rig ??= surface.SourceSkeleton ?? surface.Skeleton;
        FbxRigData? rigData = null;
        if (rig is not null)
        {
            try { rigData = BuildRigData(surface, rig, options); }
            catch (InvalidDataException error)
            {
                note?.Invoke($"NOTE FBX skeleton/weights omitted for {surface.Name}: {error.Message}");
                rig = null;
            }
        }
        else if (surface.Parts.Any(part => part.Skinning is not null))
        {
            note?.Invoke($"NOTE FBX mesh {surface.Name} has skin palettes but no matching character rig; exported as static geometry.");
        }
        FbxAnimationExport[] animationExports = rig is null || animations is null || options.OrientBonesForBlender
            ? []
            : BuildAnimationExports(animations, rig, options, note);
        if (options.OrientBonesForBlender && animations is { Count: > 0 })
            note?.Invoke("NOTE Blender-oriented FBX skeleton is model-only; animation was omitted because its curves use the original bone orientation basis.");
        Directory.CreateDirectory(texturesDirectory);

        int texSeq = 0;
        var sb = new StringBuilder();
        // header
        sb.AppendLine("; FBX 7.4.0 project file");
        sb.AppendLine("; Created by Gizmo 86");
        sb.AppendLine();
        sb.AppendLine("FBXHeaderExtension:  {");
        sb.AppendLine("    FBXHeaderVersion: 1003");
        sb.AppendLine("    FBXVersion: 7400");
        sb.AppendLine("    CreationTimeStamp:  {");
        sb.AppendLine("        Version: 1000");
        sb.AppendLine($"        Year: {DateTime.UtcNow.Year}");
        sb.AppendLine($"        Month: {DateTime.UtcNow.Month}");
        sb.AppendLine($"        Day: {DateTime.UtcNow.Day}");
        sb.AppendLine($"        Hour: {DateTime.UtcNow.Hour}");
        sb.AppendLine($"        Minute: {DateTime.UtcNow.Minute}");
        sb.AppendLine($"        Second: {DateTime.UtcNow.Second}");
        sb.AppendLine("        Millisecond: 0");
        sb.AppendLine("    }");
        sb.AppendLine("    Creator: \"Gizmo 86\"");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("GlobalSettings:  {");
        sb.AppendLine("    Version: 1000");
        sb.AppendLine("    Properties70:  {");
        sb.AppendLine("        P: \"UpAxis\", \"int\", \"Integer\", \"\",1");
        sb.AppendLine("        P: \"UpAxisSign\", \"int\", \"Integer\", \"\",1");
        sb.AppendLine("        P: \"FrontAxis\", \"int\", \"Integer\", \"\",2");
        sb.AppendLine("        P: \"FrontAxisSign\", \"int\", \"Integer\", \"\",1");
        sb.AppendLine("        P: \"CoordAxis\", \"int\", \"Integer\", \"\",0");
        sb.AppendLine("        P: \"CoordAxisSign\", \"int\", \"Integer\", \"\",1");
        sb.AppendLine("        P: \"UnitScaleFactor\", \"double\", \"Number\", \"\",1");
        sb.AppendLine("        P: \"OriginalUnitScaleFactor\", \"double\", \"Number\", \"\",1");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("Documents:  {");
        sb.AppendLine("    Count: 1");
        sb.AppendLine("    Document: 100, \"\", \"Scene\" {");
        sb.AppendLine("        RootNode: 0");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("References:  {");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("Definitions:  {");
        sb.AppendLine("    Version: 100");
        List<(string Type, int Count)> objectTypes = BuildObjectTypeCounts(surface, rigData, animationExports);
        sb.AppendLine($"    Count: {objectTypes.Count}");
        foreach ((string type, int count) in objectTypes)
            sb.AppendLine($"    ObjectType: \"{type}\" {{\n        Count: {count}\n    }}");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("Objects:  {");

        var connections = new StringBuilder();
        var textureFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        // The parent carries the game's asset name and holds every part, so the imported
        // object is named after the asset rather than after an internal part id.
        string asset = Sanitize(string.IsNullOrWhiteSpace(surface.Name) ? "model" : surface.Name);
        long rootId = 100000;
        int id = 0;
        foreach (SurfacePart part in surface.Parts)
        {
            bool hasTexture = surface.Textures.TryGetValue(part.MaterialId, out SurfaceTexture? tex);
            string materialName = hasTexture ? Sanitize(tex!.Name) : $"material_{part.MaterialId:x8}";
            string name = surface.Parts.Length == 1 ? asset : $"{asset}_{id}";
            string geometryName = $"{asset}_geometry_{id}";
            long geomId = 200000 + id * 100;
            long modelId = geomId + 1;
            long materialId = geomId + 2;
            long textureId = geomId + 3;
            long videoId = geomId + 4;
            id++;

            // normals: flat face normals repeated per triangle vertex, per-polygon-vertex,
            // rotated with the positions so they still point out of the surface.
            var normals = new float[part.Triangles.Length * 3];
            var positions = new Vector3[part.Positions.Length];
            for (int i = 0; i < positions.Length; i++) positions[i] = options.Position(part.Positions[i]);
            // A trailing partial triangle cannot come from the reader, but a caller's own
            // surface could carry one, and reading past it is not a useful error.
            for (int t = 0; t + 2 < part.Triangles.Length; t += 3)
            {
                var a = positions[part.Triangles[t]];
                var b = positions[part.Triangles[t + 1]];
                var c = positions[part.Triangles[t + 2]];
                var n = Vector3.Cross(b - a, c - a);
                if (n.LengthSquared() > 0) n = Vector3.Normalize(options.Direction(n));
                for (int k = 0; k < 3; k++)
                {
                    normals[(t + k) * 3 + 0] = n.X;
                    normals[(t + k) * 3 + 1] = n.Y;
                    normals[(t + k) * 3 + 2] = n.Z;
                }
            }

            var uvs = new float[part.Uvs.Length * 2];
            for (int v = 0; v < part.Uvs.Length; v++)
            {
                Vector2 uv = options.Uv(part.Uvs[v]);
                uvs[v * 2] = uv.X;
                uvs[v * 2 + 1] = uv.Y;
            }

            sb.AppendLine($"    Geometry: {geomId}, \"Geometry::{geometryName}\", \"Mesh\" {{");
            sb.AppendLine("        GeometryVersion: 124");
            sb.Append("        Vertices: *").Append(part.Positions.Length * 3).AppendLine(" {");
            AppendArray(sb, "            ", Positions(positions));
            sb.AppendLine("        }");
            sb.Append("        PolygonVertexIndex: *").Append(part.Triangles.Length).AppendLine(" {");
            AppendArray(sb, "            ", PolygonIndices(part.Triangles));
            sb.AppendLine("        }");
            sb.AppendLine("        LayerElementNormal: 0 {");
            sb.AppendLine("            Version: 102");
            sb.AppendLine("            Name: \"\"");
            sb.AppendLine("            MappingInformationType: \"ByPolygonVertex\"");
            sb.AppendLine("            ReferenceInformationType: \"Direct\"");
            sb.Append("            Normals: *").Append(normals.Length).AppendLine(" {");
            AppendArray(sb, "                ", Normals(normals));
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine("        LayerElementUV: 0 {");
            sb.AppendLine("            Version: 101");
            sb.AppendLine("            Name: \"UVMap\"");
            sb.AppendLine("            MappingInformationType: \"ByPolygonVertex\"");
            sb.AppendLine("            ReferenceInformationType: \"IndexToDirect\"");
            // UV declares its SCALAR count, like Vertices: two numbers per pair. ufbx - the
            // parser behind Blender 4.5 and later - counts values, not elements, when it
            // parses an ASCII array of 64 values or more on a worker thread, so declaring
            // the pair count here fails with "Threaded ASCII parse error". Meshes smaller
            // than that threshold take the single-threaded path, which divides by the
            // element size and would accept either number, which is why a small test mesh
            // proves nothing here.
            sb.Append("            UV: *").Append(uvs.Length).AppendLine(" {");
            AppendArray(sb, "                ", Normals(uvs));
            sb.AppendLine("            }");
            sb.Append("            UVIndex: *").Append(part.Triangles.Length).AppendLine(" {");
            AppendArray(sb, "                ", PolygonIndices(part.Triangles, uvIndex: true));
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine("        LayerElementMaterial: 0 {");
            sb.AppendLine("            Version: 101");
            sb.AppendLine("            Name: \"\"");
            sb.AppendLine("            MappingInformationType: \"AllSame\"");
            sb.AppendLine("            ReferenceInformationType: \"IndexToDirect\"");
            sb.AppendLine("            Materials: *1 {");
            sb.AppendLine("                a: 0");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine("        Layer: 0 {");
            sb.AppendLine("            Version: 100");
            sb.AppendLine("            Name: \"\"");
            sb.AppendLine("            LayerElement:  {");
            sb.AppendLine("                Type: \"LayerElementNormal\"");
            sb.AppendLine("                TypedIndex: 0");
            sb.AppendLine("            }");
            sb.AppendLine("            LayerElement:  {");
            sb.AppendLine("                Type: \"LayerElementUV\"");
            sb.AppendLine("                TypedIndex: 0");
            sb.AppendLine("            }");
            sb.AppendLine("            LayerElement:  {");
            sb.AppendLine("                Type: \"LayerElementMaterial\"");
            sb.AppendLine("                TypedIndex: 0");
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine("    }");

            sb.AppendLine($"    Model: {modelId}, \"Model::{name}\", \"Mesh\" {{");
            sb.AppendLine("        Version: 232");
            sb.AppendLine("        Properties70:  {");
            sb.AppendLine("            P: \"InheritType\", \"enum\", \"\", \"\",1");
            sb.AppendLine("            P: \"Lcl Translation\", \"Vector3D\", \"Vector\", \"\",0,0,0");
            sb.AppendLine("            P: \"Lcl Rotation\", \"Vector3D\", \"Vector\", \"\",0,0,0");
            sb.AppendLine("            P: \"Lcl Scaling\", \"Vector3D\", \"Vector\", \"\",1,1,1");
            sb.AppendLine("            P: \"DefaultAttributeIndex\", \"int\", \"Integer\", \"\",0");
            sb.AppendLine("        }");
            sb.AppendLine("    }");

            sb.AppendLine($"    Material: {materialId}, \"Material::{materialName}\", \"\" {{");
            sb.AppendLine("        Version: 102");
            sb.AppendLine("        ShadingModel: \"lambert\"");
            sb.AppendLine("        MultiLayer: 0");
            sb.AppendLine("        Properties70:  {");
            sb.AppendLine("            P: \"ShadingModel\", \"KString\", \"\", \"\", \"lambert\"");
            sb.AppendLine("            P: \"DiffuseColor\", \"ColorRGB\", \"Color\", \"\",0.8,0.8,0.8");
            sb.AppendLine("            P: \"EmissiveColor\", \"ColorRGB\", \"Color\", \"\",0,0,0");
            sb.AppendLine("            P: \"AmbientColor\", \"ColorRGB\", \"Color\", \"\",0.2,0.2,0.2");
            sb.AppendLine("            P: \"Opacity\", \"double\", \"Number\", \"\",1");
            sb.AppendLine("        }");
            sb.AppendLine("    }");

            if (hasTexture)
            {
                string key = $"{tex!.Name}|{tex.Width}x{tex.Height}";
                if (!textureFiles.TryGetValue(key, out string? fileName))
                {
                    fileName = $"tex_{texSeq++:x8}_{Sanitize(tex.Name)}.png";
                    textureFiles[key] = fileName;
                    string texturePath = Path.Combine(texturesDirectory, fileName);
                    File.WriteAllBytes(texturePath, PngWriter.Encode(tex.Width, tex.Height, tex.Rgba));
                }
                sb.AppendLine($"    Texture: {textureId}, \"Texture::{materialName}\", \"\" {{");
                sb.AppendLine("        Type: \"TextureVideoClip\"");
                sb.AppendLine("        Version: 202");
                sb.AppendLine($"        TextureName: \"{tex.Name}\"");
                sb.AppendLine($"        Media: \"Video::{name}\"");
                sb.AppendLine($"        RelativeFilename: \"{Path.GetFileName(texturesDirectory)}/{fileName}\"");
                sb.AppendLine($"        FileName: \"{Path.GetFileName(texturesDirectory)}/{fileName}\"");
                sb.AppendLine("        Properties70:  {");
                sb.AppendLine("            P: \"UseMaterial\", \"bool\", \"\", \"\",1");
                sb.AppendLine("            P: \"UseMipMap\", \"bool\", \"\", \"\",0");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                sb.AppendLine($"    Video: {videoId}, \"Video::{materialName}\", \"Clip\" {{");
                sb.AppendLine("        Type: \"Clip\"");
                sb.AppendLine("        Properties70:  {");
                sb.AppendLine($"            P: \"Path\", \"KString\", \"XRefUrl\", \"\",\"{Path.GetFileName(texturesDirectory)}/{fileName}\"");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                connections.AppendLine($"    C: \"OP\", {textureId}, {materialId}, \"DiffuseColor\"");
                connections.AppendLine($"    C: \"OO\", {videoId}, {textureId}");
            }
            connections.AppendLine($"    C: \"OO\", {geomId}, {modelId}");
            connections.AppendLine($"    C: \"OO\", {modelId}, {rootId}");
            connections.AppendLine($"    C: \"OO\", {materialId}, {modelId}");
            rigData?.AppendPartSkin(sb, connections, id - 1, geomId);
        }

        sb.AppendLine($"    Model: {rootId}, \"Model::{asset}\", \"Null\" {{");
        sb.AppendLine("        Version: 232");
        sb.AppendLine("        Properties70:  {");
        sb.AppendLine("            P: \"InheritType\", \"enum\", \"\", \"\",1");
        sb.AppendLine("            P: \"Lcl Translation\", \"Vector3D\", \"Vector\", \"\",0,0,0");
        sb.AppendLine("            P: \"Lcl Rotation\", \"Vector3D\", \"Vector\", \"\",0,0,0");
        sb.AppendLine("            P: \"Lcl Scaling\", \"Vector3D\", \"Vector\", \"\",1,1,1");
        sb.AppendLine("        }");
        sb.AppendLine("    }");

        rigData?.AppendObjects(sb, connections, rootId);
        AppendAnimationObjects(sb, connections, animationExports, rigData);

        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("Connections:  {");
        sb.AppendLine($"    C: \"OO\", {rootId}, 0");
        sb.Append(connections);
        sb.AppendLine("}");
        sb.Append('\n');
        // LF, not the platform's CRLF: the SDK writes ASCII FBX with Unix line endings and a
        // strict importer has no reason to tolerate anything else.
        File.WriteAllText(fbxPath, sb.ToString().Replace("\r\n", "\n"));
    }

    private sealed record BoneTransform(Vector3 Translation, Vector3 EulerDegrees, Vector3 Scale,
        Quaternion Rotation);
    private sealed record FbxWeightedBone(int BoneIndex, int[] VertexIndices, float[] Weights, long ClusterId);
    private sealed record FbxPartSkin(long SkinId, IReadOnlyList<FbxWeightedBone> Clusters);
    private sealed record FbxRigBone(int Index, long ModelId, long AttributeId, int ParentIndex,
        Matrix4x4 BindModelTransform, BoneTransform LocalBind);
    private sealed record FbxAnimationProperty(string Property, Vector3[] Values);
    private sealed record FbxAnimationBone(int BoneIndex, IReadOnlyList<FbxAnimationProperty> Properties);
    private sealed record FbxAnimationExport(string Name, long StopTime, long[] Times,
        IReadOnlyList<FbxAnimationBone> Bones);

    private sealed class FbxRigData
    {
        public required CharacterRig Rig { get; init; }
        public required FbxRigBone[] Bones { get; init; }
        public required FbxPartSkin?[] PartSkins { get; init; }
        public int ClusterCount => PartSkins.Sum(skin => skin?.Clusters.Count ?? 0);
        public int SkinCount => PartSkins.Count(skin => skin is not null);

        public void AppendPartSkin(StringBuilder sb, StringBuilder connections, int partIndex, long geometryId)
        {
            if (PartSkins[partIndex] is not { } partSkin) return;
            sb.AppendLine($"    Deformer: {partSkin.SkinId}, \"Deformer::Skin_{partIndex}\", \"Skin\" {{");
            sb.AppendLine("        Version: 101");
            sb.AppendLine("        Link_DeformAcuracy: 50");
            sb.AppendLine("    }");
            connections.AppendLine($"    C: \"OO\", {partSkin.SkinId}, {geometryId}");
            foreach (FbxWeightedBone cluster in partSkin.Clusters)
            {
                string name = Escape(Rig.Bones[cluster.BoneIndex].Name);
                sb.AppendLine($"    Deformer: {cluster.ClusterId}, \"SubDeformer::{name}\", \"Cluster\" {{");
                sb.AppendLine("        Version: 100");
                sb.AppendLine("        UserData: \"\", \"\"");
                sb.AppendLine("        Indexes: *" + cluster.VertexIndices.Length + " {");
                AppendArray(sb, "            ", cluster.VertexIndices.Select(value => value.ToString(CultureInfo.InvariantCulture)));
                sb.AppendLine("        }");
                sb.AppendLine("        Weights: *" + cluster.Weights.Length + " {");
                AppendArray(sb, "            ", cluster.Weights.Select(F));
                sb.AppendLine("        }");
                sb.AppendLine("        Transform: *16 {");
                AppendArray(sb, "            ", MatrixValues(Matrix4x4.Identity));
                sb.AppendLine("        }");
                sb.AppendLine("        TransformLink: *16 {");
                AppendArray(sb, "            ", MatrixValues(Bones[cluster.BoneIndex].BindModelTransform));
                sb.AppendLine("        }");
                sb.AppendLine("        Mode: \"Normalize\"");
                sb.AppendLine("    }");
                connections.AppendLine($"    C: \"OO\", {cluster.ClusterId}, {partSkin.SkinId}");
                connections.AppendLine($"    C: \"OO\", {Bones[cluster.BoneIndex].ModelId}, {cluster.ClusterId}");
            }
        }

        public void AppendObjects(StringBuilder sb, StringBuilder connections, long assetRootId)
        {
            sb.AppendLine($"    Model: {RigRootId}, \"Model::{Escape(Rig.Name)}_skeleton\", \"Null\" {{");
            AppendModelProperties(sb, new BoneTransform(Vector3.Zero, Vector3.Zero, Vector3.One, Quaternion.Identity), includeDefaultAttribute: false);
            sb.AppendLine("    }");
            connections.AppendLine($"    C: \"OO\", {RigRootId}, {assetRootId}");

            foreach (FbxRigBone bone in Bones)
            {
                string name = Escape(Rig.Bones[bone.Index].Name);
                sb.AppendLine($"    Model: {bone.ModelId}, \"Model::{name}\", \"LimbNode\" {{");
                AppendModelProperties(sb, bone.LocalBind, includeDefaultAttribute: true);
                sb.AppendLine("    }");
                sb.AppendLine($"    NodeAttribute: {bone.AttributeId}, \"NodeAttribute::{name}\", \"LimbNode\" {{");
                sb.AppendLine("        TypeFlags: \"Skeleton\"");
                sb.AppendLine("        Properties70:  {");
                sb.AppendLine("            P: \"Size\", \"double\", \"Number\", \"\",1");
                sb.AppendLine("        }");
                sb.AppendLine("    }");

                long parentId = bone.ParentIndex < 0 ? RigRootId : Bones[bone.ParentIndex].ModelId;
                connections.AppendLine($"    C: \"OO\", {bone.ModelId}, {parentId}");
                connections.AppendLine($"    C: \"OO\", {bone.AttributeId}, {bone.ModelId}");
            }
        }
    }

    private static List<(string Type, int Count)> BuildObjectTypeCounts(ModelSurface surface,
        FbxRigData? rigData, IReadOnlyList<FbxAnimationExport> animations)
    {
        var types = new List<(string Type, int Count)>
        {
            ("Geometry", surface.Parts.Length),
            ("Model", surface.Parts.Length + 1 + (rigData is null ? 0 : rigData.Bones.Length + 1)),
            ("Material", surface.Parts.Length),
            ("Texture", surface.Parts.Count(part => surface.Textures.ContainsKey(part.MaterialId))),
            ("Video", surface.Parts.Count(part => surface.Textures.ContainsKey(part.MaterialId)))
        };
        if (rigData is not null)
        {
            types.Add(("NodeAttribute", rigData.Bones.Length));
            int deformers = rigData.SkinCount + rigData.ClusterCount;
            if (deformers > 0) types.Add(("Deformer", deformers));
        }
        if (animations.Count > 0)
        {
            types.Add(("AnimationStack", animations.Count));
            types.Add(("AnimationLayer", animations.Count));
            int curveNodes = animations.Sum(clip => clip.Bones.Sum(bone => bone.Properties.Count));
            int curves = curveNodes * 3;
            if (curveNodes > 0)
            {
                types.Add(("AnimationCurveNode", curveNodes));
                types.Add(("AnimationCurve", curves));
            }
        }
        return types;
    }

    private static FbxRigData BuildRigData(ModelSurface surface, CharacterRig rig, FbxExportOptions options)
    {
        if (rig.Bones.Count == 0) throw new InvalidDataException($"Rig '{rig.Name}' has no bones.");
        var globalTransforms = new Matrix4x4[rig.Bones.Count];
        var localBind = new BoneTransform[rig.Bones.Count];
        for (int i = 0; i < rig.Bones.Count; i++)
        {
            CharacterBone bone = rig.Bones[i];
            if (bone.Index != i || bone.ParentIndex < -1 || bone.ParentIndex >= rig.Bones.Count || bone.ParentIndex == i)
                throw new InvalidDataException($"Rig '{rig.Name}' has an invalid bone hierarchy at index {i}.");
            Quaternion rotation = Normalize(bone.RestRotation);
            globalTransforms[i] = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(bone.RestPosition);
        }
        ValidateParentCycles(rig);

        // Blender represents each bone along local +Y. The game's rest quaternions describe
        // game frames, which need not point that axis at a child. This opt-in static mode aims
        // the frames in FBX space and leaves all joint positions fixed.
        Matrix4x4[] exportedGlobals = globalTransforms.Select(matrix => ConvertMatrix(matrix, options)).ToArray();
        if (options.OrientBonesForBlender) AimBoneFramesAtChildren(rig, exportedGlobals);
        for (int i = 0; i < rig.Bones.Count; i++)
        {
            int parent = rig.Bones[i].ParentIndex;
            Matrix4x4 local = parent < 0
                ? exportedGlobals[i]
                : Matrix4x4.Invert(exportedGlobals[parent], out Matrix4x4 inverseParent)
                    ? exportedGlobals[i] * inverseParent
                    : throw new InvalidDataException($"Rig '{rig.Name}' has a singular parent transform for '{rig.Bones[i].Name}'.");
            localBind[i] = Decompose(local, rig.Name, rig.Bones[i].Name);
        }

        var bones = rig.Bones.Select((bone, index) => new FbxRigBone(index,
            RigBoneIdBase + index, RigAttributeIdBase + index, bone.ParentIndex,
            exportedGlobals[index], localBind[index])).ToArray();
        var partSkins = new FbxPartSkin?[surface.Parts.Length];
        for (int partIndex = 0; partIndex < surface.Parts.Length; partIndex++)
            partSkins[partIndex] = BuildPartSkin(surface.Parts[partIndex], partIndex, rig, bones);
        return new FbxRigData { Rig = rig, Bones = bones, PartSkins = partSkins };
    }

    internal static void AimBoneFramesAtChildren(CharacterRig rig, Matrix4x4[] globals)
    {
        for (int i = 0; i < rig.Bones.Count; i++)
        {
            CharacterBone bone = rig.Bones[i];
            if (bone.Children.Count == 0) continue;
            Vector3 direction = Vector3.Zero;
            foreach (int childIndex in bone.Children)
                direction += new Vector3(globals[childIndex].M41 - globals[i].M41,
                    globals[childIndex].M42 - globals[i].M42, globals[childIndex].M43 - globals[i].M43);
            if (direction.LengthSquared() < 1e-12f) continue;
            direction = Vector3.Normalize(direction);
            Quaternion current = Normalize(Quaternion.CreateFromRotationMatrix(globals[i]));
            Vector3 currentY = Vector3.Transform(Vector3.UnitY, current);
            Quaternion correction = RotationBetween(currentY, direction);
            Quaternion aimed = Normalize(correction * current);
            globals[i] = Matrix4x4.CreateFromQuaternion(aimed) *
                         Matrix4x4.CreateTranslation(globals[i].M41, globals[i].M42, globals[i].M43);
        }
    }

    private static Quaternion RotationBetween(Vector3 from, Vector3 to)
    {
        from = Vector3.Normalize(from);
        to = Vector3.Normalize(to);
        float dot = Math.Clamp(Vector3.Dot(from, to), -1f, 1f);
        if (dot > 1f - 1e-6f) return Quaternion.Identity;
        if (dot < -1f + 1e-6f)
        {
            Vector3 axis = Vector3.Cross(from, MathF.Abs(from.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ);
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.PI);
        }
        Vector3 cross = Vector3.Cross(from, to);
        return Quaternion.Normalize(new Quaternion(cross, 1f + dot));
    }

    private static FbxPartSkin? BuildPartSkin(SurfacePart part, int partIndex, CharacterRig rig,
        IReadOnlyList<FbxRigBone> bones)
    {
        if (part.Skinning is not { } skin) return null;
        if (skin.BonePalette.Length == 0) throw new InvalidDataException("A skinned part has an empty bone palette.");
        byte[]? weights = skin.VertexWeights;
        if (weights is not null && weights.Length != checked(part.Positions.Length * 4))
            throw new InvalidDataException("A skinned part has an invalid per-vertex weight count.");

        var vertexIndices = new Dictionary<int, List<int>>();
        var vertexWeights = new Dictionary<int, List<float>>();
        if (weights is null)
        {
            int bone = skin.BonePalette.FirstOrDefault(index => index >= 0 && index < rig.Bones.Count, -1);
            if (bone < 0)
                throw new InvalidDataException("A skinned part has no usable palette bone.");
            vertexIndices[bone] = Enumerable.Range(0, part.Positions.Length).ToList();
            vertexWeights[bone] = Enumerable.Repeat(1f, part.Positions.Length).ToList();
        }
        else
        {
            for (int vertex = 0; vertex < part.Positions.Length; vertex++)
            {
                int offset = vertex * 4;
                int total = weights[offset] + weights[offset + 1] + weights[offset + 2] + weights[offset + 3];
                if (total == 0) continue;
                var combined = new Dictionary<int, int>();
                for (int slot = 0; slot < 4; slot++)
                {
                    int amount = weights[offset + slot];
                    if (amount == 0) continue;
                    if (slot >= skin.BonePalette.Length)
                        throw new InvalidDataException($"Vertex {vertex} has weight for missing palette slot {slot}.");
                    int bone = skin.BonePalette[slot];
                    if (bone < 0 || bone >= rig.Bones.Count)
                        throw new InvalidDataException($"Skin palette slot {slot} references bone {bone}, but rig '{rig.Name}' has {rig.Bones.Count} bones.");
                    combined[bone] = combined.GetValueOrDefault(bone) + amount;
                }
                foreach ((int bone, int amount) in combined)
                {
                    if (!vertexIndices.TryGetValue(bone, out List<int>? indices))
                        vertexIndices.Add(bone, indices = []);
                    if (!vertexWeights.TryGetValue(bone, out List<float>? values))
                        vertexWeights.Add(bone, values = []);
                    indices.Add(vertex);
                    values.Add(amount / (float)total);
                }
            }
        }

        if (vertexIndices.Count == 0) return null;
        long skinId = SkinObjectIdBase + (long)partIndex * 1100;
        var clusters = vertexIndices.Keys.Order().Select(bone => new FbxWeightedBone(
            bone, vertexIndices[bone].ToArray(), vertexWeights[bone].ToArray(), skinId + 1 + bone)).ToArray();
        return new FbxPartSkin(skinId, clusters);
    }

    private static void ValidateParentCycles(CharacterRig rig)
    {
        var state = new byte[rig.Bones.Count];
        void Visit(int index)
        {
            if (state[index] == 2) return;
            if (state[index] == 1) throw new InvalidDataException($"Rig '{rig.Name}' contains a parent cycle at '{rig.Bones[index].Name}'.");
            state[index] = 1;
            int parent = rig.Bones[index].ParentIndex;
            if (parent >= 0) Visit(parent);
            state[index] = 2;
        }
        for (int index = 0; index < rig.Bones.Count; index++) Visit(index);
    }

    private static FbxAnimationExport[] BuildAnimationExports(IReadOnlyList<FbxAnimationSource> sources,
        CharacterRig targetRig, FbxExportOptions options, Action<string>? note)
    {
        var result = new List<FbxAnimationExport>();
        foreach (FbxAnimationSource source in sources)
        {
            if (source.Channels.Bones.Count != source.SourceRig.Bones.Count)
            {
                note?.Invoke($"SKIP FBX animation {source.Clip.Name}: {source.Channels.Bones.Count} channels do not match {source.SourceRig.Name} ({source.SourceRig.Bones.Count} bones).");
                continue;
            }
            if (!AnimationPoseSampler.HasAnimatedKeys(source.Channels)) continue;
            try
            {
                FbxAnimationExport? clip = BuildAnimationExport(source, targetRig, options);
                if (clip is not null) result.Add(clip);
            }
            catch (Exception error) when (error is InvalidDataException or ArgumentException or InvalidOperationException or OverflowException)
            {
                note?.Invoke($"SKIP FBX animation {source.Clip.Name}: {error.Message}");
            }
        }
        return result.ToArray();
    }

    private static FbxAnimationExport? BuildAnimationExport(FbxAnimationSource source, CharacterRig targetRig,
        FbxExportOptions options)
    {
        long span = Math.Max(1, AnimationPoseSampler.GetTickSpan(source.Channels));
        var tickSet = new SortedSet<long> { 0, span };
        foreach (AnimationBoneChannelValues bone in source.Channels.Bones)
        {
            if (bone.Rotation.CompressedTrack is AnimationQuaternionTrack rotation)
                foreach (AnimationQuaternionKey key in rotation.Keys)
                    if (key.TimeTicks is >= 0 && key.TimeTicks <= span) tickSet.Add(key.TimeTicks);
            if (bone.Scale.CompressedTrack is AnimationVectorTrack scale)
                foreach (AnimationVectorKey key in scale.Keys)
                    if (key.TimeTicks is >= 0 && key.TimeTicks <= span) tickSet.Add(key.TimeTicks);
            if (bone.Translation.CompressedTrack is AnimationVectorTrack translation)
                foreach (AnimationVectorKey key in translation.Keys)
                    if (key.TimeTicks is >= 0 && key.TimeTicks <= span) tickSet.Add(key.TimeTicks);
        }
        long[] sampleTicks = tickSet.ToArray();

        double duration = AnimationPoseSampler.GetDurationSeconds(source.Clip, source.Channels);
        long[] fbxTimes = sampleTicks.Select(tick => checked((long)Math.Round(
            duration * (tick / (double)span) * FbxTicksPerSecond))).ToArray();
        var perBone = Enumerable.Range(0, targetRig.Bones.Count).Select(_ => new List<BoneTransform>(sampleTicks.Length)).ToArray();
        foreach (long sampleTick in sampleTicks)
        {
            double normalized = sampleTick / (double)span;
            AnimationPoseSample pose = AnimationPoseSampler.Sample(source.Clip, source.Channels,
                source.SourceRig, targetRig, null, normalized);
            for (int boneIndex = 0; boneIndex < targetRig.Bones.Count; boneIndex++)
            {
                int parentIndex = targetRig.Bones[boneIndex].ParentIndex;
                Matrix4x4 global = pose.TargetBoneTransforms[boneIndex];
                Matrix4x4 local = parentIndex < 0
                    ? global
                    : Matrix4x4.Invert(pose.TargetBoneTransforms[parentIndex], out Matrix4x4 inverseParent)
                        ? global * inverseParent
                        : throw new InvalidDataException($"Animation '{source.Clip.Name}' has a singular parent pose at '{targetRig.Bones[parentIndex].Name}'.");
                perBone[boneIndex].Add(Decompose(ConvertMatrix(local, options), targetRig.Name,
                    targetRig.Bones[boneIndex].Name));
            }
        }

        var animationBones = new List<FbxAnimationBone>();
        for (int boneIndex = 0; boneIndex < targetRig.Bones.Count; boneIndex++)
        {
            BoneTransform bind = Decompose(ConvertMatrix(CreateLocalBind(targetRig, boneIndex), options),
                targetRig.Name, targetRig.Bones[boneIndex].Name);
            BoneTransform[] samples = perBone[boneIndex].ToArray();
            Vector3[] eulers = Unwrap(samples.Select(sample => sample.EulerDegrees).ToArray());
            var properties = new List<FbxAnimationProperty>();
            if (Differs(samples.Select(sample => sample.Translation), bind.Translation))
                properties.Add(new("Lcl Translation", samples.Select(sample => sample.Translation).ToArray()));
            if (samples.Any(sample => MathF.Abs(Quaternion.Dot(sample.Rotation, bind.Rotation)) < .99999f))
                properties.Add(new("Lcl Rotation", eulers));
            if (Differs(samples.Select(sample => sample.Scale), bind.Scale))
                properties.Add(new("Lcl Scaling", samples.Select(sample => sample.Scale).ToArray()));
            if (properties.Count > 0) animationBones.Add(new(boneIndex, properties));
        }

        return animationBones.Count == 0
            ? null
            : new(source.Clip.Name, fbxTimes[^1], fbxTimes, animationBones);
    }

    private static Matrix4x4 CreateLocalBind(CharacterRig rig, int boneIndex)
    {
        CharacterBone bone = rig.Bones[boneIndex];
        Matrix4x4 global = Matrix4x4.CreateFromQuaternion(Normalize(bone.RestRotation)) *
                           Matrix4x4.CreateTranslation(bone.RestPosition);
        if (bone.ParentIndex < 0) return global;
        CharacterBone parent = rig.Bones[bone.ParentIndex];
        Matrix4x4 parentGlobal = Matrix4x4.CreateFromQuaternion(Normalize(parent.RestRotation)) *
                                 Matrix4x4.CreateTranslation(parent.RestPosition);
        if (!Matrix4x4.Invert(parentGlobal, out Matrix4x4 inverse))
            throw new InvalidDataException($"Rig '{rig.Name}' has a singular bind transform for '{parent.Name}'.");
        return global * inverse;
    }

    private static void AppendAnimationObjects(StringBuilder sb, StringBuilder connections,
        IReadOnlyList<FbxAnimationExport> animations, FbxRigData? rigData)
    {
        if (animations.Count == 0 || rigData is null) return;
        long nextId = AnimationObjectIdBase;
        foreach (FbxAnimationExport animation in animations)
        {
            long stackId = nextId++;
            long layerId = nextId++;
            string name = Escape(animation.Name);
            sb.AppendLine($"    AnimationStack: {stackId}, \"AnimStack::{name}\", \"\" {{");
            sb.AppendLine("        Properties70:  {");
            sb.AppendLine("            P: \"LocalStart\", \"KTime\", \"Time\", \"\",0");
            sb.AppendLine($"            P: \"LocalStop\", \"KTime\", \"Time\", \"\",{animation.StopTime.ToString(CultureInfo.InvariantCulture)}");
            sb.AppendLine("            P: \"ReferenceStart\", \"KTime\", \"Time\", \"\",0");
            sb.AppendLine($"            P: \"ReferenceStop\", \"KTime\", \"Time\", \"\",{animation.StopTime.ToString(CultureInfo.InvariantCulture)}");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine($"    AnimationLayer: {layerId}, \"AnimLayer::BaseLayer_{name}\", \"\" {{");
            sb.AppendLine("        Version: 100");
            sb.AppendLine("        Weight: 100");
            sb.AppendLine("        Mute: 0");
            sb.AppendLine("        Solo: 0");
            sb.AppendLine("        Lock: 0");
            sb.AppendLine("        BlendMode: 0");
            sb.AppendLine("    }");
            connections.AppendLine($"    C: \"OO\", {layerId}, {stackId}");

            foreach (FbxAnimationBone bone in animation.Bones)
            foreach (FbxAnimationProperty property in bone.Properties)
            {
                long nodeId = nextId++;
                string propertyName = property.Property;
                float firstX = Component(property.Values[0], 0);
                float firstY = Component(property.Values[0], 1);
                float firstZ = Component(property.Values[0], 2);
                sb.AppendLine($"    AnimationCurveNode: {nodeId}, \"AnimCurveNode::{propertyName}\", \"\" {{");
                sb.AppendLine("        Properties70:  {");
                sb.AppendLine($"            P: \"d|X\", \"Number\", \"\", \"A\",{F(firstX)}");
                sb.AppendLine($"            P: \"d|Y\", \"Number\", \"\", \"A\",{F(firstY)}");
                sb.AppendLine($"            P: \"d|Z\", \"Number\", \"\", \"A\",{F(firstZ)}");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                connections.AppendLine($"    C: \"OO\", {nodeId}, {layerId}");
                connections.AppendLine($"    C: \"OP\", {nodeId}, {rigData.Bones[bone.BoneIndex].ModelId}, \"{propertyName}\"");
                foreach ((string componentName, int componentIndex) in new[] { ("X", 0), ("Y", 1), ("Z", 2) })
                {
                    long curveId = nextId++;
                    float[] values = property.Values.Select(value => Component(value, componentIndex)).ToArray();
                    AppendAnimationCurve(sb, curveId, values, animation.Times);
                    connections.AppendLine($"    C: \"OP\", {curveId}, {nodeId}, \"d|{componentName}\"");
                }
            }
        }
    }

    private static void AppendAnimationCurve(StringBuilder sb, long id, IReadOnlyList<float> values,
        IReadOnlyList<long> times)
    {
        sb.AppendLine($"    AnimationCurve: {id}, \"AnimCurve::\", \"\" {{");
        sb.AppendLine($"        Default: {F(values[0])}");
        sb.AppendLine("        KeyVer: 4008");
        sb.AppendLine($"        KeyTime: *{times.Count} {{");
        AppendArray(sb, "            ", times.Select(time => time.ToString(CultureInfo.InvariantCulture)));
        sb.AppendLine("        }");
        sb.AppendLine($"        KeyValueFloat: *{values.Count} {{");
        AppendArray(sb, "            ", values.Select(F));
        sb.AppendLine("        }");
        sb.AppendLine($"        KeyAttrFlags: *{values.Count} {{");
        AppendArray(sb, "            ", Enumerable.Repeat("4", values.Count));
        sb.AppendLine("        }");
        sb.AppendLine($"        KeyAttrDataFloat: *{values.Count * 4} {{");
        AppendArray(sb, "            ", Enumerable.Repeat("0", values.Count * 4));
        sb.AppendLine("        }");
        sb.AppendLine($"        KeyAttrRefCount: *{values.Count} {{");
        AppendArray(sb, "            ", Enumerable.Repeat("1", values.Count));
        sb.AppendLine("        }");
        sb.AppendLine("    }");
    }

    private static Vector3[] Unwrap(Vector3[] values)
    {
        for (int i = 1; i < values.Length; i++)
        {
            Vector3 current = values[i];
            Vector3 previous = values[i - 1];
            values[i] = new(UnwrapAngle(current.X, previous.X),
                UnwrapAngle(current.Y, previous.Y),
                UnwrapAngle(current.Z, previous.Z));
        }
        return values;
    }

    private static float UnwrapAngle(float value, float previous)
    {
        while (value - previous > 180) value -= 360;
        while (value - previous < -180) value += 360;
        return value;
    }

    private static bool Differs(IEnumerable<Vector3> values, Vector3 reference) =>
        values.Any(value => Vector3.DistanceSquared(value, reference) > 1e-8f);

    private static void AppendModelProperties(StringBuilder sb, BoneTransform transform, bool includeDefaultAttribute)
    {
        sb.AppendLine("        Version: 232");
        sb.AppendLine("        Properties70:  {");
        sb.AppendLine("            P: \"InheritType\", \"enum\", \"\", \"\",1");
        sb.AppendLine($"            P: \"Lcl Translation\", \"Vector3D\", \"Vector\", \"\",{F(transform.Translation.X)},{F(transform.Translation.Y)},{F(transform.Translation.Z)}");
        sb.AppendLine($"            P: \"Lcl Rotation\", \"Vector3D\", \"Vector\", \"\",{F(transform.EulerDegrees.X)},{F(transform.EulerDegrees.Y)},{F(transform.EulerDegrees.Z)}");
        sb.AppendLine($"            P: \"Lcl Scaling\", \"Vector3D\", \"Vector\", \"\",{F(transform.Scale.X)},{F(transform.Scale.Y)},{F(transform.Scale.Z)}");
        if (includeDefaultAttribute)
            sb.AppendLine("            P: \"DefaultAttributeIndex\", \"int\", \"Integer\", \"\",0");
        sb.AppendLine("        }");
    }

    private static Matrix4x4 ConvertMatrix(Matrix4x4 matrix, FbxExportOptions options)
    {
        if (options.Axis == FbxAxisMode.YupToZup)
        {
            Matrix4x4 basis = Matrix4x4.CreateRotationX(-MathF.PI / 2);
            if (!Matrix4x4.Invert(basis, out Matrix4x4 inverseBasis))
                throw new InvalidDataException("Could not invert the FBX axis conversion.");
            matrix = inverseBasis * matrix * basis;
        }
        matrix.M41 *= (float)options.Scale;
        matrix.M42 *= (float)options.Scale;
        matrix.M43 *= (float)options.Scale;
        return matrix;
    }

    private static BoneTransform Decompose(Matrix4x4 matrix, string rigName, string boneName)
    {
        if (!Matrix4x4.Decompose(matrix, out Vector3 scale, out Quaternion rotation, out Vector3 translation) ||
            !Finite(scale) || !Finite(translation))
            throw new InvalidDataException($"Could not decompose rig '{rigName}' bone '{boneName}'.");
        rotation = Normalize(rotation);
        Matrix4x4 m = Matrix4x4.CreateFromQuaternion(rotation);
        float y = MathF.Asin(Math.Clamp(-m.M13, -1f, 1f));
        float cosineY = MathF.Cos(y);
        float x, z;
        if (MathF.Abs(cosineY) > 1e-5f)
        {
            x = MathF.Atan2(m.M23, m.M33);
            z = MathF.Atan2(m.M12, m.M11);
        }
        else
        {
            x = MathF.Atan2(-m.M32, m.M22);
            z = 0;
        }
        const float radiansToDegrees = 180f / MathF.PI;
        return new(translation, new(x * radiansToDegrees, y * radiansToDegrees, z * radiansToDegrees),
            scale, rotation);
    }

    private static Quaternion Normalize(Quaternion value)
    {
        float lengthSquared = value.LengthSquared();
        return float.IsFinite(lengthSquared) && lengthSquared > 1e-12f
            ? Quaternion.Normalize(value)
            : Quaternion.Identity;
    }

    private static bool Finite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static IEnumerable<string> MatrixValues(Matrix4x4 matrix) =>
    [
        F(matrix.M11), F(matrix.M12), F(matrix.M13), F(matrix.M14),
        F(matrix.M21), F(matrix.M22), F(matrix.M23), F(matrix.M24),
        F(matrix.M31), F(matrix.M32), F(matrix.M33), F(matrix.M34),
        F(matrix.M41), F(matrix.M42), F(matrix.M43), F(matrix.M44)
    ];

    private static float Component(Vector3 value, int component) => component switch
    {
        0 => value.X,
        1 => value.Y,
        2 => value.Z,
        _ => throw new ArgumentOutOfRangeException(nameof(component))
    };

    private static string Escape(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\"", "\\\"", StringComparison.Ordinal);

    private static string Sanitize(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray());
    }

    private static IEnumerable<string> Positions(Vector3[] positions)
    {
        foreach (Vector3 p in positions)
        {
            yield return F(p.X);
            yield return F(p.Y);
            yield return F(p.Z);
        }
    }

    private static IEnumerable<string> Normals(float[] values)
    {
        foreach (float value in values) yield return F(value);
    }

    // FBX encodes the last index of each polygon as its bitwise complement; UVIndex is the
    // per-polygon-vertex list and carries plain indices.
    private static IEnumerable<string> PolygonIndices(int[] triangles, bool uvIndex = false)
    {
        if (uvIndex)
        {
            foreach (int t in triangles) yield return t.ToString(CultureInfo.InvariantCulture);
            yield break;
        }
        for (int t = 0; t + 2 < triangles.Length; t += 3)
        {
            yield return triangles[t].ToString(CultureInfo.InvariantCulture);
            yield return triangles[t + 1].ToString(CultureInfo.InvariantCulture);
            yield return (~triangles[t + 2]).ToString(CultureInfo.InvariantCulture);
        }
    }

    private static string F(float value) =>
        // Round-trip exact, and never a locale comma: an exponent is fine, NaN is not allowed
        // to reach a file, and -0 is legal but pointless.
        value.ToString("R", CultureInfo.InvariantCulture);

    // Wraps the array across lines. Blender's FBX ASCII tokenizer reads into a fixed token
    // buffer, so a mesh whose vertices all sit on one line (a 1,125-value array is ~12 KB)
    // fails with "Threaded ASCII parse error" while streaming parsers such as Assimp accept
    // it. Twelve values per line keeps every token far below that buffer, and newlines are
    // ordinary whitespace inside an ASCII array.
    private static void AppendArray(StringBuilder sb, string indent, IEnumerable<string> values, int perLine = 12)
    {
        int written = 0;
        foreach (string value in values)
        {
            if (written == 0) sb.Append(indent).Append("a: ");
            else if (written % perLine == 0) sb.Append(',').Append('\n').Append(indent);
            else sb.Append(',');
            sb.Append(value);
            written++;
        }
        if (written == 0) sb.Append(indent).Append("a: ");
        sb.Append('\n');
    }
}
