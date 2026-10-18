using System.Numerics;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Tests.Previews;

public sealed class AnimationPoseSamplerTests
{
    [Fact]
    public void AppliesRawSampledChannelsAroundModelSpaceJointPivots()
    {
        Quaternion endRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        var rotationTrack = new AnimationQuaternionTrack(0, 2, 1, 1, 16, 0, 10,
        [
            new AnimationQuaternionKey(0, 0, Quaternion.Identity),
            new AnimationQuaternionKey(10, 0, endRotation)
        ]);
        var translationTrack = new AnimationVectorTrack(0, 2, 1, 1, 16, 0, 10,
            Vector3.One, Vector3.Zero,
        [
            new AnimationVectorKey(0, 0, new Vector3(5, 0, 0)),
            new AnimationVectorKey(10, 0, new Vector3(7, 0, 0))
        ]);
        var absentRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.Absent, 0, null, null);
        var absentVector = new AnimationChannelValue<Vector3>(AnimationChannelStorage.Absent, 0, null, null);
        var rootChannels = new AnimationBoneChannelValues(
            new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, rotationTrack),
            absentVector,
            new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, translationTrack));
        var idleChannels = new AnimationBoneChannelValues(absentRotation, absentVector, absentVector);
        var channels = new AnimationClipChannelData([rootChannels, idleChannels]);
        CharacterRig rig = new("Harry",
        [
            new CharacterBone(0, "root", -1, [1], new Vector3(2, 0, 0), Quaternion.Identity),
            new CharacterBone(1, "hand", 0, [], new Vector3(2, 1, 0), Quaternion.Identity)
        ], 0);
        AnimationClip clip = Clip();

        AnimationPoseSample start = AnimationPoseSampler.Sample(clip, channels, rig, rig, rig, 0);
        AnimationPoseSample middle = AnimationPoseSampler.Sample(clip, channels, rig, rig, rig, .5);

        Assert.Equal(new Vector3(7, 0, 0), start.Rig.Bones[0].RestPosition);
        Assert.Equal(rig.Bones[0].RestRotation, start.Rig.Bones[0].RestRotation);
        Assert.Equal(new Vector3(8, 0, 0), middle.Rig.Bones[0].RestPosition);
        Assert.InRange(middle.Rig.Bones[1].RestPosition.X, 7.28f, 7.31f);
        Assert.InRange(middle.Rig.Bones[1].RestPosition.Y, .70f, .72f);
        Vector3 rotated = Vector3.Transform(Vector3.UnitX, middle.Rig.Bones[0].RestRotation);
        Assert.InRange(rotated.X, .70f, .72f);
        Assert.InRange(rotated.Y, .70f, .72f);
        Assert.Equal(2, middle.SourceSkinningMatrices.Count);
        Assert.Equal(new Vector3(8, 0, 0),
            Vector3.Transform(new Vector3(2, 0, 0), middle.SourceSkinningMatrices[0]));
    }

    [Fact]
    public void UsesDurationCandidateAndDetectsCompressedMotion()
    {
        var track = new AnimationVectorTrack(0, 2, 1, 1, 8, 0, 20,
            Vector3.One, Vector3.Zero,
        [
            new AnimationVectorKey(0, 0, Vector3.Zero),
            new AnimationVectorKey(20, 0, Vector3.UnitX)
        ]);
        var absentRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.Absent, 0, null, null);
        var absentVector = new AnimationChannelValue<Vector3>(AnimationChannelStorage.Absent, 0, null, null);
        var channels = new AnimationClipChannelData([
            new AnimationBoneChannelValues(absentRotation, absentVector,
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, track))
        ]);
        AnimationClip clip = Clip() with { DurationCandidateSeconds = 2.5f };

        Assert.True(AnimationPoseSampler.HasAnimatedKeys(channels));
        Assert.Equal(20, AnimationPoseSampler.GetTickSpan(channels));
        Assert.Equal(2.5, AnimationPoseSampler.GetDurationSeconds(clip, channels));
    }

    [Fact]
    public void UsesQuaternionAuxiliaryControlsForRuntimeTrackInterpolation()
    {
        Quaternion endRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        AnimationQuaternionTrack CreateTrack(float firstAuxiliary) => new(0, 2, 1, 1, 16, 0, 10,
        [
            new AnimationQuaternionKey(0, firstAuxiliary, Quaternion.Identity),
            new AnimationQuaternionKey(10, 0, endRotation)
        ]);
        AnimationChannelValue<Vector3> absentVector =
            new(AnimationChannelStorage.Absent, 0, null, null);
        var rig = new CharacterRig("root",
        [new CharacterBone(0, "root", -1, [], Vector3.Zero, Quaternion.Identity)], 0);

        AnimationPoseSample neutral = AnimationPoseSampler.Sample(Clip(),
            new([new AnimationBoneChannelValues(
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, CreateTrack(0)),
                absentVector, absentVector)]), rig, rig, null, .25);
        AnimationPoseSample controlled = AnimationPoseSampler.Sample(Clip(),
            new([new AnimationBoneChannelValues(
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, CreateTrack(1)),
                absentVector, absentVector)]), rig, rig, null, .25);
        AnimationPoseSample endpoint = AnimationPoseSampler.Sample(Clip(),
            new([new AnimationBoneChannelValues(
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, CreateTrack(1)),
                absentVector, absentVector)]), rig, rig, null, 1);

        Assert.True(MathF.Abs(neutral.Rig.Bones[0].RestRotation.Z -
                              controlled.Rig.Bones[0].RestRotation.Z) > .05f);
        Assert.InRange(MathF.Abs(Quaternion.Dot(endRotation, endpoint.Rig.Bones[0].RestRotation)), .9999f, 1f);
    }

    [Fact]
    public void BlendsSparseActionLayerOverBaseWithoutResettingOtherBones()
    {
        Quaternion baseRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        Quaternion handRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        var baseTrack = new AnimationQuaternionTrack(0, 2, 1, 1, 16, 0, 10,
        [
            new AnimationQuaternionKey(0, 0, baseRotation),
            new AnimationQuaternionKey(10, 0, baseRotation)
        ]);
        var handTrack = new AnimationQuaternionTrack(0, 2, 1, 1, 16, 0, 10,
        [
            new AnimationQuaternionKey(0, 0, handRotation),
            new AnimationQuaternionKey(10, 0, handRotation)
        ]);
        var absentRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.Absent, 0, null, null);
        var absentVector = new AnimationChannelValue<Vector3>(AnimationChannelStorage.Absent, 0, null, null);
        var baseChannels = new AnimationClipChannelData([
            new AnimationBoneChannelValues(
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, baseTrack),
                absentVector, absentVector),
            new AnimationBoneChannelValues(absentRotation, absentVector, absentVector)
        ]);
        var actionChannels = new AnimationClipChannelData([
            new AnimationBoneChannelValues(absentRotation, absentVector, absentVector),
            new AnimationBoneChannelValues(
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, handTrack),
                absentVector, absentVector)
        ]);
        CharacterRig rig = new("Harry",
        [
            new CharacterBone(0, "root", -1, [1], Vector3.Zero, Quaternion.Identity),
            new CharacterBone(1, "hand", 0, [], Vector3.UnitY, Quaternion.Identity)
        ], 0);
        AnimationClip baseClip = Clip() with { Name = "HarryAnimRun", BoneChannels = [new(0, 0, 0), new(0, 0, 0)] };
        AnimationClip actionClip = Clip() with { Name = "HarryAnimHand", BoneChannels = [new(0, 0, 0), new(0, 0, 0)] };

        AnimationPoseSample pose = AnimationPoseSampler.SampleLayers([
            new(baseClip, baseChannels, rig, .5),
            new(actionClip, actionChannels, rig, .5, 1, AnimationBlendMode.Override)
        ], rig, null);

        Assert.InRange(MathF.Abs(Quaternion.Dot(baseRotation, pose.Rig.Bones[0].RestRotation)), .9999f, 1f);
        Assert.InRange(Vector3.Distance(Vector3.Transform(Vector3.UnitY, baseRotation),
            pose.Rig.Bones[1].RestPosition), 0, .0001f);
        Quaternion expectedHand = Quaternion.Normalize(baseRotation * handRotation);
        Assert.InRange(MathF.Abs(Quaternion.Dot(expectedHand, pose.Rig.Bones[1].RestRotation)), .9999f, 1f);

        AnimationPoseSample fullPoseOverride = AnimationPoseSampler.SampleLayers([
            new(baseClip, baseChannels, rig, .5),
            new(actionClip, actionChannels, rig, .5, 1, AnimationBlendMode.Override,
                OnlyAnimatedBones: false)
        ], rig, null);

        Assert.InRange(MathF.Abs(Quaternion.Dot(Quaternion.Identity,
            fullPoseOverride.Rig.Bones[0].RestRotation)), .9999f, 1f);
        Assert.InRange(MathF.Abs(Quaternion.Dot(handRotation,
            fullPoseOverride.Rig.Bones[1].RestRotation)), .9999f, 1f);
    }

    [Fact]
    public void AppliesWeightedAdditiveAnimationLayer()
    {
        Quaternion incomingRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        var absentRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.Absent, 0, null, null);
        var absentVector = new AnimationChannelValue<Vector3>(AnimationChannelStorage.Absent, 0, null, null);
        var identityTrack = new AnimationQuaternionTrack(0, 2, 1, 1, 16, 0, 10,
        [
            new AnimationQuaternionKey(0, 0, Quaternion.Identity),
            new AnimationQuaternionKey(10, 0, Quaternion.Identity)
        ]);
        var additiveTrack = new AnimationQuaternionTrack(0, 2, 1, 1, 16, 0, 10,
        [
            new AnimationQuaternionKey(0, 0, incomingRotation),
            new AnimationQuaternionKey(10, 0, incomingRotation)
        ]);
        AnimationClipChannelData MakeChannels(AnimationQuaternionTrack track, Vector3 translation) => new([
            new AnimationBoneChannelValues(
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, track),
                absentVector,
                new(AnimationChannelStorage.FloatTable, 0, null, translation))
        ]);
        CharacterRig rig = new("Harry",
        [new CharacterBone(0, "root", -1, [], Vector3.Zero, Quaternion.Identity)], 0);
        AnimationClip baseClip = Clip() with { Name = "HarryAnimRun", BoneChannels = [new(0, 0, 0)] };
        AnimationClip actionClip = Clip() with { Name = "HarryAnimPunch", BoneChannels = [new(0, 0, 0)] };

        AnimationPoseSample pose = AnimationPoseSampler.SampleLayers([
            new(baseClip, MakeChannels(identityTrack, new Vector3(1, 0, 0)), rig, .5),
            new(actionClip, MakeChannels(additiveTrack, new Vector3(0, 2, 0)), rig, .5,
                .5f, AnimationBlendMode.Additive)
        ], rig, null);

        Quaternion halfTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4);
        Assert.InRange(MathF.Abs(Quaternion.Dot(halfTurn, pose.Rig.Bones[0].RestRotation)), .9999f, 1f);
        Assert.InRange(Vector3.Distance(new Vector3(1, 1, 0), pose.Rig.Bones[0].RestPosition), 0, .0001f);
    }

    [Fact]
    public void AppliesModelSpacePivotRotationAndParentDeformation()
    {
        Quaternion bindRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, .7f);
        Quaternion sampleRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        var rotationTrack = new AnimationQuaternionTrack(0, 2, 1, 1, 16, 0, 10,
        [
            new AnimationQuaternionKey(0, 0, Quaternion.Identity),
            new AnimationQuaternionKey(10, 0, sampleRotation)
        ]);
        var translationTrack = new AnimationVectorTrack(0, 2, 1, 1, 16, 0, 10,
            Vector3.One, Vector3.Zero,
        [
            new AnimationVectorKey(0, 0, Vector3.Zero),
            new AnimationVectorKey(10, 0, Vector3.UnitY)
        ]);
        var absentVector = new AnimationChannelValue<Vector3>(AnimationChannelStorage.Absent, 0, null, null);
        var absentRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.Absent, 0, null, null);
        var channels = new AnimationClipChannelData([
            new AnimationBoneChannelValues(
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, rotationTrack),
                absentVector,
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, translationTrack)),
            new AnimationBoneChannelValues(absentRotation, absentVector, absentVector)
        ]);
        CharacterRig rig = new("Rig",
        [
            new CharacterBone(0, "root", -1, [1], new Vector3(2, 0, 0), bindRotation),
            new CharacterBone(1, "child", 0, [], new Vector3(2, 1, 0), Quaternion.Identity)
        ], 0);

        AnimationPoseSample pose = AnimationPoseSampler.Sample(Clip(), channels, rig, rig, rig, 1);
        Matrix4x4 expectedDeformation = Matrix4x4.CreateTranslation(new Vector3(-2, 0, 0)) *
                                        Matrix4x4.CreateFromQuaternion(sampleRotation) *
                                        Matrix4x4.CreateTranslation(new Vector3(2, 1, 0));

        AssertMatrixEqual(expectedDeformation, pose.SourceSkinningMatrices[0]);
        AssertMatrixEqual(expectedDeformation, pose.SourceSkinningMatrices[1]);
        Assert.Equal(new Vector3(2, 1, 0), pose.Rig.Bones[0].RestPosition);
        Assert.InRange(Vector3.Distance(
            Vector3.Transform(rig.Bones[1].RestPosition, expectedDeformation),
            pose.Rig.Bones[1].RestPosition), 0, .0001f);
    }

    [Fact]
    public void LeavesUnanimatedRootAtBindPoseAndUsesRawTranslationAndScale()
    {
        var absentRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.Absent, 0, null, null);
        var absentVector = new AnimationChannelValue<Vector3>(AnimationChannelStorage.Absent, 0, null, null);
        CharacterRig idleRig = new("IdleRig",
        [
            new CharacterBone(0, "root", -1, [], new Vector3(2, 0, 0), Quaternion.Identity)
        ], 0);
        var absentChannels = new AnimationClipChannelData([
            new AnimationBoneChannelValues(absentRotation, absentVector, absentVector)
        ]);

        AnimationPoseSample idle = AnimationPoseSampler.Sample(
            Clip(), absentChannels, idleRig, idleRig, idleRig, .5);

        AssertMatrixEqual(Matrix4x4.Identity, idle.SourceSkinningMatrices[0]);
        Assert.Equal(idleRig.Bones[0].RestPosition, idle.Rig.Bones[0].RestPosition);

        var scaleTrack = new AnimationVectorTrack(0, 2, 1, 1, 16, 0, 10,
            Vector3.One, Vector3.Zero,
        [
            new AnimationVectorKey(0, 0, new Vector3(2)),
            new AnimationVectorKey(10, 0, new Vector3(3))
        ]);
        var translationTrack = new AnimationVectorTrack(0, 2, 1, 1, 16, 0, 10,
            Vector3.One, Vector3.Zero,
        [
            new AnimationVectorKey(0, 0, new Vector3(5, 0, 0)),
            new AnimationVectorKey(10, 0, new Vector3(7, 0, 0))
        ]);
        var animatedChannels = new AnimationClipChannelData([
            new AnimationBoneChannelValues(
                absentRotation,
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, scaleTrack),
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, translationTrack))
        ]);
        AnimationPoseSample animated = AnimationPoseSampler.Sample(
            Clip(), animatedChannels, idleRig, idleRig, idleRig, 1);

        Assert.Equal(new Vector3(12, 0, 0),
            Vector3.Transform(new Vector3(3, 0, 0), animated.SourceSkinningMatrices[0]));
    }

    private static void AssertMatrixEqual(Matrix4x4 expected, Matrix4x4 actual)
    {
        float[] expectedValues = MatrixValues(expected);
        float[] actualValues = MatrixValues(actual);
        Assert.Equal(expectedValues.Length, actualValues.Length);
        for (int index = 0; index < expectedValues.Length; index++)
            Assert.InRange(MathF.Abs(actualValues[index] - expectedValues[index]), 0, .0001f);
    }

    private static float[] MatrixValues(Matrix4x4 value) =>
    [
        value.M11, value.M12, value.M13, value.M14,
        value.M21, value.M22, value.M23, value.M24,
        value.M31, value.M32, value.M33, value.M34,
        value.M41, value.M42, value.M43, value.M44
    ];

    private static AnimationClip Clip() => new("fixture", 0, 0, [], 0, [], 0, [], Vector3.Zero,
        false, Vector4.Zero, false, false, [], 0);
}
