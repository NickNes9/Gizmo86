using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Models;

public sealed record BoneIndexMapping(int SourceIndex, string SourceName, int TargetIndex, string TargetName, string Reason);

public sealed record ModelRigRetargetResult(
    byte[] Bytes,
    string ModelName,
    int ReferenceCount,
    int ChangedReferenceCount,
    IReadOnlyList<BoneIndexMapping> BoneMappings,
    int UnparsedTrailingByteCount);

/// <summary>
/// Reindexes ERModel command-1 bone references from a model's source rig into the player rig.
/// Vertex data, transforms, materials, and command tag bytes are preserved byte-for-byte.
/// </summary>
public static class ModelRigRetargeter
{
    private const int MaximumGroups = 100_000;
    private const int MaximumVertices = 4_000_000;
    private const int MaximumIndexCount = 8_000_000;

    public static ModelRigRetargetResult Retarget(
        ReadOnlySpan<byte> modelBytes,
        CharacterRig sourceRig,
        CharacterRig targetRig,
        IReadOnlyDictionary<int, int>? explicitMappings = null)
    {
        if (sourceRig.Bones.Count == 0 || targetRig.Bones.Count == 0)
            throw new InvalidDataException("Both source and target rigs must contain bones.");

        var mapping = BuildBoneMap(sourceRig, targetRig, explicitMappings);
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
                        _ = reader.ReadByte(); // command subtype/tag; retained unchanged
                        if (sourceIndex >= sourceRig.Bones.Count)
                            throw new InvalidDataException($"Model '{modelName}' references source bone {sourceIndex}, but rig '{sourceRig.Name}' has {sourceRig.Bones.Count} bones.");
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
                    if ((flags & 16) != 0) throw new InvalidDataException("Half-precision geometry is not supported by the retarget reader.");

                    int vertexCount = ReadCount(reader, MaximumVertices, "vertex");
                    long bytesPerVertex = 16L + ((flags & 2) != 0 ? 8 : 0) + ((flags & 4) != 0 ? 4 : 0) +
                        ((flags & 8) != 0 ? 4 : 0) + (extra ? 4 : 0);
                    EnsureRemaining(stream, checked((int)(vertexCount * bytesPerVertex)), "vertex streams");
                    stream.Position += vertexCount * bytesPerVertex;

                    if ((flags & 32) != 0 && (flags & 0x10000000) == 0)
                    {
                        int indexCount = ReadCount(reader, MaximumIndexCount, "index");
                        EnsureRemaining(stream, checked(indexCount * sizeof(ushort)), "model index stream");
                        stream.Position += (long)indexCount * sizeof(ushort);
                    }
                }
            }
        }

        return new(patched, modelName, references, changed, mapping, checked((int)(stream.Length - stream.Position)));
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
        var targetByName = targetRig.Bones
            .GroupBy(b => NormalizeName(b.Name), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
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
