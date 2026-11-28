using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Archives;

public sealed class ArcArchiveReader
{
    public const int HeaderLength = 4;

    public const int MinimumRecordLength = 21;

    public const int MaximumNameLength = 1024;

    private readonly Stream _source;
    private readonly bool _autoDetect;
    private readonly bool _allowUnsortedEntries;
    private ArcByteOrder _byteOrder;
    private ArcTablePosition _tablePosition;

    // Detects the layout. This is the default because the collection this tool reads holds four
    // platforms' archives side by side, and a caller browsing a directory should not have to know
    // which console each file came from. A PC or PlayStation 2 archive is identified by the first
    // attempt, so the cost of the default is one successful read.
    public ArcArchiveReader(Stream source, bool allowUnsortedEntries = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("The source stream must be readable and seekable.", nameof(source));

        _source = source;
        _autoDetect = true;
        _allowUnsortedEntries = allowUnsortedEntries;
        _byteOrder = ArcByteOrder.LittleEndian;
        _tablePosition = ArcTablePosition.AfterPayloads;
    }

    // Reads the layout the caller already knows, which is what a bulk sweep wants: it has
    // established the platform once and does not want four speculative parses per file.
    public ArcArchiveReader(Stream source, ArcByteOrder byteOrder, ArcTablePosition tablePosition,
        bool allowUnsortedEntries = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("The source stream must be readable and seekable.", nameof(source));

        _source = source;
        _autoDetect = false;
        _allowUnsortedEntries = allowUnsortedEntries;
        _byteOrder = byteOrder;
        _tablePosition = tablePosition;
    }

    // Works out which of the four real layouts a file uses, so a caller browsing a mixed
    // collection does not have to know which platform each archive came from. Tries all four and
    // accepts the only one that parses; a file small enough to parse two ways has no entries for
    // the interpretations to disagree about, so the first is returned rather than an error.
    public static ArcFileLayout DetectLayout(Stream source) => DetectLayout(source, allowUnsortedEntries: false);

    private static ArcFileLayout DetectLayout(Stream source, bool allowUnsortedEntries)
    {
        ArgumentNullException.ThrowIfNull(source);

        ArcFormatException? firstFailure = null;

        foreach (ArcByteOrder order in new[] { ArcByteOrder.LittleEndian, ArcByteOrder.BigEndian })
        {
            foreach (ArcTablePosition position in new[] { ArcTablePosition.AfterPayloads, ArcTablePosition.BeforePayloads })
            {
                try
                {
                    new ArcArchiveReader(source, order, position, allowUnsortedEntries).Read();
                    return new ArcFileLayout(order, position);
                }
                catch (ArcFormatException error)
                {
                    // The next candidate is a legitimate answer, not a failure to report. The first
                    // failure is kept because it is the most informative one: it comes from the
                    // layout the file most resembles, and wrapping it in a "no layout matched"
                    // message would throw away both its offset and a more specific type such as
                    // ArcDuplicateEntryException.
                    firstFailure ??= error;
                }
            }
        }

        // Rethrown unchanged rather than wrapped. The archive's own diagnosis is what a caller
        // needs, and wrapping it in a "no layout matched" message would discard both the offset
        // and a more specific type such as ArcDuplicateEntryException - so a duplicate-name
        // archive would come back as a plain format error, which is a regression in a reader
        // that reported the duplicate precisely before layout detection existed. The first
        // attempt is the one to keep: it comes from the layout the file most resembles.
        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(firstFailure!).Throw();
        throw firstFailure!; // unreachable; keeps the compiler satisfied about the return path
    }

    public ArcArchive Read(string? sourceName = null)
    {
        if (_source.Length == HeaderLength && ReadUInt32(0, ArcByteOrder.LittleEndian) == 0)
            return new ArcArchive(sourceName, HeaderLength, new ArcHeader(0), [], _byteOrder, _tablePosition);

        if (_autoDetect)
        {
            // DetectLayout constructs readers that do not auto-detect, so this does not recurse.
            ArcFileLayout detected = DetectLayout(_source, _allowUnsortedEntries);
            _byteOrder = detected.ByteOrder;
            _tablePosition = detected.TablePosition;
        }

        long length = _source.Length;

        if (length == 0)
            return new ArcArchive(sourceName, length, new ArcHeader(0), [], _byteOrder, _tablePosition);

        if (length < HeaderLength)
            throw new ArcFormatException(0,
                $"An archive needs at least a {HeaderLength}-byte header but this one is {length} byte(s) long. Leading bytes: {LeadingBytesHex(0, (int)length)}");

        // Always little-endian, on every platform including the two whose tables are not. The
        // console builds wrote this dword through shared code, which is the only reason a
        // big-endian file is still readable at all.
        uint tableOffset = ReadUInt32(0, ArcByteOrder.LittleEndian);

        if (tableOffset < HeaderLength || tableOffset > length - sizeof(int))
            throw new ArcFormatException(0,
                $"Header table offset {tableOffset} does not leave room for a 4-byte entry count inside a {length}-byte archive. Leading bytes: {LeadingBytesHex(0, HeaderLength)}");

        uint rawCount = ReadUInt32(tableOffset, _byteOrder);
        if (rawCount > int.MaxValue)
            throw new ArcFormatException(tableOffset, $"Entry count {rawCount} does not fit in a 32-bit signed integer.");

        // The records begin after the count, and that sum must be computed in long:
        // tableOffset is a uint, so adding sizeof(int) to it as uint arithmetic wraps at
        // 2^32, which both disables the guard below and mis-positions the table parse.
        long tableStart = (long)tableOffset + sizeof(int);

        // Never size an allocation from an untrusted count. Every record needs at least
        // MinimumRecordLength bytes, so a count the archive cannot physically hold is
        // malformed regardless of what the bytes after the count go on to claim. This is also
        // what rejects a byte-swapped count: reading 2 little-endian entries as big-endian gives
        // 33,554,432, which no archive of this size can hold.
        long minimumRecordBytes = (long)rawCount * MinimumRecordLength;
        if (tableStart + minimumRecordBytes > length)
            throw new ArcFormatException(tableStart,
                $"Entry count {rawCount} needs at least {minimumRecordBytes} bytes of record data but only {length - tableStart} remain in the archive.");

        var entries = new ArcEntry[rawCount];
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        long position = tableStart;

        for (int index = 0; index < entries.Length; index++)
        {
            if (position + MinimumRecordLength > length)
                throw new ArcFormatException(position,
                    $"Entry {index} needs {MinimumRecordLength} bytes of fixed fields but only {length - position} remain.");

            long recordStart = position;
            uint storedCrc = ReadUInt32(position, _byteOrder);
            uint rawOffset = ReadUInt32(position + 4, _byteOrder);
            uint rawSize = ReadUInt32(position + 8, _byteOrder);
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

            long storedTimestamp = ReadInt64(position, _byteOrder);
            position += sizeof(long);

            if (!seenNames.Add(name))
                throw new ArcDuplicateEntryException(recordStart, name,
                    $"Entry {index} repeats the name '{name}', which already appears earlier in the table.");

            entries[index] = new ArcEntry(name, entryOffset, entrySize, storedCrc, storedTimestamp);
        }

        // The payload region is only known now. With the table at the end it ends at tableOffset,
        // which was known from the first field; with the table at the front it begins where the
        // records stopped, which is only true once every record has been read. Deferring the
        // region checks to here is what lets one code path serve both layouts.
        long payloadStart = _tablePosition == ArcTablePosition.AfterPayloads ? HeaderLength : position;
        long payloadEnd = _tablePosition == ArcTablePosition.AfterPayloads ? tableOffset : length;
        long previousEnd = payloadStart;

        for (int index = 0; index < entries.Length; index++)
        {
            ArcEntry entry = entries[index];

            // entryOffset/entrySize are non-negative by construction: the raw values were
            // rejected above unless they fit a signed int32.
            if (entry.Offset < payloadStart)
                throw new ArcFormatException(0, _tablePosition == ArcTablePosition.AfterPayloads
                    ? $"Entry {index} '{entry.Name}' offset {entry.Offset} points inside the {HeaderLength}-byte header."
                    : $"Entry {index} '{entry.Name}' offset {entry.Offset} points inside the {payloadStart}-byte region that holds the entry table.");
            if (entry.Offset > payloadEnd || (long)entry.Offset + entry.Size > payloadEnd)
                throw new ArcFormatException(0,
                    $"Entry {index} '{entry.Name}' occupies [{entry.Offset}, {(long)entry.Offset + entry.Size}) which leaves the payload region [{payloadStart}, {payloadEnd}).");
            if (!_allowUnsortedEntries && entry.Offset < previousEnd)
                throw new ArcFormatException(0,
                    $"Entry {index} '{entry.Name}' offset {entry.Offset} is out of order: the previous entry ends at {previousEnd}, so this record overlaps it or sits before it.");

            previousEnd = (long)entry.Offset + entry.Size;
        }

        if (_allowUnsortedEntries)
        {
            // Prototype indexes can list replacements near the end of the payload region
            // ahead of older entries. Check physical ranges without reordering the index.
            previousEnd = payloadStart;
            foreach (ArcEntry entry in entries.Where(entry => entry.Size > 0).OrderBy(entry => entry.Offset))
            {
                if (entry.Offset < previousEnd)
                    throw new ArcFormatException(0,
                        $"Entry '{entry.Name}' at {entry.Offset} overlaps a payload ending at {previousEnd}.");
                previousEnd = entry.Offset + entry.Size;
            }
        }

        return new ArcArchive(sourceName, length, new ArcHeader(tableOffset), entries, _byteOrder, _tablePosition);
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

    private uint ReadUInt32(long position, ArcByteOrder order)
    {
        Span<byte> buffer = stackalloc byte[4];
        _source.Position = position;
        _source.ReadExactly(buffer);
        return order == ArcByteOrder.LittleEndian
            ? BinaryPrimitives.ReadUInt32LittleEndian(buffer)
            : BinaryPrimitives.ReadUInt32BigEndian(buffer);
    }

    private long ReadInt64(long position, ArcByteOrder order)
    {
        Span<byte> buffer = stackalloc byte[8];
        _source.Position = position;
        _source.ReadExactly(buffer);
        return order == ArcByteOrder.LittleEndian
            ? BinaryPrimitives.ReadInt64LittleEndian(buffer)
            : BinaryPrimitives.ReadInt64BigEndian(buffer);
    }

    private string LeadingBytesHex(long position, int count)
    {
        var buffer = new byte[count];
        _source.Position = position;
        return Convert.ToHexString(buffer, 0, _source.Read(buffer));
    }
}
