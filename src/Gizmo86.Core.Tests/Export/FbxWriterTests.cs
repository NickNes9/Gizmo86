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
    private const int Columns = 10, Rows = 8;

    public static ModelSurface Grid()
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
        return new ModelSurface("grid", [part], textures);
    }

    private static string Write(FbxExportOptions? options = null)
    {
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-fbx-" + Guid.NewGuid().ToString("N"));
        try
        {
            string fbx = Path.Combine(directory, "grid.fbx");
            string media = Path.Combine(directory, "grid.fbm");
            FbxWriter.Write(Grid(), fbx, media, options ?? new FbxExportOptions());
            Assert.True(File.Exists(Path.Combine(media, "tex_00000000_wall.png")));
            return File.ReadAllText(fbx);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static string Write(ModelSurface surface, CharacterRig rig,
        IEnumerable<FbxAnimationSource>? animations = null, Action<string>? note = null,
        FbxExportOptions? options = null)
    {
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-fbx-rig-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            string fbx = Path.Combine(directory, "rig.fbx");
            FbxWriter.Write(surface, fbx, Path.Combine(directory, "rig.fbm"), options ?? new FbxExportOptions(1, FbxAxisMode.AsStored), rig, animations, note);
            return File.ReadAllText(fbx);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static CharacterRig TwoBoneRig() => new("TestRig",
    [
        new CharacterBone(0, "Root", -1, [1], Vector3.Zero, Quaternion.Identity),
        new CharacterBone(1, "Hand", 0, [], new Vector3(0, 1, 0), Quaternion.Identity)
    ], 0);

    private static string Compact(string text) =>
        text.Replace("\n", "").Replace("\r", "").Replace(" ", "");

    // Blender's FBX ASCII tokenizer reads into a fixed buffer, so one long line fails with
    // "Threaded ASCII parse error" while Assimp, which streams tokens, accepts the same file.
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
        SurfacePart part = Grid().Parts[0];
        string text = Write();

        Assert.Contains($"Vertices: *{part.Positions.Length * 3} {{", text);
        Assert.Contains($"UV: *{part.Uvs.Length * 2} {{", text);
        Assert.Contains($"PolygonVertexIndex: *{part.Triangles.Length} {{", text);
        Assert.Contains($"UVIndex: *{part.Triangles.Length} {{", text);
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
        string text = Compact(Write());

        // The grid's first quad has vertices 0, 1, 11, 12 and splits into 0,1,12 and 0,12,11.
        Assert.Contains("0,1,-13,0,12,-12", text);
    }

    // The imported object must carry the game's own asset name, because that is what the user
    // recognises in the importer's outliner.
    [Fact]
    public void TheSceneIsNamedAfterTheGameAsset()
    {
        string text = Write();

        Assert.Contains("Model: 100000, \"Model::grid\", \"Null\" {", text);
        Assert.Contains("Material: 200002, \"Material::wall\"", text);
        Assert.Contains("Texture: 200003, \"Texture::wall\"", text);
    }

    [Fact]
    public void PositionsAreScaledByTheImportSize()
    {
        // The grid starts at (0,0,0), (1,0,0), (2,0,0), so a 10x import starts at 0, 10, 20.
        string scaled = Compact(Write(new FbxExportOptions(10, FbxAxisMode.AsStored)));
        Assert.Contains("0,0,0,10,0,0,20,0,0", scaled);

        string unit = Compact(Write(new FbxExportOptions(1, FbxAxisMode.AsStored)));
        Assert.Contains("0,0,0,1,0,0,2,0,0", unit);
        Assert.DoesNotContain("0,0,0,10,0,0,20,0,0", unit);
    }

    [Fact]
    public void TheZupOptionMapsGameMinusYOntoBlenderPlusZ()
    {
        // Grid vertex (3, 4, 0) becomes (3, 0, -4) at unit scale: game -Y becomes Blender +Z.
        string text = Compact(Write(new FbxExportOptions(1, FbxAxisMode.YupToZup, false)));

        Assert.Contains("3,0,-4", text);
    }

    [Fact]
    public void TheAxisMappingIsARotationSoWindingIsUnchanged()
    {
        var zup = new FbxExportOptions(1, FbxAxisMode.YupToZup);

        var x = zup.Direction(new Vector3(1, 0, 0));
        var y = zup.Direction(new Vector3(0, 1, 0));
        var z = zup.Direction(new Vector3(0, 0, 1));

        Assert.Equal(new Vector3(1, 0, 0), x);
        Assert.Equal(new Vector3(0, 0, -1), y);
        Assert.Equal(new Vector3(0, 1, 0), z);
        // A rotation, not a mirror: the basis still has determinant +1, so triangle winding
        // and normals stay correct without flipping any index.
        Assert.Equal(1, Vector3.Dot(Vector3.Cross(x, y), z), 4);
    }

    [Fact]
    public void TextureVIsMirroredUnlessTheCallerKeepsIt()
    {
        var flipped = new FbxExportOptions(1, FbxAxisMode.AsStored);
        Assert.Equal(0.25, flipped.Uv(new Vector2(0.25f, 0.75f)).Y, 4);

        var kept = new FbxExportOptions(1, FbxAxisMode.AsStored, false);
        Assert.Equal(0.75, kept.Uv(new Vector2(0.25f, 0.75f)).Y, 4);

        // The grid's first three UVs are (0,0), (0.1,0), (0.2,0); mirrored they start at V=1.
        Assert.Contains("a:0,1,0.1,1,0.2,1,", Compact(Write()));
        Assert.Contains("a:0,0,0.1,0,0.2,0,", Compact(Write(new FbxExportOptions(1, FbxAxisMode.AsStored, false))));
    }

    [Fact]
    public void RigAndPerVertexSkinWeightsAreWrittenAsSkinClusters()
    {
        var rig = TwoBoneRig();
        SurfacePart source = Grid().Parts[0];
        var weights = new byte[source.Positions.Length * 4];
        for (int vertex = 0; vertex < source.Positions.Length; vertex++)
        {
            weights[vertex * 4] = 192;
            weights[vertex * 4 + 1] = 63;
        }
        SurfacePart skinned = source with { Skinning = new SurfaceSkinBinding([0, 1, -1, -1], weights) };
        string text = Write(new ModelSurface("weighted", [skinned], Grid().Textures), rig);

        Assert.Contains("Model::TestRig_skeleton", text);
        Assert.Contains("Model::Root", text);
        Assert.Contains("Model::Hand", text);
        Assert.Contains("Deformer::Skin_0", text);
        Assert.Contains("SubDeformer::Root", text);
        Assert.Contains("SubDeformer::Hand", text);
        Assert.Contains("Weights: *99", text);
        Assert.Contains("0.7529412", text);
        Assert.Contains("0.24705882", text);
        Assert.Equal(text.Count(c => c == '{'), text.Count(c => c == '}'));
    }

    [Fact]
    public void StandaloneRigExportWritesTheHierarchyWithoutInventingMeshGeometry()
    {
        var surface = new ModelSurface("TestRig", [], new Dictionary<uint, SurfaceTexture>());
        string text = Write(surface, TwoBoneRig());

        Assert.Contains("Model::TestRig_skeleton", text);
        Assert.Contains("Model::Root", text);
        Assert.Contains("Model::Hand", text);
        Assert.Contains("ObjectType: \"Geometry\" {\n        Count: 0", text);
        Assert.DoesNotContain("    Geometry:", text);
        Assert.DoesNotContain("Deformer:", text);
        Assert.DoesNotContain("Pose:", text);
        Assert.Equal(text.Count(c => c == '{'), text.Count(c => c == '}'));
    }

    [Fact]
    public void EmptyMeshWithoutAValidRigIsRejectedBeforeWriting()
    {
        var surface = new ModelSurface("NoGeometry", [], new Dictionary<uint, SurfaceTexture>());
        string directory = Path.Combine(Path.GetTempPath(), "gizmo86-fbx-empty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Assert.Throws<InvalidDataException>(() => FbxWriter.Write(surface,
                Path.Combine(directory, "empty.fbx"), directory));
            Assert.False(File.Exists(Path.Combine(directory, "empty.fbx")));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void BlenderBoneAimingPreservesJointPositionsAndPointsLocalYAtChildren()
    {
        var rig = new CharacterRig("AimRig",
        [
            new CharacterBone(0, "Root", -1, [1], Vector3.Zero, Quaternion.Identity),
            new CharacterBone(1, "Elbow", 0, [2], new Vector3(2, 0, 0), Quaternion.Identity),
            new CharacterBone(2, "Wrist", 1, [], new Vector3(2, 0, 3), Quaternion.Identity)
        ], 0);
        Matrix4x4[] globals =
        [
            Matrix4x4.CreateTranslation(0, 0, 0),
            Matrix4x4.CreateTranslation(2, 0, 0),
            Matrix4x4.CreateTranslation(2, 0, 3)
        ];
        Vector3[] positions = globals.Select(m => new Vector3(m.M41, m.M42, m.M43)).ToArray();

        FbxWriter.AimBoneFramesAtChildren(rig, globals);

        for (int i = 0; i < globals.Length; i++)
            Assert.Equal(positions[i], new Vector3(globals[i].M41, globals[i].M42, globals[i].M43));
        for (int i = 0; i < 2; i++)
        {
            Quaternion rotation = Quaternion.CreateFromRotationMatrix(globals[i]);
            Vector3 boneY = Vector3.Transform(Vector3.UnitY, rotation);
            Vector3 childDirection = Vector3.Normalize(positions[i + 1] - positions[i]);
            Assert.True(Vector3.Dot(boneY, childDirection) > 0.9999f);
        }
    }

    [Fact]
    public void BlenderOrientedRigUsesAimedBindMatricesAndKeepsEmptyChannelsEmpty()
    {
        var rig = new CharacterRig("AimRig",
        [
            new CharacterBone(0, "Root", -1, [1], Vector3.Zero, Quaternion.Identity),
            new CharacterBone(1, "Hand", 0, [], Vector3.UnitX, Quaternion.Identity)
        ], 0);
        SurfacePart source = Grid().Parts[0];
        var weights = new byte[source.Positions.Length * 4];
        for (int vertex = 0; vertex < source.Positions.Length; vertex++) weights[vertex * 4] = 255;
        SurfacePart skinned = source with { Skinning = new SurfaceSkinBinding([0, 1, -1, -1], weights) };
        var notes = new List<string>();
        var clip = new AnimationClip("clip", 0, 1, [], 0, [], 0, [], Vector3.Zero,
            false, Vector4.Zero, false, false, [], 0);
        string text = Write(new ModelSurface("oriented", [skinned], Grid().Textures), rig,
            animations: [new FbxAnimationSource(clip, new AnimationClipChannelData([]), rig)], note: notes.Add,
            options: new FbxExportOptions(1, FbxAxisMode.AsStored, OrientBonesForBlender: true));

        float[] link = FirstTransformLink(text);
        Assert.Equal(16, link.Length);
        // The bind link carries the aimed root frame (Y aimed toward +X), so the mesh is
        // unchanged when the corrected skeleton is at its bind pose.
        Assert.InRange(link[1], -1.0001f, -0.9999f);
        Assert.InRange(link[4], 0.9999f, 1.0001f);
        Assert.InRange(link[12], -1e-5f, 1e-5f);
        Assert.InRange(link[13], -1e-5f, 1e-5f);
        Assert.InRange(link[14], -1e-5f, 1e-5f);
        Assert.DoesNotContain("AnimationStack:", text);
        Assert.DoesNotContain("animation was omitted", string.Join("\n", notes));
    }

    private static float[] FirstTransformLink(string text)
    {
        int marker = text.IndexOf("TransformLink: *16 {", StringComparison.Ordinal);
        Assert.True(marker >= 0);
        int start = text.IndexOf("a: ", marker, StringComparison.Ordinal) + 3;
        int end = text.IndexOf('}', start);
        return text[start..end].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => float.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    }

    [Fact]
    public void MatchingAnimationIsBakedOntoTheExportedRig()
    {
        var rig = TwoBoneRig();
        var track = new AnimationQuaternionTrack(0, 2, 0, 0, 0, 0, 10,
            [new AnimationQuaternionKey(0, 0, Quaternion.Identity),
             new AnimationQuaternionKey(10, 0, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2))]);
        var absentRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.Absent, 0, null, null);
        var absentVector = new AnimationChannelValue<Vector3>(AnimationChannelStorage.Absent, 0, null, null);
        var rootRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.CompressedBitstream,
            -1, 0, null, track);
        var channels = new AnimationClipChannelData(
        [
            new AnimationBoneChannelValues(rootRotation, absentVector, absentVector),
            new AnimationBoneChannelValues(absentRotation, absentVector, absentVector)
        ]);
        var clip = new AnimationClip("TestRig_walk", 0, 1,
            [new AnimationBoneChannels(1, 0, 0), new AnimationBoneChannels(0, 0, 0)],
            1, [], 1, [], Vector3.Zero, false, Vector4.Zero, false, false, [], 0);
        string text = Write(Grid(), rig, [new FbxAnimationSource(clip, channels, rig)]);

        Assert.Contains("AnimationStack:", text);
        Assert.Contains("AnimStack::TestRig_walk", text);
        Assert.Contains("AnimationLayer:", text);
        Assert.Contains("AnimationCurveNode:", text);
        Assert.Contains("AnimationCurve:", text);
        Assert.Contains("KeyValueFloat: *2", text);
    }

    [Fact]
    public void AnimationSourcesCanBeConsumedLazilyAndSpoolCountsStayAccurate()
    {
        var rig = TwoBoneRig();
        var track = new AnimationQuaternionTrack(0, 2, 0, 0, 0, 0, 10,
            [new AnimationQuaternionKey(0, 0, Quaternion.Identity),
             new AnimationQuaternionKey(10, 0, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2))]);
        var absentRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.Absent, 0, null, null);
        var absentVector = new AnimationChannelValue<Vector3>(AnimationChannelStorage.Absent, 0, null, null);
        var rootRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.CompressedBitstream,
            -1, 0, null, track);
        var channels = new AnimationClipChannelData(
        [
            new AnimationBoneChannelValues(rootRotation, absentVector, absentVector),
            new AnimationBoneChannelValues(absentRotation, absentVector, absentVector)
        ]);
        var clip = new AnimationClip("TestRig_walk", 0, 1,
            [new AnimationBoneChannels(1, 0, 0), new AnimationBoneChannels(0, 0, 0)],
            1, [], 1, [], Vector3.Zero, false, Vector4.Zero, false, false, [], 0);
        var source = new FbxAnimationSource(clip, channels, rig);
        int yielded = 0;
        IEnumerable<FbxAnimationSource> Sources()
        {
            yielded++;
            yield return source;
            yielded++;
            yield return source with { Clip = clip with { Name = "TestRig_run" } };
        }
        var notes = new List<string>();

        string text = Write(Grid(), rig, Sources(), notes.Add);

        Assert.Equal(2, yielded);
        Assert.Equal(2, text.Split("AnimationStack:", StringSplitOptions.None).Length - 1);
        Assert.Equal(2, text.Split("AnimationLayer:", StringSplitOptions.None).Length - 1);
        Assert.Contains("ObjectType: \"AnimationStack\" {\n        Count: 2", text);
        Assert.Contains(notes, message => message.Contains("2 decoded, 2 exported", StringComparison.Ordinal));
    }

    [Fact]
    public void OversizedAnimationClipIsSkippedBeforeEnumeratingItsKeys()
    {
        var rig = TwoBoneRig();
        var track = new AnimationVectorTrack(0, 250_001, 0, 0, 0, 0, 10,
            Vector3.One, Vector3.Zero, new CountOnlyList<AnimationVectorKey>(250_001));
        var absentRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.Absent, 0, null, null);
        var absentVector = new AnimationChannelValue<Vector3>(AnimationChannelStorage.Absent, 0, null, null);
        var translation = new AnimationChannelValue<Vector3>(AnimationChannelStorage.CompressedBitstream,
            -1, 0, null, track);
        var channels = new AnimationClipChannelData(
        [
            new AnimationBoneChannelValues(absentRotation, absentVector, absentVector),
            new AnimationBoneChannelValues(absentRotation, absentVector, translation)
        ]);
        var clip = new AnimationClip("TestRig_extreme", 0, 1,
            [new AnimationBoneChannels(0, 0, 0), new AnimationBoneChannels(0, 1, 0)],
            1, [], 1, [], Vector3.Zero, false, Vector4.Zero, false, false, [], 0);
        var notes = new List<string>();

        string text = Write(Grid(), rig, [new FbxAnimationSource(clip, channels, rig)], notes.Add);

        Assert.DoesNotContain("AnimationStack:", text);
        Assert.Contains(notes, message => message.Contains("per-clip key limit", StringComparison.Ordinal));
    }

    private sealed class CountOnlyList<T>(int count) : IReadOnlyList<T>
    {
        public int Count { get; } = count;
        public T this[int index] => throw new InvalidOperationException("The guarded export must not enumerate an oversized key list.");
        public IEnumerator<T> GetEnumerator() => throw new InvalidOperationException("The guarded export must not enumerate an oversized key list.");
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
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
