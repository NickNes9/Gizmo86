using System.Buffers.Binary;
using System.Numerics;

namespace Gizmo86.Core.Assets;

/// <summary>Fixed-size edits to proven authored placement transforms.</summary>
public static class PcLevelPlacementEditor
{
    public static byte[] Move(byte[] original, uint id, Vector3 position) => Transform(original, id, position);

    public static byte[] Transform(byte[] original, uint id, Vector3? position = null,
        Quaternion? rotation = null, Vector3? scale = null)
    {
        if (position.HasValue) ValidatePosition(position.Value);
        if (rotation.HasValue && !IsValidRotation(rotation.Value))
            throw new InvalidDataException("Level rotation must be a finite unit quaternion.");
        if (scale.HasValue && !IsValidScale(scale.Value))
            throw new InvalidDataException("Level scale must be positive, finite and within 0.0001–100000.");
        var matches = PcLevelPlacementReader.Read(original)
            .Where(item => item.Id == id && item.PositionOffset >= 0).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("Expected exactly one editable object with that ID.");
        var placement = matches[0];
        if (rotation.HasValue && placement.RotationOffset < 0)
            throw new InvalidDataException("This placement does not have a supported authored rotation.");
        if (scale.HasValue && placement.ScaleOffset < 0)
            throw new InvalidDataException("This placement does not have a supported authored scale.");
        byte[] edited = original.ToArray();
        if (position.HasValue && position != placement.Position)
            WriteVector(edited, placement.PositionOffset, position.Value);
        if (rotation.HasValue && rotation != placement.Rotation)
        {
            int offset = placement.RotationOffset;
            Quaternion q = rotation.Value;
            WriteVector(edited, offset, new(q.X, q.Y, q.Z));
            BinaryPrimitives.WriteSingleLittleEndian(edited.AsSpan(offset + 12), q.W);
        }
        if (scale.HasValue && scale != placement.Scale)
            WriteVector(edited, placement.ScaleOffset, scale.Value);
        Validate(original, edited);
        return edited;
    }

    static void WriteVector(byte[] bytes, int offset, Vector3 value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(offset), value.X);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(offset + 4), value.Y);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(offset + 8), value.Z);
    }

    internal static IEnumerable<(int Offset, int Length)> ChangedComponents(byte[] original, byte[] edited)
    {
        Validate(original, edited);
        foreach (var placement in PcLevelPlacementReader.Read(original).Where(item => item.PositionOffset >= 0))
        {
            for (int axis = 0; axis < 3; axis++)
            {
                int offset = placement.PositionOffset + axis * 4;
                if (!original.AsSpan(offset,4).SequenceEqual(edited.AsSpan(offset,4)))
                    yield return (offset,4);
            }
            int rotation = placement.RotationOffset;
            // A quaternion is indivisible when composing mods; mixing its components
            // from different rotations would change both orientation and magnitude.
            if (rotation >= 0 && !original.AsSpan(rotation, 16).SequenceEqual(edited.AsSpan(rotation, 16)))
                yield return (rotation, 16);
            if (placement.ScaleOffset >= 0)
                for (int axis = 0; axis < 3; axis++)
                {
                    int offset = placement.ScaleOffset + axis * 4;
                    if (!original.AsSpan(offset, 4).SequenceEqual(edited.AsSpan(offset, 4)))
                        yield return (offset, 4);
                }
        }
    }

    public static void Validate(byte[] original, byte[] edited)
    {
        if (original.Length != edited.Length) throw new InvalidDataException("Level stream length changed.");
        var before = PcLevelPlacementReader.Read(original);
        var after = PcLevelPlacementReader.Read(edited);
        if (before.Count != after.Count) throw new InvalidDataException("Level object count changed.");
        byte[] expected = original.ToArray();
        for (int i = 0; i < before.Count; i++)
        {
            var a = before[i]; var b = after[i];
            if (a.Id != b.Id || a.Kind != b.Kind || a.Name != b.Name || a.Offset != b.Offset ||
                a.ScriptCrc != b.ScriptCrc || a.PositionOffset != b.PositionOffset ||
                a.RotationOffset != b.RotationOffset || a.ScaleOffset != b.ScaleOffset)
                throw new InvalidDataException("Level object identity changed.");
            if (a.PositionOffset < 0) continue; // derived reward references have no separate position
            if (a.Position != b.Position) ValidatePosition(b.Position);
            edited.AsSpan(a.PositionOffset,12).CopyTo(expected.AsSpan(a.PositionOffset));
            if (a.RotationOffset >= 0)
                edited.AsSpan(a.RotationOffset, 16).CopyTo(expected.AsSpan(a.RotationOffset));
            if (a.ScaleOffset >= 0)
                edited.AsSpan(a.ScaleOffset, 12).CopyTo(expected.AsSpan(a.ScaleOffset));
        }
        if (!expected.AsSpan().SequenceEqual(edited))
            throw new InvalidDataException("Only recognized placement transform fields can change.");
    }

    internal static bool IsValidRotation(Quaternion q) =>
        float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z) && float.IsFinite(q.W) &&
        Math.Abs(q.LengthSquared() - 1f) <= 0.0001f;

    internal static bool IsValidScale(Vector3 s) =>
        s.X is >= 0.0001f and <= 100000f && s.Y is >= 0.0001f and <= 100000f && s.Z is >= 0.0001f and <= 100000f;

    static void ValidatePosition(Vector3 p)
    {
        if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z) ||
            Math.Abs(p.X) > 100000 || Math.Abs(p.Y) > 100000 || Math.Abs(p.Z) > 100000)
            throw new InvalidDataException("Level position must be finite and within 100000 world units.");
    }
}
