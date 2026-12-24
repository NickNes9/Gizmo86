namespace Gizmo86.Core.Archives;

public sealed record ArcRebuildResult(
    bool IsIdentical,
    long OriginalLength,
    long RebuiltLength,
    int EntryCount,
    int BlockSize,
    long? FirstDifference);

public static class ArcRebuildParity
{
    private const int CompareChunkBytes = 64 * 1024;

    public static ArcRebuildResult Verify(Stream original, int blockSize)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (!original.CanRead || !original.CanSeek)
            throw new ArgumentException("The original stream must be readable and seekable.", nameof(original));

        // The same guard and the same message ArcArchiveLayout.Compute applies, hoisted to
        // the top so a bad block size fails on a constant. Left to Compute it is only
        // reached after the whole original has been parsed and the temp file is open,
        // which on datasets.arc is 509 MB of reading to learn that the argument was out
        // of range. Compute keeps its own check; this one is about failing early.
        if (blockSize < 1)
            throw new ArgumentOutOfRangeException(nameof(blockSize), blockSize, "A block size must be at least 1.");

        var reader = new ArcArchiveReader(original);
        ArcArchive archive = reader.Read();

        var entries = new ArcWriteEntry[archive.Entries.Count];
        for (int index = 0; index < entries.Length; index++)
        {
            ArcEntry entry = archive.Entries[index];
            entries[index] = new ArcWriteEntry(entry.Name, entry.Size, entry.StoredCrc, entry.StoredTimestamp);
        }

        // The writer's accessor is keyed by name but the reader's OpenEntry takes the
        // parsed entry, so the mapping is built once. It cannot lose an entry to a
        // collision: the reader rejects a repeated name with ArcDuplicateEntryException
        // while parsing, so the table it hands back holds each name exactly once, and
        // ArcArchiveLayout enforces the same rule on the write side. First-wins would
        // still be the wrong choice if either side ever stopped checking, so the reader's
        // guarantee is what this map rests on, not the fifteen-container survey at
        // docs/formats/arc.md:176 (16,322 entries, no duplicate name within any one
        // archive).
        var byName = new Dictionary<string, ArcEntry>(StringComparer.Ordinal);
        foreach (ArcEntry entry in archive.Entries)
            byName.TryAdd(entry.Name, entry);

        // The rebuild goes to a temp file rather than a MemoryStream: datasets.arc is
        // 509 MB and models.arc 237 MB, so buffering the rebuild would be a ~750 MB
        // allocation on a live run. DeleteOnClose clears the file however this method
        // exits, including on a mismatch or an exception.
        string tempPath = Path.Combine(Path.GetTempPath(), $"gizmo86-rebuild-{Guid.NewGuid():N}.arc");
        using var rebuilt = new FileStream(
            tempPath,
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            CompareChunkBytes,
            FileOptions.DeleteOnClose);

        ArcArchiveWriter.Write(rebuilt, entries, blockSize, name => reader.OpenEntry(byName[name]));
        long rebuiltLength = rebuilt.Length;

        // The same handle is rewound by Compare rather than reopened: DeleteOnClose has
        // already unlinked the path by the time a second FileStream could open it.
        long? firstDifference = Compare(original, rebuilt, archive.Length, rebuiltLength);

        return new ArcRebuildResult(
            firstDifference is null,
            archive.Length,
            rebuiltLength,
            entries.Length,
            blockSize,
            firstDifference);
    }

    // Returns null when the two streams are identical, otherwise the offset of the first
    // byte that differs. A bare "not equal" is useless when the difference is one byte at
    // 509 MB, so the offset is the whole point of this method.
    private static long? Compare(Stream original, Stream rebuilt, long originalLength, long rebuiltLength)
    {
        byte[] left = new byte[CompareChunkBytes];
        byte[] right = new byte[CompareChunkBytes];
        long common = Math.Min(originalLength, rebuiltLength);
        long position = 0;

        // The common prefix is compared even when the lengths differ. A wrong block size
        // usually disagrees in the very first header byte, and reporting the length
        // boundary instead would send the reader 500 MB past the actual cause.
        while (position < common)
        {
            int wanted = (int)Math.Min(CompareChunkBytes, common - position);
            original.Position = position;
            rebuilt.Position = position;
            ReadExactly(original, left, wanted);
            ReadExactly(rebuilt, right, wanted);

            for (int index = 0; index < wanted; index++)
            {
                if (left[index] != right[index])
                    return position + index;
            }

            position += wanted;
        }

        // Identical over the shared range: the only difference is that one side has
        // bytes the other does not, so the divergence starts at the end of the shorter.
        return originalLength == rebuiltLength ? null : common;
    }

    private static void ReadExactly(Stream source, byte[] buffer, int count)
    {
        int read = 0;
        while (read < count)
        {
            int chunk = source.Read(buffer, read, count - read);
            if (chunk <= 0)
                throw new EndOfStreamException($"Expected {count} byte(s) at offset {source.Position} but the stream ended.");
            read += chunk;
        }
    }
}
