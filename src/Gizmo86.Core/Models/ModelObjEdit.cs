using System.Globalization;
using System.Numerics;

namespace Gizmo86.Core.Models;

/// <summary>Position-only editing with the original file-order vertices and triangles.</summary>
public static class ModelObjEdit
{
    public static void Export(byte[] original, Stream output)
    {
        var model = Surface(original);
        using var writer = new StreamWriter(output, leaveOpen: true);
        foreach (var part in model.Parts)
            foreach (var v in part.Positions)
                writer.WriteLine(FormattableString.Invariant($"v {v.X:R} {v.Y:R} {v.Z:R}"));
        using var indices = Indices(model).GetEnumerator();
        while (indices.MoveNext())
        {
            int a = indices.Current;
            indices.MoveNext();
            int b = indices.Current;
            indices.MoveNext();
            writer.WriteLine(FormattableString.Invariant($"f {a} {b} {indices.Current}"));
        }
    }

    static ModelSurface Surface(byte[] data)
    {
        var model = ModelSurfaceReader.Read(data);
        if (model.VertexCount == 0 || model.TriangleCount == 0) throw new InvalidDataException("No editable mesh.");
        return model;
    }

    static IEnumerable<int> Indices(ModelSurface model)
    {
        int start = 1;
        foreach (var part in model.Parts)
        {
            foreach (int index in part.Triangles) yield return start + index;
            start += part.Positions.Length;
        }
    }

    public static byte[] Import(byte[] original, Stream input)
    {
        var model = Surface(original);
        var blocks = ModelPositionEditor.Read(original);
        if (blocks.Count != model.Parts.Length || blocks.Where((b,i) => !b.Positions.SequenceEqual(model.Parts[i].Positions)).Any())
            throw new InvalidDataException("Model position streams disagree.");
        using var reader = new StreamReader(input);
        using var indices = Indices(model).GetEnumerator();
        int block = 0, vertex = 0, count = 0;
        while (reader.ReadLine() is string line)
        {
            if (line.Length > 4096) throw new InvalidDataException("OBJ line too long.");
            string[] fields = line.Split('#', 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length == 0) continue;
            switch (fields[0])
            {
                case "v" when fields.Length == 4:
                    while (block < blocks.Count && vertex == blocks[block].Positions.Length) { block++; vertex = 0; }
                    if (block == blocks.Count) throw new InvalidDataException("Extra vertices.");
                    float Number(int i) => float.Parse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture);
                    blocks[block].Positions[vertex++] = new Vector3(Number(1), Number(2), Number(3));
                    count++;
                    break;
                case "f" when fields.Length == 4:
                    foreach (string field in fields.Skip(1))
                        if (!indices.MoveNext() || int.Parse(field.Split('/')[0], CultureInfo.InvariantCulture) != indices.Current)
                            throw new InvalidDataException("Face order or indices changed. Preserve original topology.");
                    break;
                case "o" or "g" or "s" or "vn" or "vt" or "usemtl" or "mtllib": break;
                default: throw new InvalidDataException("Expected XYZ vertices and ordered triangles only.");
            }
        }
        if (count != model.VertexCount || indices.MoveNext()) throw new InvalidDataException("Missing vertices or faces.");
        var patched = ModelPositionEditor.Patch(original, blocks);
        if (!Indices(Surface(patched)).SequenceEqual(Indices(model))) throw new InvalidDataException("Edit changed decoded topology.");
        return patched;
    }
}
