using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Indexing;

// Reads data\index.ind, the game's asset manifest.
//
// The file is a header of offsets followed by one block per category:
//
//     uint32  pairTableDwords          always 2 * the category count
//     uint32  nameOffset   } 16 pairs for the shipped file, each
//     uint32  sectionOffset} describing one category's name block and its section
//     uint32  declaredLength            the file's own total length
//     ... then, per category, in pair-table order:
//     char[]  name                     NUL-terminated, padded to a 4-byte boundary
//     uint32  entryCount
//     uint32  storedCrc[entryCount]     each entry's CRC32, in archive order
//     uint32  offset[entryCount]        } one interleaved pair per entry, in the same
//     uint32  size[entryCount]          } order as the CRCs above
//
// The two per-entry blocks are what make this a manifest and not a table: stored CRC, offset
// and size, for every entry in the game, so an archive can be checked against it without
// hashing a payload or reading a name. Reading the CRCs and the offset/size pairs as one
// interleaved array of triples happens to produce the same 12 bytes per entry, so a reader
// that does that is indistinguishable from this one on a file whose blocks are laid out that
// way - but the block split is what the real file has, and a 12-byte triple read against
// sorted-looking CRC data produces confident nonsense rather than an error.
//
// The category count is not fixed, so nothing here assumes sixteen. Nor does the reader
// require the sections to tile the file: the pair table stores both offsets, and a section is
// read from where the table says it is, which is what makes a reordered category parse
// correctly instead of silently reporting the neighbouring one's entries. The shipped file
// does tile exactly - each section ends where the next name begins, and the last ends at
// declaredLength - and LiveAssetIndexTests pins that, because it is a property of this build
// of the game rather than a requirement the format states.
public sealed class AssetIndexReader
{
    public const int PairTableOffset = 4;

    public const int MinimumLength = 8;

    public const int MaximumNameLength = 1024;

    private const int FieldLength = sizeof(int);
    private const int PairLength = 2 * FieldLength;
    private const int EntryLength = 3 * FieldLength;

    private readonly Stream _source;
    private readonly bool _autoDetect;
    private AssetIndexByteOrder _byteOrder;

    // Detects the byte order. This is the default because the collection this tool reads holds
    // four platforms' data side by side, and an index is only half as useful as the archives it
    // describes, so a caller should not have to know which console wrote it.
    public AssetIndexReader(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("The source stream must be readable and seekable.", nameof(source));

        _source = source;
        _autoDetect = true;
        _byteOrder = AssetIndexByteOrder.LittleEndian;
    }

    // Reads the byte order the caller already knows, for a bulk sweep that has established the
    // platform once and does not want a second speculative parse per file.
    public AssetIndexReader(Stream source, AssetIndexByteOrder byteOrder)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("The source stream must be readable and seekable.", nameof(source));

        _source = source;
        _autoDetect = false;
        _byteOrder = byteOrder;
    }

    // An index states its own total length, so byte order is settled by a fact rather than a
    // guess: the correct reading gives an even pair-table count whose declared length equals the
    // file length. Reading a big-endian file little-endian gives 536,870,912 for the pair-table
    // count, which is neither even-length nor remotely the file size.
    public static AssetIndexByteOrder DetectByteOrder(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        long length = source.Length;

        if (length < MinimumLength)
            return AssetIndexByteOrder.LittleEndian; // Read reports the short file properly

        foreach (AssetIndexByteOrder order in new[] { AssetIndexByteOrder.LittleEndian, AssetIndexByteOrder.BigEndian })
        {
            Span<byte> buffer = stackalloc byte[4];
            source.Position = 0;
            source.ReadExactly(buffer);
            uint pairTableDwords = order == AssetIndexByteOrder.LittleEndian
                ? BinaryPrimitives.ReadUInt32LittleEndian(buffer)
                : BinaryPrimitives.ReadUInt32BigEndian(buffer);

            if (pairTableDwords == 0 || pairTableDwords > 4096 || (pairTableDwords % 2) != 0)
                continue;

            long declaredOffset = PairTableOffset + ((long)pairTableDwords * 4);
            if (declaredOffset + 4 > length)
                continue;

            source.Position = declaredOffset;
            source.ReadExactly(buffer);
            uint declared = order == AssetIndexByteOrder.LittleEndian
                ? BinaryPrimitives.ReadUInt32LittleEndian(buffer)
                : BinaryPrimitives.ReadUInt32BigEndian(buffer);

            if (declared == length)
                return order;
        }

        // No reading is self-consistent, which usually means a corrupt declared length rather
        // than an exotic byte order. Little-endian is returned so the caller reaches its own
        // declared-length check and gets a message about that field instead of about detection.
        return AssetIndexByteOrder.LittleEndian;
    }

    public AssetIndex Read(string? sourceName = null)
    {
        long length = _source.Length;

        // A zero-byte file is treated as an empty index rather than a truncated one, which is the
        // same choice ArcArchiveReader makes for a zero-byte archive: this is a data directory
        // that may legitimately hold a placeholder, and refusing it would make the manifest
        // unreadable for an install that is otherwise fine.
        if (length == 0)
            return new AssetIndex(sourceName, length, [], _byteOrder);

        // Checked before detection, which reads four bytes unconditionally: a 1-3 byte file has
        // to be reported as too short, not as an unexpected end of stream from inside detection.
        if (length < MinimumLength)
            throw new AssetIndexFormatException(0,
                $"An index needs at least an {MinimumLength}-byte header but this one is {length} byte(s) long.");

        if (_autoDetect)
        {
            // DetectByteOrder does not construct a reader, so this does not recurse.
            _byteOrder = DetectByteOrder(_source);
        }

        uint pairTableDwords = ReadUInt32(0);

        if ((pairTableDwords % 2) != 0)
            throw new AssetIndexFormatException(0,
                $"The header declares a {pairTableDwords}-dword pair table, which cannot describe whole (name offset, section offset) pairs.");

        long pairCount = pairTableDwords / 2;

        // Every sum from here on is long arithmetic. pairTableDwords is a uint, so multiplying
        // it by four in uint wraps for a value past 1073741823 and yields a declaredLength
        // offset inside a file that cannot possibly be that long - which is exactly the shape of
        // input the checks below are meant to refuse.
        long declaredLengthOffset = PairTableOffset + ((long)pairTableDwords * FieldLength);
        long headerLength = declaredLengthOffset + FieldLength;

        if (headerLength > length)
            throw new AssetIndexFormatException(0,
                $"The header declares a {pairTableDwords}-dword pair table, which needs {headerLength} bytes and does not fit in a {length}-byte index.");

        uint declaredLength = ReadUInt32(declaredLengthOffset);
        if (declaredLength != length)
            throw new AssetIndexFormatException(declaredLengthOffset,
                $"The index declares a total length of {declaredLength} but the file is {length} bytes long.");

        var categories = new AssetIndexCategory[pairCount];
        var seenNames = new HashSet<string>(StringComparer.Ordinal);

        for (long pair = 0; pair < pairCount; pair++)
        {
            long pairOffset = PairTableOffset + (pair * PairLength);
            long nameOffset = ReadUInt32(pairOffset);
            long sectionOffset = ReadUInt32(pairOffset + FieldLength);

            // Both bounds are checked before either block is read, so a corrupt table cannot
            // steer a read outside the file. The name floor is the end of the header because a
            // name block stored inside the pair table would make the table describe itself.
            if (nameOffset < headerLength || nameOffset >= length)
                throw new AssetIndexFormatException(pairOffset,
                    $"Category {pair} has name offset {nameOffset}, which is outside the [{headerLength}, {length}) region that holds the name blocks.");

            if (sectionOffset < headerLength || sectionOffset > length - FieldLength)
                throw new AssetIndexFormatException(pairOffset + FieldLength,
                    $"Category {pair} has section offset {sectionOffset}, which leaves no room for a 4-byte entry count inside a {length}-byte index.");

            string name = ReadName(nameOffset, pair);
            ValidateName(name, nameOffset, pair);

            if (sectionOffset < nameOffset + name.Length + 1)
                throw new AssetIndexFormatException(pairOffset + FieldLength,
                    $"Category {pair} '{name}' has section offset {sectionOffset}, which overlaps its own name block at [{nameOffset}, {nameOffset + name.Length + 1}).");

            if (!seenNames.Add(name))
                throw new AssetIndexDuplicateCategoryException(nameOffset, name,
                    $"Category {pair} repeats the name '{name}', which already appears earlier in the pair table.");

            categories[pair] = new AssetIndexCategory(name, ReadSection(sectionOffset, name, pair, length));
        }

        return new AssetIndex(sourceName, length, categories, _byteOrder);
    }

    private AssetIndexEntry[] ReadSection(long sectionOffset, string name, long pair, long length)
    {
        uint rawCount = ReadUInt32(sectionOffset);

        if (rawCount > int.MaxValue)
            throw new AssetIndexFormatException(sectionOffset,
                $"Category {pair} '{name}' has entry count {rawCount}, which does not fit in a 32-bit signed integer.");

        long count = rawCount;
        long crcBlock = sectionOffset + FieldLength;
        long offsetBlock = crcBlock + (count * FieldLength);
        long sectionEnd = offsetBlock + (count * (2 * FieldLength));

        // The count is the one field in this format that a corrupt or hostile file can make
        // arbitrarily large, so it is bounded by the file rather than trusted. Each entry costs
        // four bytes of CRC and eight of offset and size, and the whole sum is computed in long:
        // in uint it wraps past 357913941 entries and lands this check on an offset inside the
        // file, which is precisely how a 12-byte allocation of untrusted length gets reached.
        if (sectionEnd > length)
            throw new AssetIndexFormatException(sectionOffset,
                $"Category {pair} '{name}' has entry count {rawCount}, which needs {count * EntryLength} bytes of entry data but only {length - crcBlock} remain in the index.");

        // Two passes over the same array rather than one interleaved read: the CRCs and the
        // offset/size pairs are separate blocks on disk, and reading them as one interleaved
        // 12-byte triple per entry would produce plausible-looking nonsense on any file whose
        // entry count is not a multiple of three. See the type comment for what that costs.
        var entries = new AssetIndexEntry[count];
        for (long position = 0; position < count; position++)
            entries[position] = new AssetIndexEntry(ReadUInt32(crcBlock + (position * FieldLength)), 0, 0);

        for (long position = 0; position < count; position++)
        {
            long record = offsetBlock + (position * (2 * FieldLength));
            entries[position] = entries[position] with
            {
                Offset = ReadUInt32(record),
                Size = ReadUInt32(record + FieldLength),
            };
        }

        return entries;
    }

    private string ReadName(long position, long pair)
    {
        // Bounded by MaximumNameLength, the same bound the arc reader uses and the reason this
        // buffer is stackalloc'd at a fixed size: an untrusted file must not be able to grow it.
        Span<byte> name = stackalloc byte[MaximumNameLength];
        int count = 0;

        _source.Position = position;

        while (count < MaximumNameLength)
        {
            int value = _source.ReadByte();
            if (value < 0)
                throw new AssetIndexFormatException(position,
                    $"Category {pair} name runs to the end of the file without a NUL terminator.");
            if (value == 0)
                return Encoding.ASCII.GetString(name[..count]);

            // Rejected before decoding, not after: Encoding.ASCII silently maps a byte above
            // 0x7F to '?', so a printable-character check downstream would pass a mangled name
            // and hand the caller a category it cannot look up.
            if (value > 0x7E)
                throw new AssetIndexFormatException(position,
                    $"Category {pair} name contains a non-ASCII byte 0x{value:X2}.");

            name[count++] = (byte)value;
        }

        throw new AssetIndexFormatException(position,
            $"Category {pair} name is not NUL-terminated within {MaximumNameLength} bytes.");
    }

    private static void ValidateName(string name, long position, long pair)
    {
        if (name.Length == 0)
            throw new AssetIndexFormatException(position, $"Category {pair} has an empty name.");

        foreach (char character in name)
        {
            if (character > 0x7E || character < 0x20)
                throw new AssetIndexFormatException(position,
                    $"Category {pair} name contains a non-printable or non-ASCII character (U+{(int)character:X4}).");
        }
    }

    private uint ReadUInt32(long position)
    {
        Span<byte> buffer = stackalloc byte[4];
        _source.Position = position;
        _source.ReadExactly(buffer);
        return _byteOrder == AssetIndexByteOrder.LittleEndian
            ? BinaryPrimitives.ReadUInt32LittleEndian(buffer)
            : BinaryPrimitives.ReadUInt32BigEndian(buffer);
    }
}
