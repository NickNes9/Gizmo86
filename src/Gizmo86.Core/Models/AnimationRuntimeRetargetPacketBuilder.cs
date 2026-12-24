using System.Buffers.Binary;
using System.Numerics;

namespace Gizmo86.Core.Models;

public sealed record AnimationRootMotionReference(Quaternion NeutralRotation, Vector3 NeutralTranslation);

/// <summary>Creates the bounded GZRT profile consumed by the fingerprinted PC game bridge.</summary>
public static class AnimationRuntimeRetargetPacketBuilder
{
    public const int HeaderBytes = 20;
    public const int EntryBytes = 8;
    public const int NativeRigBoneBytes = 32;
    public const int NativeRootMotionReferenceBytes = 28;
    public const int NativeGroundContactOffsetBytes = sizeof(float);
    public const int NativeContactPointBytes = 24;
    public const int NativeGroundContactDataBytes = sizeof(float) + 4 * NativeContactPointBytes;
    public const int MaximumBones = 128;
    public const ushort NativeRigBoneFixedRootFlag = 1;
    public const ushort NativeRigBoneDirectChannelFlag = 2;
    public const ushort NativeRigBoneIgnoreAnimationFlag = 4;
    public const ushort NativeRigBoneCollapsedSegmentRootFlag = 8;
    public const ushort NativeRigBoneCollapsedSegmentEndFlag = 16;
    public const ushort NativeRigBoneContactFlag = 32;
    public const ushort NativeRigBonePlacementRootFlag = 64;
    public const ushort NativeRigBoneRootMotionFlag = 128;
    public const ushort NativeRigBoneCenterPivotFlag = 256;
    public const ushort NativeRigBoneFacingToeLeftFlag = 512;
    public const ushort NativeRigBoneFacingToeRightFlag = 1024;
    public const ushort NativeRigBoneFacingClavicleLeftFlag = 2048;
    public const ushort NativeRigBoneFacingClavicleRightFlag = 4096;
    public const ushort NativeRigBoneFacingThighLeftFlag = 8192;
    public const ushort NativeRigBoneFacingThighRightFlag = 16384;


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
            .Where(mapping => mapping.ParentCompatible && mapping.Bone.IsDirectNameMatch)
            .OrderBy(mapping => mapping.Bone.IsParentQualifiedNameMatch ? 0 : 1)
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
    /// Builds a v2-v7 packet for rendering an animation through a model's own rig. Compatible joints
    /// carry hierarchy metadata for target-parent local solving; v3 adds the idle-relative source-root
    /// reference so animated root channels can transfer without changing idle. V4 adds
    /// the mesh-derived vertical sole offset; v5 adds weighted skinned sole anchors for dynamic grounded-pose correction.
    /// V6 carries the target rig resource CRC. V7 combines that CRC with a static mesh-derived sole offset
    /// and bilateral toe, clavicle, and thigh landmarks for facing alignment.
    /// </summary>
    public static byte[] BuildForNativeRenderRig(uint targetResourceKey,
        CharacterRig sourceRig, CharacterRig targetRig, int motionPercent = 100,
        AnimationRootMotionReference? rootMotionReference = null,
        float? groundContactOffsetZ = null,
        ModelSurface? sourceContactModel = null, ModelSurface? targetContactModel = null,
        uint targetRigResourceKey = 0, ushort? sourceFaceBoneIndex = null)
    {
        ArgumentNullException.ThrowIfNull(sourceRig);
        ArgumentNullException.ThrowIfNull(targetRig);
        if (sourceRig.Bones.Count is 0 or > MaximumBones || targetRig.Bones.Count is 0 or > MaximumBones)
            throw new InvalidDataException($"Retarget rigs must each contain 1 to {MaximumBones} bones.");
        if (targetRigResourceKey != 0 && rootMotionReference is not null)
            throw new InvalidDataException("A roster rig packet uses the game's live actor root.");
        if (rootMotionReference is not null &&
            (!IsFinite(rootMotionReference.NeutralRotation) ||
             rootMotionReference.NeutralRotation.LengthSquared() <= 1e-12f ||
             !IsFinite(rootMotionReference.NeutralTranslation)))
            throw new InvalidDataException("The root-motion reference must contain a finite rotation and translation.");
        if (groundContactOffsetZ is not null && rootMotionReference is null && targetRigResourceKey == 0)
            throw new InvalidDataException("A mesh-derived ground offset requires a root-motion reference outside roster rig packets.");
        if (groundContactOffsetZ is float contactOffset && !float.IsFinite(contactOffset))
            throw new InvalidDataException("The mesh-derived ground offset must be finite.");
        if ((sourceContactModel is null) != (targetContactModel is null))
            throw new InvalidDataException("Dynamic ground contact needs both source and target skinned models.");
        if (sourceContactModel is not null && groundContactOffsetZ is null)
            throw new InvalidDataException("Dynamic ground contact needs the existing rest-pose sole offset.");

        NativeContactPoint[]? contactPoints = null;
        float sourceGroundPlaneOffset = 0;
        if (sourceContactModel is not null && targetContactModel is not null)
        {
            contactPoints =
            [
                FindSoleContactPoint(sourceContactModel, sourceRig, "L"),
                FindSoleContactPoint(sourceContactModel, sourceRig, "R"),
                FindSoleContactPoint(targetContactModel, targetRig, "L"),
                FindSoleContactPoint(targetContactModel, targetRig, "R")
            ];
            sourceGroundPlaneOffset = MeanSoleHeight(sourceContactModel, sourceRig);
        }

        var sourceByName = new Dictionary<string, CharacterBone?>(StringComparer.OrdinalIgnoreCase);
        foreach (CharacterBone bone in sourceRig.Bones)
        {
            string name = NormalizeBoneName(bone.Name);
            if (!sourceByName.TryAdd(name, bone))
                sourceByName[name] = null;
        }

        bool collapseStClaireTorso = targetResourceKey == 0x035980CA &&
            string.Equals(sourceRig.Name, "Harry", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(targetRig.Name, "StClair", StringComparison.OrdinalIgnoreCase);
        bool useRosterAliases = HasVerifiedRosterAliasRig(targetResourceKey, targetRigResourceKey, sourceRig, targetRig);
        var selected = new List<AnimationBoneRetargetMapping>();
        var directChannelTargets = new HashSet<int>();
        var collapsedSegmentRootBoneIndices = new HashSet<int>();
        var collapsedSegmentEndBoneIndices = new HashSet<int>();
        var usedSources = new HashSet<int>();
        // Root motion is actor travel in game units, not a limb or body-space
        // translation. Keep it 1:1 across rigs; only individual mapped bone
        // translations use segment proportions below.
        const float rootMotionTranslationScale = 1f;
        foreach (CharacterBone target in targetRig.Bones)
        {
            string name = NormalizeBoneName(target.Name);
            string sourceName = name;
            bool collapsedSegment = false;
            bool facialAlias = false;
            bool rosterAlias = false;
            string collapsedSegmentRootName = string.Empty;
            if (collapseStClaireTorso)
            {
                if (string.Equals(name, "Bip01 Spine", StringComparison.OrdinalIgnoreCase))
                {
                    sourceName = "Bip01 Spine1";
                    collapsedSegmentRootName = "Bip01 Spine";
                    collapsedSegment = true;
                }
                else if (string.Equals(name, "Bip01 Spine1", StringComparison.OrdinalIgnoreCase))
                {
                    sourceName = "Bip01 Neck";
                    collapsedSegmentRootName = "Bip01 Spine2";
                    collapsedSegment = true;
                }
                else if (string.Equals(name, "Bip01 Neck", StringComparison.OrdinalIgnoreCase))
                    sourceName = "Bip01 Neck1";
            }
            if (collapseStClaireTorso && string.Equals(sourceName, name, StringComparison.OrdinalIgnoreCase) &&
                StClaireFacialSourceName(name) is { } facialSourceName)
            {
                sourceName = facialSourceName;
                facialAlias = true;
            }

            // The copied PC roster has named toe/finger/head terminals and differently
            // named facial joints that correspond to Harry's channels. Keep direct
            // name links authoritative, including the existing R_HandHold route.
            if (useRosterAliases && !sourceByName.ContainsKey(name) &&
                FindRosterAlias(sourceRig, targetRig, target, sourceByName) is { } alias)
            {
                sourceName = NormalizeBoneName(alias.Name);
                rosterAlias = true;
            }

            if (!sourceByName.TryGetValue(sourceName, out CharacterBone? source) || source is null)
            {
                if (collapsedSegment && sourceByName.TryGetValue(name, out source) && source is not null)
                    collapsedSegment = false;
                else
                    continue;
            }
            if (!usedSources.Add(source.Index)) continue;

            if (collapsedSegment)
            {
                if (!sourceByName.TryGetValue(collapsedSegmentRootName, out CharacterBone? segmentRoot) ||
                    segmentRoot is null || !IsAncestor(sourceRig, segmentRoot, source))
                    throw new InvalidDataException(
                        $"Collapsed Harry segment '{source.Name}' is not descended from '{collapsedSegmentRootName}'.");
                collapsedSegmentRootBoneIndices.Add(segmentRoot.Index);
                collapsedSegmentEndBoneIndices.Add(source.Index);

            }

            CharacterBone sliderSource = source;
            if (collapsedSegment &&
                TryGetLegacyStClaireSliderSourceName(name, out string legacySourceName) &&
                sourceByName.TryGetValue(legacySourceName, out CharacterBone? legacySource) &&
                legacySource is not null)
                sliderSource = legacySource;

            // Keep the existing motion slider calibration tied to its previous source joints.
            // The segment endpoint mapping changes how rotations are combined, not the slider.
            float sourceLength = RigSegmentLength(sourceRig, sliderSource);
            float targetLength = RigSegmentLength(targetRig, target);
            bool placementRoot = rootMotionReference is not null &&
                source.ParentIndex < 0 &&
                string.Equals(NormalizeBoneName(source.Name), "Bip01", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(name, "Bip01", StringComparison.OrdinalIgnoreCase);
            float scale = placementRoot
                ? rootMotionTranslationScale
                : source.ParentIndex >= 0 && target.ParentIndex >= 0 &&
                          sourceLength > 1e-6f && float.IsFinite(sourceLength) &&
                          float.IsFinite(targetLength)
                ? targetLength / sourceLength
                : 1f;
            if (!float.IsFinite(scale) || scale <= 0 || scale > 10f) scale = 1f;

            string reason = collapsedSegment
                ? "collapsed omitted Harry torso joints onto StClair chain"
                : facialAlias
                    ? "StClair facial alias; hierarchy-aware target-pivot channel"
                : rosterAlias
                    ? "verified roster anatomical alias; hierarchy-aware target-pivot channel"
                : string.Equals(source.Name, target.Name, StringComparison.OrdinalIgnoreCase)
                    ? "same bone name; target-pivot channel"
                    : "name alias; hierarchy-aware target-pivot channel";
            var boneMap = new BoneIndexMapping(source.Index, source.Name, target.Index,
                target.Name, reason);
            selected.Add(new(boneMap, false, sourceLength, targetLength, scale));
        }

        if (selected.Count == 0)
            throw new InvalidDataException($"Rigs '{sourceRig.Name}' and '{targetRig.Name}' have no unique direct-name bone links.");

        ValidateNativePlacement(sourceRig, targetRig, selected);

        // Retain the wire flag for target-pivot channel output. The helper now solves
        // rotations through both hierarchies; it never transfers source affine offsets.
        // Grouped endpoint selections remain profile metadata, not destructive pose edits.
        foreach (AnimationBoneRetargetMapping mapping in selected)
            directChannelTargets.Add(mapping.Bone.TargetIndex);

        int metadataOffset = checked(HeaderBytes + selected.Count * EntryBytes);
        ushort packetVersion = targetRigResourceKey != 0
            ? sourceFaceBoneIndex is not null ? (ushort)9 : contactPoints is not null ? (ushort)8 : groundContactOffsetZ is not null ? (ushort)7 : (ushort)6
            : contactPoints is not null ? (ushort)5
            : rootMotionReference is null ? (ushort)2
            : groundContactOffsetZ is null ? (ushort)3 : (ushort)4;
        byte[] packet = new byte[checked(metadataOffset +
            (sourceRig.Bones.Count + targetRig.Bones.Count) * NativeRigBoneBytes +
            (rootMotionReference is null ? 0 : NativeRootMotionReferenceBytes) +
            (groundContactOffsetZ is null ? 0 : NativeGroundContactOffsetBytes) +
            (contactPoints is null ? 0 : NativeGroundContactDataBytes) +
            (targetRigResourceKey == 0 ? 0 : sizeof(uint)) +
            (packetVersion == 9 ? sizeof(ushort) : 0))];
        int clampedMotionPercent = Math.Clamp(motionPercent, 0, 100);
        WriteHeader(packet, targetResourceKey, sourceRig.Bones.Count, targetRig.Bones.Count,
            selected.Count, version: packetVersion,
            reserved: clampedMotionPercent == 100 ? (ushort)0 : checked((ushort)(clampedMotionPercent + 1)));

        int offset = HeaderBytes;
        foreach (AnimationBoneRetargetMapping mapping in selected)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(offset, 2), checked((ushort)mapping.Bone.SourceIndex));
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(offset + 2, 2), checked((ushort)mapping.Bone.TargetIndex));
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset + 4, 4), mapping.TranslationScale);
            offset += EntryBytes;
        }

        offset = metadataOffset;
        WriteRigMetadata(packet, ref offset, sourceRig, isSourceRig: true,
            directChannelTargets: null, collapsedSegmentRootBoneIndices,
            collapsedSegmentEndBoneIndices, includeRootMotion: rootMotionReference is not null,
            includeFacingLandmarks: packetVersion >= 7);
        WriteRigMetadata(packet, ref offset, targetRig, isSourceRig: false,
            directChannelTargets: directChannelTargets, includeFacingLandmarks: packetVersion >= 7);
        if (rootMotionReference is not null)
        {
            Quaternion neutralRotation = Quaternion.Normalize(rootMotionReference.NeutralRotation);
            WriteVector4(packet, ref offset,
                new Vector4(neutralRotation.X, neutralRotation.Y, neutralRotation.Z, neutralRotation.W));
            WriteVector3(packet, ref offset, rootMotionReference.NeutralTranslation);
        }
        if (groundContactOffsetZ is float verticalContactOffset)
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset, sizeof(float)), verticalContactOffset);
        offset += groundContactOffsetZ is null ? 0 : NativeGroundContactOffsetBytes;
        if (contactPoints is not null)
        {
            BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(offset, sizeof(float)),
                sourceGroundPlaneOffset);
            offset += sizeof(float);
            foreach (NativeContactPoint contactPoint in contactPoints)
                WriteContactPoint(packet, ref offset, contactPoint);
        }
        if (targetRigResourceKey != 0)
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(offset, sizeof(uint)), targetRigResourceKey);
        offset += targetRigResourceKey == 0 ? 0 : sizeof(uint);
        if (packetVersion == 9)
        {
            if (sourceFaceBoneIndex is not ushort faceBoneIndex || faceBoneIndex >= sourceRig.Bones.Count)
                throw new InvalidDataException("A roster face anchor must identify a source rig bone.");
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(offset, sizeof(ushort)), faceBoneIndex);
        }
        return packet;
    }

    private readonly record struct NativeContactPoint(Vector3 Position, ushort[] BoneIndices, byte[] Weights);

    private static NativeContactPoint FindSoleContactPoint(ModelSurface model, CharacterRig rig, string side)
    {
        var contactBones = rig.Bones.Where(bone =>
        {
            string name = NormalizeBoneName(bone.Name);
            return string.Equals(name, $"Bip01 {side} Foot", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, $"Bip01 {side} Toe0", StringComparison.OrdinalIgnoreCase);
        }).Select(bone => bone.Index).ToHashSet();
        if (contactBones.Count == 0)
            throw new InvalidDataException($"Rig '{rig.Name}' has no {side}-side foot or Toe0 bone for dynamic ground contact.");

        Vector3? lowestPosition = null;
        ushort[]? lowestBones = null;
        byte[]? lowestWeights = null;
        foreach (SurfacePart part in model.Parts)
        {
            if (part.Skinning is not { VertexWeights: { } weights } skin) continue;
            if (weights.Length != checked(part.Positions.Length * 4))
                throw new InvalidDataException($"Model '{model.Name}' has malformed weights during dynamic ground-contact extraction.");

            for (int vertex = 0; vertex < part.Positions.Length; vertex++)
            {
                int weightOffset = vertex * 4;
                int totalWeight = 0;
                int contactWeight = 0;
                for (int slot = 0; slot < 4; slot++)
                {
                    int weight = weights[weightOffset + slot];
                    if (weight == 0) continue;
                    totalWeight += weight;
                    if (slot >= skin.BonePalette.Length)
                        throw new InvalidDataException($"Model '{model.Name}' has a weighted vertex with a missing palette slot.");
                    int bone = skin.BonePalette[slot];
                    if (bone < 0 || bone >= rig.Bones.Count)
                        throw new InvalidDataException($"Model '{model.Name}' has a contact weight outside rig '{rig.Name}'.");
                    if (contactBones.Contains(bone)) contactWeight += weight;
                }
                if (totalWeight == 0 || contactWeight * 2 < totalWeight) continue;

                Vector3 position = part.Positions[vertex];
                if (!IsFinite(position))
                    throw new InvalidDataException($"Model '{model.Name}' has a non-finite dynamic sole vertex.");
                if (lowestPosition is not null && position.Z >= lowestPosition.Value.Z) continue;

                ushort[] boneIndices = new ushort[4];
                byte[] vertexWeights = new byte[4];
                for (int slot = 0; slot < 4; slot++)
                {
                    int weight = weights[weightOffset + slot];
                    if (weight == 0) continue;
                    boneIndices[slot] = checked((ushort)skin.BonePalette[slot]);
                    vertexWeights[slot] = (byte)weight;
                }
                lowestPosition = position;
                lowestBones = boneIndices;
                lowestWeights = vertexWeights;
            }
        }

        if (lowestPosition is null || lowestBones is null || lowestWeights is null)
            throw new InvalidDataException($"Model '{model.Name}' has no skinned sole vertex primarily weighted to the {side}-side foot/toe chain.");
        return new(lowestPosition.Value, lowestBones, lowestWeights);
    }

    private static void WriteContactPoint(Span<byte> packet, ref int offset, NativeContactPoint point)
    {
        if (point.BoneIndices.Length != 4 || point.Weights.Length != 4)
            throw new InvalidDataException("A dynamic contact point must contain four skin influences.");
        WriteVector3(packet, ref offset, point.Position);
        foreach (ushort bone in point.BoneIndices)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(packet.Slice(offset, sizeof(ushort)), bone);
            offset += sizeof(ushort);
        }
        foreach (byte weight in point.Weights) packet[offset++] = weight;
    }

    /// <summary>
    /// Measures the source-to-target vertical root correction from the lowest vertices weighted
    /// primarily to each foot/toe chain. The rig records store model-space positions, so subtracting
    /// each root's Z makes this valid even when the two rigs use different root origins. This is a
    /// static bind-mesh contact measure; it does not claim to solve animated foot locking.
    /// </summary>
    public static float CalculateGroundContactOffsetZ(ModelSurface sourceModel, CharacterRig sourceRig,
        ModelSurface targetModel, CharacterRig targetRig)
    {
        ArgumentNullException.ThrowIfNull(sourceModel);
        ArgumentNullException.ThrowIfNull(sourceRig);
        ArgumentNullException.ThrowIfNull(targetModel);
        ArgumentNullException.ThrowIfNull(targetRig);

        float sourceHeight = MeanSoleHeight(sourceModel, sourceRig);
        float targetHeight = MeanSoleHeight(targetModel, targetRig);
        float offset = sourceHeight - targetHeight;
        if (!float.IsFinite(offset))
            throw new InvalidDataException("The source-to-target sole-height offset is not finite.");
        return offset;
    }

    private static float MeanSoleHeight(ModelSurface model, CharacterRig rig)
    {
        CharacterBone[] roots = rig.Bones.Where(bone => string.Equals(
            NormalizeBoneName(bone.Name), "Bip01", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (roots.Length != 1)
            throw new InvalidDataException($"Rig '{rig.Name}' needs one unambiguous Bip01 root for ground-contact measurement.");
        CharacterBone root = roots[0];
        return (SoleHeightForSide(model, rig, root, "L") + SoleHeightForSide(model, rig, root, "R")) * 0.5f;
    }

    private static float SoleHeightForSide(ModelSurface model, CharacterRig rig, CharacterBone root, string side)
    {
        var contactBones = rig.Bones.Where(bone =>
        {
            string name = NormalizeBoneName(bone.Name);
            return string.Equals(name, $"Bip01 {side} Foot", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, $"Bip01 {side} Toe0", StringComparison.OrdinalIgnoreCase);
        }).Select(bone => bone.Index).ToHashSet();
        if (contactBones.Count == 0)
            throw new InvalidDataException($"Rig '{rig.Name}' has no {side}-side foot or Toe0 bone for ground-contact measurement.");

        float lowest = float.PositiveInfinity;
        foreach (SurfacePart part in model.Parts)
        {
            SurfaceSkinBinding? skin = part.Skinning;
            if (skin?.VertexWeights is not { } weights) continue;
            if (weights.Length != checked(part.Positions.Length * 4))
                throw new InvalidDataException($"Model '{model.Name}' has malformed vertex weights during ground-contact measurement.");

            for (int vertex = 0; vertex < part.Positions.Length; vertex++)
            {
                int weightOffset = vertex * 4;
                int totalWeight = 0;
                int contactWeight = 0;
                for (int slot = 0; slot < 4; slot++)
                {
                    int weight = weights[weightOffset + slot];
                    if (weight == 0) continue;
                    totalWeight += weight;
                    if (slot >= skin.BonePalette.Length)
                        throw new InvalidDataException($"Model '{model.Name}' has a weighted vertex with a missing palette slot.");
                    int boneIndex = skin.BonePalette[slot];
                    if (boneIndex < 0 || boneIndex >= rig.Bones.Count)
                        throw new InvalidDataException($"Model '{model.Name}' has a foot weight outside rig '{rig.Name}'.");
                    if (contactBones.Contains(boneIndex)) contactWeight += weight;
                }

                if (totalWeight == 0 || contactWeight * 2 < totalWeight) continue;
                float z = part.Positions[vertex].Z - root.RestPosition.Z;
                if (!float.IsFinite(z))
                    throw new InvalidDataException($"Model '{model.Name}' has a non-finite weighted sole vertex.");
                lowest = MathF.Min(lowest, z);
            }
        }

        if (!float.IsFinite(lowest))
            throw new InvalidDataException($"Model '{model.Name}' has no vertices primarily weighted to the {side}-side foot/toe chain.");
        return lowest;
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
                !mapping.Bone.IsDirectNameMatch ||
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

    private static bool TryGetLegacyStClaireSliderSourceName(string targetName, out string sourceName)
    {
        sourceName = NormalizeBoneName(targetName) switch
        {
            "Bip01 Spine" => "Bip01 Spine",
            "Bip01 Spine1" => "Bip01 Spine2",
            "Bip01 Neck" => "Bip01 Neck1",
            _ => string.Empty
        };
        return sourceName.Length > 0;
    }

    private static string? StClaireFacialSourceName(string targetName) => NormalizeBoneName(targetName) switch
    {
        "BONE_Eyelids_01" => "EyeLidBone",
        "BONE_Eye_Left_01" => "L_EyeBall",
        "BONE_Eye_Right_01" => "R_EyeBall",
        "BONE_Brow_Left_01" => "L_EyeBrowBone",
        "BONE_Brow_Right_01" => "R_EyeBrowBone",
        "BONE_Jaw_01" => "JawBone",
        "BONE_Lip_Lower_01" => "BottomLipBone",
        "BONE_Lip_Left_01" => "L_LipBone",
        "BONE_Lip_Right_01" => "R_LipBone",
        "BONE_Lip_Upper_01" => "UpperLipBone",
        _ => null
    };

    private static bool HasVerifiedRosterAliasRig(uint modelKey, uint rigKey, CharacterRig source, CharacterRig target)
    {
        if (!string.Equals(source.Name, "Harry", StringComparison.OrdinalIgnoreCase) || source.Bones.Count != 76)
            return false;
        (string Name, int Count) expected = (modelKey, rigKey) switch
        {
            (0xEA2B4CFC, 0xEA2B4CFC) => ("chief", 73),
            (0x8874E1AE, 0xA011CEFC) => ("bernard", 61),
            (0xE27FA508, 0xE27FA508) => ("LeechModel", 63),
            (0x8A0B3E7A, 0x8A0B3E7A) => ("bushninja", 70),
            (0x4D0ADF40, 0x70B7FB6A) => ("Shaman", 53),
            (0xBF755D88, 0xBF755D88) => ("SpinjaModel", 52),
            _ => (string.Empty, 0)
        };
        return target.Bones.Count == expected.Count &&
            string.Equals(target.Name, expected.Name, StringComparison.OrdinalIgnoreCase);
    }

    private static CharacterBone? FindRosterAlias(CharacterRig sourceRig, CharacterRig targetRig,
        CharacterBone target, IReadOnlyDictionary<string, CharacterBone?> sourceByName)
    {
        string targetName = NormalizeBoneName(target.Name);
        (string? Name, string Parent) terminal = targetName switch
        {
            "Bip01 L Toe0Nub" => ("Dummy04", "Bip01 L Toe0"),
            "Bip01 R Toe0Nub" => ("Dummy03", "Bip01 R Toe0"),
            "Bip01 L Finger0Nub" => ("Dummy02", "Bip01 L Finger01"),
            "Bip01 L Finger1Nub" => ("Dummy07", "Bip01 L Finger11"),
            "Bip01 L Finger2Nub" => ("Dummy09", "Bip01 L Finger21"),
            "Bip01 R Finger0Nub" => ("Dummy01", "Bip01 R Finger01"),
            "Bip01 R Finger1Nub" => ("Dummy06", "Bip01 R Finger11"),
            "Bip01 R Finger2Nub" => ("Dummy08", "Bip01 R Finger21"),
            "Bip01 HeadNub" => ("Dummy05", "Bip01 Head"),
            "Bone06" when targetRig.Name == "Shaman" => ("Dummy07", "Bip01 L Finger11"),
            _ => (null, string.Empty)
        };
        string? sourceName = terminal.Name ?? RosterFacialSourceName(targetRig.Name, targetName);
        if (sourceName is null ||
            !sourceByName.TryGetValue(sourceName, out CharacterBone? source) || source is null ||
            targetRig.Bones.Count(bone => string.Equals(NormalizeBoneName(bone.Name), targetName,
                StringComparison.OrdinalIgnoreCase)) != 1 ||
            targetRig.Bones.Any(bone => string.Equals(NormalizeBoneName(bone.Name), sourceName,
                StringComparison.OrdinalIgnoreCase)))
            return null;

        if (source.ParentIndex < 0 || source.ParentIndex >= sourceRig.Bones.Count ||
            target.ParentIndex < 0 || target.ParentIndex >= targetRig.Bones.Count)
            return null;
        string sourceParent = NormalizeBoneName(sourceRig.Bones[source.ParentIndex].Name);
        string targetParent = NormalizeBoneName(targetRig.Bones[target.ParentIndex].Name);
        if (terminal.Name is not null)
        {
            // Dummies are anatomical endpoints only when they follow the same joint.
            // Bernard's head endpoint additionally parents the facial control group.
            if (sourceParent != terminal.Parent || targetParent != terminal.Parent ||
                sourceRig.Bones.Any(bone => bone.ParentIndex == source.Index) ||
                ((targetName != "Bip01 HeadNub" || targetRig.Name != "bernard") &&
                 targetRig.Bones.Any(bone => bone.ParentIndex == target.Index)))
                return null;
        }
        else if (sourceName == "BottomLipBone")
        {
            CharacterBone sourceJaw = sourceRig.Bones[source.ParentIndex];
            if (sourceParent != "JawBone" || targetParent != "Bone_Jaw" ||
                sourceJaw.ParentIndex < 0 || sourceJaw.ParentIndex >= sourceRig.Bones.Count ||
                NormalizeBoneName(sourceRig.Bones[sourceJaw.ParentIndex].Name) != "Bip01 Head" ||
                !HasRosterFacialParent(targetRig, targetRig.Bones[target.ParentIndex]))
                return null;
        }
        else if (sourceParent != "Bip01 Head" ||
                 !HasRosterFacialParent(targetRig, target))
        {
            return null;
        }
        return source;
    }

    private static string? RosterFacialSourceName(string rigName, string targetName) => (rigName, targetName) switch
    {
        ("chief", "Bone_EyeAim_L") or ("bernard", "Bone_eye_L") => "L_EyeBall",
        ("chief", "Bone_EyeAim_R") or ("bernard", "Bone_eye_R") => "R_EyeBall",
        ("chief", "Bone_Eyebrow_L") or ("bernard", "Bone_Brow_Lt") => "L_EyeBrowBone",
        ("chief", "Bone_Eyebrow_R") or ("bernard", "Bone_Brow_Rt") => "R_EyeBrowBone",
        ("bernard", "Bone_Eyelids") => "EyeLidBone",
        ("chief" or "bernard", "Bone_Jaw") => "JawBone",
        ("chief" or "bernard", "Bone_LowerLip") => "BottomLipBone",
        ("chief", "Bone_Mouth_L") => "L_LipBone",
        ("chief", "Bone_Mouth_R") => "R_LipBone",
        ("chief", "Bone_UpperLip") or ("bernard", "Bone_UpperLip_Center") => "UpperLipBone",
        _ => null
    };

    private static bool HasRosterFacialParent(CharacterRig rig, CharacterBone target)
    {
        if (target.ParentIndex < 0 || target.ParentIndex >= rig.Bones.Count)
            return false;
        CharacterBone parent = rig.Bones[target.ParentIndex];
        if (rig.Name == "chief")
            return NormalizeBoneName(parent.Name) == "Bip01 Head";
        if (rig.Name != "bernard" || parent.Name != "Point01" ||
            parent.ParentIndex < 0 || parent.ParentIndex >= rig.Bones.Count)
            return false;
        CharacterBone nub = rig.Bones[parent.ParentIndex];
        return NormalizeBoneName(nub.Name) == "Bip01 HeadNub" &&
            nub.ParentIndex >= 0 && nub.ParentIndex < rig.Bones.Count &&
            NormalizeBoneName(rig.Bones[nub.ParentIndex].Name) == "Bip01 Head";
    }

    private static void WriteRigMetadata(Span<byte> packet, ref int offset, CharacterRig rig,
        bool isSourceRig, HashSet<int>? directChannelTargets,
        HashSet<int>? collapsedSegmentRootBoneIndices = null,
        HashSet<int>? collapsedSegmentEndBoneIndices = null,
        bool includeRootMotion = false,
        bool includeFacingLandmarks = false)
    {
        foreach (CharacterBone bone in rig.Bones)
        {
            BinaryPrimitives.WriteInt16LittleEndian(packet.Slice(offset, 2), checked((short)bone.ParentIndex));
            ushort flags;
            if (isSourceRig)
            {
                flags = bone.ParentIndex < 0
                    ? (ushort)(NativeRigBoneFixedRootFlag |
                        (includeRootMotion && string.Equals(NormalizeBoneName(bone.Name), "Bip01",
                            StringComparison.OrdinalIgnoreCase) ? NativeRigBoneRootMotionFlag : 0))
                    : (ushort)0;
                if (collapsedSegmentRootBoneIndices?.Contains(bone.Index) == true)
                    flags |= NativeRigBoneCollapsedSegmentRootFlag;
                if (collapsedSegmentEndBoneIndices?.Contains(bone.Index) == true)
                    flags |= NativeRigBoneCollapsedSegmentEndFlag;
            }
            else
            {
                flags = directChannelTargets?.Contains(bone.Index) == true
                    ? NativeRigBoneDirectChannelFlag
                    : (ushort)0;
            }
            // Semantic landmarks are encoded explicitly; the native math has no bone-name/index guesses.
            string normalizedName = NormalizeBoneName(bone.Name);
            if (string.Equals(normalizedName, "Bip01 L Toe0", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(normalizedName, "Bip01 R Toe0", StringComparison.OrdinalIgnoreCase))
                flags |= NativeRigBoneContactFlag;
            if (includeFacingLandmarks)
            {
                flags |= normalizedName switch
                {
                    "Bip01 L Toe0" => NativeRigBoneFacingToeLeftFlag,
                    "Bip01 R Toe0" => NativeRigBoneFacingToeRightFlag,
                    "Bip01 L Clavicle" => NativeRigBoneFacingClavicleLeftFlag,
                    "Bip01 R Clavicle" => NativeRigBoneFacingClavicleRightFlag,
                    "Bip01 L Thigh" => NativeRigBoneFacingThighLeftFlag,
                    "Bip01 R Thigh" => NativeRigBoneFacingThighRightFlag,
                    _ => (ushort)0
                };
            }
            if (!isSourceRig && string.Equals(normalizedName, "Bip01", StringComparison.OrdinalIgnoreCase))
                flags |= NativeRigBonePlacementRootFlag;
            if (!isSourceRig && string.Equals(normalizedName, "Bip01 Pelvis", StringComparison.OrdinalIgnoreCase))
                flags |= NativeRigBoneCenterPivotFlag;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.Slice(offset + 2, 2), flags);
            BinaryPrimitives.WriteSingleLittleEndian(packet.Slice(offset + 4, 4), bone.RestPosition.X);
            BinaryPrimitives.WriteSingleLittleEndian(packet.Slice(offset + 8, 4), bone.RestPosition.Y);
            BinaryPrimitives.WriteSingleLittleEndian(packet.Slice(offset + 12, 4), bone.RestPosition.Z);
            Quaternion rotation = bone.RestRotation.LengthSquared() > 1e-12f
                ? Quaternion.Normalize(bone.RestRotation)
                : Quaternion.Identity;
            BinaryPrimitives.WriteSingleLittleEndian(packet.Slice(offset + 16, 4), rotation.X);
            BinaryPrimitives.WriteSingleLittleEndian(packet.Slice(offset + 20, 4), rotation.Y);
            BinaryPrimitives.WriteSingleLittleEndian(packet.Slice(offset + 24, 4), rotation.Z);
            BinaryPrimitives.WriteSingleLittleEndian(packet.Slice(offset + 28, 4), rotation.W);
            offset += NativeRigBoneBytes;
        }
    }


    private static bool IsAncestor(CharacterRig rig, CharacterBone ancestor, CharacterBone descendant)
    {
        int parentIndex = descendant.ParentIndex;
        for (int depth = 0; parentIndex >= 0 && parentIndex < rig.Bones.Count && depth < rig.Bones.Count; depth++)
        {
            if (parentIndex == ancestor.Index) return true;
            parentIndex = rig.Bones[parentIndex].ParentIndex;
        }
        return false;
    }

    private static string NormalizeBoneName(string name)
    {
        string value = name.Trim().TrimStart('?').Trim();
        // Bip01/Bip02 are biped instance prefixes, not different anatomical joints.
        // Only normalize a complete numeric prefix; preserve arbitrary accessory names.
        if (value.StartsWith("Bip", StringComparison.OrdinalIgnoreCase))
        {
            int end = 3;
            while (end < value.Length && char.IsAsciiDigit(value[end])) end++;
            if (end > 3 && (end == value.Length || value[end] == ' '))
                value = "Bip01" + value[end..];
        }
        return value;
    }

    private static void ValidateNativePlacement(CharacterRig sourceRig, CharacterRig targetRig,
        IReadOnlyList<AnimationBoneRetargetMapping> selected)
    {
        CharacterBone Unique(CharacterRig rig, string semanticName)
        {
            CharacterBone[] matches = rig.Bones.Where(b => string.Equals(
                NormalizeBoneName(b.Name), semanticName, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1)
                throw new InvalidDataException($"Rig '{rig.Name}' needs one unambiguous '{semanticName}' landmark; found {matches.Length}.");
            return matches[0];
        }
        CharacterBone sourceRoot = Unique(sourceRig, "Bip01");
        CharacterBone targetRoot = Unique(targetRig, "Bip01");
        foreach (string name in new[] { "Bip01", "Bip01 L Toe0", "Bip01 R Toe0" })
        {
            CharacterBone source = Unique(sourceRig, name), target = Unique(targetRig, name);
            if (!selected.Any(m => m.Bone.SourceIndex == source.Index && m.Bone.TargetIndex == target.Index))
                throw new InvalidDataException($"Native placement landmark '{name}' is not uniquely mapped.");
            if (name != "Bip01" && (!IsAncestor(sourceRig, sourceRoot, source) || !IsAncestor(targetRig, targetRoot, target)))
                throw new InvalidDataException($"Native contact '{name}' is outside its placement root.");
        }
        // Applying one root alignment is valid only when no mapped transform precedes it.
        int parent = targetRoot.ParentIndex;
        for (int depth = 0; parent >= 0; depth++)
        {
            if (parent >= targetRig.Bones.Count || depth >= targetRig.Bones.Count ||
                selected.Any(m => m.Bone.TargetIndex == parent))
                throw new InvalidDataException("Native placement root has an invalid or animated mapped ancestor.");
            parent = targetRig.Bones[parent].ParentIndex;
        }
    }

    private static float RigSegmentLength(CharacterRig rig, CharacterBone bone) =>
        bone.ParentIndex < 0 || bone.ParentIndex >= rig.Bones.Count
            ? 0f
            : Vector3.Distance(bone.RestPosition, rig.Bones[bone.ParentIndex].RestPosition);

    private static bool IsFinite(Quaternion value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) &&
        float.IsFinite(value.Z) && float.IsFinite(value.W);

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static void WriteVector4(Span<byte> packet, ref int offset, Vector4 value)
    {
        foreach (float component in new[] { value.X, value.Y, value.Z, value.W })
        {
            BinaryPrimitives.WriteSingleLittleEndian(packet.Slice(offset, sizeof(float)), component);
            offset += sizeof(float);
        }
    }

    private static void WriteVector3(Span<byte> packet, ref int offset, Vector3 value)
    {
        foreach (float component in new[] { value.X, value.Y, value.Z })
        {
            BinaryPrimitives.WriteSingleLittleEndian(packet.Slice(offset, sizeof(float)), component);
            offset += sizeof(float);
        }
    }

    private static void WriteHeader(Span<byte> packet, uint targetResourceKey,
        int sourceBoneCount, int targetBoneCount, int mappingCount, ushort version = 1,
        ushort reserved = 0)
    {
        "GZRT"u8.CopyTo(packet);
        BinaryPrimitives.WriteUInt16LittleEndian(packet[4..], version);
        BinaryPrimitives.WriteUInt16LittleEndian(packet[6..], HeaderBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(packet[8..], targetResourceKey);
        BinaryPrimitives.WriteUInt16LittleEndian(packet[12..], checked((ushort)sourceBoneCount));
        BinaryPrimitives.WriteUInt16LittleEndian(packet[14..], checked((ushort)targetBoneCount));
        BinaryPrimitives.WriteUInt16LittleEndian(packet[16..], checked((ushort)mappingCount));
        BinaryPrimitives.WriteUInt16LittleEndian(packet[18..], reserved);
    }
}
