using System.Numerics;

namespace Gizmo86.Core.Models;

/// <summary>
/// Applies per-vertex skin weights to bind-space positions. Matrices map vertices from the source
/// model's bind space into the selected rig's current model space.
/// </summary>
public static class ModelSkinning
{
    public static int? FindMissingPaletteBone(IEnumerable<SurfacePart> parts, CharacterRig sourceRig)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(sourceRig);
        foreach (SurfacePart part in parts)
        {
            if (part.Skinning is not { } skinning) continue;
            foreach (int bone in skinning.BonePalette)
                if (bone < 0 || bone >= sourceRig.Bones.Count) return bone;
        }
        return null;
    }

    /// <summary>
    /// Builds reference-pose transfer matrices for a model rig and a target rig. The rig records
    /// store model-space joint positions and quaternions; with System.Numerics row-vector
    /// transforms, source inverse-bind is applied before the target joint transform.
    /// </summary>
    public static Matrix4x4[] BuildReferencePoseTransfer(CharacterRig sourceRig, CharacterRig targetRig,
        IReadOnlyDictionary<int, int>? explicitMappings = null)
    {
        ArgumentNullException.ThrowIfNull(targetRig);
        Matrix4x4[] targetBindTransforms = targetRig.Bones.Select(CreateModelSpaceTransform).ToArray();
        return BuildPoseTransfer(sourceRig, targetRig, targetBindTransforms, explicitMappings);
    }

    /// <summary>Builds source-bind to target-pose matrices for a model-space target pose.</summary>
    public static Matrix4x4[] BuildPoseTransfer(CharacterRig sourceRig, CharacterRig targetRig,
        IReadOnlyList<Matrix4x4> targetModelSpaceTransforms,
        IReadOnlyDictionary<int, int>? explicitMappings = null)
    {
        ArgumentNullException.ThrowIfNull(sourceRig);
        ArgumentNullException.ThrowIfNull(targetRig);
        ArgumentNullException.ThrowIfNull(targetModelSpaceTransforms);
        if (sourceRig.Bones.Count == 0 || targetRig.Bones.Count == 0)
            throw new InvalidDataException("Both source and target rigs must contain bones.");
        if (targetModelSpaceTransforms.Count != targetRig.Bones.Count)
            throw new InvalidDataException($"Target pose has {targetModelSpaceTransforms.Count} transforms for {targetRig.Bones.Count} joints.");

        IReadOnlyList<BoneIndexMapping> mapping = ModelRigRetargeter.BuildBoneMap(sourceRig, targetRig, explicitMappings);
        var matrices = new Matrix4x4[sourceRig.Bones.Count];
        foreach (BoneIndexMapping boneMapping in mapping)
        {
            CharacterBone sourceBone = sourceRig.Bones[boneMapping.SourceIndex];
            Matrix4x4 sourceBind = CreateModelSpaceTransform(sourceBone);
            if (!Matrix4x4.Invert(sourceBind, out Matrix4x4 inverseSourceBind))
                throw new InvalidDataException($"Source rig '{sourceRig.Name}' has a singular bind transform at '{sourceBone.Name}'.");
            matrices[boneMapping.SourceIndex] =
                inverseSourceBind * targetModelSpaceTransforms[boneMapping.TargetIndex];
        }
        return matrices;
    }
    public static Vector3[] Apply(SurfacePart part, IReadOnlyList<Matrix4x4>? boneMatrices)
    {
        ArgumentNullException.ThrowIfNull(part);
        Vector3[] source = part.Positions;
        SurfaceSkinBinding? binding = part.Skinning;
        if (binding is null || boneMatrices is null) return source;

        int[] palette = binding.BonePalette;
        byte[]? weights = binding.VertexWeights;
        if (palette.Length == 0) throw new InvalidDataException("A skinned model part has an empty bone palette.");
        if (weights is not null && weights.Length != checked(source.Length * 4))
            throw new InvalidDataException("A skinned model part has an invalid per-vertex weight count.");

        var result = new Vector3[source.Length];
        for (int vertex = 0; vertex < source.Length; vertex++)
        {
            Vector3 position = source[vertex];
            if (weights is null)
            {
                result[vertex] = Vector3.Transform(position, GetBoneMatrix(palette[0], boneMatrices));
                continue;
            }

            int weightOffset = vertex * 4;
            int total = weights[weightOffset] + weights[weightOffset + 1] + weights[weightOffset + 2] + weights[weightOffset + 3];
            if (total == 0)
            {
                result[vertex] = position;
                continue;
            }

            Vector3 skinned = Vector3.Zero;
            for (int slot = 0; slot < 4; slot++)
            {
                int weight = weights[weightOffset + slot];
                if (weight == 0) continue;
                if (slot >= palette.Length || palette[slot] < 0)
                    throw new InvalidDataException($"Vertex {vertex} has weight for missing skin palette slot {slot}.");
                Vector3 transformed = Vector3.Transform(position, GetBoneMatrix(palette[slot], boneMatrices));
                skinned += transformed * (weight / (float)total);
            }
            result[vertex] = skinned;
        }
        return result;
    }

    private static Matrix4x4 GetBoneMatrix(int index, IReadOnlyList<Matrix4x4> matrices)
    {
        if (index < 0 || index >= matrices.Count)
            throw new InvalidDataException($"Skin palette references bone {index}, but only {matrices.Count} bone matrices were supplied.");
        return matrices[index];
    }

    private static Matrix4x4 CreateModelSpaceTransform(CharacterBone bone)
    {
        Quaternion rotation = bone.RestRotation;
        float lengthSquared = rotation.LengthSquared();
        rotation = lengthSquared > 1e-12f && float.IsFinite(lengthSquared)
            ? Quaternion.Normalize(rotation)
            : Quaternion.Identity;
        return Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(bone.RestPosition);
    }
}
