using System.Buffers.Binary;
using System.Numerics;

namespace Gizmo86.Core.Assets;

/// <summary>Fixed-size candidate edits to the measured EIGamePlatform transform subset.</summary>
public static class PcCollisionMeshPlacementEditor
{
    public sealed record ScaleEdit(int GroupOffset, int RowIndex, uint ModelCrc, Vector3 Scale);

    public static byte[] Scale(byte[] original, IReadOnlyList<ScaleEdit> edits)
    {
        if (edits.Count is < 1 or > 64) throw new InvalidDataException("Expected 1–64 platform scale edits.");
        var placements = PcCollisionMeshPlacementReader.Read(original)
            .ToDictionary(p => (p.GroupOffset, p.RowIndex));
        var seen = new HashSet<(int, int)>();
        byte[] result = original.ToArray();
        foreach (var edit in edits)
        {
            var address = (edit.GroupOffset, edit.RowIndex);
            if (!seen.Add(address) || !placements.TryGetValue(address, out var placement) ||
                placement.ModelCrc != edit.ModelCrc || !PcLevelPlacementEditor.IsValidScale(edit.Scale))
                throw new InvalidDataException("Expected a unique measured platform row and positive finite scale.");
            int offset = PcCollisionMeshPlacementReader.ScaleOffset(original, placement);
            BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(offset), edit.Scale.X);
            BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(offset + 4), edit.Scale.Y);
            BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(offset + 8), edit.Scale.Z);
        }
        var after = PcCollisionMeshPlacementReader.Read(result).ToDictionary(p => (p.GroupOffset, p.RowIndex));
        foreach (var edit in edits)
            if (!after.TryGetValue((edit.GroupOffset, edit.RowIndex), out var placement) ||
                placement.ModelCrc != edit.ModelCrc || placement.Scale != edit.Scale)
                throw new InvalidDataException("Platform scale did not round-trip.");
        return result;
    }

    internal static IEnumerable<(int Offset, int Length)> ChangedScales(byte[] original, byte[] edited)
    {
        if (original.Length != edited.Length) throw new InvalidDataException("Platform stream length changed.");
        var before = PcCollisionMeshPlacementReader.Read(original);
        var after = PcCollisionMeshPlacementReader.Read(edited).ToDictionary(p => (p.GroupOffset, p.RowIndex));
        if (before.Count != after.Count) throw new InvalidDataException("Platform rows changed.");
        foreach (var p in before)
        {
            if (!after.TryGetValue((p.GroupOffset, p.RowIndex), out var q) || p.ModelCrc != q.ModelCrc)
                throw new InvalidDataException("Platform identity changed.");
            int offset = PcCollisionMeshPlacementReader.ScaleOffset(original, p);
            if (!original.AsSpan(offset, 12).SequenceEqual(edited.AsSpan(offset, 12))) yield return (offset, 12);
        }
    }

    internal static void ValidateWithPlacements(byte[] original, byte[] edited)
    {
        byte[] restored = edited.ToArray();
        foreach (var (offset, length) in ChangedScales(original, edited))
            original.AsSpan(offset, length).CopyTo(restored.AsSpan(offset, length));
        PcLevelPlacementEditor.Validate(original, restored);
    }
}
