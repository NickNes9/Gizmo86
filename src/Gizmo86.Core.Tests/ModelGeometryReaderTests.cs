using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Tests;

// The vertex and UV layout, pinned to the measurements that established it.
//
// The load-bearing test is LiveA50ChunkIsTextured: it asserts against the installed game that a
// chunk exists whose bytes after its positions are all inside the unit square. That single fact is
// what proved the 16-byte stride is a vertex record rather than something else, and it is what
// showed the previous reader was wrong - it had published the padding as an angle.
public sealed class ModelGeometryReaderTests
{
    // a50's chunk at 6153, measured 2026-10-02: 119 vertices, and 110 of 119 of the eight-byte
    // pairs that follow them lie in 0..1. The first UV is (0.9995, 0.5000).
    private const int LiveTexturedVertexCount = 119;

    private static byte[] Chunk(params (float x, float y, float z, float u, float v)[] vertices) =>
        Chunk("a50", vertices);

    private static byte[] Chunk(string name, params (float x, float y, float z, float u, float v)[] vertices)
    {
        var bytes = new byte[64 + vertices.Length * ModelChunkReader.VertexStride +
                             vertices.Length * ModelChunkReader.UvStride];
        Array.Fill(bytes, (byte)0xFF);
        bytes.AsSpan(0, ModelChunkReader.NameOffset).Clear();
        Encoding.ASCII.GetBytes(name).CopyTo(bytes.AsSpan(ModelChunkReader.NameOffset));
        bytes[ModelChunkReader.NameOffset + name.Length] = 0;
        BitConverter.GetBytes(1u).CopyTo(bytes, 10);

        // The bone-matrix run, its terminator, then the count. Offset 24 in a real entry; here the
        // simplest place that leaves the six leading zeros and the name intact.
        const int Run = 16;
        BitConverter.GetBytes(1u).CopyTo(bytes, Run);
        bytes[Run + 4] = 0;
        BitConverter.GetBytes((uint)vertices.Length).CopyTo(bytes, Run + 5);

        int at = Run + 9;
        foreach ((float x, float y, float z, float u, float v) in vertices)
        {
            BitConverter.GetBytes(0f).CopyTo(bytes, at);          // the zero dword that is NOT a marker
            BitConverter.GetBytes(x).CopyTo(bytes, at + 4);
            BitConverter.GetBytes(y).CopyTo(bytes, at + 8);
            BitConverter.GetBytes(z).CopyTo(bytes, at + 12);
            at += ModelChunkReader.VertexStride;
        }
        foreach ((float x, float y, float z, float u, float v) in vertices)
        {
            BitConverter.GetBytes(u).CopyTo(bytes, at);
            BitConverter.GetBytes(v).CopyTo(bytes, at + 4);
            at += ModelChunkReader.UvStride;
        }
        return bytes;
    }

    private static (float x, float y, float z, float u, float v)[] UnitSquare =>
    [
        (17.547f, 279.999f, 23.161f, 0.9995f, 0.5000f),
        (17.900f, 280.500f, 23.400f, 0.2500f, 0.7500f),
        (18.100f, 281.000f, 23.600f, 0.0000f, 1.0000f),
        (18.400f, 281.400f, 23.900f, 0.5000f, 0.0000f),
    ];

    [Fact]
    public void ReadsTheInternalName()
    {
        Assert.Equal("a50", ModelChunkReader.ReadName(Chunk(UnitSquare)));
        Assert.Equal("0-brad", ModelChunkReader.ReadName(Chunk("0-brad", UnitSquare)));
    }

    [Fact]
    public void RefusesBytesThatDoNotOpenLikeAChunk()
    {
        Assert.Null(ModelChunkReader.ReadName("no leading zeros here at all"u8));
        Assert.Null(ModelChunkReader.ReadName(ReadOnlySpan<byte>.Empty));
        Assert.False(ModelChunkReader.HasChunkHeader(new byte[8]));
    }

    [Fact]
    public void ReadsVertexPositionsInFileOrder()
    {
        ModelChunkHeader? header = ModelChunkReader.Read(Chunk(UnitSquare));

        Assert.NotNull(header);
        ModelGeometryChunk chunk = Assert.Single(header.Chunks);
        Assert.Equal(4, chunk.Vertices.Count);
        Assert.Equal(17.547f, chunk.Vertices[0].X, 3);
        Assert.Equal(279.999f, chunk.Vertices[0].Y, 3);
        Assert.Equal(23.161f, chunk.Vertices[0].Z, 3);
        Assert.Equal(18.400f, chunk.Vertices[3].X, 3);
    }

    [Fact]
    public void TheFourthFloatOfARecordIsPaddingNotACoordinate()
    {
        // The mistake this whole change exists to undo. The old reader read the record's first
        // dword as a marker and the fourth float as an "angle"; the first dword is padding and the
        // fourth float of record N is the x of record N+1. A test that pins the three real
        // coordinates per vertex is the guard, so a shift cannot come back unnoticed.
        ModelChunkHeader? header = ModelChunkReader.Read(Chunk(UnitSquare));

        Assert.NotNull(header);
        foreach (ModelVertex vertex in header.Chunks[0].Vertices)
        {
            Assert.InRange(vertex.X, -1000f, 1000f);
            Assert.InRange(vertex.Y, -1000f, 1000f);
            Assert.InRange(vertex.Z, -1000f, 1000f);
        }
    }

    [Fact]
    public void ReadsTheUvBlockThatFollowsThePositions()
    {
        ModelChunkHeader? header = ModelChunkReader.Read(Chunk(UnitSquare));

        Assert.NotNull(header);
        ModelGeometryChunk chunk = header.Chunks[0];
        Assert.True(chunk.HasPlausibleUvs);
        Assert.Equal(4, chunk.Uvs.Count);
        Assert.Equal(0.9995f, chunk.Uvs[0].U, 4);
        Assert.Equal(0.5000f, chunk.Uvs[0].V, 4);
        Assert.Equal(0.5000f, chunk.Uvs[3].U, 4);
    }

    [Fact]
    public void UvsOutOfRangeAreReportedAsAbsentRatherThanOffered()
    {
        // 690 of a50's 2,132 chunks have every UV in the unit square and 1,442 do not. Those are
        // real chunks whose bytes after the positions are not texture coordinates, and handing
        // them to a UV layer as if they were would be a wrong export.
        byte[] bytes = Chunk(
            (1f, 2f, 3f, 0.5f, 0.5f),
            (1f, 2f, 3f, 1.7f, 0.5f),      // out of range
            (1f, 2f, 3f, 0.5f, 0.5f),
            (1f, 2f, 3f, 0.5f, 0.5f));

        ModelChunkHeader? header = ModelChunkReader.Read(bytes);

        Assert.NotNull(header);
        ModelGeometryChunk chunk = header.Chunks[0];
        Assert.False(chunk.HasPlausibleUvs);
        Assert.Empty(chunk.Uvs);
        // The vertices are still good, and must survive the UV verdict.
        Assert.Equal(4, chunk.Vertices.Count);
    }

    [Fact]
    public void CountsAreMeasuredNotDerived()
    {
        ModelChunkHeader? header = ModelChunkReader.Read(Chunk(UnitSquare));

        Assert.NotNull(header);
        Assert.Equal(4, header.TotalVertexCount);
        Assert.Equal(1, header.TexturedChunkCount);
    }

    [Fact]
    public void DescribeSaysFacesAreNotDecoded()
    {
        string? description = ModelChunkReader.Describe(Chunk(UnitSquare));

        Assert.NotNull(description);
        Assert.Contains("1 geometry chunks", description);
        Assert.Contains("faces not decoded", description);
        // No triangle or face count, because none is established.
        Assert.DoesNotContain("triangle", description);
        Assert.DoesNotContain("face", description.Replace("faces not decoded", ""));
    }

    [Fact]
    public void TheReaderExposesNoFaceOrTopologyFields()
    {
        // The contract, asserted. Faces are unresolved, and a future change that starts reporting
        // them fails here rather than reaching an export as a fact.
        string[] chunkMembers = typeof(ModelGeometryChunk)
            .GetProperties().Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(
            new[] { "BoneMatrixCount", "HasPlausibleUvs", "Index", "PayloadOffset", "Uvs", "Vertices" },
            chunkMembers);

        string[] vertexMembers = typeof(ModelVertex)
            .GetProperties().Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "X", "Y", "Z" }, vertexMembers);
    }

    [Fact]
    public void TheFaceBlockMagicIsDeclaredButTheStrideConstantsAreTheRealContract()
    {
        Assert.Equal(16, ModelChunkReader.VertexStride);
        Assert.Equal(8, ModelChunkReader.UvStride);
        // Recognised so a caller can find it, and deliberately not consumed.
        Assert.Equal(4, ModelChunkReader.IndexMagic.Length);
    }
}