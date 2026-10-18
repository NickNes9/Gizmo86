using System.Numerics;

namespace Gizmo86.Core.Models;

/// <summary>One Harry-to-target correspondence and its measured reference-pose translation candidates.</summary>
public sealed record BoneTranslationEntry(
    int SourceIndex,
    string SourceName,
    int TargetIndex,
    string TargetName,
    string MappingReason,
    bool DirectNameMatch,
    bool ParentCompatible,
    bool IsAttachmentBone,
    Vector3 SourceLocalPosition,
    Vector3 TargetLocalPosition,
    Vector3? LocalTranslationDeltaCandidate,
    Vector3 SourceRootRelativePosition,
    Vector3 TargetRootRelativePosition,
    Vector3? RootRelativePositionDifference);

/// <summary>Data-only profile measured from the source and target character rigs.</summary>
public sealed record BoneTranslationProfile(
    string SourceRig,
    string TargetRig,
    int SourceBoneCount,
    int TargetBoneCount,
    int DirectMatchCount,
    int ParentCompatibleDirectMatchCount,
    int ParentFallbackCount,
    IReadOnlyList<BoneTranslationEntry> Bones);

/// <summary>
/// Builds candidate rest-pose translations from Harry's rig into another humanoid rig.
/// These are measurements for pose retargeting research, not a mesh or runtime patch.
/// </summary>
public static class BoneTranslationProfileBuilder
{
    public static BoneTranslationProfile Build(
        CharacterRig sourceRig,
        CharacterRig targetRig,
        IReadOnlyDictionary<int, int>? explicitMappings = null)
    {
        ArgumentNullException.ThrowIfNull(sourceRig);
        ArgumentNullException.ThrowIfNull(targetRig);
        if (sourceRig.Bones.Count == 0 || targetRig.Bones.Count == 0)
            throw new InvalidDataException("Both source and target rigs must contain bones.");

        IReadOnlyList<BoneIndexMapping> mappings = ModelRigRetargeter.BuildBoneMap(sourceRig, targetRig, explicitMappings);
        var mappingBySource = mappings.ToDictionary(mapping => mapping.SourceIndex);
        CharacterBone sourceRoot = sourceRig.Bones.FirstOrDefault(bone => bone.ParentIndex == -1) ?? sourceRig.Bones[0];
        CharacterBone targetRoot = targetRig.Bones.FirstOrDefault(bone => bone.ParentIndex == -1) ?? targetRig.Bones[0];
        var entries = new List<BoneTranslationEntry>(sourceRig.Bones.Count);

        foreach (BoneIndexMapping mapping in mappings)
        {
            CharacterBone source = sourceRig.Bones[mapping.SourceIndex];
            CharacterBone target = targetRig.Bones[mapping.TargetIndex];
            bool directNameMatch = mapping.Reason is "same bone name" or "same name and parent";
            bool parentCompatible = source.ParentIndex < 0
                ? target.ParentIndex < 0
                : mappingBySource.TryGetValue(source.ParentIndex, out BoneIndexMapping? mappedParent) &&
                    target.ParentIndex == mappedParent.TargetIndex;
            Vector3 sourceLocal = LocalPosition(sourceRig, source);
            Vector3 targetLocal = LocalPosition(targetRig, target);
            Vector3 sourceRootRelative = source.RestPosition - sourceRoot.RestPosition;
            Vector3 targetRootRelative = target.RestPosition - targetRoot.RestPosition;
            bool canCompareLocalTransforms = directNameMatch && parentCompatible;

            entries.Add(new(
                mapping.SourceIndex,
                source.Name,
                mapping.TargetIndex,
                target.Name,
                mapping.Reason,
                directNameMatch,
                parentCompatible,
                IsAttachmentBone(source.Name),
                sourceLocal,
                targetLocal,
                canCompareLocalTransforms ? targetLocal - sourceLocal : null,
                sourceRootRelative,
                targetRootRelative,
                directNameMatch ? targetRootRelative - sourceRootRelative : null));
        }

        return new(
            sourceRig.Name,
            targetRig.Name,
            sourceRig.Bones.Count,
            targetRig.Bones.Count,
            entries.Count(entry => entry.DirectNameMatch),
            entries.Count(entry => entry.DirectNameMatch && entry.ParentCompatible),
            entries.Count(entry => entry.MappingReason is "nearest mapped parent" or "target root fallback"),
            entries);
    }

    private static Vector3 LocalPosition(CharacterRig rig, CharacterBone bone) =>
        bone.ParentIndex >= 0
            ? bone.RestPosition - rig.Bones[bone.ParentIndex].RestPosition
            : bone.RestPosition;

    private static bool IsAttachmentBone(string name) =>
        name.Contains("BackP", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("SlingBone", StringComparison.OrdinalIgnoreCase);
}