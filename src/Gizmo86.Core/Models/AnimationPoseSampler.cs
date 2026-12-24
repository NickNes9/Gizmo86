using System.Numerics;
using System.Runtime.CompilerServices;

namespace Gizmo86.Core.Models;

/// <summary>A clip-relative pose sampled for the model inspector's animation preview.</summary>
public sealed record AnimationPoseSample(
    CharacterRig Rig,
    IReadOnlyList<Matrix4x4> TargetBoneTransforms,
    IReadOnlyList<Matrix4x4> SourceSkinningMatrices,
    long TimeTicks,
    long TickSpan);

public enum AnimationBlendMode
{
    Override,
    Additive
}

public sealed record AnimationPoseLayer(
    AnimationClip Clip,
    AnimationClipChannelData Channels,
    CharacterRig AnimationRig,
    double NormalizedPosition,
    float Weight = 1,
    AnimationBlendMode BlendMode = AnimationBlendMode.Override,
    bool OnlyAnimatedBones = true);

/// <summary>
/// Samples decoded PC animation channels for the model preview. The game applies sampled transforms
/// around each joint's model-space reference position, then composes that deformation with the parent.
/// </summary>
public static class AnimationPoseSampler
{
    public const int PreviewTicksPerSecond = 30;

    // A profile depends only on the immutable source/target rig pair, so playback reuses it instead
    // of rebuilding bone-name and segment mappings on every preview frame.
    private static readonly ConditionalWeakTable<CharacterRig,
        ConditionalWeakTable<CharacterRig, AnimationRigRetargetProfile>> RetargetProfiles = new();

    public static bool HasAnimatedKeys(AnimationClipChannelData channels)
    {
        ArgumentNullException.ThrowIfNull(channels);
        return EnumerateTracks(channels).Any(track => track.KeyCount > 1);
    }

    public static long GetTickSpan(AnimationClipChannelData channels)
    {
        ArgumentNullException.ThrowIfNull(channels);
        return EnumerateTracks(channels).Select(track => track.TotalTimeTicks).DefaultIfEmpty(0).Max();
    }

    public static double GetDurationSeconds(AnimationClip clip, AnimationClipChannelData channels)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(channels);
        if (float.IsFinite(clip.DurationCandidateSeconds) &&
            clip.DurationCandidateSeconds is > 0 and <= 60)
            return clip.DurationCandidateSeconds;

        long span = GetTickSpan(channels);
        return span > 0 ? Math.Clamp(span / 30d, 0.25d, 30d) : 1d;
    }

    /// <summary>
    /// Uses the clip's stored duration field when it is finite and plausible. Decoded key ticks
    /// are a seek timeline, not a universal count of real-time frames; treating them as 30 Hz made
    /// some short clips play many times too slowly. The 30-tick estimate is only a fallback.
    /// </summary>
    public static double GetPreviewDurationSeconds(AnimationClip clip, AnimationClipChannelData channels)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(channels);
        if (float.IsFinite(clip.DurationCandidateSeconds) &&
            clip.DurationCandidateSeconds is > 0 and <= 60)
            return clip.DurationCandidateSeconds;

        return GetPreviewDurationSeconds(channels);
    }

    /// <summary>Fallback playback length when a clip has no plausible stored duration candidate.</summary>
    public static double GetPreviewDurationSeconds(AnimationClipChannelData channels)
    {
        ArgumentNullException.ThrowIfNull(channels);
        long span = GetTickSpan(channels);
        return span > 0
            ? Math.Clamp(span / (double)PreviewTicksPerSecond, 1d / PreviewTicksPerSecond, 60d)
            : 1d;
    }

    public static AnimationPoseSample Sample(AnimationClip clip, AnimationClipChannelData channels,
        CharacterRig animationRig, CharacterRig targetRig, CharacterRig? sourceRig,
        double normalizedPosition)
    {
        return SampleLayers([
            new AnimationPoseLayer(clip, channels, animationRig, normalizedPosition)
        ], targetRig, sourceRig);
    }

    public static AnimationPoseSample SampleLayers(IReadOnlyList<AnimationPoseLayer> layers,
        CharacterRig targetRig, CharacterRig? sourceRig)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(targetRig);
        if (layers.Count == 0)
            throw new ArgumentException("At least one animation layer is required.", nameof(layers));
        if (targetRig.Bones.Count == 0)
            throw new InvalidDataException($"Target rig '{targetRig.Name}' has no joints.");
        foreach (AnimationPoseLayer layer in layers)
        {
            ArgumentNullException.ThrowIfNull(layer);
            ArgumentNullException.ThrowIfNull(layer.Clip);
            ArgumentNullException.ThrowIfNull(layer.Channels);
            ArgumentNullException.ThrowIfNull(layer.AnimationRig);
        }

        AnimationPoseLayer baseLayer = layers[0];
        long tickSpan = Math.Max(1, GetTickSpan(baseLayer.Channels));
        double normalized = Math.Clamp(double.IsFinite(baseLayer.NormalizedPosition)
            ? baseLayer.NormalizedPosition : 0, 0, 1);
        long tick = (long)Math.Round(tickSpan * normalized);

        AnimationBoneChannelValues?[] blendedChannels = BlendLayers(layers, targetRig);
        Matrix4x4[] deformations = BuildDeformations(targetRig, blendedChannels, tick);
        Matrix4x4[] bindTransforms = targetRig.Bones.Select(CreateBoneTransform).ToArray();
        var targetTransforms = new Matrix4x4[targetRig.Bones.Count];
        for (int index = 0; index < targetTransforms.Length; index++)
            targetTransforms[index] = bindTransforms[index] * deformations[index];
        CharacterBone[] posedBones = targetRig.Bones.Select((bone, index) =>
        {
            if (!Matrix4x4.Decompose(targetTransforms[index], out _, out Quaternion rotation, out Vector3 position))
                throw new InvalidDataException($"Could not decompose posed transform for '{bone.Name}'.");
            return bone with { RestPosition = position, RestRotation = Normalize(rotation) };
        }).ToArray();
        CharacterRig posedRig = targetRig with { Bones = posedBones };
        Matrix4x4[] skinMatrices = sourceRig is null
            ? []
            : ModelSkinning.BuildPoseTransfer(sourceRig, targetRig, targetTransforms);

        return new(posedRig, targetTransforms, skinMatrices, tick, tickSpan);
    }

    private static AnimationBoneChannelValues?[] BlendLayers(IReadOnlyList<AnimationPoseLayer> layers,
        CharacterRig targetRig)
    {
        int boneCount = targetRig.Bones.Count;
        var rotations = Enumerable.Repeat(Quaternion.Identity, boneCount).ToArray();
        var scales = Enumerable.Repeat(Vector3.One, boneCount).ToArray();
        var translations = new Vector3[boneCount];

        foreach (AnimationPoseLayer layer in layers)
        {
            ArgumentNullException.ThrowIfNull(layer.Clip);
            ArgumentNullException.ThrowIfNull(layer.Channels);
            ArgumentNullException.ThrowIfNull(layer.AnimationRig);
            if (layer.Channels.Bones.Count != layer.AnimationRig.Bones.Count)
                throw new InvalidDataException(
                    $"Clip '{layer.Clip.Name}' has {layer.Channels.Bones.Count} decoded channels for " +
                    $"{layer.AnimationRig.Bones.Count} joints in rig '{layer.AnimationRig.Name}'.");

            float weight = float.IsFinite(layer.Weight) ? Math.Clamp(layer.Weight, 0, 1) : 0;
            if (weight <= 0) continue;
            long layerTickSpan = Math.Max(1, GetTickSpan(layer.Channels));
            double layerPosition = Math.Clamp(double.IsFinite(layer.NormalizedPosition)
                ? layer.NormalizedPosition : 0, 0, 1);
            long layerTick = (long)Math.Round(layerTickSpan * layerPosition);
            AnimationRigRetargetProfile profile = GetRetargetProfile(layer.AnimationRig, targetRig);
            var animatedTargets = new HashSet<int>();

            foreach (AnimationBoneRetargetMapping retarget in profile.Bones)
            {
                BoneIndexMapping boneMap = retarget.Bone;
                if (boneMap.SourceIndex >= layer.Channels.Bones.Count || !boneMap.IsDirectNameMatch)
                    continue;

                AnimationBoneChannelValues channels = layer.Channels.Bones[boneMap.SourceIndex];
                Quaternion? incomingRotation = ReadRotation(channels.Rotation, layerTick);
                Vector3? incomingScale = ReadVector(channels.Scale, layerTick);
                Vector3? incomingTranslation = ReadVector(channels.Translation, layerTick);
                int targetIndex = boneMap.TargetIndex;
                if (incomingRotation is not null || incomingScale is not null || incomingTranslation is not null)
                    animatedTargets.Add(targetIndex);

                if (layer.BlendMode == AnimationBlendMode.Additive)
                {
                    if (incomingRotation is Quaternion rotation)
                    {
                        Quaternion weighted = Quaternion.Slerp(Quaternion.Identity, rotation, weight);
                        rotations[targetIndex] = Normalize(weighted * rotations[targetIndex]);
                    }
                    if (incomingScale is Vector3 scale)
                    {
                        Vector3 addedScale = scales[targetIndex] * scale;
                        scales[targetIndex] = Vector3.Lerp(scales[targetIndex], addedScale, weight);
                    }
                    if (incomingTranslation is Vector3 translation)
                        translations[targetIndex] += translation * (weight * retarget.TranslationScale);
                }
                else
                {
                    if (incomingRotation is Quaternion rotation)
                        rotations[targetIndex] = Normalize(Quaternion.Slerp(rotations[targetIndex], rotation, weight));
                    if (incomingScale is Vector3 scale)
                        scales[targetIndex] = Vector3.Lerp(scales[targetIndex], scale, weight);
                    if (incomingTranslation is Vector3 translation)
                        translations[targetIndex] = Vector3.Lerp(translations[targetIndex],
                            translation * retarget.TranslationScale, weight);
                }
            }

            if (!layer.OnlyAnimatedBones && layer.BlendMode == AnimationBlendMode.Override)
            {
                for (int targetIndex = 0; targetIndex < boneCount; targetIndex++)
                {
                    if (animatedTargets.Contains(targetIndex)) continue;
                    rotations[targetIndex] = Normalize(Quaternion.Slerp(
                        rotations[targetIndex], Quaternion.Identity, weight));
                    scales[targetIndex] = Vector3.Lerp(scales[targetIndex], Vector3.One, weight);
                    translations[targetIndex] = Vector3.Lerp(translations[targetIndex], Vector3.Zero, weight);
                }
            }
        }

        var result = new AnimationBoneChannelValues?[boneCount];
        var rotationValue = new AnimationChannelValue<Vector4>[boneCount];
        var scaleValue = new AnimationChannelValue<Vector3>[boneCount];
        var translationValue = new AnimationChannelValue<Vector3>[boneCount];
        for (int index = 0; index < boneCount; index++)
        {
            Quaternion rotation = Normalize(rotations[index]);
            rotationValue[index] = new(AnimationChannelStorage.FloatTable, 0, null,
                new Vector4(rotation.X, rotation.Y, rotation.Z, rotation.W));
            scaleValue[index] = new(AnimationChannelStorage.FloatTable, 0, null, scales[index]);
            translationValue[index] = new(AnimationChannelStorage.FloatTable, 0, null, translations[index]);
            result[index] = new(rotationValue[index], scaleValue[index], translationValue[index]);
        }
        return result;
    }

    private static AnimationRigRetargetProfile GetRetargetProfile(CharacterRig sourceRig, CharacterRig targetRig)
    {
        ConditionalWeakTable<CharacterRig, AnimationRigRetargetProfile> byTarget =
            RetargetProfiles.GetValue(sourceRig, static _ => new());
        return byTarget.GetValue(targetRig,
            target => AnimationRigRetargetProfileBuilder.Build(sourceRig, target));
    }

    private static Matrix4x4[] BuildDeformations(CharacterRig rig,
        IReadOnlyList<AnimationBoneChannelValues?> channels, long tick)
    {
        var deformations = new Matrix4x4[rig.Bones.Count];
        var state = new byte[rig.Bones.Count];
        Matrix4x4 Resolve(int index)
        {
            if (state[index] == 2) return deformations[index];
            if (state[index] == 1)
                throw new InvalidDataException($"Rig '{rig.Name}' contains a parent cycle at '{rig.Bones[index].Name}'.");
            state[index] = 1;

            CharacterBone bone = rig.Bones[index];
            int parent = bone.ParentIndex;
            Matrix4x4 parentDeformation = parent < 0 || parent >= rig.Bones.Count
                ? Matrix4x4.Identity
                : Resolve(parent);
            AnimationBoneChannelValues? channel = channels[index];
            if (channel is null || !HasAnimatedComponent(channel))
            {
                // With no channels the game copies the parent deformation. This keeps the joint
                // fixed relative to its parent; the root stays at identity unless animated.
                deformations[index] = parentDeformation;
            }
            else
            {
                Quaternion rotation = ReadRotation(channel.Rotation, tick) ?? Quaternion.Identity;
                Vector3 scale = ReadVector(channel.Scale, tick) ?? Vector3.One;
                Vector3 translation = ReadVector(channel.Translation, tick) ?? Vector3.Zero;
                Vector3 pivot = bone.RestPosition;
                Matrix4x4 local = Matrix4x4.CreateTranslation(-pivot) *
                                  Matrix4x4.CreateScale(scale) *
                                  Matrix4x4.CreateFromQuaternion(rotation) *
                                  Matrix4x4.CreateTranslation(pivot + translation);
                deformations[index] = local * parentDeformation;
            }

            state[index] = 2;
            return deformations[index];
        }

        for (int index = 0; index < deformations.Length; index++) _ = Resolve(index);
        return deformations;
    }

    private static bool HasAnimatedComponent(AnimationBoneChannelValues channels) =>
        channels.Rotation.Storage != AnimationChannelStorage.Absent ||
        channels.Scale.Storage != AnimationChannelStorage.Absent ||
        channels.Translation.Storage != AnimationChannelStorage.Absent;

    private static Matrix4x4 CreateBoneTransform(CharacterBone bone) =>
        CreateTransform(Vector3.One, Normalize(bone.RestRotation), bone.RestPosition);

    private static Matrix4x4 CreateTransform(Vector3 scale, Quaternion rotation, Vector3 position) =>
        Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);

    private static IEnumerable<AnimationCompressedTrack> EnumerateTracks(AnimationClipChannelData channels) =>
        channels.Bones.SelectMany(bone => new[]
        {
            bone.Rotation.CompressedTrack,
            bone.Scale.CompressedTrack,
            bone.Translation.CompressedTrack
        }).OfType<AnimationCompressedTrack>();

    private static Quaternion? ReadRotation(AnimationChannelValue<Vector4> channel, long tick)
    {
        if (channel.CompressedTrack is AnimationQuaternionTrack track && track.Keys.Count > 0)
            return SampleQuaternion(track.Keys, tick);
        if (channel.Storage == AnimationChannelStorage.FloatTable && channel.StaticValue is Vector4 value)
            return Normalize(ToQuaternion(value));
        return null;
    }

    private static Vector3? ReadVector(AnimationChannelValue<Vector3> channel, long tick)
    {
        if (channel.CompressedTrack is AnimationVectorTrack track && track.Keys.Count > 0)
            return SampleVector(track.Keys, tick);
        if (channel.Storage == AnimationChannelStorage.FloatTable && channel.StaticValue is Vector3 value)
            return value;
        return null;
    }

    private static Vector3 SampleVector(IReadOnlyList<AnimationVectorKey> keys, long tick) =>
        SampleBetween(keys, tick, key => key.TimeTicks, key => key.Value, Vector3.Lerp);

    private static Quaternion SampleQuaternion(IReadOnlyList<AnimationQuaternionKey> keys, long tick)
    {
        if (keys.Count == 1 || tick <= keys[0].TimeTicks)
            return Normalize(keys[0].Rotation);

        var outgoing = new Quaternion[keys.Count];
        var incoming = new Quaternion[keys.Count];
        for (int index = 0; index < keys.Count; index++)
        {
            AnimationQuaternionKey key = keys[index];
            Quaternion rotation = Normalize(key.Rotation);
            if (index == 0)
            {
                outgoing[index] = Nlerp(rotation, Normalize(keys[index + 1].Rotation),
                    (1f + key.AuxiliaryValue) * .5f);
            }
            else if (index == keys.Count - 1)
            {
                incoming[index] = Nlerp(rotation, Normalize(keys[index - 1].Rotation),
                    (1f - key.AuxiliaryValue) * .5f);
            }
            else
            {
                long previousSpan = key.TimeTicks - keys[index - 1].TimeTicks;
                long nextSpan = keys[index + 1].TimeTicks - key.TimeTicks;
                long spanSum = previousSpan + nextSpan;
                if (previousSpan <= 0 || nextSpan <= 0 || spanSum <= 0)
                {
                    outgoing[index] = rotation;
                    incoming[index] = rotation;
                    continue;
                }

                Quaternion previous = Normalize(keys[index - 1].Rotation);
                Quaternion next = Normalize(keys[index + 1].Rotation);
                Quaternion left = Nlerp(rotation, previous, -(1f + key.AuxiliaryValue) * .5f);
                Quaternion right = Nlerp(rotation, next, (1f - key.AuxiliaryValue) * .5f);
                Quaternion middle = Nlerp(left, right, .5f);
                outgoing[index] = Nlerp(rotation, middle, 2f * nextSpan / spanSum);
                incoming[index] = Nlerp(rotation, middle, -2f * previousSpan / spanSum);
            }
        }

        for (int index = 1; index < keys.Count; index++)
        {
            AnimationQuaternionKey startKey = keys[index - 1];
            AnimationQuaternionKey endKey = keys[index];
            if (tick > endKey.TimeTicks) continue;

            long duration = endKey.TimeTicks - startKey.TimeTicks;
            float amount = duration <= 0
                ? 1f
                : Math.Clamp((tick - startKey.TimeTicks) / (float)duration, 0f, 1f);
            Quaternion middle = Lerp(outgoing[index - 1], incoming[index], amount);
            Quaternion left = Lerp(Normalize(startKey.Rotation), middle, amount);
            Quaternion right = Lerp(middle, Normalize(endKey.Rotation), amount);
            return Nlerp(left, right, amount);
        }

        return Normalize(keys[^1].Rotation);
    }

    private static Quaternion Nlerp(Quaternion from, Quaternion to, float amount) =>
        Normalize(Lerp(from, to, amount));

    private static Quaternion Lerp(Quaternion from, Quaternion to, float amount) => new(
        from.X + ((to.X - from.X) * amount),
        from.Y + ((to.Y - from.Y) * amount),
        from.Z + ((to.Z - from.Z) * amount),
        from.W + ((to.W - from.W) * amount));
    private static TValue SampleBetween<TKey, TValue>(IReadOnlyList<TKey> keys, long tick,
        Func<TKey, long> getTime, Func<TKey, TValue> getValue, Func<TValue, TValue, float, TValue> lerp)
    {
        if (keys.Count == 1 || tick <= getTime(keys[0])) return getValue(keys[0]);
        for (int index = 1; index < keys.Count; index++)
        {
            long end = getTime(keys[index]);
            if (tick > end) continue;
            long start = getTime(keys[index - 1]);
            float amount = end <= start ? 1f : Math.Clamp((tick - start) / (float)(end - start), 0f, 1f);
            return lerp(getValue(keys[index - 1]), getValue(keys[index]), amount);
        }
        return getValue(keys[^1]);
    }

    private static Quaternion ToQuaternion(Vector4 value) => new(value.X, value.Y, value.Z, value.W);

    private static Quaternion Normalize(Quaternion value)
    {
        float lengthSquared = value.LengthSquared();
        return lengthSquared > 1e-12f && float.IsFinite(lengthSquared)
            ? Quaternion.Normalize(value)
            : Quaternion.Identity;
    }
}
