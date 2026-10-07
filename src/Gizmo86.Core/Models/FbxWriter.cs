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

    /// The game's Y-up axes turned into Blender's Z-up ones, in the direction the user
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
public sealed record FbxExportOptions(double Scale = 10.0, FbxAxisMode Axis = FbxAxisMode.YupToZup, bool FlipTextureV = true)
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
// A static, non-rigged FBX 7.4 project in ASCII form. ASCII side-steps the binary FBX
// node/footer encoding (which Autodesk's SDK documents rather than publishes verbatim), and
// the plan only claims embed support once binary FBX is available - so this writer emits
// companion PNG textures instead. It exists so the model geometry, triangle structure,
// UVs and material-to-texture links survive the trip, and it is proven by importing the
// result with ufbx, the parser behind Blender's importer
// (scripts/research/ufbx-fbx-probe.c).
public static class FbxWriter
{
    public static void Write(ModelSurface surface, string fbxPath, string texturesDirectory,
        FbxExportOptions options = null!)
    {
        ArgumentNullException.ThrowIfNull(surface);
        options ??= new FbxExportOptions();
        if (options.Scale is <= 0 or > 1000) throw new ArgumentOutOfRangeException(nameof(options), "Scale must be between 0 and 1000.");
        if (surface.Parts.Length == 0) throw new InvalidDataException("A model export needs at least one part.");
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
        sb.AppendLine("    Count: 6");
        foreach (var t in new[] { "Geometry", "Model", "Material", "Texture", "Video" })
            sb.AppendLine($"    ObjectType: \"{t}\" {{\n        Count: {CountObjects(surface, t)}\n    }}");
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

    private static int CountObjects(ModelSurface surface, string t)
    {
        return t switch
        {
            // One extra Model node: the parent that carries the asset's name.
            "Model" => surface.Parts.Length + 1,
            "Geometry" or "Material" => surface.Parts.Length,
            "Texture" or "Video" => surface.Parts.Count(p => surface.Textures.ContainsKey(p.MaterialId)),
            _ => 0,
        };
    }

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
