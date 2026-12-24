using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Archives;

/// <summary>Read-only file catalog for 2048-byte-sector ISO and original Xbox disc images.</summary>
public static class DiscFileCatalog
{
    const int SectorSize = 2048;
    const int MaximumEntries = 100_000;
    const int MaximumDirectoryBytes = 16 * 1024 * 1024;

    public static IReadOnlyList<ArcEntry> Read(Stream source, CancellationToken token = default)
    {
        var files = new List<ArcEntry>();
        var visited = new HashSet<long>();
        var descriptor = new byte[SectorSize];
        int entries = 0;

        if (source.Length >= 33L * SectorSize)
        {
            source.Position = 32L * SectorSize;
            source.ReadExactly(descriptor);
            if (descriptor.AsSpan(0, 20).SequenceEqual("MICROSOFT*XBOX*MEDIA"u8))
            {
                ReadXbox(U32(descriptor, 20), U32(descriptor, 24), "", 0);
                return files;
            }
        }

        for (int sector = 16; sector < 64 && (sector + 1L) * SectorSize <= source.Length; sector++)
        {
            source.Position = sector * (long)SectorSize;
            source.ReadExactly(descriptor);
            if (!descriptor.AsSpan(1, 5).SequenceEqual("CD001"u8) || descriptor[0] == 255) break;
            if (descriptor[0] != 1) continue;
            if (U16(descriptor, 128) != SectorSize)
                throw new InvalidDataException("This disc uses an unsupported ISO block size.");
            ReadIso(checked(U32(descriptor, 158) + descriptor[157]), U32(descriptor, 166), "", 0);
            return files;
        }

        throw new InvalidDataException("No supported 2048-byte-sector ISO or Xbox filesystem was found.");

        byte[] DirectoryData(uint sector, uint size, int depth)
        {
            long offset = sector * (long)SectorSize;
            if (size > MaximumDirectoryBytes || offset > source.Length - size || depth > 64)
                throw new InvalidDataException("Disc directory extent exceeds the supported bounds.");
            if (size == 0) return [];
            if (!visited.Add(offset))
                throw new InvalidDataException($"Disc directory extent at sector {sector} is repeated or cyclic.");
            var bytes = new byte[checked((int)size)];
            source.Position = offset;
            source.ReadExactly(bytes);
            return bytes;
        }

        string EntryPath(string prefix, ReadOnlySpan<byte> name, bool iso)
        {
            if (++entries > MaximumEntries) throw new InvalidDataException("Too many disc entries.");
            string part = Encoding.ASCII.GetString(name);
            int version = part.LastIndexOf(';');
            if (iso && version >= 0)
                part = part[..version];
            if (part.Length == 0 || part is "." or ".." || part.Any(char.IsControl) ||
                part.IndexOfAny(['/', '\\', ':']) >= 0)
                throw new InvalidDataException("The disc contains an invalid file name.");
            return prefix.Length == 0 ? part : prefix + "/" + part;
        }

        void AddFile(string path, uint sector, uint size)
        {
            long offset = sector * (long)SectorSize;
            if (offset > source.Length - size)
                throw new InvalidDataException("A disc file extends beyond the image.");
            files.Add(new(path, offset, size, 0, 0));
        }

        void ReadIso(uint sector, uint size, string prefix, int depth)
        {
            byte[] data = DirectoryData(sector, size, depth);
            for (int at = 0; at < data.Length;)
            {
                token.ThrowIfCancellationRequested();
                int length = data[at];
                if (length == 0)
                {
                    at = (at / SectorSize + 1) * SectorSize;
                    continue;
                }
                if (length < 34 || length > data.Length - at || length > SectorSize - at % SectorSize)
                    throw new InvalidDataException("Invalid ISO directory record.");
                var record = data.AsSpan(at, length);
                at += length;
                int nameLength = record[32];
                if (nameLength == 1 && record[33] is 0 or 1) continue;
                if (nameLength > length - 33 || (record[25] & 128) != 0 || record[26] != 0 || record[27] != 0)
                    throw new InvalidDataException("Unsupported ISO filename or fragmented file.");
                string path = EntryPath(prefix, record.Slice(33, nameLength), true);
                uint start = checked(U32(record, 2) + record[1]), bytes = U32(record, 10);
                if ((record[25] & 2) != 0) ReadIso(start, bytes, path, depth + 1);
                else AddFile(path, start, bytes);
            }
        }

        void ReadXbox(uint sector, uint size, string prefix, int depth)
        {
            byte[] data = DirectoryData(sector, size, depth);
            if (data.Length == 0) return;
            var pending = new Stack<int>();
            var seen = new HashSet<int>();
            pending.Push(0);
            while (pending.TryPop(out int at))
            {
                token.ThrowIfCancellationRequested();
                if (at > data.Length - 14 || !seen.Add(at))
                    throw new InvalidDataException("Invalid Xbox directory entry link.");
                var record = data.AsSpan(at);
                int nameLength = record[13];
                if (nameLength > record.Length - 14)
                    throw new InvalidDataException("Invalid Xbox directory name length.");
                string path = EntryPath(prefix, record.Slice(14, nameLength), false);
                uint start = U32(record, 4), bytes = U32(record, 8);
                if ((record[12] & 16) != 0) ReadXbox(start, bytes, path, depth + 1);
                else AddFile(path, start, bytes);
                int left = U16(record, 0), right = U16(record, 2);
                if (right != 0) pending.Push(right * 4);
                if (left != 0) pending.Push(left * 4);
            }
        }
    }

    static ushort U16(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
    static uint U32(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
}
