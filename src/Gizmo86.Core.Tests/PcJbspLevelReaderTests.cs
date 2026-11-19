using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Tests;

public sealed class PcJbspLevelReaderTests
{
    [Fact]
    public void MapsTheLengthPrefixedBlockAndAllFiveRecordRanges()
    {
        byte[] payload = BuildPayload();

        PcJbspLevelMap map = PcJbspLevelReader.Read(payload, TestContext.Current.CancellationToken);

        Assert.Equal(payload.Length, map.PayloadByteLength);
        Assert.Equal(16, map.BlockOffset);
        Assert.Equal(180, map.BlockByteLength);
        Assert.Equal(196, map.BlockEndOffset);
        Assert.Equal(7u, map.HeaderWord08);
        Assert.Equal(104, map.GapOffset);
        Assert.Equal(4, map.GapByteLength);
        Assert.Collection(map.Arrays,
            array => AssertArray(array, 0x20, 0x04, 2, 12, 68, 24),
            array => AssertArray(array, 0x24, 0x10, 1, 12, 92, 12),
            array => AssertArray(array, 0x28, 0x0C, 2, 16, 108, 32),
            array => AssertArray(array, 0x2C, 0x14, 1, 20, 140, 20),
            array => AssertArray(array, 0x30, 0x18, 3, 12, 160, 36));
    }

    [Fact]
    public void RejectsPayloadsWithoutOneUniqueSelfConsistentBlock()
    {
        byte[] valid = BuildPayload();
        Assert.False(PcJbspLevelReader.TryRead("not a level"u8, out PcJbspLevelMap? missing));
        Assert.Null(missing);

        byte[] mismatched = (byte[])valid.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(mismatched.AsSpan(16 + 4), 3);
        Assert.False(PcJbspLevelReader.TryRead(mismatched, out PcJbspLevelMap? badEquation));
        Assert.Null(badEquation);

        byte[] truncated = valid[..195];
        Assert.False(PcJbspLevelReader.TryRead(truncated, out PcJbspLevelMap? shortBlock));
        Assert.Null(shortBlock);

        byte[] ambiguous = BuildPayload(totalTailBytes: 196);
        byte[] second = BuildPayload(blockOffset: 212, totalTailBytes: 0);
        second.AsSpan(208, 184).CopyTo(ambiguous.AsSpan(208));
        Assert.Throws<InvalidDataException>(() => PcJbspLevelReader.Read(ambiguous,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void RejectsCountsWhoseCalculatedLayoutDoesNotFitDeclaredSize()
    {
        byte[] payload = BuildPayload();
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(16 + 0x18), uint.MaxValue);

        Assert.False(PcJbspLevelReader.TryRead(payload, out PcJbspLevelMap? map));
        Assert.Null(map);
    }

    [Fact]
    public void TextSummaryStatesWhatIsAndIsNotDecoded()
    {
        PcJbspLevelMap map = PcJbspLevelReader.Read(BuildPayload(), TestContext.Current.CancellationToken);

        string text = PcJbspLevelReader.DescribePreview(map);

        Assert.Contains("partition polygons have an empirical preview", text, StringComparison.Ordinal);
        Assert.Contains("Runtime pointer slot +0x20", text, StringComparison.Ordinal);
        Assert.Contains("Havok world and entity stream are not decoded", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ExposesBoundedRawWordsForUnknownFirstArrayWithoutAssigningSemantics()
    {
        byte[] payload = BuildPayload();
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(68), 0x11223344);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(72), 0x55667788);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(76), 0xFFFFFFFF);
        PcJbspLevelMap map = PcJbspLevelReader.Read(payload, TestContext.Current.CancellationToken);

        IReadOnlyList<PcJbspRawWordSample> samples = PcJbspLevelReader.ReadFirstArrayWordSamples(payload, map, 1);
        string text = PcJbspLevelReader.DescribePreview(payload, map);

        Assert.Single(samples);
        Assert.Equal(new PcJbspRawWordSample(0, 68, 0x11223344, 0x55667788, 0xFFFFFFFF), samples[0]);
        Assert.Contains("First record group raw words (meaning unknown)", text, StringComparison.Ordinal);
        Assert.Contains("0x11223344  0x55667788  0xFFFFFFFF", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsRawWordSamplesWhenMapDoesNotMatchPayloadOrLimitIsUnbounded()
    {
        byte[] payload = BuildPayload();
        PcJbspLevelMap map = PcJbspLevelReader.Read(payload, TestContext.Current.CancellationToken);

        Assert.Throws<InvalidDataException>(() => PcJbspLevelReader.ReadFirstArrayWordSamples(payload.AsSpan(1), map));
        Assert.Throws<ArgumentOutOfRangeException>(() => PcJbspLevelReader.ReadFirstArrayWordSamples(payload, map, 65));
    }

    [Fact]
    public void ReconstructsEmpiricalPartitionPolygonAsColoredSurface()
    {
        PcJbspPartitionPreview preview = PcJbspLevelReader.ReadPartitionSurface(
            BuildPartitionPayload(), TestContext.Current.CancellationToken);

        Assert.Equal(1, preview.PolygonCount);
        Assert.Equal(3, preview.SourceVertexCount);
        Assert.Single(preview.Surface.Parts);
        Assert.Equal(1, preview.Surface.TriangleCount);
        Assert.Equal(new Vector3(0, 1, 0), preview.Surface.Parts[0].Positions[2]);
        Assert.Equal(1, preview.Surface.Textures[0].Width);
        Assert.True(preview.Surface.TrustSourceNormalsForPreview);
        Assert.Equal(Vector3.UnitZ, preview.Surface.Parts[0].Normals![0]);
    }

    [Fact]
    public void RejectsPartitionRangesAndPlaneReferencesOutsideMeasuredArrays()
    {
        byte[] badPartitionRange = BuildPartitionPayload();
        BinaryPrimitives.WriteUInt32LittleEndian(badPartitionRange.AsSpan(80 + 4), 2);
        Assert.Throws<InvalidDataException>(() => PcJbspLevelReader.ReadPartitionSurface(
            badPartitionRange, TestContext.Current.CancellationToken));

        byte[] badPlaneReference = BuildPartitionPayload();
        BinaryPrimitives.WriteUInt32LittleEndian(badPlaneReference.AsSpan(108 + 16), 5);
        Assert.Throws<InvalidDataException>(() => PcJbspLevelReader.ReadPartitionSurface(
            badPlaneReference, TestContext.Current.CancellationToken));

        byte[] nonFiniteVertex = BuildPartitionPayload();
        BinaryPrimitives.WriteUInt32LittleEndian(nonFiniteVertex.AsSpan(128), 0x7F800000);
        Assert.Throws<InvalidDataException>(() => PcJbspLevelReader.ReadPartitionSurface(
            nonFiniteVertex, TestContext.Current.CancellationToken));
    }

    internal static byte[] BuildPayload(int blockOffset = 16, int totalTailBytes = 8)
    {
        const uint countAt04 = 2;
        const uint countAt10 = 1;
        const uint countAt0C = 2;
        const uint countAt14 = 1;
        const uint countAt18 = 3;
        const uint gapBytes = 4;
        const int blockBytes = 0x34 + 2 * 12 + 1 * 12 + 4 + 2 * 16 + 1 * 20 + 3 * 12;

        var payload = new byte[blockOffset + blockBytes + totalTailBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset - 4), blockBytes);
        Encoding.ASCII.GetBytes("JBSP").CopyTo(payload, blockOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x04), countAt04);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x08), 7);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x0C), countAt0C);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x10), countAt10);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x14), countAt14);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x18), countAt18);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x1C), gapBytes);
        return payload;
    }

    internal static byte[] BuildPartitionPayload()
    {
        const int blockOffset = 16;
        const int blockBytes = 0x34 + 12 + 12 + 16 + 20 + 3 * 12;
        var payload = new byte[blockOffset + blockBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset - 4), blockBytes);
        Encoding.ASCII.GetBytes("JBSP").CopyTo(payload, blockOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x04), 1); // routing node
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x0C), 1); // plane
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x10), 1); // partition descriptor
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x14), 1); // polygon
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(blockOffset + 0x18), 3); // vertex

        int routingOffset = blockOffset + 0x34;
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(routingOffset), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(routingOffset + 4), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(routingOffset + 8), uint.MaxValue);

        int partitionOffset = routingOffset + 12;
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(partitionOffset), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(partitionOffset + 4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(partitionOffset + 8), uint.MaxValue);

        int planeOffset = partitionOffset + 12;
        WriteFloat(payload, planeOffset, 0);
        WriteFloat(payload, planeOffset + 4, 0);
        WriteFloat(payload, planeOffset + 8, 1);
        WriteFloat(payload, planeOffset + 12, 0);

        int polygonOffset = planeOffset + 16;
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(polygonOffset), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(polygonOffset + 4), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(polygonOffset + 8), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(polygonOffset + 12), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(polygonOffset + 16), uint.MaxValue); // ~0 plane, forward orientation

        int verticesOffset = polygonOffset + 20;
        WriteVector(payload, verticesOffset, new Vector3(0, 0, 0));
        WriteVector(payload, verticesOffset + 12, new Vector3(1, 0, 0));
        WriteVector(payload, verticesOffset + 24, new Vector3(0, 1, 0));
        return payload;
    }

    private static void WriteVector(byte[] payload, int offset, Vector3 value)
    {
        WriteFloat(payload, offset, value.X);
        WriteFloat(payload, offset + 4, value.Y);
        WriteFloat(payload, offset + 8, value.Z);
    }

    private static void WriteFloat(byte[] payload, int offset, float value)
        => BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(offset), BitConverter.SingleToInt32Bits(value));

    private static void AssertArray(PcJbspArrayLayout array, int pointerOffset, int countOffset,
        uint count, int stride, int entryOffset, int byteLength)
    {
        Assert.Equal(pointerOffset, array.RuntimePointerFieldOffset);
        Assert.Equal(countOffset, array.CountFieldOffset);
        Assert.Equal(count, array.Count);
        Assert.Equal(stride, array.RecordStrideBytes);
        Assert.Equal(entryOffset, array.EntryOffset);
        Assert.Equal(byteLength, array.ByteLength);
    }
}
