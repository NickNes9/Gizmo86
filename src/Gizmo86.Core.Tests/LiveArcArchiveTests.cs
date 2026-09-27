using System.Security.Cryptography;
using System.Text;
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class LiveArcArchiveTests
{
    private static byte[] Hash(ArcArchiveReader reader, ArcEntry entry)
    {
        using var stream = reader.OpenEntry(entry);
        return SHA256.HashData(stream);
    }

    [LooseTreeFact]
    public void FontsArcHasTwoEntriesMatchingTheLooseTreeByteForByte()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("fonts.arc");
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read("fonts.arc");

        Assert.Equal(18_636, archive.Length);
        Assert.Equal(18_567u, archive.Header.TableOffset);
        Assert.Equal(["systemfont", "pitfall_harry"], archive.Entries.Select(entry => entry.Name));
        Assert.Equal([4L, 10_004L], archive.Entries.Select(entry => entry.Offset));
        Assert.Equal([10_000L, 8_563L], archive.Entries.Select(entry => entry.Size));

        foreach (var entry in archive.Entries)
        {
            string loose = Path.Combine(fixture.LooseTree!, "fonts", entry.Name);
            Assert.True(File.Exists(loose), $"loose file missing: {loose}");
            Assert.Equal(entry.Size, new FileInfo(loose).Length);

            using var looseStream = File.OpenRead(loose);
            Assert.True(Hash(reader, entry).AsSpan().SequenceEqual(SHA256.HashData(looseStream)), $"hash differs: {entry.Name}");
        }
    }

    [LooseTreeFact]
    public void TexturesArcHasSeventeenZeroThreeEntriesAllMatchingTheLooseTree()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("textures.arc");
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read("textures.arc");

        Assert.Equal(1_703, archive.Entries.Count);
        Assert.Equal(39_496_516, archive.Length);
        Assert.Equal(39_428_336u, archive.Header.TableOffset);

        var problems = new List<string>();
        foreach (var entry in archive.Entries)
        {
            string loose = Path.Combine(fixture.LooseTree!, "textures", entry.Name);
            if (!File.Exists(loose))
            {
                problems.Add($"missing loose file: {entry.Name}");
                continue;
            }

            if (new FileInfo(loose).Length != entry.Size)
            {
                problems.Add($"size differs: {entry.Name}");
                continue;
            }

            using var looseStream = File.OpenRead(loose);
            if (!Hash(reader, entry).AsSpan().SequenceEqual(SHA256.HashData(looseStream)))
                problems.Add($"hash differs: {entry.Name}");
        }

        Assert.Empty(problems);
    }

    [GameFact]
    public void PaddedArchivesKeepTheirGaps()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("sounds.arc");
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read("sounds.arc");

        // sounds.arc aligns every payload to 64 bytes, so entries are NOT contiguous.
        Assert.All(archive.Entries, entry => Assert.Equal(0, entry.Offset % 64));
        Assert.NotEqual(
            archive.Entries[0].Offset + archive.Entries[0].Size,
            archive.Entries[1].Offset);
    }

    [GameFact]
    public void EveryRealEntryNameIsUsableAsAFileName()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("models.arc");
        var archive = new ArcArchiveReader(file).Read("models.arc");

        Assert.All(archive.Entries, entry =>
        {
            Assert.DoesNotContain('/', entry.Name);
            Assert.DoesNotContain('\\', entry.Name);
            Assert.All(entry.Name, character => Assert.InRange(character, ' ', '~'));
            Assert.NotEqual(".", entry.Name);
            Assert.NotEqual("..", entry.Name);
        });
    }
}

internal static class ArcTableMath
{
    public static long EndOffset(uint tableOffset, IEnumerable<ArcEntry> entries) =>
        tableOffset + 4 + entries.Sum(entry => 21 + Encoding.ASCII.GetByteCount(entry.Name));
}
