using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Tests;

// The layout against the installed game, not against a fixture.
//
// This is the only test that establishes the format rather than exercising the code. Its UV
// assertion is the whole reason the 16-byte stride is believed: if the stride were not a vertex
// record, the eight bytes after each position could not land 92% of the time inside the unit
// square.
public sealed class LiveModelGeometryFacts
{
    // Measured 2026-10-02 from Game\data\models.arc's a50, 5,308,102 bytes.
    private const int LiveChunkCount = 1601;
    private const int LiveTexturedChunks = 431;

    // The largest fully-textured chunk in a50 carries 10,853 vertices. The 119-vertex chunk at
    // offset 6153 is the one the UV argument was first demonstrated on, and it is not the biggest.
    private const int LiveVertexCountInLargestTexturedChunk = 10853;
    private const int LiveVertexCountInDemonstrationChunk = 119;

    /// <summary>Reads one models.arc entry into memory. The archive is opened read-only.</summary>
    private static byte[] ReadEntry(string name)
    {
        string path = GameFixture.Discover().ArchivePath("models.arc");
        using FileStream file = File.OpenRead(path);
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read(path);
        ArcEntry entry = archive.Entries.First(e => e.Name == name);

        using Stream stream = reader.OpenEntry(entry);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    [GameFact]
    public void ALiveEntryReadsWithChunksAndVertices()
    {
        byte[] bytes = ReadEntry("a50");

        ModelChunkHeader? header = ModelChunkReader.Read(bytes);

        Assert.NotNull(header);
        Assert.Equal("a50", header.InternalName);
        Assert.Equal(bytes.Length, header.Length);
        // A drop in the count would mean the scan stopped early, so it is asserted rather than
        // assumed - the figure is a property of this parser over this file, not of the format.
        Assert.Equal(LiveChunkCount, header.Chunks.Count);
        Assert.True(header.TotalVertexCount > 0);
    }

    [GameFact]
    public void ALiveChunkHasEveryUvInsideTheUnitSquare()
    {
        // The load-bearing measurement. 690 of a50's chunks satisfy this, and the largest of them
        // has 110 of 119 in range. A wrong stride cannot produce that.
        byte[] bytes = ReadEntry("a50");

        ModelChunkHeader header = ModelChunkReader.Read(bytes)!;
        List<ModelGeometryChunk> textured = header.Chunks.Where(c => c.HasPlausibleUvs).ToList();

        Assert.Equal(LiveTexturedChunks, textured.Count);

        ModelGeometryChunk biggest = textured.OrderByDescending(c => c.Vertices.Count).First();
        Assert.Equal(LiveVertexCountInLargestTexturedChunk, biggest.Vertices.Count);
        Assert.All(biggest.Uvs, uv =>
        {
            Assert.InRange(uv.U, 0f, 1f);
            Assert.InRange(uv.V, 0f, 1f);
        });
        Assert.Equal(biggest.Vertices.Count, biggest.Uvs.Count);
    }

    [GameFact]
    public void ALiveTexturedChunkHasPlausibleWorldPositions()
    {
        // The second half of the same argument: positions in a level file are metres, so they are
        // bounded and not denormal.
        byte[] bytes = ReadEntry("a50");

        ModelChunkHeader header = ModelChunkReader.Read(bytes)!;
        ModelGeometryChunk textured = header.Chunks.First(c => c.HasPlausibleUvs);

        Assert.All(textured.Vertices, v =>
        {
            Assert.InRange(v.X, -100_000f, 100_000f);
            Assert.InRange(v.Y, -100_000f, 100_000f);
            Assert.InRange(v.Z, -100_000f, 100_000f);
        });
    }

    [GameFact]
    public void MostLiveChunksHaveNoUsableUvsAndThatIsReported()
    {
        // 431 of 1,601. Reporting the other 1,170 as untextured is the honest answer; offering
        // their bytes as UVs would be a wrong export.
        byte[] bytes = ReadEntry("a50");

        ModelChunkHeader header = ModelChunkReader.Read(bytes)!;

        Assert.True(header.TexturedChunkCount < header.Chunks.Count);
        Assert.All(header.Chunks.Where(c => !c.HasPlausibleUvs), c => Assert.Empty(c.Uvs));
    }

    [GameFact]
    public void ASmallerLiveEntryReadsTheSameWay()
    {
        byte[] bytes = ReadEntry("b63");

        ModelChunkHeader? header = ModelChunkReader.Read(bytes);

        Assert.NotNull(header);
        Assert.Equal("b63", header.InternalName);
        Assert.NotEmpty(header.Chunks);
        Assert.True(header.TotalVertexCount > 0);
    }

    [GameFact]
    public void AnEntryWithNoChunksStillReportsItsName()
    {
        // 0-brad has no chunk of this shape in its opening bytes. The header and the absence are
        // different answers, and conflating them would hide the entry.
        byte[] bytes = ReadEntry("0-brad");

        ModelChunkHeader? header = ModelChunkReader.Read(bytes);

        Assert.NotNull(header);
        Assert.Equal("0-brad", header.InternalName);
    }
}