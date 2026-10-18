using System.Numerics;

namespace Gizmo86.Core.Models;

/// <summary>A Harry/source bone mapped to a target-rig joint, with a safe segment ratio for translation.</summary>
public sealed record AnimationBoneRetargetMapping(
    BoneIndexMapping Bone,
    bool ParentCompatible,
    float SourceSegmentLength,
    float TargetSegmentLength,
    float TranslationScale);

/// <summary>Reusable bone correspondence and proportions for one animation-rig/target-rig pair.</summary>
public sealed record AnimationRigRetargetProfile(
    string SourceRig,
    string TargetRig,
    IReadOnlyList<AnimationBoneRetargetMapping> Bones);

/// <summary>
/// Builds the per-character data used to apply one rig's animation motion to another rig's rest pose.
/// Bone rotations stay unchanged; only animated translations use the ratio of compatible parent-child segments.
/// </summary>
public static class AnimationRigRetargetProfileBuilder
{
    public static AnimationRigRetargetProfile Build(CharacterRig sourceRig, CharacterRig targetRig,
        IReadOnlyDictionary<int, int>? explicitMappings = null)
    {
        ArgumentNullException.ThrowIfNull(sourceRig);
        ArgumentNullException.ThrowIfNull(targetRig);
        if (sourceRig.Bones.Count == 0 || targetRig.Bones.Count == 0)
            throw new InvalidDataException("Both animation and target rigs must contain bones.");

        IReadOnlyList<BoneIndexMapping> mappings =
            ModelRigRetargeter.BuildBoneMap(sourceRig, targetRig, explicitMappings);
        var mappingBySource = mappings.ToDictionary(mapping => mapping.SourceIndex);
        var result = new AnimationBoneRetargetMapping[mappings.Count];

        foreach (BoneIndexMapping mapping in mappings)
        {
            CharacterBone source = sourceRig.Bones[mapping.SourceIndex];
            CharacterBone target = targetRig.Bones[mapping.TargetIndex];
            bool directNameMatch = mapping.Reason is "same bone name" or "same name and parent";
            bool parentCompatible = source.ParentIndex < 0
                ? target.ParentIndex < 0
                : mappingBySource.TryGetValue(source.ParentIndex, out BoneIndexMapping? mappedParent) &&
                    target.ParentIndex == mappedParent.TargetIndex;

            float sourceLength = SegmentLength(sourceRig, source);
            float targetLength = SegmentLength(targetRig, target);
            float translationScale = directNameMatch && parentCompatible && source.ParentIndex >= 0 &&
                                     sourceLength > 1e-6f && float.IsFinite(sourceLength) &&
                                     float.IsFinite(targetLength)
                ? targetLength / sourceLength
                : 1f;

            if (!float.IsFinite(translationScale) || translationScale <= 0)
                translationScale = 1f;

            result[mapping.SourceIndex] = new(mapping, parentCompatible,
                sourceLength, targetLength, translationScale);
        }

        return new(sourceRig.Name, targetRig.Name, result);
    }

    private static float SegmentLength(CharacterRig rig, CharacterBone bone)
    {
        if (bone.ParentIndex < 0 || bone.ParentIndex >= rig.Bones.Count) return 0;
        return Vector3.Distance(bone.RestPosition, rig.Bones[bone.ParentIndex].RestPosition);
    }
}
