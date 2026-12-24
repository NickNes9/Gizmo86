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

    /// <summary>Applies the legacy axis transform (x, y, z) -> (x, z, -y). The inspected PC
    /// character data is Z-up, so the serialized FBX content becomes Y-up; the mode name is
    /// retained for compatibility with existing settings and CLI arguments. This is a proper
    /// rotation, so triangle winding does not need flipping.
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
    bool FlipTextureV = true, bool OrientBonesForBlender = true)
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
    private const long BindPoseObjectId = 4_000_000_000;
    private const long MaxAnimationTrackKeysPerClip = 250_000;
    private const long MaxAnimationPoseWorkPerClip = 250_000;

    public static void Write(ModelSurface surface, string fbxPath, string texturesDirectory,
        FbxExportOptions? options = null, CharacterRig? rig = null,
        IEnumerable<FbxAnimationSource>? animations = null, Action<string>? note = null)
    {
        ArgumentNullException.ThrowIfNull(surface);
        options ??= new FbxExportOptions();
        if (options.Scale is <= 0 or > 1000) throw new ArgumentOutOfRangeException(nameof(options), "Scale must be between 0 and 1000.");
        rig ??= surface.SourceSkeleton ?? surface.Skeleton;
        if (surface.Parts.Length == 0 && rig is null)
            throw new InvalidDataException("An FBX export needs mesh parts or a character rig.");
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
        if (surface.Parts.Length == 0 && rigData is null)
            throw new InvalidDataException("A geometry-free FBX export needs a valid character rig.");
        using FbxAnimationSpool? animationSpool = rigData is null || animations is null
            ? null
            : BuildAnimationSpool(animations, rigData, options, note);
        Directory.CreateDirectory(texturesDirectory);

        int texSeq = 0;
        using var sb = new FbxTextWriter(fbxPath);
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
        // GlobalSettings must describe the coordinates already written into mesh and rig data.
        // The inspected PC data is +Z-up / -Y-front. The legacy transform maps +Z to +Y
        // and -Y to +Z, so its serialized result is +Y-up / +Z-front.
        bool transformedToYUp = options.Axis == FbxAxisMode.YupToZup;
        int upAxis = transformedToYUp ? 1 : 2; // FBX ASCII axis indices are X=0, Y=1, Z=2.
        int frontAxis = transformedToYUp ? 2 : 1;
        int frontAxisSign = transformedToYUp ? 1 : -1;
        sb.AppendLine("GlobalSettings:  {");
        sb.AppendLine("    Version: 1000");
        sb.AppendLine("    Properties70:  {");
        sb.AppendLine($"        P: \"UpAxis\", \"int\", \"Integer\", \"\",{upAxis}");
        sb.AppendLine("        P: \"UpAxisSign\", \"int\", \"Integer\", \"\",1");
        sb.AppendLine($"        P: \"FrontAxis\", \"int\", \"Integer\", \"\",{frontAxis}");
        sb.AppendLine($"        P: \"FrontAxisSign\", \"int\", \"Integer\", \"\",{frontAxisSign}");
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
        List<(string Type, int Count)> objectTypes = BuildObjectTypeCounts(surface, rigData, animationSpool);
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

            // FBX normals and colors are emitted per polygon vertex, expanded from the
            // source per-vertex data when it exists.
            var normals = new float[part.Triangles.Length * 3];
            var positions = new Vector3[part.Positions.Length];
            for (int i = 0; i < positions.Length; i++) positions[i] = options.Position(part.Positions[i]);
            Vector3[]? sourceNormals = part.Normals;
            Vector4[]? sourceColors = part.VertexColors;
            bool hasVertexNormals = sourceNormals?.Length == part.Positions.Length;
            bool hasVertexColors = sourceColors?.Length == part.Positions.Length;
            float[]? vertexColors = hasVertexColors ? new float[part.Triangles.Length * 4] : null;
            // A trailing partial triangle cannot come from the reader, but a caller's own
            // surface could carry one, and reading past it is not a useful error.
            for (int t = 0; t + 2 < part.Triangles.Length; t += 3)
            {
                var a = positions[part.Triangles[t]];
                var b = positions[part.Triangles[t + 1]];
                var c = positions[part.Triangles[t + 2]];
                var n = Vector3.Cross(b - a, c - a);
                if (n.LengthSquared() > 0) n = Vector3.Normalize(n);
                for (int k = 0; k < 3; k++)
                {
                    int vertex = part.Triangles[t + k];
                    Vector3 cornerNormal = n;
                    if (hasVertexNormals)
                    {
                        cornerNormal = options.Direction(sourceNormals![vertex]);
                        if (cornerNormal.LengthSquared() > 1e-12f)
                            cornerNormal = Vector3.Normalize(cornerNormal);
                        else
                            cornerNormal = n;
                    }
                    normals[(t + k) * 3 + 0] = cornerNormal.X;
                    normals[(t + k) * 3 + 1] = cornerNormal.Y;
                    normals[(t + k) * 3 + 2] = cornerNormal.Z;
                    if (vertexColors is not null)
                    {
                        Vector4 color = sourceColors![vertex];
                        int colorIndex = (t + k) * 4;
                        vertexColors[colorIndex + 0] = Math.Clamp(color.X, 0, 1);
                        vertexColors[colorIndex + 1] = Math.Clamp(color.Y, 0, 1);
                        vertexColors[colorIndex + 2] = Math.Clamp(color.Z, 0, 1);
                        vertexColors[colorIndex + 3] = Math.Clamp(color.W, 0, 1);
                    }
                }
            }

            bool hasUvs = part.Uvs.Length > 0 && part.Uvs.Length == part.Positions.Length;
            var uvs = new float[hasUvs ? part.Uvs.Length * 2 : 0];
            for (int v = 0; hasUvs && v < part.Uvs.Length; v++)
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
            if (vertexColors is not null)
            {
                sb.AppendLine("        LayerElementColor: 0 {");
                sb.AppendLine("            Version: 101");
                sb.AppendLine("            Name: \"Color\"");
                sb.AppendLine("            MappingInformationType: \"ByPolygonVertex\"");
                sb.AppendLine("            ReferenceInformationType: \"Direct\"");
                sb.Append("            Colors: *").Append(vertexColors.Length).AppendLine(" {");
                AppendArray(sb, "                ", Normals(vertexColors));
                sb.AppendLine("            }");
                sb.AppendLine("        }");
            }
            if (hasUvs)
            {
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
            }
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
            if (vertexColors is not null)
            {
                sb.AppendLine("            LayerElement:  {");
                sb.AppendLine("                Type: \"LayerElementColor\"");
                sb.AppendLine("                TypedIndex: 0");
                sb.AppendLine("            }");
            }
            if (hasUvs)
            {
                sb.AppendLine("            LayerElement:  {");
                sb.AppendLine("                Type: \"LayerElementUV\"");
                sb.AppendLine("                TypedIndex: 0");
                sb.AppendLine("            }");
            }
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
        animationSpool?.AppendObjects(sb);
        var bindPoseConnections = new StringBuilder();
        rigData?.AppendBindPose(sb, bindPoseConnections, rootId);

        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("Connections:  {");
        sb.AppendLine($"    C: \"OO\", {rootId}, 0");
        sb.Append(connections);
        animationSpool?.AppendConnections(sb);
        sb.Append(bindPoseConnections);
        sb.AppendLine("}");
        sb.Append('\n');
        // LF, not the platform's CRLF: the SDK writes ASCII FBX with Unix line endings and a
        // strict importer has no reason to tolerate anything else.
        sb.Complete();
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

    private sealed class FbxAnimationSpool : IDisposable
    {
        private readonly string _directory;
        public string ObjectsPath { get; }
        public string ConnectionsPath { get; }
        public int AnimationCount { get; private set; }
        public int CurveNodeCount { get; private set; }

        public FbxAnimationSpool()
        {
            _directory = Path.Combine(Path.GetTempPath(), "gizmo86-fbx-animation-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            ObjectsPath = Path.Combine(_directory, "objects.fbxpart");
            ConnectionsPath = Path.Combine(_directory, "connections.fbxpart");
        }

        public void Record(FbxAnimationExport animation)
        {
            AnimationCount = checked(AnimationCount + 1);
            CurveNodeCount = checked(CurveNodeCount + animation.Bones.Sum(bone => bone.Properties.Count));
        }

        public void AppendObjects(FbxTextWriter writer) => writer.AppendFileContents(ObjectsPath);
        public void AppendConnections(FbxTextWriter writer) => writer.AppendFileContents(ConnectionsPath);

        public void Dispose()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
        }
    }

    private sealed class FbxRigData
    {
        public required CharacterRig Rig { get; init; }
        public required FbxRigBone[] Bones { get; init; }
        public required Matrix4x4[] BoneFrameCorrections { get; init; }
        public required FbxPartSkin?[] PartSkins { get; init; }
        public int ClusterCount => PartSkins.Sum(skin => skin?.Clusters.Count ?? 0);
        public int SkinCount => PartSkins.Count(skin => skin is not null);

        public void AppendPartSkin(FbxTextWriter sb, StringBuilder connections, int partIndex, long geometryId)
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

        public void AppendObjects(FbxTextWriter sb, StringBuilder connections, long assetRootId)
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

        public void AppendBindPose(FbxTextWriter sb, StringBuilder connections, long assetRootId)
        {
            if (SkinCount == 0) return;

            // FBX bind poses store the global bind matrix of each skinned geometry node,
            // each cluster link, and every ancestor needed to evaluate those links.
            var poseNodes = new List<(long NodeId, Matrix4x4 GlobalTransform)>
            {
                (0, Matrix4x4.Identity),
                (assetRootId, Matrix4x4.Identity),
                (RigRootId, Matrix4x4.Identity)
            };
            for (int partIndex = 0; partIndex < PartSkins.Length; partIndex++)
            {
                if (PartSkins[partIndex] is not null)
                    poseNodes.Add((200_001L + partIndex * 100L, Matrix4x4.Identity));
            }
            foreach (FbxRigBone bone in Bones)
                poseNodes.Add((bone.ModelId, bone.BindModelTransform));

            sb.AppendLine($"    Pose: {BindPoseObjectId}, \"Pose::{Escape(Rig.Name)}_bindPose\", \"BindPose\" {{");
            sb.AppendLine("        Type: \"BindPose\"");
            sb.AppendLine("        Version: 100");
            sb.AppendLine($"        NbPoseNodes: {poseNodes.Count}");
            foreach ((long nodeId, Matrix4x4 globalTransform) in poseNodes)
            {
                sb.AppendLine("        PoseNode: {");
                sb.AppendLine($"            Node: {nodeId}");
                sb.AppendLine("            Matrix: *16 {");
                AppendArray(sb, "                ", MatrixValues(globalTransform));
                sb.AppendLine("            }");
                sb.AppendLine("        }");
            }
            sb.AppendLine("    }");
            connections.AppendLine($"    C: \"OO\", {BindPoseObjectId}, 0");
        }
    }

    private static List<(string Type, int Count)> BuildObjectTypeCounts(ModelSurface surface,
        FbxRigData? rigData, FbxAnimationSpool? animations)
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
            if (rigData.SkinCount > 0) types.Add(("Pose", 1));
        }
        if (animations is { AnimationCount: > 0 })
        {
            types.Add(("AnimationStack", animations.AnimationCount));
            types.Add(("AnimationLayer", animations.AnimationCount));
            int curves = checked(animations.CurveNodeCount * 3);
            if (animations.CurveNodeCount > 0)
            {
                types.Add(("AnimationCurveNode", animations.CurveNodeCount));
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

        // Blender represents each bone along local +Y. Preserve the unmodified FBX-space bind
        // frames so the same per-bone correction can be applied to every sampled animation pose.
        Matrix4x4[] originalExportedGlobals = globalTransforms
            .Select(matrix => ConvertMatrix(matrix, options)).ToArray();
        Matrix4x4[] exportedGlobals = originalExportedGlobals.ToArray();
        if (options.OrientBonesForBlender) AimBoneFramesAtChildren(rig, exportedGlobals);
        var boneFrameCorrections = new Matrix4x4[rig.Bones.Count];
        for (int i = 0; i < rig.Bones.Count; i++)
        {
            if (options.OrientBonesForBlender)
            {
                if (!Matrix4x4.Invert(originalExportedGlobals[i], out Matrix4x4 inverseOriginal))
                    throw new InvalidDataException($"Rig '{rig.Name}' has a singular bind transform for '{rig.Bones[i].Name}'.");
                // System.Numerics uses row-vector transforms. For original bind G, adjusted bind
                // A, and posed global P, applying (A * inverse(G)) * P keeps the skinned result
                // invariant: inverse(A) * (A * inverse(G) * P) == inverse(G) * P.
                boneFrameCorrections[i] = exportedGlobals[i] * inverseOriginal;
            }
            else
            {
                boneFrameCorrections[i] = Matrix4x4.Identity;
            }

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
        return new FbxRigData
        {
            Rig = rig,
            Bones = bones,
            BoneFrameCorrections = boneFrameCorrections,
            PartSkins = partSkins
        };
    }

    internal static void AimBoneFramesAtChildren(CharacterRig rig, Matrix4x4[] globals)
    {
        for (int i = 0; i < rig.Bones.Count; i++)
        {
            CharacterBone bone = rig.Bones[i];
            if (bone.Children.Count == 0) continue;

            Vector3 position = new(globals[i].M41, globals[i].M42, globals[i].M43);
            Quaternion current = Normalize(Quaternion.CreateFromRotationMatrix(globals[i]));
            Vector3 axisHint = Vector3.Transform(Vector3.UnitY, current);
            if (bone.ParentIndex >= 0)
            {
                Matrix4x4 parent = globals[bone.ParentIndex];
                Vector3 parentPosition = new(parent.M41, parent.M42, parent.M43);
                Vector3 incoming = position - parentPosition;
                if (incoming.LengthSquared() > 1e-12f)
                    axisHint = Vector3.Normalize(incoming);
            }

            // A branch is not a single bone segment. Averaging all child directions can point
            // away from the continuing chain (StClair Spine has two leg branches and Spine1;
            // the old average pointed opposite Spine1). Select the child most aligned with the
            // incoming bone direction; use length only to break near-equal alignment ties.
            axisHint = Vector3.Normalize(axisHint);
            Vector3 direction = Vector3.Zero;
            float bestAlignment = float.NegativeInfinity;
            float bestLengthSquared = 0;
            foreach (int childIndex in bone.Children)
            {
                Matrix4x4 child = globals[childIndex];
                Vector3 childDirection = new(child.M41 - position.X, child.M42 - position.Y,
                    child.M43 - position.Z);
                float lengthSquared = childDirection.LengthSquared();
                if (lengthSquared < 1e-12f) continue;
                Vector3 normalizedChildDirection = Vector3.Normalize(childDirection);
                float alignment = Vector3.Dot(axisHint, normalizedChildDirection);
                if (alignment < bestAlignment - 1e-6f ||
                    (MathF.Abs(alignment - bestAlignment) <= 1e-6f && lengthSquared <= bestLengthSquared))
                    continue;
                direction = normalizedChildDirection;
                bestAlignment = alignment;
                bestLengthSquared = lengthSquared;
            }
            if (direction.LengthSquared() < 1e-12f) continue;

            Vector3 currentY = Vector3.Transform(Vector3.UnitY, current);
            Quaternion correction = RotationBetween(currentY, direction);
            Quaternion aimed = Normalize(correction * current);
            globals[i] = Matrix4x4.CreateFromQuaternion(aimed) * Matrix4x4.CreateTranslation(position);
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

    private static FbxAnimationSpool BuildAnimationSpool(IEnumerable<FbxAnimationSource> sources,
        FbxRigData rigData, FbxExportOptions options, Action<string>? note)
    {
        var spool = new FbxAnimationSpool();
        try
        {
            using var objects = new FbxTextWriter(spool.ObjectsPath);
            using var connections = new FbxTextWriter(spool.ConnectionsPath);
            var clipNotes = new List<string>(12);
            int sourcesRead = 0, rigMismatches = 0, noMotion = 0, unchanged = 0, skipped = 0;
            void RecordClipNote(string message)
            {
                if (clipNotes.Count < 12) clipNotes.Add(message);
            }

            long nextId = AnimationObjectIdBase;
            foreach (FbxAnimationSource source in sources)
            {
                sourcesRead++;
                if (source.Channels.Bones.Count != source.SourceRig.Bones.Count)
                {
                    rigMismatches++;
                    RecordClipNote($"SKIP FBX animation {source.Clip.Name}: {source.Channels.Bones.Count} channels do not match {source.SourceRig.Name} ({source.SourceRig.Bones.Count} bones).");
                    continue;
                }
                if (!AnimationPoseSampler.HasAnimatedKeys(source.Channels))
                {
                    int animatedTrackCount = source.Channels.Bones.SelectMany(bone => new AnimationCompressedTrack?[]
                        {
                            bone.Rotation.CompressedTrack,
                            bone.Scale.CompressedTrack,
                            bone.Translation.CompressedTrack
                        })
                        .Count(track => track is { KeyCount: > 1 });
                    noMotion++;
                    RecordClipNote($"NOTE FBX animation {source.Clip.Name} omitted: no channel has multiple keys (animated tracks: {animatedTrackCount}).");
                    continue;
                }
                try
                {
                    FbxAnimationExport? clip = BuildAnimationExport(source, rigData, options);
                    if (clip is null)
                    {
                        unchanged++;
                        RecordClipNote($"NOTE FBX animation {source.Clip.Name} omitted: sampled target pose does not differ from the rig bind pose.");
                        continue;
                    }

                    AppendAnimationObject(objects, connections, clip, rigData, ref nextId);
                    spool.Record(clip);
                }
                catch (Exception error) when (error is InvalidDataException or ArgumentException or InvalidOperationException or OverflowException)
                {
                    skipped++;
                    RecordClipNote($"SKIP FBX animation {source.Clip.Name}: {error.Message}");
                }
            }

            objects.Complete();
            connections.Complete();
            if (sourcesRead > 0)
            {
                note?.Invoke($"NOTE FBX animation summary for {rigData.Rig.Name}: {sourcesRead} decoded, {spool.AnimationCount} exported, {noMotion} had no multi-key motion, {unchanged} matched bind pose, {rigMismatches} rig mismatches, {skipped} skipped by validation or safety bounds.");
                foreach (string clipNote in clipNotes) note?.Invoke(clipNote);
                if (sourcesRead > clipNotes.Count + spool.AnimationCount)
                    note?.Invoke($"NOTE FBX animation summary: additional clip details are omitted; all original clips remain individually available for raw export.");
            }
            return spool;
        }
        catch
        {
            spool.Dispose();
            throw;
        }
    }

    private static FbxAnimationExport? BuildAnimationExport(FbxAnimationSource source, FbxRigData rigData,
        FbxExportOptions options)
    {
        CharacterRig targetRig = rigData.Rig;
        long keyCount = 0;
        foreach (AnimationBoneChannelValues bone in source.Channels.Bones)
        {
            keyCount = checked(keyCount + (bone.Rotation.CompressedTrack is AnimationQuaternionTrack rotation ? rotation.Keys.Count : 0));
            keyCount = checked(keyCount + (bone.Scale.CompressedTrack is AnimationVectorTrack scale ? scale.Keys.Count : 0));
            keyCount = checked(keyCount + (bone.Translation.CompressedTrack is AnimationVectorTrack translation ? translation.Keys.Count : 0));
            if (keyCount > MaxAnimationTrackKeysPerClip)
                throw new InvalidDataException($"clip exceeds the per-clip key limit of {MaxAnimationTrackKeysPerClip:N0}; original animation remains available for raw export.");
        }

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
        if ((long)tickSet.Count * targetRig.Bones.Count > MaxAnimationPoseWorkPerClip)
            throw new InvalidDataException($"sampled clip would exceed the per-clip pose-work limit of {MaxAnimationPoseWorkPerClip:N0}; original animation remains available for raw export.");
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
                Matrix4x4 global = rigData.BoneFrameCorrections[boneIndex] *
                                   ConvertMatrix(pose.TargetBoneTransforms[boneIndex], options);
                Matrix4x4 local = parentIndex < 0
                    ? global
                    : Matrix4x4.Invert(
                        rigData.BoneFrameCorrections[parentIndex] *
                        ConvertMatrix(pose.TargetBoneTransforms[parentIndex], options),
                        out Matrix4x4 inverseParent)
                        ? global * inverseParent
                        : throw new InvalidDataException($"Animation '{source.Clip.Name}' has a singular parent pose at '{targetRig.Bones[parentIndex].Name}'.");
                perBone[boneIndex].Add(Decompose(local, targetRig.Name,
                    targetRig.Bones[boneIndex].Name));
            }
        }

        var animationBones = new List<FbxAnimationBone>();
        for (int boneIndex = 0; boneIndex < targetRig.Bones.Count; boneIndex++)
        {
            BoneTransform bind = rigData.Bones[boneIndex].LocalBind;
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

    private static void AppendAnimationObject(FbxTextWriter sb, FbxTextWriter connections,
        FbxAnimationExport animation, FbxRigData rigData, ref long nextId)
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

    private static void AppendAnimationCurve(FbxTextWriter sb, long id, IReadOnlyList<float> values,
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

    private static void AppendModelProperties(FbxTextWriter sb, BoneTransform transform, bool includeDefaultAttribute)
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
    private static void AppendArray(FbxTextWriter sb, string indent, IEnumerable<string> values, int perLine = 12)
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
