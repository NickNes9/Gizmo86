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
            // textures.arc stores 'p_plant_mushroom_02 ' with a trailing space, which the
            // loose tree cannot hold, so this only resolves because Win32 strips a
            // trailing space from the final path component. Do not "fix" the lookup.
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
    public void SoundsArchiveHasAGapAfterItsFirstEntry()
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

    // Win32 rejects these outright, so a name containing one cannot be written at all.
    private static readonly char[] WindowsIllegalFileNameCharacters = ['*', '?', '"', '<', '>', '|'];

    // A *bare* reserved name resolves to a device on Win32, which is a far quieter
    // failure than a rejected write. Note the rule is deliberately stricter than Win32:
    // NUL.txt, com1.foo and con.tar.gz are creatable real files on Windows (verified by
    // CreateFileW), but we still reject the stem before the first dot. Over-rejecting
    // costs nothing here — all 16,322 real entry names are clear of the set — whereas
    // under-rejecting would hand ticket 3's writer a name that behaves as a device.
    private static readonly HashSet<string> ReservedDeviceNames = new(
        ["CON", "PRN", "AUX", "NUL",
         "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
         "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"],
        StringComparer.OrdinalIgnoreCase);

    [GameFact]
    public void NoModelEntryNameContainsACharacterThatCannotSurviveAFileSystem()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("models.arc");
        var archive = new ArcArchiveReader(file).Read("models.arc");

        // Without this anchor Assert.All below is satisfied by an empty entry list, so
        // a test that stopped reading models.arc would pass having checked nothing.
        Assert.Equal(1_797, archive.Entries.Count);

        Assert.All(archive.Entries, entry =>
        {
            Assert.DoesNotContain('/', entry.Name);
            Assert.DoesNotContain('\\', entry.Name);
            Assert.All(entry.Name, character => Assert.InRange(character, ' ', '~'));
            Assert.NotEqual(".", entry.Name);
            Assert.NotEqual("..", entry.Name);

            foreach (char character in WindowsIllegalFileNameCharacters)
                Assert.DoesNotContain(character, entry.Name);

            int dot = entry.Name.IndexOf('.');
            string device = dot >= 0 ? entry.Name[..dot] : entry.Name;
            Assert.DoesNotContain(device.TrimEnd(' ', '.'), ReservedDeviceNames);

            // A trailing space or dot is deliberately NOT rejected: Win32 strips it
            // before the name reaches the filesystem, so the archive may store what it
            // likes. Colliding such a name is the writer's problem, not the reader's.
        });
    }
}

internal static class ArcPadding
{
    // Every byte no entry claims: the gap between the end of one payload and the start
    // of the next, then the tail from the last payload to the entry table, with the
    // 4-byte header standing in for the first previous payload.
    public static IEnumerable<(long Start, long Length)> Regions(ArcArchive archive)
    {
        long previousEnd = ArcArchiveReader.HeaderLength;

        foreach (var entry in archive.Entries)
        {
            if (entry.Offset > previousEnd)
                yield return (previousEnd, entry.Offset - previousEnd);

            previousEnd = entry.Offset + entry.Size;
        }

        if (archive.Header.TableOffset > previousEnd)
            yield return (previousEnd, archive.Header.TableOffset - previousEnd);
    }

    // A hole an offset error left behind holds the payload bytes that belong in it, so
    // only zero-filled gaps can be alignment padding.
    public static IEnumerable<string> NonZeroRegions(Stream source, IEnumerable<(long Start, long Length)> regions)
    {
        var buffer = new byte[64 * 1024];

        foreach ((long start, long length) in regions)
        {
            if (!AllZero(source, start, length, buffer))
                yield return $"[{start}, {start + length}) is not zero-filled";
        }
    }

    private static bool AllZero(Stream source, long start, long length, byte[] buffer)
    {
        source.Position = start;

        for (long remaining = length; remaining > 0;)
        {
            int read = source.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
            if (read == 0)
                return false;

            for (int i = 0; i < read; i++)
            {
                if (buffer[i] != 0)
                    return false;
            }

            remaining -= read;
        }

        return true;
    }
}

internal static class ArcTableMath
{
    public static long EndOffset(uint tableOffset, IEnumerable<ArcEntry> entries) =>
        tableOffset + 4 + entries.Sum(entry => 21 + Encoding.ASCII.GetByteCount(entry.Name));
}
