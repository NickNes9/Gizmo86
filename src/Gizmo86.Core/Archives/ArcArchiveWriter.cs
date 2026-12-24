using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Archives;

public static class ArcArchiveWriter
{
    // Contract for openPayload: the stream it returns must contain exactly Size bytes of
    // that entry's payload, and nothing else. Both halves of that are the caller's to
    // guarantee -- a stream positioned mid-buffer, or one carrying the next entry's bytes
    // behind the payload, fails the length check or trips the over-long lookahead.
    //
    // Contract for destination: it must be positioned at 0. Write is streaming and never
    // reads the destination's position, so it cannot check this, and appending to a
    // non-empty stream produces a corrupt file with no error. Write to a fresh file, or
    // truncate first.
    public static ArcLayout Write(
        Stream destination,
        IReadOnlyList<ArcWriteEntry> entries,
        int blockSize,
        Func<string, Stream> openPayload)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(openPayload);
        if (!destination.CanWrite)
            throw new ArgumentException("The destination stream must be writable.", nameof(destination));

        // Validated and laid out before a single byte is written, so invalid metadata cannot
        // leave a half-written archive behind. A payload that disagrees with its own table
        // size is a different case and is only detectable mid-copy, so it can: the
        // destination holds a header and a partial payload with no table, which the reader
        // rejects rather than misreads. Writing over an existing .arc is Task 4's problem.
        ArcLayout layout = ArcArchiveLayout.Compute(entries, blockSize);
        if (entries.Count == 0)
            return layout;

        // One copy buffer for the whole archive. Allocated per entry it is 64 KiB zeroed
        // once per entry, and the cost is driven by the entry count alone: scripts.arc's
        // 3,584 entries would spend 224 MiB of Gen0 traffic zeroing buffers, whatever its
        // payloads happen to weigh. The file itself is 1,452,829 bytes.
        byte[] buffer = new byte[64 * 1024];

        // The table offset is known from the sizes alone, so the header is written first
        // and the destination is never required to be seekable. `position` is tracked
        // here rather than read from the stream, which cannot report one.
        WriteUInt32(destination, (uint)layout.TableOffset);
        long position = 4;

        for (int index = 0; index < entries.Count; index++)
        {
            ArcWriteEntry entry = entries[index];
            long offset = layout.Entries[index].Offset;

            // Zero padding up to the aligned start. Measured across all 825,102 padding
            // bytes in the four padded archives, every one of them is zero.
            WriteZeros(destination, offset - position);
            position = offset;

            // Deliberately not disposed: openPayload's streams belong to the caller, and
            // the parity harness hands back reader-backed views over a stream it owns.
            Stream? payload = openPayload(entry.Name);
            if (payload is null)
                throw new ArgumentException($"openPayload returned null for entry '{entry.Name}'.", nameof(openPayload));
            if (!payload.CanRead)
                throw new ArgumentException($"openPayload returned an unreadable stream for entry '{entry.Name}'.", nameof(openPayload));

            CopyPayload(payload, destination, entry, buffer);
            position += entry.Size;
        }

        // No trailing padding: in all fifteen populated containers the table begins at the
        // exact end of the last payload.
        WriteTable(destination, entries, layout);
        return layout;
    }

    private static void WriteTable(Stream destination, IReadOnlyList<ArcWriteEntry> entries, ArcLayout layout)
    {
        WriteUInt32(destination, (uint)entries.Count);

        for (int index = 0; index < entries.Count; index++)
        {
            ArcWriteEntry entry = entries[index];
            ArcLayoutEntry placement = layout.Entries[index];

            // Field order is crc, offset, size, then the NUL-terminated name, then a
            // trailing int64 timestamp. Getting this order wrong yields a file the reader
            // rejects, which is why the reader's order is mirrored literally here.
            WriteUInt32(destination, entry.StoredCrc);
            WriteUInt32(destination, (uint)placement.Offset);
            WriteUInt32(destination, (uint)placement.Size);
            destination.Write(Encoding.ASCII.GetBytes(entry.Name));
            destination.WriteByte(0);
            WriteInt64(destination, entry.StoredTimestamp);
        }
    }

    // Copies exactly the declared size and refuses a payload that is longer or shorter.
    // The layout has already reserved this many bytes, so a mismatch would push every
    // following offset out of step with the table and the parity gate would report a
    // difference hundreds of megabytes from its cause.
    //
    // `buffer` is owned by Write and shared across entries, which is safe only because
    // Stream.Write is synchronous: the bytes are consumed before this method returns, so
    // nothing can read the buffer again. Write's per-entry loop must therefore stay
    // sequential -- parallelising it, or switching to CopyToAsync or a pooled rental, puts
    // two callers on one buffer and corrupts the output nondeterministically.
    private static void CopyPayload(Stream source, Stream destination, ArcWriteEntry entry, byte[] buffer)
    {
        long copied = 0;

        while (copied < entry.Size)
        {
            int wanted = (int)Math.Min(buffer.Length, entry.Size - copied);
            int read = source.Read(buffer, 0, wanted);
            if (read <= 0)
                // A literal, not nameof: CopyPayload has no openPayload parameter to bind
                // to. It names the real parameter of Write, so a reader can correlate it
                // with the call site even though the messages above do not repeat it.
                throw new ArgumentException(
                    $"Entry '{entry.Name}' declares {entry.Size} byte(s) but its payload ended after {copied}.",
                    "openPayload");

            destination.Write(buffer, 0, read);
            copied += read;
        }

        // One byte of lookahead: without it a payload longer than the table says is
        // silently truncated instead of reported. This reads from whatever the caller
        // returned, so it is only meaningful when that stream's remaining length is
        // exactly Size -- which is what Write's contract requires. Against a stream with
        // trailing bytes it fails closed rather than writing a wrong archive.
        if (source.Read(buffer, 0, 1) > 0)
            throw new ArgumentException(
                $"Entry '{entry.Name}' declares {entry.Size} byte(s) but its payload is longer.",
                "openPayload");
    }

    private static void WriteZeros(Stream destination, long count)
    {
        // Written in chunks rather than one allocation sized to the whole gap, which for
        // a 4096-byte block size would be a wasteful buffer per entry.
        Span<byte> zeros = stackalloc byte[1024];
        zeros.Clear();
        while (count > 0)
        {
            int chunk = (int)Math.Min(zeros.Length, count);
            destination.Write(zeros[..chunk]);
            count -= chunk;
        }
    }

    private static void WriteUInt32(Stream destination, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        destination.Write(buffer);
    }

    private static void WriteInt64(Stream destination, long value)
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
        destination.Write(buffer);
    }
}
