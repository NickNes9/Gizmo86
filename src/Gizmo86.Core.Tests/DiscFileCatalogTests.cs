using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public sealed class DiscFileCatalogTests
{
    [Fact]
    public void ListsIsoFilesAndRecursesIntoDirectoriesWithVersionSuffixesRemoved()
    {
        byte[] image = DiscImageFixture.BuildIso(
            [
                new("DATA", 21, DiscImageFixture.SectorSize, IsDirectory: true),
                new("README.TXT;1", 22, 4),
                new("NESTED.ARC;1", 23, 64)
            ],
            new Dictionary<uint, DiscImageFixture.Entry[]>
            {
                [21] = [new("HELLO.BIN;1", 24, 3)]
            },
            new Dictionary<uint, byte[]>
            {
                [22] = "read"u8.ToArray(),
                [24] = [1, 2, 3]
            });

        ArcEntry[] entries = DiscFileCatalog.Read(new MemoryStream(image), TestContext.Current.CancellationToken).ToArray();

        Assert.Contains(entries, entry => entry.Name == "README.TXT" && entry.Offset == 22L * 2048 && entry.Size == 4);
        Assert.Contains(entries, entry => entry.Name == "DATA/HELLO.BIN" && entry.Offset == 24L * 2048 && entry.Size == 3);
        Assert.Contains(entries, entry => entry.Name == "NESTED.ARC" && entry.Offset == 23L * 2048);
    }

    [Fact]
    public void ListsXboxDiscTreeAndReadsAnArchiveInsideANestedDirectory()
    {
        byte[] nestedArc = BuildUnsortedArc();
        byte[] image = DiscImageFixture.BuildXbox(
        [
            new("ROOT.ARC", 24, "arc"u8.ToArray()),
            new("DATA", 21, [], IsDirectory: true,
                Children: [new("NESTED.ARC", 22, nestedArc)]),
            new("LEFT.BIN", 25, "left"u8.ToArray()),
            new("RIGHT.BIN", 26, "right"u8.ToArray())
        ]);

        using var source = new MemoryStream(image);
        ArcEntry[] entries = DiscFileCatalog.Read(source, TestContext.Current.CancellationToken).ToArray();

        Assert.Equal(["DATA/NESTED.ARC", "LEFT.BIN", "RIGHT.BIN", "ROOT.ARC"],
            entries.Select(entry => entry.Name).Order(StringComparer.Ordinal));
        ArcEntry root = Assert.Single(entries, entry => entry.Name == "ROOT.ARC");
        Assert.Equal(24L * DiscImageFixture.SectorSize, root.Offset);
        Assert.Equal(3L, root.Size);
        ArcEntry nestedEntry = Assert.Single(entries, entry => entry.Name == "DATA/NESTED.ARC");
        Assert.Equal(22L * DiscImageFixture.SectorSize, nestedEntry.Offset);

        using var nestedPayload = new BoundedReadStream(source, nestedEntry.Offset, nestedEntry.Size);
        var reader = new ArcArchiveReader(nestedPayload, allowUnsortedEntries: true);
        ArcArchive archive = reader.Read(nestedEntry.Name);
        Assert.Equal(["late.bin", "early.bin"], archive.Entries.Select(entry => entry.Name));
        using Stream late = reader.OpenEntry(archive.Entries[0]);
        using Stream early = reader.OpenEntry(archive.Entries[1]);
        Assert.Equal((int)'B', late.ReadByte());
        Assert.Equal((int)'A', early.ReadByte());
    }

    [Fact]
    public void RejectsInvalidXboxDirectoryLinksAndRepeatedDirectoryExtents()
    {
        byte[] badLink = DiscImageFixture.BuildXbox([new("ONLY.BIN", 24, [1])]);
        int root = checked((int)DiscImageFixture.RootSector * DiscImageFixture.SectorSize);
        BinaryPrimitives.WriteUInt16LittleEndian(badLink.AsSpan(root), ushort.MaxValue);

        var linkError = Assert.Throws<InvalidDataException>(() =>
            DiscFileCatalog.Read(new MemoryStream(badLink), TestContext.Current.CancellationToken));
        Assert.Contains("Invalid Xbox directory entry link", linkError.Message, StringComparison.Ordinal);

        byte[] repeated = DiscImageFixture.BuildXbox(
            [new("LOOP", 21, [], IsDirectory: true, Children: [new("CHILD.BIN", 22, [1])])]);
        BinaryPrimitives.WriteUInt32LittleEndian(repeated.AsSpan(root + 4), DiscImageFixture.RootSector);

        var repeatedError = Assert.Throws<InvalidDataException>(() =>
            DiscFileCatalog.Read(new MemoryStream(repeated), TestContext.Current.CancellationToken));
        Assert.Contains("repeated or cyclic", repeatedError.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ReadsAnArcNestedOnAnIsoDiscThroughTheBoundedEntryStream()
    {
        byte[] child = BuildUnsortedArc();
        byte[] image = DiscImageFixture.BuildIso(
            [new("TOOLS.ARC;1", 21, (uint)child.Length)],
            filePayloads: new Dictionary<uint, byte[]> { [21] = child });

        using var discSource = new MemoryStream(image);
        ArcEntry discFile = Assert.Single(DiscFileCatalog.Read(discSource, TestContext.Current.CancellationToken));
        var defaultReaderError = Assert.Throws<ArcFormatException>(() =>
            new ArcArchiveReader(new BoundedReadStream(discSource, discFile.Offset, discFile.Size)).Read(discFile.Name));
        Assert.Contains("out of order", defaultReaderError.Message, StringComparison.OrdinalIgnoreCase);

        using var childPayload = new BoundedReadStream(discSource, discFile.Offset, discFile.Size);
        var childReader = new ArcArchiveReader(childPayload, allowUnsortedEntries: true);
        ArcArchive childArchive = childReader.Read(discFile.Name);

        Assert.Equal(["late.bin", "early.bin"], childArchive.Entries.Select(entry => entry.Name));
        using Stream late = childReader.OpenEntry(childArchive.Entries[0]);
        using Stream early = childReader.OpenEntry(childArchive.Entries[1]);
        Assert.Equal((int)'B', late.ReadByte());
        Assert.Equal((int)'A', early.ReadByte());
    }

    [Fact]
    public void StillRejectsOverlappingNestedArcPayloadsWhenUnsortedTablesAreAllowed()
    {
        byte[] nested = BuildOverlappingArc();
        using var payload = new MemoryStream(nested);

        var error = Assert.Throws<ArcFormatException>(() =>
            new ArcArchiveReader(payload, allowUnsortedEntries: true).Read("overlap.arc"));

        Assert.Contains("overlaps", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsARepeatedIsoDirectoryExtentInsteadOfDisplayingItAsEmpty()
    {
        byte[] image = DiscImageFixture.BuildIso(
            [new("LOOP", DiscImageFixture.RootSector, DiscImageFixture.SectorSize, IsDirectory: true)]);

        var error = Assert.Throws<InvalidDataException>(() =>
            DiscFileCatalog.Read(new MemoryStream(image), TestContext.Current.CancellationToken));

        Assert.Contains("repeated or cyclic", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsAnIsoFileExtentOutsideTheDiscImage()
    {
        byte[] image = DiscImageFixture.BuildIso([new("ESCAPE.BIN;1", 100, 32)]);
        // The fixture builder allocates the declared extent. Truncate exactly before it
        // so the directory is still readable but the file payload is genuinely missing.
        Array.Resize(ref image, 100 * DiscImageFixture.SectorSize);

        var error = Assert.Throws<InvalidDataException>(() =>
            DiscFileCatalog.Read(new MemoryStream(image), TestContext.Current.CancellationToken));

        Assert.Contains("extends beyond the image", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsMalformedNestedArchiveAndUnsupportedDiscSignaturesClearly()
    {
        byte[] badArchive = [1, 2, 3];
        byte[] outerBytes = BuildArc("child.arc", badArchive);
        using var outerSource = new MemoryStream(outerBytes);
        var outerReader = new ArcArchiveReader(outerSource);
        ArcArchive outer = outerReader.Read();
        using Stream child = outerReader.OpenEntry(Assert.Single(outer.Entries));

        Assert.Throws<ArcFormatException>(() => new ArcArchiveReader(child, allowUnsortedEntries: true).Read("child.arc"));
        var discError = Assert.Throws<InvalidDataException>(() =>
            DiscFileCatalog.Read(new MemoryStream(new byte[24 * 2048]), TestContext.Current.CancellationToken));
        Assert.Contains("No supported", discError.Message, StringComparison.Ordinal);
    }

    private static byte[] BuildArc(string name, byte[] payload) => ArcBytes.Concat(
        ArcBytes.U32(checked((uint)(ArcBytes.HeaderLength + payload.Length))),
        payload,
        ArcBytes.I32(1),
        ArcBytes.U32(0),
        ArcBytes.U32(ArcBytes.HeaderLength),
        ArcBytes.U32((uint)payload.Length),
        ArcBytes.AsciiZ(name),
        ArcBytes.I64(0));

    private static byte[] BuildUnsortedArc()
    {
        const int tableOffset = 6;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write((uint)tableOffset);
        writer.Write((byte)'A');
        writer.Write((byte)'B');
        writer.Write(2);
        WriteEntry(1, 5, "late.bin");
        WriteEntry(2, 4, "early.bin");
        writer.Flush();
        return stream.ToArray();

        void WriteEntry(uint crc, int offset, string name)
        {
            writer.Write(crc);
            writer.Write((uint)offset);
            writer.Write(1u);
            writer.Write(Encoding.ASCII.GetBytes(name + "\0"));
            writer.Write(0L);
        }
    }

    private static byte[] BuildOverlappingArc()
    {
        const int tableOffset = 6;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write((uint)tableOffset);
        writer.Write((byte)'A');
        writer.Write((byte)'B');
        writer.Write(2);
        WriteEntry("first.bin");
        WriteEntry("second.bin");
        writer.Flush();
        return stream.ToArray();

        void WriteEntry(string name)
        {
            writer.Write(0u);
            writer.Write(4u);
            writer.Write(2u);
            writer.Write(Encoding.ASCII.GetBytes(name + "\0"));
            writer.Write(0L);
        }
    }
}
