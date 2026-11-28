using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Gizmo86.Core.Models;

public sealed record BoneIndexMapping(int SourceIndex, string SourceName, int TargetIndex, string TargetName, string Reason)
{
    public bool IsDirectNameMatch => Reason is "same bone name" or "same name and parent" or
        "semantic bone alias" or "semantic bone alias and parent";
    public bool IsParentQualifiedNameMatch => Reason is "same name and parent" or "semantic bone alias and parent";
}

public sealed record ModelRigRetargetResult(
    byte[] Bytes,
    string ModelName,
    int ReferenceCount,
    int ChangedReferenceCount,
    IReadOnlyList<BoneIndexMapping> BoneMappings,
    int UnparsedTrailingByteCount,
    int BindPoseVerticesBaked = 0,
    int UnskinnedVerticesPreserved = 0,
    int BindPoseNormalsBaked = 0);

/// <summary>
/// Reindexes ERModel command-1 bone references from a model's source rig into the player rig.
/// Optional bind-pose baking first transfers each weighted vertex from its source reference pose
/// into the target reference pose, keeping the model's fixed-size command and geometry layout.
/// </summary>
public static class ModelRigRetargeter
{
    private const int MaximumGroups = 100_000;
    private const int MaximumVertices = 4_000_000;
    private const int MaximumIndexCount = 8_000_000;
    private static readonly IReadOnlyDictionary<string, string> SemanticBoneAliases =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Facial joints use several naming styles across the PC character rigs.
            // These aliases are intentionally limited to unmistakable single-purpose joints.
            ["jawbone"] = "jaw",
            ["bonejaw"] = "jaw",
            ["bonejaw01"] = "jaw",
            ["bonejawlower"] = "jaw",
            ["bonejawlower01"] = "jaw",
            ["bottomlipbone"] = "lowerlip",
            ["bonelowerlip"] = "lowerlip",
            ["bonelowerlip01"] = "lowerlip",
            ["boneliplower"] = "lowerlip",
            ["boneliplower01"] = "lowerlip",
            ["upperlipbone"] = "upperlip",
            ["boneupperlip"] = "upperlip",
            ["boneupperlipcenter"] = "upperlip",
            ["bonelipupper"] = "upperlip",
            ["bonelipupper01"] = "upperlip",
            ["leyeball"] = "left-eye",
            ["boneeyel"] = "left-eye",
            ["boneeyeleft"] = "left-eye",
            ["boneeyeleft01"] = "left-eye",
            ["boneeyel01"] = "left-eye",
            ["reyeball"] = "right-eye",
            ["boneeyer"] = "right-eye",
            ["boneeyeright"] = "right-eye",
            ["boneeyeright01"] = "right-eye",
            ["boneeyer01"] = "right-eye",
            ["leyebrowbone"] = "left-brow",
            ["bonebrowl"] = "left-brow",
            ["bonebrowlt"] = "left-brow",
            ["bonebrowleft"] = "left-brow",
            ["bonebrowleft01"] = "left-brow",
            ["boneeyebrowl"] = "left-brow",
            ["boneeyebrowleft"] = "left-brow",
            ["boneeyebrowleft01"] = "left-brow",
            ["facelleyebrowbone"] = "left-brow",
            ["reyebrowbone"] = "right-brow",
            ["bonebrowr"] = "right-brow",
            ["bonebrowrt"] = "right-brow",
            ["bonebrowright"] = "right-brow",
            ["bonebrowright01"] = "right-brow",
            ["boneeyebrowr"] = "right-brow",
            ["boneeyebrowright"] = "right-brow",
            ["boneeyebrowright01"] = "right-brow",
            ["facereyebrowbone"] = "right-brow",
            ["llipbone"] = "left-lip",
            ["bonelipleft"] = "left-lip",
            ["bonelipleft01"] = "left-lip",
            ["boneleftlip"] = "left-lip",
            ["boneleftlip01"] = "left-lip",
            ["rlipbone"] = "right-lip",
            ["bonelipright"] = "right-lip",
            ["bonelipright01"] = "right-lip",
            ["bonerightlip"] = "right-lip",
            ["bonerightlip01"] = "right-lip"
        };

    public static ModelRigRetargetResult Retarget(
        ReadOnlySpan<byte> modelBytes,
        CharacterRig sourceRig,
        CharacterRig targetRig,
        IReadOnlyDictionary<int, int>? explicitMappings = null,
        bool bakeBindPose = false)
    {
        if (sourceRig.Bones.Count == 0 || targetRig.Bones.Count == 0)
            throw new InvalidDataException("Both source and target rigs must contain bones.");

        var mapping = BuildBoneMap(sourceRig, targetRig, explicitMappings);
        Matrix4x4[]? bindPoseTransfer = bakeBindPose
            ? ModelSkinning.BuildReferencePoseTransfer(sourceRig, targetRig, explicitMappings)
            : null;
        byte[] patched = modelBytes.ToArray();
        using var stream = new MemoryStream(patched, writable: true);
        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        if (reader.ReadBytes(6).Length != 6 || patched.AsSpan(0, 6).IndexOfAnyExcept((byte)0) >= 0)
            throw new InvalidDataException("Not a PC ERModel header.");

        string modelName = ReadString(reader, 97, "model name");
        if (reader.ReadByte() != 0) throw new InvalidDataException("Missing model header terminator.");
        EnsureRemaining(stream, sizeof(float) + sizeof(int), "model header");
        _ = reader.ReadSingle();
        int groupCount = ReadCount(reader, MaximumGroups, "model group");
        int references = 0;
        int changed = 0;
        int bindPoseVerticesBaked = 0;
        int unskinnedVerticesPreserved = 0;
        int bindPoseNormalsBaked = 0;

        for (int group = 0; group < groupCount; group++)
        {
            EnsureRemaining(stream, sizeof(int) * 2, $"group {group} header");
            _ = reader.ReadInt32();
            int variantCount = ReadCount(reader, MaximumGroups, $"group {group} variant");
            for (int variant = 0; variant < variantCount; variant++)
            {
                EnsureRemaining(stream, sizeof(uint) * 3, $"group {group}, variant {variant} header");
                _ = reader.ReadUInt32();
                uint flags = reader.ReadUInt32();
                _ = reader.ReadUInt32(); // geometry count reported by the model
                bool extra = false;
                var sourcePalette = new SortedDictionary<byte, ushort>();
                int commandCount = 0;
                while (true)
                {
                    if (++commandCount > 1_000_000) throw new InvalidDataException("Model command stream exceeds its safety limit.");
                    EnsureRemaining(stream, 1, "model command");
                    byte command = reader.ReadByte();
                    if (command == 6) break;
                    if (command == 1)
                    {
                        EnsureRemaining(stream, 3, "model bone reference");
                        long indexOffset = stream.Position;
                        ushort sourceIndex = reader.ReadUInt16();
                        byte slot = reader.ReadByte(); // command subtype/tag; retained unchanged
                        if (sourceIndex >= sourceRig.Bones.Count)
                            throw new InvalidDataException($"Model '{modelName}' references source bone {sourceIndex}, but rig '{sourceRig.Name}' has {sourceRig.Bones.Count} bones.");
                        sourcePalette[slot] = sourceIndex;
                        int targetIndex = mapping[sourceIndex].TargetIndex;
                        if (targetIndex > ushort.MaxValue)
                            throw new InvalidDataException($"Target bone index {targetIndex} cannot fit the model format.");
                        references++;
                        if (sourceIndex != targetIndex)
                        {
                            BinaryPrimitives.WriteUInt16LittleEndian(patched.AsSpan(checked((int)indexOffset), sizeof(ushort)), (ushort)targetIndex);
                            changed++;
                        }
                        continue;
                    }
                    if (command is 2 or 4) { extra = true; continue; }
                    if (command is 3 or 5) { extra = false; continue; }
                    if (command != 0) throw new InvalidDataException($"Unknown model command {command} at offset {stream.Position - 1}.");
                    bool fixedPoint = (flags & 16) != 0;
                    int vertexCount = ReadCount(reader, MaximumVertices, "vertex");
                    long bytesPerVertex = (fixedPoint ? 8L : 16L) + ((flags & 2) != 0 ? (fixedPoint ? 4 : 8) : 0) + ((flags & 4) != 0 ? 4 : 0) +
                        ((flags & 8) != 0 ? 4 : 0) + (extra ? 4 : 0);
                    EnsureRemaining(stream, checked((int)(vertexCount * bytesPerVertex)), "vertex streams");

                    long[]? positionOffsets = bindPoseTransfer is not null && sourcePalette.Count > 0
                        ? new long[vertexCount]
                        : null;
                    Vector4[]? sourcePositions = positionOffsets is null ? null : new Vector4[vertexCount];
                    long[]? normalOffsets = bindPoseTransfer is not null && sourcePalette.Count > 0 && (flags & 8) != 0
                        ? new long[vertexCount]
                        : null;
                    uint[]? packedNormals = normalOffsets is null ? null : new uint[vertexCount];
                    for (int vertex = 0; vertex < vertexCount; vertex++)
                    {
                        if (positionOffsets is not null) positionOffsets[vertex] = stream.Position;
                        Vector4 position;
                        if (fixedPoint)
                        {
                            position = new Vector4(
                                ReadFixedPoint12(reader), ReadFixedPoint12(reader),
                                ReadFixedPoint12(reader), ReadFixedPoint12(reader));
                        }
                        else
                        {
                            position = new Vector4(reader.ReadSingle(), reader.ReadSingle(),
                                reader.ReadSingle(), reader.ReadSingle());
                        }
                        if (sourcePositions is not null)
                        {
                            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) ||
                                !float.IsFinite(position.Z) || !float.IsFinite(position.W))
                                throw new InvalidDataException($"Model '{modelName}' has a non-finite position at vertex {vertex}.");
                            sourcePositions[vertex] = position;
                        }
                    }

                    long uvBytes = (long)vertexCount * ((flags & 2) == 0 ? 0 : fixedPoint ? 4 : 8);
                    long colorBytes = (flags & 4) == 0 ? 0 : (long)vertexCount * 4;
                    stream.Position += uvBytes + colorBytes;
                    if (normalOffsets is not null && packedNormals is not null)
                    {
                        for (int vertex = 0; vertex < vertexCount; vertex++)
                        {
                            normalOffsets[vertex] = stream.Position;
                            packedNormals[vertex] = reader.ReadUInt32();
                        }
                    }
                    else
                    {
                        stream.Position += (flags & 8) == 0 ? 0 : (long)vertexCount * 4;
                    }
                    byte[]? weights = null;
                    if (extra)
                    {
                        weights = reader.ReadBytes(checked(vertexCount * 4));
                        if (weights.Length != checked(vertexCount * 4))
                            throw new InvalidDataException("Truncated model skin weights.");
                    }

                    if (sourcePositions is not null && positionOffsets is not null && bindPoseTransfer is not null)
                    {
                        for (int vertex = 0; vertex < vertexCount; vertex++)
                        {
                            Vector4 transformed = TransformVertex(sourcePositions[vertex], vertex,
                                sourcePalette, weights, bindPoseTransfer, modelName);
                            WritePosition(patched, checked((int)positionOffsets[vertex]), transformed, fixedPoint, modelName, vertex);
                            bindPoseVerticesBaked++;
                        }

                        if (normalOffsets is not null && packedNormals is not null)
                        {
                            for (int vertex = 0; vertex < vertexCount; vertex++)
                            {
                                uint transformed = TransformPackedNormal(packedNormals[vertex], vertex,
                                    sourcePalette, weights, bindPoseTransfer, modelName);
                                BinaryPrimitives.WriteUInt32LittleEndian(
                                    patched.AsSpan(checked((int)normalOffsets[vertex]), sizeof(uint)), transformed);
                                bindPoseNormalsBaked++;
                            }
                        }
                    }
                    else if (bindPoseTransfer is not null)
                    {
                        unskinnedVerticesPreserved += vertexCount;
                    }

                    if ((flags & 32) != 0 && (flags & 0x10000000) == 0)
                    {
                        int indexCount = ReadCount(reader, MaximumIndexCount, "index");
                        EnsureRemaining(stream, checked(indexCount * sizeof(ushort)), "model index stream");
                        stream.Position += (long)indexCount * sizeof(ushort);
                    }
                    sourcePalette.Clear();
                }
            }
        }

        return new(patched, modelName, references, changed, mapping, checked((int)(stream.Length - stream.Position)),
            bindPoseVerticesBaked, unskinnedVerticesPreserved, bindPoseNormalsBaked);
    }

    private static uint TransformPackedNormal(uint packedNormal, int vertex,
        IReadOnlyDictionary<byte, ushort> sourcePalette, byte[]? weights,
        IReadOnlyList<Matrix4x4> transfer, string modelName)
    {
        Vector3 normal = DecodePackedDec3N(packedNormal);
        if (weights is null)
        {
            if (!sourcePalette.TryGetValue(0, out ushort sourceBone))
                throw new InvalidDataException($"Model '{modelName}' has unweighted normals without palette slot 0.");
            normal = Vector3.TransformNormal(normal, GetTransfer(sourceBone, transfer, modelName));
        }
        else
        {
            int offset = checked(vertex * 4);
            int total = weights[offset] + weights[offset + 1] + weights[offset + 2] + weights[offset + 3];
            if (total == 0) return packedNormal;
            Vector3 blended = Vector3.Zero;
            for (byte slot = 0; slot < 4; slot++)
            {
                int weight = weights[offset + slot];
                if (weight == 0) continue;
                if (!sourcePalette.TryGetValue(slot, out ushort sourceBone))
                    throw new InvalidDataException($"Model '{modelName}' vertex {vertex} has normal weight for missing palette slot {slot}.");
                blended += Vector3.TransformNormal(normal, GetTransfer(sourceBone, transfer, modelName)) * (weight / (float)total);
            }
            normal = blended;
        }

        float lengthSquared = normal.LengthSquared();
        if (!float.IsFinite(lengthSquared) || lengthSquared < 1e-12f) return packedNormal;
        normal /= MathF.Sqrt(lengthSquared);
        return EncodePackedDec3N(normal, packedNormal & 0xC0000000u);
    }

    // PC model flag 0x08 stores a four-byte packed normal. The game uses a D3D9-era
    // vertex declaration; DEC3N's signed normalized 10:10:10 channels match this stream.
    private static Vector3 DecodePackedDec3N(uint packed)
    {
        static int SignExtend10(uint component) => (component & 0x200u) != 0
            ? unchecked((int)(component | 0xFFFFFC00u))
            : (int)component;

        int x = SignExtend10(packed & 0x3FFu);
        int y = SignExtend10((packed >> 10) & 0x3FFu);
        int z = SignExtend10((packed >> 20) & 0x3FFu);
        return new Vector3(MathF.Max(-1f, x / 511f), MathF.Max(-1f, y / 511f), MathF.Max(-1f, z / 511f));
    }

    private static uint EncodePackedDec3N(Vector3 normal, uint preservedW)
    {
        static uint Pack(float component)
        {
            int value = (int)MathF.Round(Math.Clamp(component, -1f, 1f) * 511f, MidpointRounding.ToEven);
            return unchecked((uint)value) & 0x3FFu;
        }

        return Pack(normal.X) | (Pack(normal.Y) << 10) | (Pack(normal.Z) << 20) | preservedW;
    }

    private static Vector4 TransformVertex(Vector4 position, int vertex,
        IReadOnlyDictionary<byte, ushort> sourcePalette, byte[]? weights,
        IReadOnlyList<Matrix4x4> transfer, string modelName)
    {
        if (weights is null)
        {
            if (!sourcePalette.TryGetValue(0, out ushort sourceBone))
                throw new InvalidDataException($"Model '{modelName}' has unweighted geometry without palette slot 0.");
            return Vector4.Transform(position, GetTransfer(sourceBone, transfer, modelName));
        }

        int offset = checked(vertex * 4);
        int total = weights[offset] + weights[offset + 1] + weights[offset + 2] + weights[offset + 3];
        if (total == 0) return position;

        Vector4 transformed = Vector4.Zero;
        for (byte slot = 0; slot < 4; slot++)
        {
            int weight = weights[offset + slot];
            if (weight == 0) continue;
            if (!sourcePalette.TryGetValue(slot, out ushort sourceBone))
                throw new InvalidDataException($"Model '{modelName}' vertex {vertex} has weight for missing palette slot {slot}.");
            transformed += Vector4.Transform(position, GetTransfer(sourceBone, transfer, modelName)) * (weight / (float)total);
        }
        return transformed;
    }

    private static Matrix4x4 GetTransfer(ushort sourceBone, IReadOnlyList<Matrix4x4> transfer, string modelName)
    {
        if (sourceBone >= transfer.Count)
            throw new InvalidDataException($"Model '{modelName}' references source bone {sourceBone}, but only {transfer.Count} bind transforms were built.");
        return transfer[sourceBone];
    }

    private static void WritePosition(byte[] destination, int offset, Vector4 position,
        bool fixedPoint, string modelName, int vertex)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
            throw new InvalidDataException($"Bind-pose transfer produced a non-finite position in model '{modelName}', vertex {vertex}.");

        if (fixedPoint)
        {
            WriteFixedPoint12(destination, offset, position.X, modelName, vertex);
            WriteFixedPoint12(destination, offset + 2, position.Y, modelName, vertex);
            WriteFixedPoint12(destination, offset + 4, position.Z, modelName, vertex);
            // The fourth fixed-point component is retained byte-for-byte. It is padding in the
            // supported PC character meshes and not part of the transformed XYZ position.
            return;
        }

        BinaryPrimitives.WriteSingleLittleEndian(destination.AsSpan(offset, sizeof(float)), position.X);
        BinaryPrimitives.WriteSingleLittleEndian(destination.AsSpan(offset + 4, sizeof(float)), position.Y);
        BinaryPrimitives.WriteSingleLittleEndian(destination.AsSpan(offset + 8, sizeof(float)), position.Z);
    }

    private static float ReadFixedPoint12(BinaryReader reader) => reader.ReadInt16() / 4096f;

    private static void WriteFixedPoint12(byte[] destination, int offset, float value, string modelName, int vertex)
    {
        double scaled = Math.Round(value * 4096d, MidpointRounding.ToEven);
        if (scaled < short.MinValue || scaled > short.MaxValue)
            throw new InvalidDataException($"Bind-pose transfer exceeds fixed-point range in model '{modelName}', vertex {vertex}.");
        BinaryPrimitives.WriteInt16LittleEndian(destination.AsSpan(offset, sizeof(short)), (short)scaled);
    }

    public static IReadOnlyList<BoneIndexMapping> BuildBoneMap(
        CharacterRig sourceRig,
        CharacterRig targetRig,
        IReadOnlyDictionary<int, int>? explicitMappings = null)
    {
        explicitMappings ??= new Dictionary<int, int>();
        foreach ((int source, int target) in explicitMappings)
        {
            if (source < 0 || source >= sourceRig.Bones.Count)
                throw new InvalidDataException($"Explicit source bone {source} is outside rig '{sourceRig.Name}'.");
            if (target < 0 || target >= targetRig.Bones.Count)
                throw new InvalidDataException($"Explicit target bone {target} is outside rig '{targetRig.Name}'.");
        }

        int targetRoot = targetRig.Bones.FirstOrDefault(b => b.ParentIndex == -1)?.Index ?? 0;
        int? targetFaceAttachment = sourceRig.Bones.Any(bone => IsStaticMaskBone(bone.Name))
            ? FindFaceAttachmentBone(targetRig)
            : null;
        var targetByName = targetRig.Bones
            .GroupBy(b => NormalizeName(b.Name), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        var sourceAliasCounts = sourceRig.Bones
            .Select(bone => (Bone: bone, Alias: GetSemanticBoneAlias(bone.Name)))
            .Where(item => item.Alias is not null)
            .GroupBy(item => item.Alias!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        var targetBySemanticAlias = targetRig.Bones
            .Select(bone => (Bone: bone, Alias: GetSemanticBoneAlias(bone.Name)))
            .Where(item => item.Alias is not null)
            .GroupBy(item => item.Alias!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(item => item.Bone).ToArray(), StringComparer.Ordinal);
        var resolved = new int?[sourceRig.Bones.Count];
        var reasons = new string[sourceRig.Bones.Count];
        var visiting = new HashSet<int>();

        int Resolve(int index)
        {
            if (resolved[index] is int existing) return existing;
            if (!visiting.Add(index)) throw new InvalidDataException($"Rig '{sourceRig.Name}' has a parent cycle at bone {index}.");
            CharacterBone source = sourceRig.Bones[index];
            int result;
            if (explicitMappings.TryGetValue(index, out int explicitTarget))
            {
                result = explicitTarget;
                reasons[index] = "explicit mapping";
            }
            else if (IsStaticMaskBone(source.Name))
            {
                // A mask is a rigid face accessory. Its source rig may put it under a
                // helper named Face or directly under Head; neither helper necessarily
                // exists on Harry's player rig, so attach the mesh palette to the target
                // face/head joint explicitly instead of letting it fall through the body.
                result = targetFaceAttachment!.Value;
                reasons[index] = "static mask attached to target face";
            }
            else
            {
                string normalized = NormalizeName(source.Name);
                if (targetByName.TryGetValue(normalized, out CharacterBone[]? candidates))
                {
                    if (candidates.Length == 1)
                    {
                        result = candidates[0].Index;
                        reasons[index] = "same bone name";
                    }
                    else
                    {
                        int? parentTarget = source.ParentIndex >= 0 ? Resolve(source.ParentIndex) : null;
                        CharacterBone[] matchingParent = parentTarget is int parent
                            ? candidates.Where(candidate => candidate.ParentIndex == parent).ToArray()
                            : [];
                        if (matchingParent.Length == 1)
                        {
                            result = matchingParent[0].Index;
                            reasons[index] = "same name and parent";
                        }
                        else throw new InvalidDataException($"Bone '{source.Name}' is ambiguous in target rig '{targetRig.Name}'; provide an explicit mapping.");
                    }
                }
                else if (GetSemanticBoneAlias(source.Name) is { } alias &&
                         sourceAliasCounts.GetValueOrDefault(alias) == 1 &&
                         targetBySemanticAlias.TryGetValue(alias, out CharacterBone[]? semanticCandidates))
                {
                    // Multiple source controls (for example upper/lower eyelids) must not be
                    // collapsed onto one target joint just because their names share a broad
                    // category. A target-side duplicate is accepted only when hierarchy
                    // resolves it to one unique parent-compatible candidate.
                    if (semanticCandidates.Length == 1)
                    {
                        result = semanticCandidates[0].Index;
                        reasons[index] = "semantic bone alias";
                    }
                    else
                    {
                        int? parentTarget = source.ParentIndex >= 0 ? Resolve(source.ParentIndex) : null;
                        CharacterBone[] matchingParent = parentTarget is int parent
                            ? semanticCandidates.Where(candidate => candidate.ParentIndex == parent).ToArray()
                            : [];
                        if (matchingParent.Length == 1)
                        {
                            result = matchingParent[0].Index;
                            reasons[index] = "semantic bone alias and parent";
                        }
                        else if (source.ParentIndex >= 0)
                        {
                            result = Resolve(source.ParentIndex);
                            reasons[index] = "ambiguous semantic alias; nearest mapped parent";
                        }
                        else
                        {
                            result = targetRoot;
                            reasons[index] = "ambiguous semantic alias; target root fallback";
                        }
                    }
                }
                else if (source.ParentIndex >= 0)
                {
                    result = Resolve(source.ParentIndex);
                    reasons[index] = "nearest mapped parent";
                }
                else
                {
                    result = targetRoot;
                    reasons[index] = "target root fallback";
                }
            }

            visiting.Remove(index);
            resolved[index] = result;
            return result;
        }

        return sourceRig.Bones.Select(bone =>
        {
            int targetIndex = Resolve(bone.Index);
            return new BoneIndexMapping(bone.Index, bone.Name, targetIndex, targetRig.Bones[targetIndex].Name, reasons[bone.Index]);
        }).ToArray();
    }

    private static bool IsStaticMaskBone(string name) =>
        name.Contains("mask", StringComparison.OrdinalIgnoreCase);

    private static string? GetSemanticBoneAlias(string name)
    {
        string compact = new(NormalizeName(name)
            .Where(char.IsLetterOrDigit)
            .Select(char.ToLowerInvariant)
            .ToArray());
        return SemanticBoneAliases.GetValueOrDefault(compact);
    }

    private static int FindFaceAttachmentBone(CharacterRig targetRig)
    {
        static int? FindUnique(CharacterRig rig, string normalizedName)
        {
            CharacterBone[] matches = rig.Bones
                .Where(bone => NormalizeName(bone.Name).Equals(normalizedName, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (matches.Length > 1)
            {
                CharacterBone[] headChildren = matches.Where(bone => bone.ParentIndex >= 0 &&
                    NormalizeName(rig.Bones[bone.ParentIndex].Name).Contains("Neck", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (headChildren.Length == 1) return headChildren[0].Index;
                throw new InvalidDataException($"Target rig '{rig.Name}' has multiple '{normalizedName}' face attachment bones.");
            }
            return matches.Length == 1 ? matches[0].Index : null;
        }

        return FindUnique(targetRig, "Face") ??
            FindUnique(targetRig, "Bip01 Head") ??
            FindUnique(targetRig, "Head") ??
            throw new InvalidDataException($"Target rig '{targetRig.Name}' has no unambiguous face or head attachment bone for a static mask.");
    }

    private static string NormalizeName(string name)
    {
        string normalized = name.Trim().TrimStart('?');
        if (normalized.StartsWith("Bip02", StringComparison.OrdinalIgnoreCase))
            normalized = "Bip01" + normalized[5..];
        return normalized;
    }

    private static int ReadCount(BinaryReader reader, int maximum, string label)
    {
        EnsureRemaining(reader.BaseStream, sizeof(int), $"{label} count");
        int count = reader.ReadInt32();
        if (count < 0 || count > maximum) throw new InvalidDataException($"Invalid {label} count {count}.");
        return count;
    }

    private static string ReadString(BinaryReader reader, int maximumBytes, string label)
    {
        var value = new List<byte>();
        for (int i = 0; i <= maximumBytes; i++)
        {
            EnsureRemaining(reader.BaseStream, 1, label);
            byte next = reader.ReadByte();
            if (next == 0) return Encoding.ASCII.GetString(value.ToArray());
            if (i == maximumBytes) throw new InvalidDataException($"The {label} is too long.");
            value.Add(next);
        }
        throw new InvalidDataException($"Invalid {label}.");
    }

    private static void EnsureRemaining(Stream stream, int required, string label)
    {
        if (required < 0 || required > stream.Length - stream.Position)
            throw new InvalidDataException($"Truncated {label}.");
    }
}
