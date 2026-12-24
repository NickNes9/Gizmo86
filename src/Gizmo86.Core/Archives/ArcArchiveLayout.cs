using System.Text;

namespace Gizmo86.Core.Archives;

public sealed record ArcLayoutEntry(long Offset, long Size);

public sealed record ArcLayout(
    IReadOnlyList<ArcLayoutEntry> Entries,
    long TableOffset,
    long Length);

public static class ArcArchiveLayout
{
    private const int FixedRecordBytes = 21;
    private const int CountBytes = 4;

    public static ArcLayout Compute(IReadOnlyList<ArcWriteEntry> entries, int blockSize)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (blockSize < 1)
            throw new ArgumentOutOfRangeException(nameof(blockSize), blockSize, "A block size must be at least 1.");

        // An empty archive is 0 bytes, matching movies.arc, so there is no header to
        // write and nothing to align against.
        if (entries.Count == 0)
            return new ArcLayout(Array.Empty<ArcLayoutEntry>(), 0, 0);

        var placements = new ArcLayoutEntry[entries.Count];
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        long previousEnd = 4;

        for (int index = 0; index < entries.Count; index++)
        {
            ArcWriteEntry entry = entries[index];
            ValidateName(entry.Name, index);
            ValidateSize(entry.Size, index, entry.Name);

            if (!seenNames.Add(entry.Name))
                throw new ArgumentException(
                    $"Entry {index} repeats the name '{entry.Name}', which already appears earlier in the table.",
                    nameof(entries));

            // Every payload, the first included, is aligned: sounds.arc, audiostr.arc and
            // datasets.arc all begin above 4. previousEnd is the *unpadded* end of the
            // previous payload, which is what makes the last payload's own padding
            // irrelevant.
            long offset = RoundUp(previousEnd, blockSize);
            placements[index] = new ArcLayoutEntry(offset, entry.Size);
            previousEnd = offset + entry.Size;
        }

        long tableOffset = previousEnd;

        // The reader reads each entry's offset and size as a uint32 and then rejects either
        // above int.MaxValue, so int.MaxValue - not uint.MaxValue - is the limit here. Every
        // entry offset is below tableOffset, so capping it bounds them all. Guarding at
        // uint.MaxValue would admit the whole band up to 4 GB and hand back a layout the
        // reader refuses on the first archive it is given.
        if (tableOffset > int.MaxValue)
            throw new ArgumentOutOfRangeException(
                nameof(entries),
                tableOffset,
                "The rebuilt table would start past the 2 GB the reader's 32-bit signed entry offsets can address.");

        long length = tableOffset + CountBytes;
        foreach (ArcWriteEntry entry in entries)
            length += FixedRecordBytes + Encoding.ASCII.GetByteCount(entry.Name);

        return new ArcLayout(placements, tableOffset, length);
    }

    private static long RoundUp(long value, int blockSize)
    {
        long remainder = value % blockSize;
        return remainder == 0 ? value : value + (blockSize - remainder);
    }

    // Mirrors the reader's rule so the writer cannot produce a file its own reader would
    // reject. 0x20-0x7E only: a trailing space is legal and the data contains names that
    // end in one, but control bytes and anything above 0x7E are not.
    private static void ValidateName(string name, int index)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (name.Length == 0)
            throw new ArgumentException($"Entry {index} has an empty name.", nameof(name));

        // ReadName tests for the NUL terminator *inside* its `while (name.Count <
        // MaximumNameLength)` loop, so a name of exactly MaximumNameLength characters runs
        // the loop out before its terminator is read and the reader rejects the archive. The
        // longest name the reader accepts is one shorter than the constant.
        if (name.Length >= ArcArchiveReader.MaximumNameLength)
            throw new ArgumentException(
                $"Entry {index} name is {name.Length} characters, which leaves no room for a NUL terminator within {ArcArchiveReader.MaximumNameLength} bytes.",
                nameof(name));

        foreach (char character in name)
        {
            if (character > 0x7E || character < 0x20)
                throw new ArgumentException(
                    $"Entry {index} name contains character 0x{(int)character:X2}, which is outside the printable ASCII range 0x20-0x7E.",
                    nameof(name));
        }

        // The reader refuses these as well, so accepting them would let the writer emit a
        // file its own reader rejects, and would be a path-traversal hazard the first time
        // a caller extracts entries to disk.
        if (name.Contains('/') || name.Contains('\\') || name.Contains(':') || name is "." or "..")
            throw new ArgumentException(
                $"Entry {index} name '{name}' contains a path separator or a parent-directory segment.",
                nameof(name));
    }

    private static void ValidateSize(long size, int index, string name)
    {
        if (size < 0)
            throw new ArgumentOutOfRangeException(nameof(size), size, $"Entry {index} '{name}' has a negative size.");
        if (size > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(size), size, $"Entry {index} '{name}' is {size} bytes, which does not fit in a 32-bit field.");
    }
}
