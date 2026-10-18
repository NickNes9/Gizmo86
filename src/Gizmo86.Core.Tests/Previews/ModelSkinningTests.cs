using System.Numerics;
using System.Text;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests.Previews;

public sealed class ModelSkinningTests
{
    [Fact]
    public void ReadsBonePaletteAndFourByteVertexWeightsFromModelCommands()
    {
        ModelSurface surface = ModelSurfaceReader.Read(SkinnedModel(), TestContext.Current.CancellationToken);

        SurfacePart part = Assert.Single(surface.Parts);
        Assert.Equal(new[] { 0, 1 }, part.Skinning!.BonePalette);
        Assert.Equal(new byte[]
        {
            255, 0, 0, 0,
            0, 255, 0, 0,
            128, 127, 0, 0
        }, part.Skinning.VertexWeights);
        Assert.Equal(1, surface.TriangleCount);
    }

    [Fact]
    public void AppliesNormalizedWeightsAcrossTheChunkBonePalette()
    {
        var part = new SurfacePart(0,
            [Vector3.Zero, Vector3.Zero, Vector3.Zero], [], [])
        {
            Skinning = new SurfaceSkinBinding([0, 1], [255, 0, 0, 0, 0, 255, 0, 0, 128, 127, 0, 0])
        };
        Matrix4x4[] pose =
        [
            Matrix4x4.CreateTranslation(2, 0, 0),
            Matrix4x4.CreateTranslation(0, 4, 0)
        ];

        Vector3[] result = ModelSkinning.Apply(part, pose);

        Assert.Equal(new Vector3(2, 0, 0), result[0]);
        Assert.Equal(new Vector3(0, 4, 0), result[1]);
        Assert.Equal(new Vector3(2 * 128 / 255f, 4 * 127 / 255f, 0), result[2]);
        Assert.Equal(Vector3.Zero, part.Positions[0]);
    }

    [Fact]
    public void SingleBonePartUsesItsPaletteEntryWhenNoWeightStreamExists()
    {
        var part = new SurfacePart(0, [new Vector3(1, 2, 3)], [], [])
        {
            Skinning = new SurfaceSkinBinding([1], null)
        };

        Vector3[] result = ModelSkinning.Apply(part,
        [
            Matrix4x4.Identity,
            Matrix4x4.CreateTranslation(0, 5, 0)
        ]);

        Assert.Equal(new Vector3(1, 7, 3), result[0]);
    }

    [Fact]
    public void ReferencePoseTransferKeepsExactRigsAtRest()
    {
        CharacterRig rig = Rig("Harry",
            new CharacterBone(0, "root", -1, [1], Vector3.Zero, Quaternion.Identity),
            new CharacterBone(1, "hand", 0, [], new Vector3(0, 0, 1), Quaternion.Identity));
        Matrix4x4[] transfer = ModelSkinning.BuildReferencePoseTransfer(rig, rig);
        var part = new SurfacePart(0, [new Vector3(1, 2, 1)], [], [])
        {
            Skinning = new SurfaceSkinBinding([1], null)
        };

        Vector3[] result = ModelSkinning.Apply(part, transfer);

        Assert.Equal(part.Positions[0], result[0]);
    }

    [Fact]
    public void ReferencePoseTransferUsesTargetJointPositionAndRotation()
    {
        CharacterRig source = Rig("Nichole",
            new CharacterBone(0, "root", -1, [1], Vector3.Zero, Quaternion.Identity),
            new CharacterBone(1, "hand", 0, [], new Vector3(0, 0, 1), Quaternion.Identity));
        CharacterRig target = Rig("Nicole Player",
            new CharacterBone(0, "root", -1, [1], Vector3.Zero, Quaternion.Identity),
            new CharacterBone(1, "hand", 0, [], new Vector3(0, 0, 2), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2)));
        Matrix4x4[] transfer = ModelSkinning.BuildReferencePoseTransfer(source, target);
        var part = new SurfacePart(0, [new Vector3(1, 0, 1)], [], [])
        {
            Skinning = new SurfaceSkinBinding([1], null)
        };

        Vector3[] result = ModelSkinning.Apply(part, transfer);

        Assert.InRange(result[0].X, -.0001f, .0001f);
        Assert.InRange(result[0].Y, .9999f, 1.0001f);
        Assert.Equal(2, result[0].Z);
    }

    [Fact]
    public void RetargetedSurfaceCanRestoreItsOriginalSkinPaletteWithoutChangingGeometry()
    {
        Vector3[] positions = [new(1, 2, 3), new(4, 5, 6)];
        Vector2[] uvs = [new(.1f, .2f), new(.7f, .8f)];
        int[] triangles = [0, 1, 0];
        byte[] weights = [255, 0, 0, 0, 0, 255, 0, 0];
        var original = new ModelSurface("StClair",
            [new SurfacePart(17, positions, uvs, triangles)
            {
                Skinning = new SurfaceSkinBinding([3, 4], weights)
            }], new Dictionary<uint, SurfaceTexture>());
        var retargeted = new ModelSurface("StClair",
            [new SurfacePart(17, positions, uvs, triangles)
            {
                Skinning = new SurfaceSkinBinding([65, 66], weights)
            }], new Dictionary<uint, SurfaceTexture>());

        ModelSurface restored = retargeted.WithSkinBindingsFrom(original);

        Assert.Equal(new[] { 3, 4 }, restored.Parts[0].Skinning!.BonePalette);
        Assert.Same(weights, restored.Parts[0].Skinning!.VertexWeights);
        Assert.Same(positions, restored.Parts[0].Positions);
        Assert.Same(uvs, restored.Parts[0].Uvs);
        Assert.Same(triangles, restored.Parts[0].Triangles);
    }

    [Fact]
    public void FindsSkinPaletteJointsMissingFromTheDeclaredSourceRig()
    {
        CharacterRig rig = Rig("Nichole",
            new CharacterBone(0, "root", -1, [], Vector3.Zero, Quaternion.Identity));
        SurfacePart part = new(0, [Vector3.Zero], [], [])
        {
            Skinning = new SurfaceSkinBinding([0, 1], [0, 255, 0, 0])
        };

        Assert.Equal(1, ModelSkinning.FindMissingPaletteBone([part], rig));
    }

    [Fact]
    public void RasterizerKeepsBindShapeWhenPaletteReferencesMissingSourceJoint()
    {
        CharacterRig source = Rig("Nichole",
            new CharacterBone(0, "root", -1, [], Vector3.Zero, Quaternion.Identity));
        CharacterRig target = Rig("Nicole Player",
            new CharacterBone(0, "root", -1, [1], Vector3.Zero, Quaternion.Identity),
            new CharacterBone(1, "hand", 0, [], Vector3.UnitX, Quaternion.Identity));
        SurfacePart part = new(1,
            [new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(0, 1, 0)], [], [0, 1, 2])
        {
            Skinning = new SurfaceSkinBinding([1], [255, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0])
        };
        var model = new ModelSurface("Nicole", [part], new Dictionary<uint, SurfaceTexture>())
        {
            SourceSkeleton = source,
            Skeleton = target
        };
        var bindShape = model with { SourceSkeleton = null, Skeleton = null };

        byte[] guarded = ModelSurfaceRasterizer.Render(model, 64, 0, 0, 0, 0, 1,
            PreviewRenderMode.Shaded, token: TestContext.Current.CancellationToken);
        byte[] original = ModelSurfaceRasterizer.Render(bindShape, 64, 0, 0, 0, 0, 1,
            PreviewRenderMode.Shaded, token: TestContext.Current.CancellationToken);

        Assert.Equal(original, guarded);
    }

    private static byte[] SkinnedModel()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(new byte[6]);
        WriteString(writer, "skin-fixture");
        writer.Write((byte)0);
        writer.Write(1f);
        writer.Write(1); // group count
        writer.Write(0); // group id
        writer.Write(1); // variant count
        writer.Write(0u); // material
        writer.Write(0u); // flags
        writer.Write(1u); // reported geometry count
        WriteBone(writer, 0, 0);
        WriteBone(writer, 1, 1);
        writer.Write((byte)2); // weighted vertex stream on
        writer.Write((byte)0); // geometry
        writer.Write(3); // vertices
        WritePosition(writer, new(0, 0, 0));
        WritePosition(writer, new(1, 0, 0));
        WritePosition(writer, new(0, 1, 0));
        writer.Write(new byte[]
        {
            255, 0, 0, 0,
            0, 255, 0, 0,
            128, 127, 0, 0
        });
        writer.Write((byte)6); // variant end
        return stream.ToArray();
    }

    private static CharacterRig Rig(string name, params CharacterBone[] bones) =>
        new(name, bones, 0);

    private static void WriteBone(BinaryWriter writer, ushort index, byte slot)
    {
        writer.Write((byte)1);
        writer.Write(index);
        writer.Write(slot);
    }

    private static void WritePosition(BinaryWriter writer, Vector3 position)
    {
        writer.Write(position.X);
        writer.Write(position.Y);
        writer.Write(position.Z);
        writer.Write(1f); // fourth position component
    }

    private static void WriteString(BinaryWriter writer, string value)
    {
        writer.Write(Encoding.ASCII.GetBytes(value));
        writer.Write((byte)0);
    }
}
