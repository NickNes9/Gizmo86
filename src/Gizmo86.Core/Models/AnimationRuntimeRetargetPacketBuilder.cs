using System.Buffers.Binary;

namespace Gizmo86.Core.Models;

/// <summary>Creates the bounded GZRT profile consumed by the fingerprinted PC game bridge.</summary>
public static class AnimationRuntimeRetargetPacketBuilder
{
    public const int HeaderBytes = 20;
    public const int EntryBytes = 8;
    public const int MaximumBones = 128;

    /// <summary>Creates a valid no-retarget packet, clearing any earlier live profile.</summary>
    public static byte[] CreateDisabled(uint targetResourceKey)
    {
        byte[] packet = new byte[HeaderBytes];
        WriteHeader(packet, targetResourceKey, 0, 0, 0);
        return packet;
    }

    /// <summary>
    /// Builds one-to-one, direct-name, parent-compatible links from the animation rig to the
    /// selected character rig. Unmatched target joints retain the game rig's neutral transform.
    /// </summary>
    public static byte[] Build(uint targetResourceKey, CharacterRig sourceRig, CharacterRig targetRig)
    {
        ArgumentNullException.ThrowIfNull(sourceRig);
        ArgumentNullException.ThrowIfNull(targetRig);
        if (sourceRig.Bones.Count is 0 or > MaximumBones || targetRig.Bones.Count is 0 or > MaximumBones)
            throw new InvalidDataException($"Retarget rigs must each contain 1 to {MaximumBones} bones.");

        AnimationRigRetargetProfile profile = AnimationRigRetargetProfileBuilder.Build(sourceRig, targetRig);
        AnimationBoneRetargetMapping[] candidates = profile.Bones
            .Where(mapping => mapping.ParentCompatible &&
                mapping.Bone.Reason is "same bone name" or "same name and parent")
            .OrderBy(mapping => mapping.Bone.Reason == "same name and parent" ? 0 : 1)
            .ThenBy(mapping => mapping.Bone.SourceIndex)
            .ToArray();

        var usedTargets = new HashSet<int>();
        var selected = new List<AnimationBoneRetargetMapping>();
        foreach (AnimationBoneRetargetMapping candidate in candidates)
        {
            if (!usedTargets.Add(candidate.Bone.TargetIndex)) continue;
            selected.Add(candidate);
        }
        if (selected.Count == 0)
            throw new InvalidDataException($"Rigs '{sourceRig.Name}' and '{targetRig.Name}' have no direct, parent-compatible bone links.");

        byte[] packet = new byte[checked(HeaderBytes + selected.Count * EntryBytes)];
        WriteHeader(packet, targetResourceKey, sourceRig.Bones.Count, targetRig.Bones.Count, selected.Count);
        int offset = HeaderBytes;
        foreach (AnimationBoneRetargetMapping mapping in selected)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(offset, 2), checked((ushort)mapping.Bone.SourceIndex));
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(offset + 2, 2), checked((ushort)mapping.Bone.TargetIndex));
            float scale = mapping.TranslationScale;
            if (!float.IsFinite(scale) || scale <= 0 || scale > 10) scale = 1;
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset + 4, 4), scale);
            offset += EntryBytes;
        }
        return packet;
    }

    /// <summary>
    /// Builds a pose packet for the game's existing player skeleton. The selected model may have
    /// a different original rig, but its skin references have already been reindexed to this player
    /// rig. Preserve every player bone and scale its animated translation using the selected
    /// model's matching rest-segment length.
    /// </summary>
    public static byte[] BuildForPlayerRig(uint targetResourceKey, CharacterRig playerRig,
        CharacterRig appearanceRig)
    {
        ArgumentNullException.ThrowIfNull(playerRig);
        ArgumentNullException.ThrowIfNull(appearanceRig);
        if (playerRig.Bones.Count is 0 or > MaximumBones || appearanceRig.Bones.Count is 0 or > MaximumBones)
            throw new InvalidDataException($"Retarget rigs must each contain 1 to {MaximumBones} bones.");

        AnimationRigRetargetProfile profile = AnimationRigRetargetProfileBuilder.Build(playerRig, appearanceRig);
        var translationScales = Enumerable.Repeat(1f, playerRig.Bones.Count).ToArray();
        foreach (AnimationBoneRetargetMapping mapping in profile.Bones)
        {
            if (!mapping.ParentCompatible ||
                mapping.Bone.Reason is not ("same bone name" or "same name and parent") ||
                IsHandOrFingerBone(mapping.Bone.SourceName) ||
                IsHandOrFingerBone(mapping.Bone.TargetName))
                continue;

            float scale = mapping.TranslationScale;
            if (!float.IsFinite(scale) || scale <= 0 || scale > 10) scale = 1f;
            translationScales[mapping.Bone.SourceIndex] = scale;
        }

        byte[] packet = new byte[checked(HeaderBytes + playerRig.Bones.Count * EntryBytes)];
        WriteHeader(packet, targetResourceKey, playerRig.Bones.Count, playerRig.Bones.Count,
            playerRig.Bones.Count);
        int offset = HeaderBytes;
        for (int index = 0; index < playerRig.Bones.Count; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(offset, 2), checked((ushort)index));
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(offset + 2, 2), checked((ushort)index));
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset + 4, 4), translationScales[index]);
            offset += EntryBytes;
        }
        return packet;
    }

    private static bool IsHandOrFingerBone(string name) =>
        name.Contains("hand", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("finger", StringComparison.OrdinalIgnoreCase);

    private static void WriteHeader(Span<byte> packet, uint targetResourceKey,
        int sourceBoneCount, int targetBoneCount, int mappingCount)
    {
        "GZRT"u8.CopyTo(packet);
        BinaryPrimitives.WriteUInt16LittleEndian(packet[4..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(packet[6..], HeaderBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(packet[8..], targetResourceKey);
        BinaryPrimitives.WriteUInt16LittleEndian(packet[12..], checked((ushort)sourceBoneCount));
        BinaryPrimitives.WriteUInt16LittleEndian(packet[14..], checked((ushort)targetBoneCount));
        BinaryPrimitives.WriteUInt16LittleEndian(packet[16..], checked((ushort)mappingCount));
        BinaryPrimitives.WriteUInt16LittleEndian(packet[18..], 0);
    }
}
