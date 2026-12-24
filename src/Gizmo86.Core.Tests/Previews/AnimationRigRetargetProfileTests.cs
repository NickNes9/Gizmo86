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
    public void NativeRigPacketPreservesHierarchyAcrossWrapperAndSkippedBones()
    {
        CharacterRig source = new("Harry",
        [
            new CharacterBone(0, "?Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "?Bip01 Spine", 0, [2], new Vector3(0, 0, 1)),
            new CharacterBone(2, "?Bip01 Spine2", 1, [3], new Vector3(0, 0, 2)),
            new CharacterBone(3, "?Bip01 Neck", 2, [4], new Vector3(0, 0, 3)),
            new CharacterBone(4, "?Bip01 Neck1", 3, [], new Vector3(0, 0, 4))
        ], 0);
        CharacterRig target = new("StClair",
        [
            new CharacterBone(0, "?_Scene Root", -1, [1], Vector3.Zero),
            new CharacterBone(1, "?Bip01", 0, [2], Vector3.Zero),
            new CharacterBone(2, "?Bip01 Spine", 1, [3], new Vector3(0, 0, 1)),
            new CharacterBone(3, "?Bip01 Neck", 2, [], new Vector3(0, 0, 3))
        ], 0);

        byte[] packet = BuildTestNativePacket(
            0x035980CA, source, target, motionPercent: 75);
        Assert.Equal((ushort)76, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(18)));
        int nativeMappingCount = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16));
        int metadataOffset = 20 + nativeMappingCount * 8;
        int sourceBoneCount = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12));
        int targetMetadataOffset = metadataOffset + sourceBoneCount * 32;

        Assert.Equal((ushort)2, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)));
        Assert.Equal((ushort)5, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16)));
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(20)));
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(22)));
        Assert.Equal((ushort)4, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(36)));
        Assert.Equal((ushort)3, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(38)));
        Assert.Equal(2.0f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(40)), 5);
        Assert.Equal(2, BinaryPrimitives.ReadInt16LittleEndian(packet.AsSpan(metadataOffset + 3 * 32)));
        Assert.Equal(2, BinaryPrimitives.ReadInt16LittleEndian(packet.AsSpan(targetMetadataOffset + 3 * 32)));
        int targetBoneCount = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14));
        Assert.Equal(metadataOffset + (sourceBoneCount + targetBoneCount) * 32, packet.Length);
    }

    [Fact]
    public void NativeRigRetargetKeepsLegacyFullMotionHeaderAtOneHundredPercent()
    {
        CharacterRig source = new("Harry", [
            new CharacterBone(0, "Bip01", -1, [], Vector3.Zero)
        ], 0);
        CharacterRig target = new("StClair", [
            new CharacterBone(0, "Bip01", -1, [], Vector3.Zero)
        ], 0);

        byte[] packet = BuildTestNativePacket(
            0x035980CA, source, target);

        Assert.Equal((ushort)2, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)));
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(18)));
    }

    [Fact]
    public void StClaireNativeRigCombinesHarrySpineNeckSegmentsAtTheirSourceEndpoints()
    {
        CharacterRig source = new("Harry",
        [
            new CharacterBone(0, "?Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "?Bip01 Pelvis", 0, [2], new Vector3(0, 0, 1)),
            new CharacterBone(2, "?Bip01 Spine", 1, [3], new Vector3(0, 0, 2)),
            new CharacterBone(3, "?Bip01 Spine1", 2, [4], new Vector3(0, 0, 3)),
            new CharacterBone(4, "?Bip01 Spine2", 3, [5], new Vector3(0, 0, 4)),
            new CharacterBone(5, "?Bip01 Spine3", 4, [6], new Vector3(0, 0, 5)),
            new CharacterBone(6, "?Bip01 Neck", 5, [7], new Vector3(0, 0, 6)),
            new CharacterBone(7, "?Bip01 Neck1", 6, [8], new Vector3(0, 0, 7)),
            new CharacterBone(8, "?Bip01 Head", 7, [], new Vector3(0, 0, 8))
        ], 0);
        CharacterRig target = new("StClair",
        [
            new CharacterBone(0, "?_Scene Root", -1, [1], Vector3.Zero),
            new CharacterBone(1, "?Bip01", 0, [2], Vector3.Zero),
            new CharacterBone(2, "?Bip01 Pelvis", 1, [3], new Vector3(0, 0, 1)),
            new CharacterBone(3, "?Bip01 Spine", 2, [4], new Vector3(0, 0, 2)),
            new CharacterBone(4, "?Bip01 Spine1", 3, [5], new Vector3(0, 0, 4)),
            new CharacterBone(5, "?Bip01 Neck", 4, [6], new Vector3(0, 0, 6)),
            new CharacterBone(6, "?Bip01 Head", 5, [], new Vector3(0, 0, 7))
        ], 0);

        byte[] packet = BuildTestNativePacket(
            0x035980CA, source, target, motionPercent: 75);
        Assert.Equal((ushort)76, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(18)));
        int mappingCount = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16));
        var links = Enumerable.Range(0, mappingCount).ToDictionary(
            index => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(20 + index * 8 + 2)),
            index => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(20 + index * 8)));
        Assert.Equal((ushort)3, links[3]); // StClair Spine receives the end of Harry Spine + Spine1.
        Assert.Equal((ushort)6, links[4]); // StClair Spine1 receives the end of Harry Spine2 + Spine3 + Neck.
        Assert.Equal((ushort)7, links[5]); // StClair Neck receives Harry Neck1.
        Assert.Equal((ushort)8, links[6]); // Head keeps Harry Head.
        int metadataOffset = 20 + mappingCount * 8;
        int sourceBoneCount = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12));
        int targetMetadataOffset = metadataOffset + sourceBoneCount * 32;
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneCollapsedSegmentRootFlag,
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(metadataOffset + 2 * 32 + 2)));
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneCollapsedSegmentEndFlag,
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(metadataOffset + 3 * 32 + 2)));
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneCollapsedSegmentRootFlag,
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(metadataOffset + 4 * 32 + 2)));
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneCollapsedSegmentEndFlag,
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(metadataOffset + 6 * 32 + 2)));
        Assert.Equal((ushort)0,
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(metadataOffset + 5 * 32 + 2)));
        Assert.Equal((ushort)0,
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(metadataOffset + 7 * 32 + 2)));
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag |
            AnimationRuntimeRetargetPacketBuilder.NativeRigBoneCenterPivotFlag,
            BinaryPrimitives.ReadUInt16LittleEndian(
                packet.AsSpan(targetMetadataOffset + 2 * 32 + 2)));
        foreach (int targetIndex in new[] { 3, 4 })
            Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag,
                BinaryPrimitives.ReadUInt16LittleEndian(
                    packet.AsSpan(targetMetadataOffset + targetIndex * 32 + 2)));
        foreach (int targetIndex in new[] { 5, 6 })
            Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag,
                BinaryPrimitives.ReadUInt16LittleEndian(
                    packet.AsSpan(targetMetadataOffset + targetIndex * 32 + 2)));
        foreach (int sourceIndex in new[] { 3, 5, 6 })
            Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(
                packet.AsSpan(metadataOffset + sourceIndex * 32 + 2)) &
                AnimationRuntimeRetargetPacketBuilder.NativeRigBoneIgnoreAnimationFlag);

        float ReadTargetScale(int targetIndex)
        {
            int entryOffset = Enumerable.Range(0, mappingCount)
                .Select(index => 20 + index * 8)
                .Single(offset => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(offset + 2)) == targetIndex);
            return BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(entryOffset + 4));
        }
        Assert.Equal(1.0f, ReadTargetScale(3));
        Assert.Equal(2.0f, ReadTargetScale(4));
        Assert.Equal(2.0f, ReadTargetScale(5));
    }

    [Fact]
    public void StClaireNativeRigMapsHarryFacialJointsToTheirWeightedTargets()
    {
        CharacterRig source = new("Harry",
        [
            new CharacterBone(0, "?Bip01", -1, [], Vector3.Zero),
            new CharacterBone(1, "?Bip01 Head", 0, [], new Vector3(0, 0, 8)),
            new CharacterBone(2, "?EyeLidBone", 1, [], Vector3.Zero),
            new CharacterBone(3, "?L_EyeBall", 1, [], Vector3.Zero),
            new CharacterBone(4, "?R_EyeBall", 1, [], Vector3.Zero),
            new CharacterBone(5, "?L_EyeBrowBone", 1, [], Vector3.Zero),
            new CharacterBone(6, "?R_EyeBrowBone", 1, [], Vector3.Zero),
            new CharacterBone(7, "?JawBone", 1, [], Vector3.Zero),
            new CharacterBone(8, "?BottomLipBone", 7, [], Vector3.Zero),
            new CharacterBone(9, "?L_LipBone", 1, [], Vector3.Zero),
            new CharacterBone(10, "?R_LipBone", 1, [], Vector3.Zero),
            new CharacterBone(11, "?UpperLipBone", 1, [], Vector3.Zero),
            new CharacterBone(12, "?F_HairBone", 1, [], Vector3.Zero)
        ], 0);
        CharacterRig target = new("StClair",
        [
            new CharacterBone(0, "?_Scene Root", -1, [], Vector3.Zero),
            new CharacterBone(1, "?Bip01", 0, [], Vector3.Zero),
            new CharacterBone(2, "?Bip01 Head", 1, [], new Vector3(0, 0, 8)),
            new CharacterBone(3, "?BONE_Eyelids_01", 2, [], Vector3.Zero),
            new CharacterBone(4, "?BONE_Eye_Left_01", 2, [], Vector3.Zero),
            new CharacterBone(5, "?BONE_Eye_Right_01", 2, [], Vector3.Zero),
            new CharacterBone(6, "?BONE_Brow_Left_01", 2, [], Vector3.Zero),
            new CharacterBone(7, "?BONE_Brow_Right_01", 2, [], Vector3.Zero),
            new CharacterBone(8, "?BONE_Jaw_01", 2, [], Vector3.Zero),
            new CharacterBone(9, "?BONE_Lip_Lower_01", 8, [], Vector3.Zero),
            new CharacterBone(10, "?BONE_Lip_Left_01", 2, [], Vector3.Zero),
            new CharacterBone(11, "?BONE_Lip_Right_01", 2, [], Vector3.Zero),
            new CharacterBone(12, "?BONE_Lip_Upper_01", 2, [], Vector3.Zero)
        ], 0);

        byte[] packet = BuildTestNativePacket(0x035980CA, source, target);
        int mappingCount = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16));
        var links = Enumerable.Range(0, mappingCount).ToDictionary(
            index => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(20 + index * 8 + 2)),
            index => BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(20 + index * 8)));
        (int Source, int Target)[] facePairs =
        [
            (2, 3), (3, 4), (4, 5), (5, 6), (6, 7),
            (7, 8), (8, 9), (9, 10), (10, 11), (11, 12)
        ];

        Assert.Equal(14, mappingCount); // Root, both feet, head, and ten facial joints.
        foreach ((int sourceIndex, int targetIndex) in facePairs)
            Assert.Equal((ushort)sourceIndex, links[(ushort)targetIndex]);
        Assert.DoesNotContain((ushort)12, links.Values); // Harry's unmatched hair channel stays omitted.

        int targetMetadataOffset = AnimationRuntimeRetargetPacketBuilder.HeaderBytes +
            mappingCount * AnimationRuntimeRetargetPacketBuilder.EntryBytes +
            (source.Bones.Count + 2) * AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes;
        foreach (var (_, targetIndex) in facePairs)
            Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag,
                BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(targetMetadataOffset +
                    targetIndex * AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes + 2)));
    }

    [Fact]
    public void StClaireMappedChannelsStayTargetLocalAcrossDifferentParentChains()
    {
        CharacterRig source = new("Harry",
        [
            new CharacterBone(0, "Bip01", -1, [], Vector3.Zero),
            new CharacterBone(1, "Bip01 Pelvis", 0, [], new Vector3(0, 0, 1)),
            new CharacterBone(2, "Bip01 Spine", 1, [], new Vector3(0, 0, 2)),
            new CharacterBone(3, "Bip01 Spine1", 2, [], new Vector3(0, 0, 3)),
            new CharacterBone(4, "Bip01 Spine2", 3, [], new Vector3(0, 0, 4)),
            new CharacterBone(5, "Bip01 Spine3", 4, [], new Vector3(0, 0, 5)),
            new CharacterBone(6, "Bip01 Neck", 5, [], new Vector3(0, 0, 6)),
            new CharacterBone(7, "Bip01 Neck1", 6, [], new Vector3(0, 0, 7)),
            new CharacterBone(8, "Bip01 Head", 7, [], new Vector3(0, 0, 8)),
            new CharacterBone(9, "Bip01 L Thigh", 2, [], new Vector3(1, 0, 2)),
            new CharacterBone(10, "Bip01 L Clavicle", 6, [], new Vector3(1, 0, 6)),
            new CharacterBone(11, "Bip01 L UpperArm", 10, [], new Vector3(2, 0, 6)),
            new CharacterBone(12, "Bip01 L Forearm", 11, [], new Vector3(3, 0, 6))
        ], 0);
        CharacterRig target = new("StClair",
        [
            new CharacterBone(0, "_Scene Root", -1, [], Vector3.Zero),
            new CharacterBone(1, "Bip01", 0, [], Vector3.Zero),
            new CharacterBone(2, "Bip01 Pelvis", 1, [], new Vector3(0, 0, 1)),
            new CharacterBone(3, "Bip01 Spine", 2, [], new Vector3(0, 0, 2)),
            new CharacterBone(4, "Bip01 Spine1", 3, [], new Vector3(0, 0, 4)),
            new CharacterBone(5, "Bip01 Neck", 4, [], new Vector3(0, 0, 6)),
            new CharacterBone(6, "Bip01 Head", 5, [], new Vector3(0, 0, 7)),
            new CharacterBone(7, "Bip01 L Thigh", 3, [], new Vector3(1, 0, 2)),
            new CharacterBone(8, "Bip01 L Clavicle", 5, [], new Vector3(1, 0, 6)),
            new CharacterBone(9, "Bip01 L UpperArm", 8, [], new Vector3(2, 0, 6)),
            new CharacterBone(10, "Bip01 L Forearm", 9, [], new Vector3(3, 0, 6))
        ], 0);

        byte[] packet = BuildTestNativePacket(
            0x035980CA, source, target);
        int mappingCount = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16));
        int targetMetadataOffset = AnimationRuntimeRetargetPacketBuilder.HeaderBytes +
            mappingCount * AnimationRuntimeRetargetPacketBuilder.EntryBytes +
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)) *
            AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes;
        ushort Flags(int targetIndex) => BinaryPrimitives.ReadUInt16LittleEndian(
            packet.AsSpan(targetMetadataOffset + targetIndex * AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes + 2));

        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag |
            AnimationRuntimeRetargetPacketBuilder.NativeRigBoneCenterPivotFlag, Flags(2));
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag, Flags(7));
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag, Flags(8));
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag, Flags(9));
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag, Flags(10));
    }

    [Fact]
    public void NativeRigPacketUsesTargetPivotsForCompatibleHandChannelsAndKeepsRootFixed()
    {
        CharacterRig source = new("Harry",
        [
            new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "Bip01 Forearm", 0, [2], new Vector3(0, 0, 2)),
            new CharacterBone(2, "Bip01 Hand", 1, [3], new Vector3(1, 0, 2)),
            new CharacterBone(3, "Bip01 Finger0", 2, [], new Vector3(2, 0, 2))
        ], 0);
        CharacterRig target = new("StClair",
        [
            new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "Bip01 Forearm", 0, [2], new Vector3(0, 0, 3)),
            new CharacterBone(2, "Bip01 Hand", 1, [3], new Vector3(1.3f, 0, 3)),
            new CharacterBone(3, "Bip01 Finger0", 2, [], new Vector3(2.5f, 0, 3))
        ], 0);

        byte[] packet = BuildTestNativePacket(
            0x035980CA, source, target);
        int entries = AnimationRuntimeRetargetPacketBuilder.HeaderBytes;

        int mappingCount = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16));
        Assert.Equal((ushort)6, mappingCount);
        Assert.Equal(1.5f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(entries + 1 * 8 + 4)));
        Assert.Equal(1.3f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(entries + 2 * 8 + 4)), 5);
        Assert.Equal(1.2f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(entries + 3 * 8 + 4)), 5);
        int metadataOffset = AnimationRuntimeRetargetPacketBuilder.HeaderBytes +
            mappingCount * AnimationRuntimeRetargetPacketBuilder.EntryBytes;
        int targetMetadataOffset = metadataOffset +
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)) *
            AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes;
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneFixedRootFlag,
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(metadataOffset + 2)));
        Assert.Equal((ushort)(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag |
            AnimationRuntimeRetargetPacketBuilder.NativeRigBonePlacementRootFlag),
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(targetMetadataOffset + 2)));
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag,
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(targetMetadataOffset +
                2 * AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes + 2)));
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneDirectChannelFlag,
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(targetMetadataOffset +
                3 * AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes + 2)));
    }

    [Fact]
    public void NativeRootMotionPacketUsesIdleReferenceAndPreservesActorTravel()
    {
        CharacterRig source = new("Harry",
        [
            new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "Bip01 Head", 0, [], new Vector3(0, 0, 4))
        ], 0);
        CharacterRig target = new("StClair",
        [
            new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "Bip01 Head", 0, [], new Vector3(0, 0, 5))
        ], 0);
        var reference = new AnimationRootMotionReference(
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.4f), new Vector3(0.1f, -0.2f, 0.3f));

        byte[] packet = BuildTestNativePacket(0x035980CA, source, target,
            rootMotionReference: reference);

        Assert.Equal((ushort)3, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)));
        ushort mappingCount = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16));
        Assert.Equal(1f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(
            AnimationRuntimeRetargetPacketBuilder.HeaderBytes + 4)), 5);
        int sourceMetadataOffset = AnimationRuntimeRetargetPacketBuilder.HeaderBytes +
            mappingCount * AnimationRuntimeRetargetPacketBuilder.EntryBytes;
        Assert.Equal((ushort)(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneFixedRootFlag |
            AnimationRuntimeRetargetPacketBuilder.NativeRigBoneRootMotionFlag),
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(sourceMetadataOffset + 2)));
        int referenceOffset = sourceMetadataOffset +
            (BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)) +
             BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(14))) *
            AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes;
        Assert.Equal(reference.NeutralRotation.X,
            BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(referenceOffset)), 6);
        Assert.Equal(reference.NeutralTranslation.X,
            BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(referenceOffset + 16)), 6);
        Assert.Equal(reference.NeutralTranslation.Z,
            BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(referenceOffset + 24)), 6);
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRootMotionReferenceBytes,
            packet.Length - referenceOffset);
    }

    [Fact]
    public void NativeRenderRigPacketMarksPelvisAsAnimationCenterPivot()
    {
        CharacterRig source = new("Harry",
        [
            new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "Bip01 Head", 0, [], new Vector3(0, 0, 4))
        ], 0);
        CharacterRig target = new("StClair",
        [
            new CharacterBone(0, "Bip01", -1, [1, 2], Vector3.Zero),
            new CharacterBone(1, "Bip01 Pelvis", 0, [], new Vector3(0, 0, 3)),
            new CharacterBone(2, "Bip01 Head", 0, [], new Vector3(0, 0, 5))
        ], 0);

        byte[] packet = BuildTestNativePacket(0x035980CA, source, target,
            rootMotionReference: new AnimationRootMotionReference(Quaternion.Identity, Vector3.Zero));
        ushort mappingCount = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16));
        int targetMetadataOffset = AnimationRuntimeRetargetPacketBuilder.HeaderBytes +
            mappingCount * AnimationRuntimeRetargetPacketBuilder.EntryBytes +
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(12)) *
            AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes;

        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRigBoneCenterPivotFlag,
            BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(targetMetadataOffset +
                AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes + 2)));
    }

    [Fact]
    public void NativeGroundContactPacketAppendsFiniteMeshDerivedSoleOffset()
    {
        CharacterRig source = new("Harry",
        [
            new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "Bip01 Head", 0, [], new Vector3(0, 0, 4))
        ], 0);
        CharacterRig target = new("StClair",
        [
            new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "Bip01 Head", 0, [], new Vector3(0, 0, 5))
        ], 0);
        var reference = new AnimationRootMotionReference(Quaternion.Identity, Vector3.Zero);

        byte[] packet = BuildTestNativePacket(0x035980CA, source, target,
            rootMotionReference: reference, groundContactOffsetZ: -0.125f);

        Assert.Equal((ushort)4, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)));
        int referenceOffset = packet.Length - AnimationRuntimeRetargetPacketBuilder.NativeRootMotionReferenceBytes -
            AnimationRuntimeRetargetPacketBuilder.NativeGroundContactOffsetBytes;
        Assert.Equal(0f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(referenceOffset + 24)), 6);
        Assert.Equal(-0.125f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(referenceOffset + 28)), 6);
        Assert.Equal(AnimationRuntimeRetargetPacketBuilder.NativeRootMotionReferenceBytes +
            AnimationRuntimeRetargetPacketBuilder.NativeGroundContactOffsetBytes,
            packet.Length - referenceOffset);
    }

    [Fact]
    public void NativeContactPacketCarriesWeightedSoleAnchorsAndSourceGroundPlane()
    {
        CharacterRig sourceRig = AddTestToeContacts(
            GroundRig("Harry", rootZ: 1, headZ: 5, leftFootZ: 0.8f, rightFootZ: 0.7f));
        CharacterRig targetRig = AddTestToeContacts(
            GroundRig("StClair", rootZ: -2, headZ: 3, leftFootZ: -1.6f, rightFootZ: -1.7f));
        ModelSurface sourceModel = SoleSurface("Harry", leftBone: 2, rightBone: 3,
            leftSoleZ: 0.8f, rightSoleZ: 0.7f);
        ModelSurface targetModel = SoleSurface("StClair", leftBone: 2, rightBone: 3,
            leftSoleZ: -1.6f, rightSoleZ: -1.7f);
        var reference = new AnimationRootMotionReference(Quaternion.Identity, Vector3.Zero);

        byte[] packet = AnimationRuntimeRetargetPacketBuilder.BuildForNativeRenderRig(
            0x035980CA, sourceRig, targetRig, 100, reference, -0.125f,
            sourceContactModel: sourceModel, targetContactModel: targetModel);

        Assert.Equal((ushort)5, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)));
        int mappingCount = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(16));
        int metadataOffset = AnimationRuntimeRetargetPacketBuilder.HeaderBytes +
            mappingCount * AnimationRuntimeRetargetPacketBuilder.EntryBytes;
        int rigBytes = (sourceRig.Bones.Count + targetRig.Bones.Count) *
            AnimationRuntimeRetargetPacketBuilder.NativeRigBoneBytes;
        int sourceGroundOffset = metadataOffset + rigBytes +
            AnimationRuntimeRetargetPacketBuilder.NativeRootMotionReferenceBytes +
            AnimationRuntimeRetargetPacketBuilder.NativeGroundContactOffsetBytes;
        Assert.Equal(-0.25f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(sourceGroundOffset)), 5);
        int anchors = sourceGroundOffset + sizeof(float);
        Assert.Equal(4 * AnimationRuntimeRetargetPacketBuilder.NativeContactPointBytes,
            packet.Length - anchors);
        Assert.Equal(0.8f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(anchors + 8)), 5);
        Assert.Equal((ushort)2, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(anchors + 12)));
        Assert.Equal((byte)255, packet[anchors + 20]);
        int targetLeft = anchors + 2 * AnimationRuntimeRetargetPacketBuilder.NativeContactPointBytes;
        Assert.Equal(-1.6f, BinaryPrimitives.ReadSingleLittleEndian(packet.AsSpan(targetLeft + 8)), 5);
        Assert.Equal((ushort)2, BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(targetLeft + 12)));
    }

    [Fact]
    public void GroundContactOffsetUsesWeightedFootSolesRelativeToEachRigRoot()
    {
        CharacterRig sourceRig = GroundRig("Harry", rootZ: 1, headZ: 5, leftFootZ: 0.8f, rightFootZ: 0.7f);
        CharacterRig targetRig = GroundRig("StClair", rootZ: -2, headZ: 3, leftFootZ: -1.6f, rightFootZ: -1.7f);
        ModelSurface sourceModel = SoleSurface("Harry", leftBone: 2, rightBone: 3,
            leftSoleZ: 0.8f, rightSoleZ: 0.7f);
        ModelSurface targetModel = SoleSurface("StClair", leftBone: 2, rightBone: 3,
            leftSoleZ: -1.6f, rightSoleZ: -1.7f);

        float offset = AnimationRuntimeRetargetPacketBuilder.CalculateGroundContactOffsetZ(
            sourceModel, sourceRig, targetModel, targetRig);

        Assert.Equal(-0.6f, offset, 5);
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

    private static byte[] BuildTestNativePacket(uint targetResourceKey, CharacterRig sourceRig,
        CharacterRig targetRig, int motionPercent = 100,
        AnimationRootMotionReference? rootMotionReference = null,
        float? groundContactOffsetZ = null) =>
        AnimationRuntimeRetargetPacketBuilder.BuildForNativeRenderRig(targetResourceKey,
            AddTestToeContacts(sourceRig), AddTestToeContacts(targetRig), motionPercent,
            rootMotionReference, groundContactOffsetZ);

    private static CharacterRig GroundRig(string name, float rootZ, float headZ,
        float leftFootZ, float rightFootZ) => new(name,
    [
        new CharacterBone(0, "Bip01", -1, [1, 2, 3], new Vector3(0, 0, rootZ)),
        new CharacterBone(1, "Bip01 Head", 0, [], new Vector3(0, 0, headZ)),
        new CharacterBone(2, "Bip01 L Foot", 0, [], new Vector3(0, 0, leftFootZ)),
        new CharacterBone(3, "Bip01 R Foot", 0, [], new Vector3(0, 0, rightFootZ))
    ], 0);

    private static ModelSurface SoleSurface(string name, int leftBone, int rightBone,
        float leftSoleZ, float rightSoleZ) => new(name,
    [
        new SurfacePart(0, [new Vector3(0, 0, leftSoleZ)], [], [])
        {
            Skinning = new SurfaceSkinBinding([leftBone], [255, 0, 0, 0])
        },
        new SurfacePart(0, [new Vector3(0, 0, rightSoleZ)], [], [])
        {
            Skinning = new SurfaceSkinBinding([rightBone], [255, 0, 0, 0])
        },
        new SurfacePart(0, [new Vector3(0, 0, -100)], [], [])
    ], new Dictionary<uint, SurfaceTexture>());

    private static CharacterRig AddTestToeContacts(CharacterRig rig)
    {
        List<CharacterBone> bones = rig.Bones.ToList();
        CharacterBone root = bones.Single(bone => bone.Name.TrimStart('?') == "Bip01");
        int leftIndex = bones.Count;
        int rightIndex = leftIndex + 1;
        bones[root.Index] = root with
        {
            Children = root.Children.Concat([leftIndex, rightIndex]).ToArray()
        };
        string prefix = root.Name.StartsWith('?') ? "?" : string.Empty;
        Vector3 center = root.RestPosition;
        bones.Add(new(leftIndex, $"{prefix}Bip01 L Toe0", root.Index, [],
            center + new Vector3(-0.25f, 0, -0.1f)));
        bones.Add(new(rightIndex, $"{prefix}Bip01 R Toe0", root.Index, [],
            center + new Vector3(0.25f, 0, -0.1f)));
        return rig with { Bones = bones };
    }
    private static CharacterRig Rig(string name, float spineLength) => new(name,
    [
        new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero, Quaternion.Identity),
        new CharacterBone(1, "Spine", 0, [], new Vector3(spineLength, 0, 0), Quaternion.Identity)
    ], 0);
}
