using System.Buffers.Binary;
using System.Numerics;

namespace Gizmo86.Core.Assets;

/// <summary>
/// Reads the small, measured subset of PC EIGamePlatform rows that reference named
/// collision-purpose model resources. These placements are useful for offline asset
/// inspection; they are not proof that the referenced triangles are Havok's active shapes.
/// </summary>
public static class PcCollisionMeshPlacementReader
{
    private const int RowLength = 0x72;
    private const int MaximumEntities = 16_384;
    private const int MaximumLeadingBytes = 4096;
    private const uint GroupEnd = 0x900DBEEF;
    private static ReadOnlySpan<byte> GroupName => "EIGamePlatform\0"u8;

    private sealed record ModelReference(uint Crc, string Name, int KeyOffset, int TransformOffset,
        bool HasDecodedGeometry);

    // CRCs and names come from the European PC model-archive census. The two row layouts
    // are measured from the matching EIGamePlatform references in seven level resources.
    private static readonly IReadOnlyDictionary<uint, ModelReference> KnownModels =
        new Dictionary<uint, ModelReference>
        {
            [0x4B410C70] = new(0x4B410C70, "m05_collision_broken_tree", 0x4D, 0x1A, true),
            [0xC81DD933] = new(0xC81DD933, "m05_gyro_collision", 0x4D, 0x1A, true),
            [0x5569C9E5] = new(0x5569C9E5, "m05_gyro_wing_collision", 0x4D, 0x1A, true),
            [0xA34DA094] = new(0xA34DA094, "s01a_pressure_plate_collision_barrier", 0x37, 0x04, true),
            [0xAEECCB79] = new(0xAEECCB79, "b60_collision_exit_block", 0x37, 0x04, true),
            [0x33FF7185] = new(0x33FF7185, "a202_collision_gameplatform_group2", 0x37, 0x04, true),
            [0x44F84113] = new(0x44F84113, "a202_collision_gameplatform_group3", 0x37, 0x04, true),
            [0xDA9CD4B0] = new(0xDA9CD4B0, "a202_collision_gameplatform_group4", 0x37, 0x04, true),
            [0xD5DB1CBF] = new(0xD5DB1CBF, "a202_collision_gameplatform_group2-2", 0x37, 0x04, true),
            [0x7303C0D3] = new(0x7303C0D3, "a202_collision_gameplatform_group1_shroom", 0x37, 0x04, true),
            [0xAD9BE426] = new(0xAD9BE426, "a202_collision_gameplatform_group5", 0x37, 0x04, true),
            [0xAAF6203F] = new(0xAAF6203F, "a202_collision_gameplatform_group1", 0x37, 0x04, false),
            [0xC806E91A] = new(0xC806E91A, "a03b_collision_plane_window", 0x37, 0x04, true),
            [0x84F34279] = new(0x84F34279, "s06__pressure_plate_01_collision", 0x37, 0x04, true),
            [0x1D112478] = new(0x1D112478, "s06__pressure_plate_02_collision", 0x37, 0x04, true),
            [0xDC9FFBB8] = new(0xDC9FFBB8, "s06__pressure_plate_03_collision", 0x37, 0x04, true),
            [0xEB886B8D] = new(0xEB886B8D, "s06_central_pressure_plate_collision", 0x37, 0x04, true),
            [0xF1655EE3] = new(0xF1655EE3, "collision box 20 x 2 x 1", 0x37, 0x04, true),
            [0x99D2EDDB] = new(0x99D2EDDB, "b60_collision_turtle_eye", 0x37, 0x04, true),
        };

    public sealed record Placement(uint ModelCrc, string ModelName, Vector3 Position, Vector3 Scale,
        Quaternion Rotation, int RowIndex, int GroupOffset, bool HasDecodedGeometry);

    /// <summary>
    /// Reads only EIGamePlatform rows whose model key matches the measured collision-mesh
    /// catalog. Unknown row fields and other entity types are left uninterpreted.
    /// </summary>
    public static IReadOnlyList<Placement> Read(ReadOnlySpan<byte> payload,
        CancellationToken cancellationToken = default)
    {
        if (payload.Length > PcJbspLevelReader.MaximumPayloadBytes)
            throw new InvalidDataException("PC level payload exceeds the measured 64 MiB read limit.");

        var placements = new List<Placement>();
        int searchFrom = 0;
        while (searchFrom <= payload.Length - GroupName.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int groupOffset = payload[searchFrom..].IndexOf(GroupName);
            if (groupOffset < 0) break;
            groupOffset += searchFrom;
            searchFrom = groupOffset + GroupName.Length;

            int headerOffset = groupOffset + GroupName.Length;
            if (headerOffset > payload.Length - 10) continue;
            ushort version = ReadUInt16(payload, headerOffset);
            uint countValue = ReadUInt32(payload, headerOffset + 2);
            uint byteLengthValue = ReadUInt32(payload, headerOffset + 6);
            if (version != 5 || countValue is 0 or > MaximumEntities || byteLengthValue > int.MaxValue)
                continue;

            int count = (int)countValue;
            int byteLength = (int)byteLengthValue;
            int rowsLength;
            try { rowsLength = checked(count * RowLength); }
            catch (OverflowException) { continue; }
            int leadingLength = byteLength - rowsLength;
            if (leadingLength is < 0 or > MaximumLeadingBytes) continue;

            int dataOffset = headerOffset + 10;
            long groupEndLong = (long)dataOffset + byteLength;
            if (groupEndLong > payload.Length - sizeof(uint)) continue;
            int groupEnd = (int)groupEndLong;
            if (ReadUInt32(payload, groupEnd) != GroupEnd) continue;

            int rowsOffset = checked(dataOffset + leadingLength);
            for (int rowIndex = 0; rowIndex < count; rowIndex++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int rowOffset = checked(rowsOffset + rowIndex * RowLength);
                foreach (ModelReference reference in KnownModels.Values)
                {
                    if (ReadUInt32(payload, rowOffset + reference.KeyOffset) != reference.Crc) continue;
                    placements.Add(ReadPlacement(payload, reference, rowIndex, groupOffset));
                    break;
                }
            }
        }

        return placements;
    }

    private static Placement ReadPlacement(ReadOnlySpan<byte> payload, ModelReference reference,
        int rowIndex, int groupOffset)
    {
        int offset = groupOffset + GroupName.Length + 10;
        uint count = ReadUInt32(payload, groupOffset + GroupName.Length + 2);
        uint size = ReadUInt32(payload, groupOffset + GroupName.Length + 6);
        int leadingLength = checked((int)size - checked((int)count * RowLength));
        int rowOffset = checked(offset + leadingLength + rowIndex * RowLength);
        int transformOffset = checked(rowOffset + reference.TransformOffset);
        Vector3 position = ReadVector3(payload, transformOffset);
        Vector3 scale = ReadVector3(payload, transformOffset + 12);
        var rotation = new Quaternion(
            ReadSingle(payload, transformOffset + 24), ReadSingle(payload, transformOffset + 28),
            ReadSingle(payload, transformOffset + 32), ReadSingle(payload, transformOffset + 36));

        float rotationLengthSquared = rotation.LengthSquared();
        if (!IsFinite(position) || MathF.Abs(position.X) > 100_000f ||
            MathF.Abs(position.Y) > 100_000f || MathF.Abs(position.Z) > 100_000f ||
            !IsFinite(scale) || !IsFinite(rotation) ||
            !PcLevelPlacementEditor.IsValidScale(scale) ||
            !float.IsFinite(rotationLengthSquared) || MathF.Abs(rotationLengthSquared - 1f) > 0.002f)
            throw new InvalidDataException(
                $"EIGamePlatform row {rowIndex} for {reference.Name} does not match the measured transform layout.");

        return new Placement(reference.Crc, reference.Name, position, scale,
            Quaternion.Normalize(rotation), rowIndex, groupOffset, reference.HasDecodedGeometry);
    }

    // Call only with a placement returned by Read for this same payload.
    internal static int ScaleOffset(ReadOnlySpan<byte> payload, Placement placement)
    {
        var reference = KnownModels[placement.ModelCrc];
        int header = checked(placement.GroupOffset + GroupName.Length);
        int count = checked((int)ReadUInt32(payload, header + 2));
        int size = checked((int)ReadUInt32(payload, header + 6));
        return checked(header + 10 + size - count * RowLength + placement.RowIndex * RowLength + reference.TransformOffset + 12);
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> payload, int offset)
    {
        if ((uint)offset > (uint)(payload.Length - sizeof(ushort))) throw new InvalidDataException("Truncated EIGamePlatform header.");
        return BinaryPrimitives.ReadUInt16LittleEndian(payload[offset..]);
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> payload, int offset)
    {
        if ((uint)offset > (uint)(payload.Length - sizeof(uint))) throw new InvalidDataException("Truncated EIGamePlatform record.");
        return BinaryPrimitives.ReadUInt32LittleEndian(payload[offset..]);
    }

    private static float ReadSingle(ReadOnlySpan<byte> payload, int offset)
        => BitConverter.Int32BitsToSingle(unchecked((int)ReadUInt32(payload, offset)));

    private static Vector3 ReadVector3(ReadOnlySpan<byte> payload, int offset)
        => new(ReadSingle(payload, offset), ReadSingle(payload, offset + 4), ReadSingle(payload, offset + 8));

    private static bool IsFinite(Vector3 value)
        => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static bool IsFinite(Quaternion value)
        => float.IsFinite(value.X) && float.IsFinite(value.Y) &&
           float.IsFinite(value.Z) && float.IsFinite(value.W);
}
