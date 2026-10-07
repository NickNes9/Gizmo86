using System.Numerics;
using System.Text;
using Gizmo86.Core.Models;
using Xunit;

namespace Gizmo86.Core.Tests.Export;

// The ASCII FBX writer is exercised structurally rather than against a real game model: the
// failure this guards against is a formatting one, and it is only visible in the text.
public sealed class FbxWriterTests
{
    private static ModelSurface Quad()
    {
        var positions = new[]
        {
            new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(0, 1, 0)
        };
        var uvs = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        var part = new SurfacePart(7, positions, uvs, [0, 1, 2, 0, 2, 3]);
        var textures = new Dictionary<uint, SurfaceTexture>
        {
            [7] = new SurfaceTexture("wall", 1, 1, [255, 0, 0, 255])
        };
        return new ModelSurface("quad", [part], textures);
    }

    private static string Write()
    {
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-fbx-" + Guid.NewGuid().ToString("N"));
        try
        {
            string fbx = Path.Combine(directory, "quad.fbx");
            string media = Path.Combine(directory, "quad.fbm");
            FbxWriter.Write(Quad(), fbx, media);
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

    [Fact]
    public void BracesBalanceAndEveryArrayCountMatchesItsValues()
    {
        string text = Write();

        Assert.Equal(text.Count(c => c == '{'), text.Count(c => c == '}'));
        foreach ((string label, string values) in Arrays(text))
        {
            int declared = int.Parse(label.Split('*')[1].Split(' ')[0]);
            int actual = values.Split(',', StringSplitOptions.RemoveEmptyEntries).Length;
            // Every FBX array holds scalars except UV, which holds one pair per entry.
            int perEntry = label.StartsWith("UV:", StringComparison.Ordinal) ? 2 : 1;
            Assert.Equal(declared * perEntry, actual);
        }
    }

    [Fact]
    public void TheLastIndexOfEachPolygonIsBitwiseComplemented()
    {
        string text = Write();

        // 0,1,2 and 0,2,3 become 0,1,-3 and 0,2,-4.
        Assert.Contains("0,1,-3,0,2,-4", Compact(Write()));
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
