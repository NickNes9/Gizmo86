using System.Text;
using System.Numerics;

namespace Gizmo86.Core.Models;

public sealed record CharacterBone(
    int Index,
    string Name,
    int ParentIndex,
    IReadOnlyList<int> Children,
    Vector3 RestPosition,
    Quaternion RestRotation = default,
    byte TransformFlags = 0)
{
    // Stored rotation-only reference matrix and its inverse; runtime use is separate.
    public Matrix4x4 ReferenceMatrix { get; init; } = Matrix4x4.Identity;
    public Matrix4x4 InverseReferenceMatrix { get; init; } = Matrix4x4.Identity;
}

public sealed record CharacterRig(string Name, IReadOnlyList<CharacterBone> Bones, int TrailingByteCount);

/// <summary>Reads the character skeleton records stored in characte.arc.</summary>
public static class CharacterRigReader
{
    private const int TransformRecordBytes = 157;
    private const int MaximumBones = 1024;

    public static CharacterRig Read(ReadOnlySpan<byte> bytes)
    {
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        string name = ReadString(reader, 256, "character name");
        int count = ReadCount(reader, MaximumBones, "bone");
        var bones = new List<CharacterBone>(count);

        for (int i = 0; i < count; i++)
        {
            EnsureRemaining(stream, sizeof(int) * 2, $"bone {i} header");
            int parent = reader.ReadInt32();
            int childCount = ReadCount(reader, count, $"bone {i} child");
            EnsureRemaining(stream, checked(childCount * sizeof(int) + TransformRecordBytes), $"bone {i} data");
            int[] children = new int[childCount];
            for (int child = 0; child < childCount; child++) children[child] = reader.ReadInt32();
            // PC character records begin with a reference-pose position and quaternion, then one
            // byte of flags and two packed 64-byte matrices. There is no alignment padding.
            // A 156-byte read stole the final 0x3F of matrix M44=1 as a '?' bone-name prefix.
            Vector3 restPosition = new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            if (!float.IsFinite(restPosition.X) || !float.IsFinite(restPosition.Y) || !float.IsFinite(restPosition.Z))
                throw new InvalidDataException($"Character rig '{name}' has a non-finite position for bone {i}.");
            Quaternion restRotation = new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            if (!float.IsFinite(restRotation.X) || !float.IsFinite(restRotation.Y) ||
                !float.IsFinite(restRotation.Z) || !float.IsFinite(restRotation.W))
                throw new InvalidDataException($"Character rig '{name}' has a non-finite rotation for bone {i}.");
            float rotationLengthSquared = restRotation.LengthSquared();
            restRotation = rotationLengthSquared > 1e-12f
                ? Quaternion.Normalize(restRotation)
                : Quaternion.Identity;
            byte transformFlags = reader.ReadByte();
            Matrix4x4 referenceMatrix = ReadMatrix(reader);
            Matrix4x4 inverseReferenceMatrix = ReadMatrix(reader);
            string boneName = ReadString(reader, 256, $"bone {i} name");
            bones.Add(new(i, boneName, parent, children, restPosition, restRotation, transformFlags)
            {
                ReferenceMatrix = referenceMatrix,
                InverseReferenceMatrix = inverseReferenceMatrix
            });
        }

        foreach (CharacterBone bone in bones)
        {
            if (bone.ParentIndex < -1 || bone.ParentIndex >= count)
                throw new InvalidDataException($"Character rig '{name}' has invalid parent {bone.ParentIndex} for bone {bone.Index}.");
            foreach (int child in bone.Children)
                if (child < 0 || child >= count)
                    throw new InvalidDataException($"Character rig '{name}' has invalid child {child} for bone {bone.Index}.");
        }

        return new(name, bones, checked((int)(stream.Length - stream.Position)));
    }

    private static Matrix4x4 ReadMatrix(BinaryReader reader) => new(
        reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
        reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
        reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
        reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    private static int ReadCount(BinaryReader reader, int maximum, string label)
    {
        if (reader.BaseStream.Length - reader.BaseStream.Position < sizeof(int))
            throw new InvalidDataException($"Truncated {label} count.");
        int count = reader.ReadInt32();
        if (count < 0 || count > maximum) throw new InvalidDataException($"Invalid {label} count {count}.");
        return count;
    }

    private static string ReadString(BinaryReader reader, int maximumBytes, string label)
    {
        var value = new List<byte>();
        for (int i = 0; i <= maximumBytes; i++)
        {
            if (reader.BaseStream.Position >= reader.BaseStream.Length)
                throw new InvalidDataException($"Truncated {label}.");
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
