using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Assets;

/// <summary>
/// Locates and maps the length-prefixed JBSP block in a PC level payload. The map reports record
/// counts, byte widths and ranges only; it does not claim names or meanings for those records.
/// </summary>
public static class PcJbspLevelReader
{
    public const int MaximumPayloadBytes = 64 * 1024 * 1024;

    private const int HeaderByteLength = 0x34;
    private const int MaximumPreviewPartitions = 8_192;
    private const int MaximumPreviewPolygons = 250_000;
    private const int MaximumPreviewVertices = 2_000_000;
    private static ReadOnlySpan<byte> Magic => "JBSP"u8;

    private static readonly (byte R, byte G, byte B)[] PreviewPalette =
    [
        (224, 112, 78), (89, 166, 214), (143, 190, 106), (220, 174, 78),
        (164, 126, 201), (75, 177, 153), (211, 119, 151), (127, 145, 218),
        (203, 137, 91), (105, 174, 174), (185, 174, 82), (151, 137, 128),
    ];

    public static PcJbspLevelMap Read(ReadOnlySpan<byte> payload, CancellationToken cancellationToken = default)
    {
        if (payload.Length > MaximumPayloadBytes)
            throw new InvalidDataException($"PC level payload exceeds the {MaximumPayloadBytes:N0}-byte read limit.");

        List<PcJbspLevelMap> matches = [];
        for (int markerOffset = sizeof(uint); markerOffset <= payload.Length - HeaderByteLength; markerOffset++)
        {
            if ((markerOffset & 0xFFFF) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (!payload.Slice(markerOffset, Magic.Length).SequenceEqual(Magic)) continue;
            if (TryReadBlock(payload, markerOffset, out PcJbspLevelMap? candidate))
                matches.Add(candidate!);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new InvalidDataException("No bounded JBSP block with a self-consistent measured layout was found."),
            _ => throw new InvalidDataException($"Found {matches.Count} structurally valid JBSP blocks; selection is ambiguous."),
        };
    }

    public static bool TryRead(ReadOnlySpan<byte> payload, out PcJbspLevelMap? map)
        => TryRead(payload, out map, out _, CancellationToken.None);

    public static bool TryRead(ReadOnlySpan<byte> payload, out PcJbspLevelMap? map, out string error,
        CancellationToken cancellationToken = default)
    {
        try
        {
            map = Read(payload, cancellationToken);
            error = string.Empty;
            return true;
        }
        catch (InvalidDataException exception)
        {
            map = null;
            error = exception.Message;
            return false;
        }
    }

    /// <summary>
    /// Reconstructs the empirically identified polygons in the JBSP spatial-partition block.
    /// This is not the rendered level surface and does not decode Havok collision geometry.
    /// </summary>
    public static PcJbspPartitionPreview ReadPartitionSurface(ReadOnlySpan<byte> payload,
        CancellationToken cancellationToken = default)
    {
        PcJbspLevelMap map = Read(payload, cancellationToken);
        if (map.Arrays.Count != 5)
            throw new InvalidDataException("The JBSP block does not contain the five measured record groups.");

        PcJbspArrayLayout partitions = map.Arrays[1];
        PcJbspArrayLayout planes = map.Arrays[2];
        PcJbspArrayLayout polygons = map.Arrays[3];
        PcJbspArrayLayout vertices = map.Arrays[4];
        if (partitions.Count is 0 or > MaximumPreviewPartitions ||
            polygons.Count > MaximumPreviewPolygons ||
            vertices.Count > MaximumPreviewVertices)
            throw new InvalidDataException("JBSP partition preview exceeds the bounded polygon or vertex limits.");
        if (polygons.Count == 0 || vertices.Count == 0)
            throw new InvalidDataException("This JBSP block contains no spatial-partition polygons to preview.");

        int partitionCount = checked((int)partitions.Count);
        int polygonCount = checked((int)polygons.Count);
        int vertexCount = checked((int)vertices.Count);
        var coveredPolygons = new bool[polygonCount];
        var coveredVertices = new bool[vertexCount];
        var parts = new List<SurfacePart>(partitionCount);
        var textures = new Dictionary<uint, SurfaceTexture>(partitionCount);

        for (int partitionIndex = 0; partitionIndex < partitionCount; partitionIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int descriptorOffset = checked(partitions.EntryOffset + partitionIndex * partitions.RecordStrideBytes);
            // Corpus layout: descriptor index is the polygon owner; its first two words are
            // [first polygon, past-last polygon]. The third word is retained but not interpreted.
            uint owner = checked((uint)partitionIndex);
            int polygonStart = ReadBoundedIndex(payload, descriptorOffset, polygonCount, "partition polygon start");
            int polygonEnd = ReadBoundedIndex(payload, descriptorOffset + 4, polygonCount, "partition polygon end");
            if (polygonEnd < polygonStart)
                throw new InvalidDataException($"JBSP partition {owner} has a reversed polygon range.");
            if (polygonStart == polygonEnd) continue;

            var positions = new List<Vector3>();
            var uvs = new List<Vector2>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();

            for (int polygonIndex = polygonStart; polygonIndex < polygonEnd; polygonIndex++)
            {
                if ((polygonIndex & 0x3FF) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (coveredPolygons[polygonIndex])
                    throw new InvalidDataException($"JBSP polygon {polygonIndex} is assigned to multiple partitions.");
                coveredPolygons[polygonIndex] = true;

                int polygonOffset = checked(polygons.EntryOffset + polygonIndex * polygons.RecordStrideBytes);
                uint polygonOwner = ReadUInt32(payload, polygonOffset);
                if (polygonOwner != owner)
                    throw new InvalidDataException($"JBSP polygon {polygonIndex} owner does not match its partition descriptor.");

                int firstVertex = ReadBoundedIndex(payload, polygonOffset + 8, vertexCount, "polygon vertex start");
                int pastLastVertex = ReadBoundedIndex(payload, polygonOffset + 12, vertexCount, "polygon vertex end");
                int polygonVertexCount = pastLastVertex - firstVertex;
                if (polygonVertexCount is < 3 or > 64)
                    throw new InvalidDataException($"JBSP polygon {polygonIndex} has unsupported vertex count {polygonVertexCount}.");

                int encodedPlaneIndex = unchecked((int)ReadUInt32(payload, polygonOffset + 16));
                int planeIndex = encodedPlaneIndex < 0 ? ~encodedPlaneIndex : encodedPlaneIndex;
                if ((uint)planeIndex >= planes.Count)
                    throw new InvalidDataException($"JBSP polygon {polygonIndex} references a plane outside its plane table.");
                int planeOffset = checked(planes.EntryOffset + planeIndex * planes.RecordStrideBytes);
                var planeNormal = new Vector3(
                    ReadSingle(payload, planeOffset),
                    ReadSingle(payload, planeOffset + 4),
                    ReadSingle(payload, planeOffset + 8));
                float planeDistance = ReadSingle(payload, planeOffset + 12);
                float normalLengthSquared = planeNormal.LengthSquared();
                if (!float.IsFinite(normalLengthSquared) || !float.IsFinite(planeDistance) || normalLengthSquared < 1e-12f)
                    throw new InvalidDataException($"JBSP plane {planeIndex} has an invalid normal.");
                planeNormal /= MathF.Sqrt(normalLengthSquared);
                Vector3 orientedNormal = encodedPlaneIndex < 0 ? planeNormal : -planeNormal;

                int localStart = positions.Count;
                if ((long)localStart + polygonVertexCount > MaximumPreviewVertices)
                    throw new InvalidDataException("JBSP partition preview exceeds the bounded generated-vertex limit.");
                for (int vertexIndex = firstVertex; vertexIndex < pastLastVertex; vertexIndex++)
                {
                    if (coveredVertices[vertexIndex])
                        throw new InvalidDataException($"JBSP vertex {vertexIndex} is assigned to multiple polygon ranges.");
                    coveredVertices[vertexIndex] = true;
                    int vertexOffset = checked(vertices.EntryOffset + vertexIndex * vertices.RecordStrideBytes);
                    var position = new Vector3(
                        ReadSingle(payload, vertexOffset),
                        ReadSingle(payload, vertexOffset + 4),
                        ReadSingle(payload, vertexOffset + 8));
                    if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
                        throw new InvalidDataException($"JBSP vertex {vertexIndex} contains a non-finite coordinate.");
                    positions.Add(position);
                    uvs.Add(Vector2.Zero);
                    normals.Add(orientedNormal);
                }

                for (int fan = 1; fan < polygonVertexCount - 1; fan++)
                {
                    triangles.Add(localStart);
                    triangles.Add(localStart + fan);
                    triangles.Add(localStart + fan + 1);
                }
            }

            var color = PreviewPalette[(int)(owner % (uint)PreviewPalette.Length)];
            textures.Add(owner, new SurfaceTexture($"JBSP partition {owner}", 1, 1,
                [color.R, color.G, color.B, 255]));
            parts.Add(new SurfacePart(owner, positions.ToArray(), uvs.ToArray(), triangles.ToArray())
            {
                Normals = normals.ToArray(),
            });
        }

        int uncovered = Array.FindIndex(coveredPolygons, covered => !covered);
        if (uncovered >= 0)
            throw new InvalidDataException($"JBSP polygon {uncovered} is not assigned to a partition descriptor.");
        int unusedVertex = Array.FindIndex(coveredVertices, covered => !covered);
        if (unusedVertex >= 0)
            throw new InvalidDataException($"JBSP vertex {unusedVertex} is not referenced by a partition polygon.");
        if (parts.Count == 0)
            throw new InvalidDataException("The JBSP block contains no previewable partition polygons.");

        var surface = new ModelSurface("JBSP spatial partitions", parts.ToArray(), textures)
        {
            TrustSourceNormalsForPreview = true,
            PreferredPreviewYaw = -0.25f,
            PreferredPreviewPitch = 0.12f,
        };
        return new PcJbspPartitionPreview(surface, polygonCount, vertexCount);
    }

    private static int ReadBoundedIndex(ReadOnlySpan<byte> payload, int offset, int exclusiveLimit, string label)
    {
        uint value = ReadUInt32(payload, offset);
        if (value > int.MaxValue || value > exclusiveLimit)
            throw new InvalidDataException($"JBSP {label} is outside its measured record group.");
        return (int)value;
    }

    private static float ReadSingle(ReadOnlySpan<byte> payload, int offset)
        => BitConverter.Int32BitsToSingle(unchecked((int)ReadUInt32(payload, offset)));

    public static string DescribePreview(PcJbspLevelMap map)
    {
        ArgumentNullException.ThrowIfNull(map);

        var text = new StringBuilder();
        text.AppendLine("PC level structural map — partition polygons have an empirical preview; other record meanings remain undecoded.");
        text.Append("Level payload: ").Append(map.PayloadByteLength.ToString("N0")).AppendLine(" bytes");
        text.Append("JBSP block: 0x").Append(map.BlockOffset.ToString("X"))
            .Append("–0x").Append(map.BlockEndOffset.ToString("X"))
            .Append(" (").Append(map.BlockByteLength.ToString("N0")).AppendLine(" bytes)");
        text.Append("Header word at +0x08: 0x").AppendLine(map.HeaderWord08.ToString("X8"));
        text.Append("Inter-array byte run: offset 0x").Append(map.GapOffset.ToString("X"))
            .Append(" · ").Append(map.GapByteLength.ToString("N0")).AppendLine(" bytes");
        text.AppendLine("Record groups (ranges are offsets in the original level entry):");
        foreach (PcJbspArrayLayout array in map.Arrays)
        {
            text.Append("  Runtime pointer slot +0x").Append(array.RuntimePointerFieldOffset.ToString("X2"))
                .Append(" ← ").Append(array.Count.ToString("N0")).Append(" × ")
                .Append(array.RecordStrideBytes).Append(" bytes at 0x")
                .Append(array.EntryOffset.ToString("X"))
                .Append(" (0x").Append(array.ByteLength.ToString("X")).AppendLine(" bytes)");
        }
        text.AppendLine("The measured header plus record-group lengths and byte run exactly match the block length.");
        text.AppendLine("This maps structure only; the full level surface, Havok world and entity stream are not decoded.");
        return text.ToString();
    }

    /// <summary>
    /// Adds a bounded raw-word sample from the first measured JBSP record group. Its
    /// three words are deliberately not assigned meanings by this view.
    /// </summary>
    public static string DescribePreview(ReadOnlySpan<byte> payload, PcJbspLevelMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var samples = ReadFirstArrayWordSamples(payload, map);
        var text = new StringBuilder(DescribePreview(map));
        PcJbspArrayLayout array = map.Arrays[0];
        text.Append("First record group raw words (meaning unknown): sampled ")
            .Append(samples.Count).Append(" of ").Append(array.Count).AppendLine(" records.");
        foreach (PcJbspRawWordSample sample in samples)
        {
            text.Append("  [").Append(sample.RecordIndex).Append("] @0x")
                .Append(sample.PayloadOffset.ToString("X"))
                .Append("  0x").Append(sample.Word0.ToString("X8"))
                .Append("  0x").Append(sample.Word1.ToString("X8"))
                .Append("  0x").Append(sample.Word2.ToString("X8")).AppendLine();
        }
        return text.ToString();
    }

    public static IReadOnlyList<PcJbspRawWordSample> ReadFirstArrayWordSamples(
        ReadOnlySpan<byte> payload, PcJbspLevelMap map, int maximumSamples = 16)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (maximumSamples is < 1 or > 64)
            throw new ArgumentOutOfRangeException(nameof(maximumSamples), "The raw sample limit must be between 1 and 64 records.");
        if (map.Arrays.Count != 5)
            throw new InvalidDataException("The JBSP map does not contain the five measured record groups.");
        if (map.PayloadByteLength != payload.Length || map.BlockOffset < sizeof(uint) ||
            map.BlockEndOffset > payload.Length)
            throw new InvalidDataException("The JBSP map does not belong to the supplied payload.");

        PcJbspArrayLayout array = map.Arrays[0];
        if (array.RecordStrideBytes != 12 || array.ByteLength != (long)array.Count * array.RecordStrideBytes ||
            array.EntryOffset < map.BlockOffset || array.EntryOffset + (long)array.ByteLength > map.BlockEndOffset ||
            array.Count > int.MaxValue)
            throw new InvalidDataException("The first JBSP record group does not match its measured 12-byte bounds.");

        int count = Math.Min((int)array.Count, maximumSamples);
        var samples = new PcJbspRawWordSample[count];
        for (int index = 0; index < count; index++)
        {
            int offset = checked(array.EntryOffset + index * array.RecordStrideBytes);
            samples[index] = new(index, offset,
                ReadUInt32(payload, offset),
                ReadUInt32(payload, offset + 4),
                ReadUInt32(payload, offset + 8));
        }
        return samples;
    }

    private static bool TryReadBlock(ReadOnlySpan<byte> payload, int markerOffset, out PcJbspLevelMap? map)
    {
        map = null;
        uint blockByteLength = BinaryPrimitives.ReadUInt32LittleEndian(payload[(markerOffset - sizeof(uint))..]);
        if (blockByteLength < HeaderByteLength || (ulong)markerOffset + blockByteLength > (ulong)payload.Length)
            return false;

        uint countAt04 = ReadUInt32(payload, markerOffset + 0x04);
        uint headerWord08 = ReadUInt32(payload, markerOffset + 0x08);
        uint countAt0C = ReadUInt32(payload, markerOffset + 0x0C);
        uint countAt10 = ReadUInt32(payload, markerOffset + 0x10);
        uint countAt14 = ReadUInt32(payload, markerOffset + 0x14);
        uint countAt18 = ReadUInt32(payload, markerOffset + 0x18);
        uint gapByteLength = ReadUInt32(payload, markerOffset + 0x1C);

        // These widths and pointer-slot relationships come from FUN_006b4b50 in DaveUltra's
        // Ghidra database. The current installed PC corpus independently matches the resulting
        // total size for every level payload; semantic record labels remain intentionally absent.
        ulong array0Length = (ulong)countAt04 * 12;
        ulong array1Length = (ulong)countAt10 * 12;
        ulong array2Length = (ulong)countAt0C * 16;
        ulong array3Length = (ulong)countAt14 * 20;
        ulong array4Length = (ulong)countAt18 * 12;
        ulong expectedLength = HeaderByteLength + array0Length + array1Length + gapByteLength +
                               array2Length + array3Length + array4Length;
        if (expectedLength != blockByteLength) return false;

        int array0Offset = checked(markerOffset + HeaderByteLength);
        int array1Offset = checked(array0Offset + (int)array0Length);
        int gapOffset = checked(array1Offset + (int)array1Length);
        int array2Offset = checked(gapOffset + (int)gapByteLength);
        int array3Offset = checked(array2Offset + (int)array2Length);
        int array4Offset = checked(array3Offset + (int)array3Length);

        PcJbspArrayLayout[] arrays =
        [
            new(0x20, 0x04, countAt04, 12, array0Offset, (int)array0Length),
            new(0x24, 0x10, countAt10, 12, array1Offset, (int)array1Length),
            new(0x28, 0x0C, countAt0C, 16, array2Offset, (int)array2Length),
            new(0x2C, 0x14, countAt14, 20, array3Offset, (int)array3Length),
            new(0x30, 0x18, countAt18, 12, array4Offset, (int)array4Length),
        ];

        if ((ulong)array4Offset + array4Length != (ulong)markerOffset + blockByteLength)
            return false;

        map = new PcJbspLevelMap(
            payload.Length,
            markerOffset,
            (int)blockByteLength,
            headerWord08,
            gapOffset,
            (int)gapByteLength,
            arrays,
            "A unique length-prefixed JBSP block matched the measured header and record-size equation.",
            [
                "The partition preview uses only a corpus-validated subset of fields; other record meanings and the header word at +0x08 remain unconfirmed.",
                "The JBSP block map and partition preview are not the rendered level surface; Havok and entity data are not decoded.",
                "The pointer-slot layout is drawn from DaveUltra's Ghidra database; its executable hash differs from the installed game.",
            ]);
        return true;
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> payload, int offset)
        => BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(offset, sizeof(uint)));
}

public sealed record PcJbspLevelMap(
    int PayloadByteLength,
    int BlockOffset,
    int BlockByteLength,
    uint HeaderWord08,
    int GapOffset,
    int GapByteLength,
    IReadOnlyList<PcJbspArrayLayout> Arrays,
    string Recognition,
    IReadOnlyList<string> Limitations)
{
    public int BlockEndOffset => checked(BlockOffset + BlockByteLength);
}

public sealed record PcJbspPartitionPreview(ModelSurface Surface, int PolygonCount, int SourceVertexCount);

public sealed record PcJbspRawWordSample(int RecordIndex, int PayloadOffset,
    uint Word0, uint Word1, uint Word2);

public sealed record PcJbspArrayLayout(
    int RuntimePointerFieldOffset,
    int CountFieldOffset,
    uint Count,
    int RecordStrideBytes,
    int EntryOffset,
    int ByteLength);
