using System.Globalization;
using System.Text;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Models;

// A static, non-rigged FBX 7.4 project in ASCII form. ASCII side-steps the binary FBX
// node/footer encoding (which Autodesk's SDK documents rather than publishes verbatim), and
// the plan only claims embed support once binary FBX is available - so this writer emits
// companion PNG textures instead. It exists so the model geometry, triangle structure,
// UVs and material-to-texture links survive the trip, and it is proven by importing the
// result with Assimp (scripts/research/test-fbx-import.py).
public static class FbxWriter
{
    public static void Write(ModelSurface surface, string fbxPath, string texturesDirectory)
    {
        ArgumentNullException.ThrowIfNull(surface);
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
        sb.AppendLine("    Count: 5");
        foreach (var t in new[] { "Geometry", "Model", "Material", "Texture", "Video" })
            sb.AppendLine($"    ObjectType: \"{t}\" {{\n        Count: {CountObjects(surface, t)}\n    }}");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("Objects:  {");

        var connections = new StringBuilder();
        var textureFiles = new Dictionary<string, string>(StringComparer.Ordinal);
        int id = 0;
        foreach (SurfacePart part in surface.Parts)
        {
            string name = $"part_{part.MaterialId:x8}_{id}";
            long geomId = 200000 + id * 100;
            long modelId = geomId + 1;
            long materialId = geomId + 2;
            long textureId = geomId + 3;
            long videoId = geomId + 4;
            id++;

            // normals: flat face normals repeated per triangle vertex, per-polygon-vertex.
            var normals = new float[part.Triangles.Length * 3];
            for (int t = 0; t < part.Triangles.Length; t += 3)
            {
                var a = part.Positions[part.Triangles[t]];
                var b = part.Positions[part.Triangles[t + 1]];
                var c = part.Positions[part.Triangles[t + 2]];
                var n = System.Numerics.Vector3.Cross(b - a, c - a);
                if (n.LengthSquared() > 0) n = System.Numerics.Vector3.Normalize(n);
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
                uvs[v * 2] = part.Uvs[v].X;
                uvs[v * 2 + 1] = part.Uvs[v].Y;
            }

            sb.AppendLine($"    Geometry: {geomId}, \"Geometry::{name}\", \"Mesh\" {{");
            sb.AppendLine("        GeometryVersion: 124");
            sb.Append("        Vertices: *").Append(part.Positions.Length * 3).AppendLine(" {");
            sb.Append("            a: ");
            AppendFloats(sb, part.Positions, v => new[] { v.X, v.Y, v.Z });
            sb.AppendLine("        }");
            sb.Append("        PolygonVertexIndex: *").Append(part.Triangles.Length).AppendLine(" {");
            sb.Append("            a: ");
            var sbIndices = new StringBuilder();
            for (int t = 0; t < part.Triangles.Length; t += 3)
                sbIndices.Append(part.Triangles[t]).Append(',').Append(part.Triangles[t + 1]).Append(',').Append(~part.Triangles[t + 2]).Append(',');
            if (sbIndices.Length > 0) sbIndices.Length--;
            sb.AppendLine(sbIndices.ToString());
            sb.AppendLine("        }");
            sb.AppendLine("        LayerElementNormal: 0 {");
            sb.AppendLine("            Version: 102");
            sb.AppendLine("            Name: \"\"");
            sb.AppendLine("            MappingInformationType: \"ByPolygonVertex\"");
            sb.AppendLine("            ReferenceInformationType: \"Direct\"");
            sb.Append("            Normals: *").Append(normals.Length).AppendLine(" {");
            sb.Append("                a: ");
            AppendFloats(sb, normals);
            sb.AppendLine("            }");
            sb.AppendLine("        }");
            sb.AppendLine("        LayerElementUV: 0 {");
            sb.AppendLine("            Version: 101");
            sb.AppendLine("            Name: \"UVMap\"");
            sb.AppendLine("            MappingInformationType: \"ByPolygonVertex\"");
            sb.AppendLine("            ReferenceInformationType: \"IndexToDirect\"");
            sb.Append("            UV: *").Append(uvs.Length / 2).AppendLine(" {");
            sb.Append("                a: ");
            AppendFloats(sb, uvs);
            sb.AppendLine("            }");
            sb.Append("            UVIndex: *").Append(part.Triangles.Length).AppendLine(" {");
            sb.Append("                a: ");
            var sbUvIdx = new StringBuilder();
            for (int t = 0; t < part.Triangles.Length; t++)
                sbUvIdx.Append(part.Triangles[t]).Append(',');
            if (sbUvIdx.Length > 0) sbUvIdx.Length--;
            sb.AppendLine(sbUvIdx.ToString());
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

            bool hasTexture = surface.Textures.TryGetValue(part.MaterialId, out SurfaceTexture? tex);
            sb.AppendLine($"    Material: {materialId}, \"Material::{name}\", \"\" {{");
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
                sb.AppendLine($"    Texture: {textureId}, \"Texture::{name}\", \"\" {{");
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
                sb.AppendLine($"    Video: {videoId}, \"Video::{name}\", \"Clip\" {{");
                sb.AppendLine("        Type: \"Clip\"");
                sb.AppendLine("        Properties70:  {");
                sb.AppendLine($"            P: \"Path\", \"KString\", \"XRefUrl\", \"\",\"{Path.GetFileName(texturesDirectory)}/{fileName}\"");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                connections.AppendLine($"    C: \"OP\", {textureId}, {materialId}, \"DiffuseColor\"");
                connections.AppendLine($"    C: \"OO\", {videoId}, {textureId}");
            }
            connections.AppendLine($"    C: \"OO\", {geomId}, {modelId}");
            connections.AppendLine($"    C: \"OO\", {modelId}, 0");
            connections.AppendLine($"    C: \"OO\", {materialId}, {modelId}");
        }

        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("Connections:  {");
        sb.Append(connections);
        sb.AppendLine("}");
        File.WriteAllText(fbxPath, sb.ToString());
    }

    private static int CountObjects(ModelSurface surface, string t)
    {
        return t switch
        {
            "Geometry" or "Model" or "Material" => surface.Parts.Length,
            "Texture" or "Video" => surface.Parts.Count(p => surface.Textures.ContainsKey(p.MaterialId)),
            _ => 0,
        };
    }

    private static string Sanitize(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray());
    }

    private static void AppendFloats(StringBuilder sb, float[] values)
    {
        var ci = CultureInfo.InvariantCulture;
        for (int i = 0; i < values.Length; i++)
            sb.Append(values[i].ToString("G9", ci)).Append(',');
        if (values.Length > 0) sb.Length--;
    }

    private static void AppendFloats<T>(StringBuilder sb, T[] items, Func<T, float[]> pick)
    {
        var ci = CultureInfo.InvariantCulture;
        bool first = true;
        foreach (var item in items)
            foreach (var f in pick(item))
            {
                if (!first) sb.Append(',');
                sb.Append(f.ToString("G9", ci));
                first = false;
            }
    }
}
