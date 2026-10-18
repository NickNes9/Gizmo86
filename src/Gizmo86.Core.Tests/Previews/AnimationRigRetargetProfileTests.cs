using System.Numerics;
using System.Buffers.Binary;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Tests.Previews;

public sealed class AnimationRigRetargetProfileTests
{
    [Fact]
    public void StoresCompatiblePerBoneSegmentRatios()
    {
        CharacterRig source = Rig("Harry", spineLength: 12);
        CharacterRig target = Rig("StClair", spineLength: 15);

        AnimationRigRetargetProfile profile = AnimationRigRetargetProfileBuilder.Build(source, target);
        AnimationBoneRetargetMapping spine = Assert.Single(profile.Bones,
            mapping => mapping.Bone.SourceName == "Spine");

        Assert.True(spine.ParentCompatible);
        Assert.Equal(12, spine.SourceSegmentLength);
        Assert.Equal(15, spine.TargetSegmentLength);
        Assert.Equal(1.25f, spine.TranslationScale);
    }

    [Fact]
    public void AppliesTranslationRatioToHarryMotionWhileKeepingTargetRestLength()
    {
        CharacterRig harry = Rig("Harry", spineLength: 12);
        CharacterRig bittenbinder = Rig("Bittenbinder", spineLength: 15);
        var absentRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.Absent, 0, null, null);
        var absentVector = new AnimationChannelValue<Vector3>(AnimationChannelStorage.Absent, 0, null, null);
        var channels = new AnimationClipChannelData([
            new(absentRotation, absentVector, absentVector),
            new(absentRotation, absentVector,
                new(AnimationChannelStorage.FloatTable, 1, null, new Vector3(2, 0, 0)))
        ]);
        AnimationClip clip = new("HarryAnimTest", 0, 0, [new(0, 0, 0), new(0, 0, 0)], 1,
            [0, 2, 0, 0], 0, [], Vector3.Zero, false, Vector4.Zero, false, false, [], 0);

        AnimationPoseSample pose = AnimationPoseSampler.Sample(
            clip, channels, harry, bittenbinder, bittenbinder, 1);

        // The target keeps its 15-unit bind segment and receives Harry's 2-unit animated
        // translation scaled by the precomputed 15/12 ratio.
        Assert.Equal(new Vector3(17.5f, 0, 0), pose.Rig.Bones[1].RestPosition);
    }

    [Fact]
    public void DoesNotScaleRootMotionOrBonesWithDifferentParentChains()
    {
        CharacterRig source = new("Harry",
        [
            new CharacterBone(0, "Bip01", -1, [1, 2], Vector3.Zero),
            new CharacterBone(1, "Spine", 0, [], new Vector3(12, 0, 0)),
            new CharacterBone(2, "Thigh", 0, [], new Vector3(0, -8, 0))
        ], 0);
        CharacterRig target = new("Graham",
        [
            new CharacterBone(0, "Bip01", -1, [1, 2], Vector3.Zero),
            new CharacterBone(1, "Spine", 0, [], new Vector3(15, 0, 0)),
            new CharacterBone(2, "Thigh", 1, [], new Vector3(0, -8, 0))
        ], 0);

        AnimationRigRetargetProfile profile = AnimationRigRetargetProfileBuilder.Build(source, target);

        Assert.Equal(1f, Assert.Single(profile.Bones, mapping => mapping.Bone.SourceName == "Bip01").TranslationScale);
        AnimationBoneRetargetMapping thigh = Assert.Single(profile.Bones,
            mapping => mapping.Bone.SourceName == "Thigh");
        Assert.False(thigh.ParentCompatible);
        Assert.Equal(1f, thigh.TranslationScale);
    }

    [Fact]
    public void RuntimePacketContainsOnlyOneToOneParentCompatibleBoneLinks()
    {
        CharacterRig source = new("Harry",
        [
            new CharacterBone(0, "Bip01", -1, [1, 2], Vector3.Zero),
            new CharacterBone(1, "Spine", 0, [], new Vector3(12, 0, 0)),
            new CharacterBone(2, "Thigh", 0, [], new Vector3(0, -8, 0))
        ], 0);
        CharacterRig target = new("Graham",
        [
            new CharacterBone(0, "Bip01", -1, [1, 2], Vector3.Zero),
            new CharacterBone(1, "Spine", 0, [], new Vector3(15, 0, 0)),
            new CharacterBone(2, "Thigh", 1, [], new Vector3(0, -8, 0))
        ], 0);

        byte[] packet = AnimationRuntimeRetargetPacketBuilder.Build(0x035980CA, source, target);

        Assert.Equal("GZRT", System.Text.Encoding.ASCII.GetString(packet, 0, 4));
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)));
        Assert.Equal((ushort)20, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)));
        Assert.Equal(0x035980CAu, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)));
        Assert.Equal((ushort)3, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)));
        Assert.Equal((ushort)3, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)));
        Assert.Equal((ushort)2, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)));
        Assert.Equal(1.25f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(20 + 12)));
        Assert.Equal(36, packet.Length);
    }

    [Fact]
    public void RuntimePlayerPacketKeepsPlayerBoneLayoutAndUsesAppearanceSegmentRatios()
    {
        CharacterRig player = new("Harry",
        [
            new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "Spine", 0, [], new Vector3(12, 0, 0))
        ], 0);
        CharacterRig appearance = new("StClair",
        [
            new CharacterBone(0, "Bip01", -1, [2], Vector3.Zero),
            new CharacterBone(1, "Accessory", 0, [], new Vector3(0, 1, 0)),
            new CharacterBone(2, "Spine", 0, [], new Vector3(15, 0, 0))
        ], 0);

        byte[] packet = AnimationRuntimeRetargetPacketBuilder.BuildForPlayerRig(0x035980CA, player, appearance);

        Assert.Equal((ushort)2, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)));
        Assert.Equal((ushort)2, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)));
        Assert.Equal((ushort)2, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)));
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(20)));
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(22)));
        Assert.Equal(1f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(24)));
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(28)));
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(30)));
        Assert.Equal(1.25f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(32)));
        Assert.Equal(36, packet.Length);
    }

    [Fact]
    public void RuntimePlayerPacketKeepsHandAndFingerTranslationsAtPlayerScale()
    {
        CharacterRig player = new("Harry",
        [
            new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "Hand", 0, [2], new Vector3(12, 0, 0)),
            new CharacterBone(2, "Finger0", 1, [], new Vector3(13, 0, 0))
        ], 0);
        CharacterRig appearance = new("StClair",
        [
            new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "Hand", 0, [2], new Vector3(15, 0, 0)),
            new CharacterBone(2, "Finger0", 1, [], new Vector3(18, 0, 0))
        ], 0);
        byte[] packet = AnimationRuntimeRetargetPacketBuilder.BuildForPlayerRig(0x035980CA, player, appearance);

        Assert.Equal((ushort)3, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)));
        Assert.Equal((ushort)3, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)));
        Assert.Equal((ushort)3, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)));
        Assert.Equal(1f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(24)));
        Assert.Equal(1f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(32)));
        Assert.Equal(1f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(40)));
        Assert.Equal(44, packet.Length);
    }

    [Fact]
    public void DisabledRuntimePacketClearsAnEarlierCharacterProfile()
    {
        byte[] packet = AnimationRuntimeRetargetPacketBuilder.CreateDisabled(0xC9252A08);

        Assert.Equal(20, packet.Length);
        Assert.Equal(0xC9252A08u, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(8)));
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)));
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14)));
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)));
    }

    private static CharacterRig Rig(string name, float spineLength) => new(name,
    [
        new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero, Quaternion.Identity),
        new CharacterBone(1, "Spine", 0, [], new Vector3(spineLength, 0, 0), Quaternion.Identity)
    ], 0);
}
