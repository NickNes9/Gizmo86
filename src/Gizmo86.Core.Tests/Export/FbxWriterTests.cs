using System.Numerics;
using System.Text;
using Gizmo86.Core.Models;
using Xunit;

namespace Gizmo86.Core.Tests.Export;

// The ASCII FBX writer is exercised structurally rather than against a real game model: the
// failures it has had are formatting ones, and they are only visible in the text.
//
// The fixture mesh is deliberately larger than ufbx's 64-value threading threshold. A small
// mesh takes the single-threaded parser path, which accepts array counts that the threaded
// path rejects, so a four-vertex fixture would have passed while every real export failed.
public sealed class FbxWriterTests
{
    // A 10 x 8 quad grid: 81 vertices, 80 quads, 160 triangles, 81 UV pairs.
    private const int Columns = 10, Rows = 8;

    public static (ModelSurface Surface, int VertexCount, int PairCount) Grid()
    {
        var positions = new List<Vector3>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        for (int y = 0; y <= Rows; y++)
            for (int x = 0; x <= Columns; x++)
            {
                positions.Add(new Vector3(x, y, 0));
                uvs.Add(new Vector2(x / (float)Columns, y / (float)Rows));
            }
        for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Columns; x++)
            {
                int a = y * (Columns + 1) + x, b = a + 1, c = a + Columns + 1, d = c + 1;
                triangles.AddRange([a, b, d, a, d, c]);
            }
        var part = new SurfacePart(7, positions.ToArray(), uvs.ToArray(), triangles.ToArray());
        var textures = new Dictionary<uint, SurfaceTexture>
        {
            [7] = new SurfaceTexture("wall", 1, 1, [255, 0, 0, 255])
        };
        return (new ModelSurface("grid", [part], textures), positions.Count, uvs.Count);
    }

    private static string Write()
    {
        (ModelSurface surface, _, _) = Grid();
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-fbx-" + Guid.NewGuid().ToString("N"));
        try
        {
            string fbx = Path.Combine(directory, "grid.fbx");
            string media = Path.Combine(directory, "grid.fbm");
            FbxWriter.Write(surface, fbx, media);
            Assert.True(File.Exists(Path.Combine(media, "tex_00000000_wall.png")));
            return File.ReadAllText(fbx);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    // Blender's FBX ASCII tokenizer reads into a fixed buffer, so one long line fails with
    // "Threaded ASCII parse error" while Assimp, which streams tokens, accepts the same file.
    // Every line therefore has to stay short no matter how large the mesh is.
    [Fact]
    public void EveryLineStaysShortEnoughForBlendersTokenizer()
    {
        string text = Write();

        int longest = text.Replace("\r\n", "\n").Split('\n').Max(line => line.Length);
        Assert.True(longest < 500, $"Longest FBX line was {longest} characters; Blender's tokenizer buffer is smaller than that.");
    }

    // Every array count is a SCALAR count, UV included: two numbers per pair, like Vertices'
    // three per vertex. Declaring UV as a pair count imports in Assimp and in this test, and
    // fails in Blender's threaded parser, which counts values rather than elements.
    [Fact]
    public void EveryArrayCountIsAScalarCountIncludingUv()
    {
        (ModelSurface surface, int vertices, int pairs) = Grid();
        string text = Write();
        int indexCount = surface.Parts[0].Triangles.Length;

        Assert.Contains($"Vertices: *{vertices * 3} {{", text);
        Assert.Contains($"UV: *{pairs * 2} {{", text);
        Assert.Contains($"PolygonVertexIndex: *{indexCount} {{", text);
        Assert.Contains($"UVIndex: *{indexCount} {{", text);
    }

    [Fact]
    public void BracesBalanceAndEveryArrayCountMatchesItsValues()
    {
        string text = Write();

        Assert.Equal(text.Count(c => c == '{'), text.Count(c => c == '}'));
        foreach ((string label, string values) in Arrays(text))
        {
            int declared = int.Parse(label.Split('*')[1].Split(' ')[0]);
            int actual = values.Split(',', StringSplitOptions.RemoveEmptyEntries).Length;
            Assert.Equal(declared, actual);
        }
    }

    [Fact]
    public void TheLastIndexOfEachPolygonIsBitwiseComplemented()
    {
        string text = Write();

        // The grid's first quad has vertices 0, 1, 11, 12 and splits into 0,1,12 and 0,12,11.
        Assert.Contains("0,1,-13,0,12,-12", Compact(text));
    }

    private static string Compact(string text) => text.Replace("\n", "").Replace("\r", "").Replace(" ", "");

    private static IEnumerable<(string Label, string Values)> Arrays(string text)
    {
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            int marker = trimmed.IndexOf("a: ", StringComparison.Ordinal);
            if (!trimmed.Contains('*') || marker < 0) continue;
            var collected = new StringBuilder(trimmed[(marker + 3)..].Trim());
            for (int j = i + 1; j < lines.Length && !lines[j].Trim().StartsWith('}'); j++)
                collected.Append(',').Append(lines[j].Trim());
            yield return (trimmed[..marker].Trim(), collected.ToString());
        }
    }
}
