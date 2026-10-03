using System.Text;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Tests;

// These pin the models.arc header reader to the shapes measured in three real entries and refuse
// to let it claim more than that.
//
// The last test is the important one. Stage 4 wants positions, normals, UVs and topology, and the
// temptation with a reader that has found a plausible-looking table is to report derived numbers -
// "1,234 vertices" from a count that means something else. The record's own members are asserted
// here so a future change that adds such a field fails loudly instead of shipping a plausible
// wrong number.
public sealed class ModelChunkReaderTests
{
    // An entry shaped like models.arc's a50: six zero bytes, a three-character name, then the
    // 16-byte table whose first dword is zero.
    //
    // The bytes between the name and the table are filled with 0xFF, not left zero. A real entry
    // has a non-zero header there - a50 has 0x80000000 at +10 and counts at +14 and +18 - and
    // writing real zeros there made the reader's table scan legitimately find offset 0 instead of
    // 56. The fixture had to match the real shape, not the simplest one.
    // The record's first dword is the exact-zero marker, not a value, so this takes only the three
    // floats that follow it. An earlier version took four and wrote the first - which callers
    // passed as 0f - at +4 as well, leaving Second permanently zero. Every value assertion then
    // failed against a fixture that looked correct in the source.
    private static byte[] Chunk(string name, params (float second, float third, float angle)[] rows)
    {
        var bytes = new byte[56 + rows.Length * RecordLength];
        Array.Fill(bytes, (byte)0xFF);
        bytes.AsSpan(0, NameOffset).Clear();
        for (int at2 = 10; at2 < 56; at2 += 4)
        {
            BitConverter.GetBytes(0x80000000u).CopyTo(bytes, at2);
        }

        Encoding.ASCII.GetBytes(name).CopyTo(bytes.AsSpan(NameOffset));
        bytes[NameOffset + name.Length] = 0;

        int at = 56;
        foreach ((float second, float third, float angle) in rows)
        {
            BitConverter.GetBytes(0f).CopyTo(bytes, at);
            BitConverter.GetBytes(second).CopyTo(bytes, at + 4);
            BitConverter.GetBytes(third).CopyTo(bytes, at + 8);
            BitConverter.GetBytes(angle).CopyTo(bytes, at + 12);
            at += RecordLength;
        }
        return bytes;
    }

    private const int NameOffset = ModelChunkReader.NameOffset;
    private const int RecordLength = ModelChunkReader.RecordLength;

    [Fact]
    public void ReadsTheInternalName()
    {
        Assert.Equal("a50", ModelChunkReader.ReadName(Chunk("a50", (1f, 2f, 3f), (1f, 2f, 3f),
            (1f, 2f, 3f), (1f, 2f, 3f))));
        Assert.Equal("0-brad", ModelChunkReader.ReadName(Chunk("0-brad", (1f, 2f, 3f), (1f, 2f, 3f),
            (1f, 2f, 3f), (1f, 2f, 3f))));
    }

    [Fact]
    public void RefusesBytesThatDoNotOpenLikeAChunk()
    {
        Assert.Null(ModelChunkReader.ReadName("not a chunk at all, no leading zeros here"u8));
        Assert.Null(ModelChunkReader.ReadName(ReadOnlySpan<byte>.Empty));
        // Six zero bytes and then nothing is a header with no name, not a chunk.
        Assert.False(ModelChunkReader.HasChunkHeader(new byte[8]));
    }

    [Fact]
    public void ReadsTheOpeningTable()
    {
        byte[] bytes = Chunk("a50",
            (-202.7390f, 334.1295f, 17.3085f),
            (-202.7390f, 335.2838f, 15.8451f),
            (-217.6233f, 333.6213f, 17.3085f),
            (-228.7894f, 335.1814f, 16.5889f),
            (-228.7894f, 334.7487f, 17.3085f));

        ModelChunkHeader? header = ModelChunkReader.Read(bytes);

        Assert.NotNull(header);
        Assert.Equal("a50", header.InternalName);
        Assert.Equal(56, header.TransformTableOffset);
        Assert.Equal(5, header.MatchingTransformCount);
    }

    [Fact]
    public void TableRecordsKeepTheOrderTheyAppearIn()
    {
        // a50's real first five rows. The Y/Z values pair up (records 0 and 1 share -202.7390),
        // which is the kind of detail that would be destroyed by a sort or a dedupe.
        byte[] bytes = Chunk("a50",
            (-202.7390f, 334.1295f, 17.3085f),
            (-202.7390f, 335.2838f, 15.8451f),
            (-217.6233f, 333.6213f, 17.3085f),
            (-228.7894f, 335.1814f, 16.5889f),
            (-228.7894f, 334.7487f, 17.3085f));

        ModelChunkHeader? header = ModelChunkReader.Read(bytes);

        Assert.NotNull(header);
        IReadOnlyList<ModelTransformRecord> table = header.TransformTable;
        Assert.Equal(0, table[0].Index);
        Assert.Equal(4, table[^1].Index);
        Assert.Equal(-202.7390f, table[0].Second, 3);
        Assert.Equal(335.2838f, table[1].Third, 3);
        Assert.Equal(17.3085f, table[2].Angle, 3);
    }

    [Fact]
    public void TheTableStopsAtTheFirstNonZeroFirstDword()
    {
        // A table of three is shorter than the four needed to be recognised at all, so this
        // asserts the stopping behaviour through a five-row table whose fifth row is not zero.
        byte[] bytes = Chunk("a50",
            (-1f, -2f, 3f),
            (-1f, -2f, 3f),
            (-1f, -2f, 3f),
            (-1f, -2f, 3f),
            (-1f, -2f, 3f));
        BitConverter.GetBytes(1f).CopyTo(bytes, 56 + 4 * RecordLength);   // break record 4

        ModelChunkHeader? header = ModelChunkReader.Read(bytes);

        Assert.NotNull(header);
        Assert.Equal(4, header.MatchingTransformCount);
    }

    [Fact]
    public void AChunkWithATableElsewhereIsNotGivenAMadeUpOne()
    {
        // 0-brad has a six-character name and no table of this shape in its first 4 KB. The reader
        // must report the header and the absence separately rather than inventing a table.
        byte[] bytes = Chunk("0-brad", (1f, 2f, 3f));
        // Destroy the table, not the whole buffer. Clearing everything also erases the six leading
        // zeros and the name, so Read returns null for want of a header - which is a different
        // answer from the one under test, and hid the fact that 0-brad genuinely has no table of
        // this shape. Only the records are removed here.
        Array.Clear(bytes, 56, bytes.Length - 56);

        ModelChunkHeader? header = ModelChunkReader.Read(bytes);

        Assert.NotNull(header);
        Assert.Equal("0-brad", header.InternalName);
        Assert.Equal(-1, header.TransformTableOffset);
        Assert.Empty(header.TransformTable);
        Assert.Contains("no opening table found", ModelChunkReader.Describe(bytes));
    }

    [Fact]
    public void DescribeSaysGeometryIsNotDecoded()
    {
        byte[] bytes = Chunk("a50",
            (-1f, -2f, 3f), (-1f, -2f, 3f), (-1f, -2f, 3f), (-1f, -2f, 3f));

        string? description = ModelChunkReader.Describe(bytes);

        Assert.NotNull(description);
        Assert.Contains("Model chunk \"a50\"", description);
        Assert.Contains("geometry not decoded", description);
        // No vertex count, because none is known. A number here would be the ROADMAP Stage 4 trap.
        Assert.DoesNotContain("vertices", description);
        Assert.DoesNotContain("bones", description);
    }

    [Fact]
    public void TheReaderPublishesNoGeometryFields()
    {
        // The contract, asserted. Adding a vertex or UV count without decoding the geometry would
        // fail here rather than reach a list row as a fact.
        string[] recordMembers = typeof(ModelTransformRecord)
            .GetProperties().Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "Angle", "Index", "Second", "Third", "Zero" }, recordMembers);

        string[] headerMembers = typeof(ModelChunkHeader)
            .GetProperties().Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(
            new[] { "InternalName", "Length", "MatchingTransformCount", "TransformTable", "TransformTableOffset" },
            headerMembers);
    }
}