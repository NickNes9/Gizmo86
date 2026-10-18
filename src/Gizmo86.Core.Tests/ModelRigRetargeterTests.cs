using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Tests;

public sealed class ModelRigRetargeterTests
{
    [Fact]
    public void ReadsCharacterHierarchyAndKeepsOpaqueTrailer()
    {
        CharacterRig rig = CharacterRigReader.Read(Rig("Test", [
            (-1, [1], "?Bip01"),
            (0, [], "?Bip01 Pelvis")
        ]));

        Assert.Equal("Test", rig.Name);
        Assert.Equal(2, rig.Bones.Count);
        Assert.Equal(new[] { 1 }, rig.Bones[0].Children);
        Assert.Equal(0, rig.Bones[1].ParentIndex);
        Assert.Equal("?Bip01 Pelvis", rig.Bones[1].Name);
        Assert.Equal(Quaternion.Identity, rig.Bones[0].RestRotation);
        Assert.Equal(20, rig.TrailingByteCount);
    }

    [Fact]
    public void RetargetsOnlyJointIndicesAndFallsBackToNearestMappedAncestor()
    {
        CharacterRig source = CharacterRigReader.Read(Rig("Source", [
            (-1, [1], "?Bip01"),
            (0, [2], "?Bip01 Pelvis"),
            (1, [], "BONE_Chest_L")
        ]));
        CharacterRig target = CharacterRigReader.Read(Rig("Target", [
            (-1, [1], "?Bip01"),
            (0, [2], "?Bip01 Pelvis"),
            (1, [3], "?Bip01 Spine"),
            (2, [], "?Bip01 Head")
        ]));
        byte[] model = Model("sample", [(2, 0xA5), (1, 0x5A)]);

        ModelRigRetargetResult result = ModelRigRetargeter.Retarget(model, source, target);

        Assert.Equal("sample", result.ModelName);
        Assert.Equal(2, result.ReferenceCount);
        Assert.Equal(1, result.ChangedReferenceCount);
        Assert.Contains(result.BoneMappings, mapping => mapping.SourceIndex == 2 && mapping.TargetIndex == 1 && mapping.Reason == "nearest mapped parent");
        Assert.NotEqual(model, result.Bytes);
        Assert.Equal(model.Length, result.Bytes.Length);
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(result.Bytes.AsSpan(43, 2)));
        Assert.Equal((byte)0xA5, result.Bytes[45]);
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(result.Bytes.AsSpan(47, 2)));
        Assert.Equal((byte)0x5A, result.Bytes[49]);

        byte[] expected = model.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(expected.AsSpan(43, 2), 1);
        Assert.Equal(expected, result.Bytes);
    }

    [Fact]
    public void RejectsBoneReferencesOutsideTheSelectedSourceRig()
    {
        CharacterRig rig = CharacterRigReader.Read(Rig("Rig", [(-1, [], "?Bip01")]));
        byte[] model = Model("sample", [(1, 0)]);

        Assert.Throws<InvalidDataException>(() => ModelRigRetargeter.Retarget(model, rig, rig));
    }

    [Fact]
    public void BuildsLocalTranslationCandidatesForDirectParentCompatibleBones()
    {
        CharacterRig source = CharacterRigReader.Read(RigWithPositions("Harry", [
            (-1, [1], "?Bip01", new(0, 0, 0)),
            (0, [], "?Bip01 Pelvis", new(0, 0, 1))
        ]));
        CharacterRig target = CharacterRigReader.Read(RigWithPositions("Target", [
            (-1, [1], "?Bip01", new(0, 0, 0)),
            (0, [], "?Bip01 Pelvis", new(0, 0, 1.25f))
        ]));

        BoneTranslationProfile profile = BoneTranslationProfileBuilder.Build(source, target);
        BoneTranslationEntry pelvis = Assert.Single(profile.Bones, bone => bone.SourceIndex == 1);

        Assert.True(pelvis.DirectNameMatch);
        Assert.True(pelvis.ParentCompatible);
        Assert.Equal(new System.Numerics.Vector3(0, 0, 0.25f), pelvis.LocalTranslationDeltaCandidate);
        Assert.Equal(new System.Numerics.Vector3(0, 0, 0.25f), pelvis.RootRelativePositionDifference);
        Assert.Equal(2, profile.ParentCompatibleDirectMatchCount);
    }

    [Fact]
    public void DoesNotInventTranslationForParentFallbackBones()
    {
        CharacterRig source = CharacterRigReader.Read(RigWithPositions("Harry", [
            (-1, [1], "?Bip01", new(0, 0, 0)),
            (0, [2], "?Bip01 Pelvis", new(0, 0, 1)),
            (1, [], "BONE_Chest_L", new(0, 0, 2))
        ]));
        CharacterRig target = CharacterRigReader.Read(RigWithPositions("Target", [
            (-1, [1], "?Bip01", new(0, 0, 0)),
            (0, [], "?Bip01 Pelvis", new(0, 0, 1))
        ]));

        BoneTranslationProfile profile = BoneTranslationProfileBuilder.Build(source, target);
        BoneTranslationEntry fallback = Assert.Single(profile.Bones, bone => bone.SourceIndex == 2);

        Assert.Equal("nearest mapped parent", fallback.MappingReason);
        Assert.False(fallback.DirectNameMatch);
        Assert.False(fallback.ParentCompatible);
        Assert.Null(fallback.LocalTranslationDeltaCandidate);
        Assert.Null(fallback.RootRelativePositionDifference);
    }
    private static byte[] Rig(string name, (int Parent, int[] Children, string Name)[] bones)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        WriteString(writer, name);
        writer.Write(bones.Length);
        foreach ((int parent, int[] children, string boneName) in bones)
        {
            writer.Write(parent);
            writer.Write(children.Length);
            foreach (int child in children) writer.Write(child);
            writer.Write(new byte[156]);
            WriteString(writer, boneName);
        }
        writer.Write(new byte[20]);
        return stream.ToArray();
    }

    private static byte[] RigWithPositions(string name, (int Parent, int[] Children, string Name, System.Numerics.Vector3 Position)[] bones)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        WriteString(writer, name);
        writer.Write(bones.Length);
        foreach ((int parent, int[] children, string boneName, System.Numerics.Vector3 position) in bones)
        {
            writer.Write(parent);
            writer.Write(children.Length);
            foreach (int child in children) writer.Write(child);
            writer.Write(position.X);
            writer.Write(position.Y);
            writer.Write(position.Z);
            writer.Write(new byte[144]);
            WriteString(writer, boneName);
        }
        writer.Write(new byte[20]);
        return stream.ToArray();
    }
    private static byte[] Model(string name, (ushort Bone, byte Tag)[] references)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(new byte[6]);
        WriteString(writer, name);
        writer.Write((byte)0); // secondary model-header terminator
        writer.Write(1f);      // model scale
        writer.Write(1);       // groups
        writer.Write(0);       // group id
        writer.Write(1);       // variants
        writer.Write(0u);      // material id
        writer.Write(0u);      // vertex flags
        writer.Write(0u);      // reported geometry count
        foreach ((ushort bone, byte tag) in references)
        {
            writer.Write((byte)1);
            writer.Write(bone);
            writer.Write(tag);
        }
        writer.Write((byte)0); // zero-vertex geometry block
        writer.Write(0);
        writer.Write((byte)6); // variant end
        writer.Write(new byte[] { 0xDE, 0xAD }); // opaque trailing bytes
        return stream.ToArray();
    }

    private static void WriteString(BinaryWriter writer, string value)
    {
        writer.Write(Encoding.ASCII.GetBytes(value));
        writer.Write((byte)0);
    }
}
