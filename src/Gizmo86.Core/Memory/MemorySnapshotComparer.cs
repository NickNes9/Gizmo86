using System.Buffers.Binary;
using System.IO.Compression;

namespace Gizmo86.Core.Memory;

public sealed record MemorySnapshotChange(ulong Address, string BeforeHex, string AfterHex);

public sealed record MemorySnapshotComparison(
    long ComparedBytes,
    long ChangedCells,
    long AddedBytes,
    long RemovedBytes,
    long OmittedChangeDetails,
    IReadOnlyList<MemorySnapshotChange> Changes);

/// <summary>Compares two saved process-memory captures by address, using bounded streaming reads.</summary>
public static class MemorySnapshotComparer
{
    private const int MaximumCellWidth = sizeof(uint);

    public static MemorySnapshotComparison Compare(
        MemoryWatchSnapshot before,
        MemoryWatchSnapshot after,
        int maximumDetails = 5000)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (maximumDetails is < 0 or > 100_000)
            throw new ArgumentOutOfRangeException(nameof(maximumDetails));
        if (!File.Exists(before.SnapshotFile))
            throw new FileNotFoundException("The earlier memory snapshot is missing.", before.SnapshotFile);
        if (!File.Exists(after.SnapshotFile))
            throw new FileNotFoundException("The later memory snapshot is missing.", after.SnapshotFile);

        using var earlier = new SnapshotReader(before.SnapshotFile);
        using var later = new SnapshotReader(after.SnapshotFile);
        SnapshotRange? left = earlier.ReadNext();
        SnapshotRange? right = later.ReadNext();
        long comparedBytes = 0;
        long changedCells = 0;
        long addedBytes = 0;
        long removedBytes = 0;
        long omitted = 0;
        var changes = new List<MemorySnapshotChange>(Math.Min(maximumDetails, 1024));

        while (left is not null || right is not null)
        {
            if (left is null)
            {
                addedBytes += right!.RemainingLength;
                right = later.ReadNext();
                continue;
            }
            if (right is null)
            {
                removedBytes += left.RemainingLength;
                left = earlier.ReadNext();
                continue;
            }

            if (left.EndAddress <= right.Address)
            {
                removedBytes += left.RemainingLength;
                left = earlier.ReadNext();
                continue;
            }
            if (right.EndAddress <= left.Address)
            {
                addedBytes += right.RemainingLength;
                right = later.ReadNext();
                continue;
            }

            if (left.Address < right.Address)
            {
                int gap = checked((int)(right.Address - left.Address));
                removedBytes += gap;
                left.Consume(gap);
                continue;
            }
            if (right.Address < left.Address)
            {
                int gap = checked((int)(left.Address - right.Address));
                addedBytes += gap;
                right.Consume(gap);
                continue;
            }

            ulong overlapEnd = Math.Min(left.EndAddress, right.EndAddress);
            int overlapLength = checked((int)(overlapEnd - left.Address));
            comparedBytes += overlapLength;
            for (int offset = 0; offset < overlapLength; offset += MaximumCellWidth)
            {
                int width = Math.Min(MaximumCellWidth, overlapLength - offset);
                ReadOnlySpan<byte> oldCell = left.Bytes.AsSpan(left.Offset + offset, width);
                ReadOnlySpan<byte> newCell = right.Bytes.AsSpan(right.Offset + offset, width);
                if (oldCell.SequenceEqual(newCell))
                    continue;

                changedCells++;
                if (changes.Count < maximumDetails)
                {
                    changes.Add(new MemorySnapshotChange(left.Address + (uint)offset,
                        Convert.ToHexString(oldCell), Convert.ToHexString(newCell)));
                }
                else
                {
                    omitted++;
                }
            }

            left.Consume(overlapLength);
            right.Consume(overlapLength);
            if (left.RemainingLength == 0)
                left = earlier.ReadNext();
            if (right.RemainingLength == 0)
                right = later.ReadNext();
        }

        return new MemorySnapshotComparison(comparedBytes, changedCells, addedBytes, removedBytes, omitted, changes);
    }

    private sealed class SnapshotReader : IDisposable
    {
        private readonly BinaryReader _reader;

        public SnapshotReader(string path)
        {
            var file = File.OpenRead(path);
            try
            {
                _reader = new BinaryReader(new GZipStream(file, CompressionMode.Decompress), System.Text.Encoding.UTF8);
            }
            catch
            {
                file.Dispose();
                throw;
            }
        }

        public SnapshotRange? ReadNext()
        {
            int first = _reader.BaseStream.ReadByte();
            if (first < 0)
                return null;

            byte[] addressTail = _reader.ReadBytes(sizeof(ulong) - 1);
            if (addressTail.Length != sizeof(ulong) - 1)
                throw new InvalidDataException("A memory snapshot ended inside an address header.");
            Span<byte> addressBytes = stackalloc byte[sizeof(ulong)];
            addressBytes[0] = (byte)first;
            addressTail.CopyTo(addressBytes[1..]);
            ulong address = BinaryPrimitives.ReadUInt64LittleEndian(addressBytes);
            uint length = _reader.ReadUInt32();
            if (length == 0 || length > 64 * 1024)
                throw new InvalidDataException($"A memory snapshot contains an invalid block length ({length}).");
            byte[] bytes = _reader.ReadBytes(checked((int)length));
            if (bytes.Length != length)
                throw new InvalidDataException("A memory snapshot ended inside a data block.");
            return new SnapshotRange(address, bytes);
        }

        public void Dispose() => _reader.Dispose();
    }

    private sealed class SnapshotRange(ulong address, byte[] bytes)
    {
        public ulong Address { get; private set; } = address;
        public byte[] Bytes { get; } = bytes;
        public int Offset { get; private set; }
        public int RemainingLength { get; private set; } = bytes.Length;
        public ulong EndAddress => Address + (uint)RemainingLength;

        public void Consume(int count)
        {
            if (count < 0 || count > RemainingLength)
                throw new ArgumentOutOfRangeException(nameof(count));
            Address += (uint)count;
            Offset += count;
            RemainingLength -= count;
        }
    }
}
