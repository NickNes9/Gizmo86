using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Archives;

public sealed class ArcArchiveReader
{
    public const int HeaderLength = 4;

    public const int MinimumRecordLength = 21;

    public const int MaximumNameLength = 1024;

    private readonly Stream _source;

    public ArcArchiveReader(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("The source stream must be readable and seekable.", nameof(source));

        _source = source;
    }

    public ArcArchive Read(string? sourceName = null)
    {
        long length = _source.Length;

        if (length == 0)
            return new ArcArchive(sourceName, length, new ArcHeader(0), Array.Empty<ArcEntry>());

        if (length < HeaderLength)
            throw new ArcFormatException(0,
                $"An archive needs at least a {HeaderLength}-byte header but this one is {length} byte(s) long. Leading bytes: {LeadingBytesHex(0, (int)length)}");

        uint tableOffset = ReadUInt32(0);

        if (tableOffset < HeaderLength || tableOffset > length - sizeof(int))
            throw new ArcFormatException(0,
                $"Header table offset {tableOffset} does not leave room for a 4-byte entry count inside a {length}-byte archive. Leading bytes: {LeadingBytesHex(0, HeaderLength)}");

        uint rawCount = ReadUInt32(tableOffset);
        if (rawCount > int.MaxValue)
            throw new ArcFormatException(tableOffset, $"Entry count {rawCount} does not fit in a 32-bit signed integer.");

        // The records begin after the count, and that sum must be computed in long:
        // tableOffset is a uint, so adding sizeof(int) to it as uint arithmetic wraps at
        // 2^32, which both disables the guard below and mis-positions the table parse.
        long tableStart = (long)tableOffset + sizeof(int);

        // Never size an allocation from an untrusted count. Every record needs at least
        // MinimumRecordLength bytes, so a count the archive cannot physically hold is
        // malformed regardless of what the bytes after the count go on to claim.
        long minimumRecordBytes = (long)rawCount * MinimumRecordLength;
        if (tableStart + minimumRecordBytes > length)
            throw new ArcFormatException(tableStart,
                $"Entry count {rawCount} needs at least {minimumRecordBytes} bytes of record data but only {length - tableStart} remain in the archive.");

        var entries = new ArcEntry[rawCount];
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        long position = tableStart;
        long previousEnd = HeaderLength;

        for (int index = 0; index < entries.Length; index++)
        {
            if (position + MinimumRecordLength > length)
                throw new ArcFormatException(position,
                    $"Entry {index} needs {MinimumRecordLength} bytes of fixed fields but only {length - position} remain.");

            long recordStart = position;
            uint storedCrc = ReadUInt32(position);
            uint rawOffset = ReadUInt32(position + 4);
            uint rawSize = ReadUInt32(position + 8);
            position += 12;

            if (rawOffset > int.MaxValue || rawSize > int.MaxValue)
                throw new ArcFormatException(recordStart,
                    $"Entry {index} offset {rawOffset} or size {rawSize} does not fit in a 32-bit signed integer.");

            int entryOffset = (int)rawOffset;
            int entrySize = (int)rawSize;

            string name = ReadName(position, length, index);

            // Validate before the name reaches any message below: ReadName only rejects
            // bytes above 0x7E, so control bytes (0x1B and friends) would otherwise reach
            // text the CLI prints to a terminal.
            ValidateName(name, index, recordStart);

            position += name.Length + 1;

            if (position + sizeof(long) > length)
                throw new ArcFormatException(position,
                    $"Entry {index} '{name}' needs an 8-byte timestamp but only {length - position} byte(s) remain.");

            long storedTimestamp = ReadInt64(position);
            position += sizeof(long);

            // entryOffset/entrySize are non-negative by construction: the raw values were
            // rejected above unless they fit a signed int32.
            if (entryOffset < HeaderLength)
                throw new ArcFormatException(recordStart,
                    $"Entry {index} '{name}' offset {entryOffset} points inside the {HeaderLength}-byte header.");
            if (entryOffset > tableOffset || (long)entryOffset + entrySize > tableOffset)
                throw new ArcFormatException(recordStart,
                    $"Entry {index} '{name}' occupies [{entryOffset}, {(long)entryOffset + entrySize}) which leaves the payload region [{HeaderLength}, {tableOffset}).");
            if (entryOffset < previousEnd)
                throw new ArcFormatException(recordStart,
                    $"Entry {index} '{name}' offset {entryOffset} is out of order: the previous entry ends at {previousEnd}, so this record overlaps it or sits before it.");

            if (!seenNames.Add(name))
                throw new ArcDuplicateEntryException(recordStart, name,
                    $"Entry {index} repeats the name '{name}', which already appears earlier in the table.");

            entries[index] = new ArcEntry(name, entryOffset, entrySize, storedCrc, storedTimestamp);
            previousEnd = (long)entryOffset + entrySize;
        }

        return new ArcArchive(sourceName, length, new ArcHeader(tableOffset), entries);
    }

    public Stream OpenEntry(ArcEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new BoundedReadStream(_source, entry.Offset, entry.Size);
    }

    private static void ValidateName(string name, int index, long recordStart)
    {
        if (name.Length == 0)
            throw new ArcFormatException(recordStart, $"Entry {index} has an empty name.");

        foreach (char character in name)
        {
            if (character > 0x7E || character < 0x20)
                throw new ArcFormatException(recordStart,
                    $"Entry {index} name contains a non-printable or non-ASCII character (U+{(int)character:X4}).");
        }

        if (name.Contains('/') || name.Contains('\\') || name.Contains(':') || name == "." || name == "..")
            throw new ArcFormatException(recordStart,
                $"Entry {index} name '{name}' contains a path separator or a parent-directory segment.");
    }

    private string ReadName(long position, long length, int index)
    {
        if (position >= length)
            throw new ArcFormatException(position, $"Entry {index} has no room for a name.");

        _source.Position = position;
        // A fixed stack buffer avoids a List<byte> allocation per entry name - scripts.arc
        // alone opens 3,584 records, each of which used to churn the GC over this loop. The
        // buffer is deliberately bounded by MaximumNameLength, which is also the runaway-name
        // guard below, so stack usage can never grow with untrusted input.
        Span<byte> name = stackalloc byte[MaximumNameLength];
        int count = 0;

        while (count < MaximumNameLength)
        {
            int value = _source.ReadByte();
            if (value < 0)
                throw new ArcFormatException(position,
                    $"Entry {index} name runs to the end of the archive without a NUL terminator.");
            if (value == 0)
                return Encoding.ASCII.GetString(name[..count]);

            // Reject here rather than in ValidateName: Encoding.ASCII silently maps
            // bytes above 0x7F to '?', which would slip past a printable-character check.
            if (value > 0x7E)
                throw new ArcFormatException(position,
                    $"Entry {index} name contains a non-ASCII byte 0x{value:X2}.");

            name[count++] = (byte)value;
        }

        throw new ArcFormatException(position,
            $"Entry {index} name is not NUL-terminated within {MaximumNameLength} bytes.");
    }

    private uint ReadUInt32(long position)
    {
        Span<byte> buffer = stackalloc byte[4];
        _source.Position = position;
        _source.ReadExactly(buffer);
        return BinaryPrimitives.ReadUInt32LittleEndian(buffer);
    }

    private long ReadInt64(long position)
    {
        Span<byte> buffer = stackalloc byte[8];
        _source.Position = position;
        _source.ReadExactly(buffer);
        return BinaryPrimitives.ReadInt64LittleEndian(buffer);
    }

    private string LeadingBytesHex(long position, int count)
    {
        var buffer = new byte[count];
        _source.Position = position;
        return Convert.ToHexString(buffer, 0, _source.Read(buffer));
    }
}
