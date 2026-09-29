using System.Buffers.Binary;
using System.IO.Compression;

namespace Gizmo86.Core.Textures.Encoding;

// BCL-only 8-bit RGBA PNG writer (color type 6), the sibling of PpmWriter: lets a decoded
// texture be viewed/stored without pulling an image library into Core. The zlib stream comes
// from System.IO.Compression, so converting a decoded texture to PNG adds no package deps.
// Scanlines are adaptively filtered (0/1/2/3/4, best by sum-of-absolute-deltas) so flat
// game textures compress far better than an unfiltered image would; the TestPngReader in
// the test project decodes every one of those filters back to exact pixels.
public static class PngWriter
{
    public static void WritePng(string path, int width, int height, ReadOnlySpan<byte> rgba32)
    {
        ArgumentNullException.ThrowIfNull(path);
        // Validate before opening the file, not after: FileMode.Create truncates whatever is
        // at the path, so a rejected call must leave an existing file there untouched.
        ValidateArguments(width, height, rgba32);
        using var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        WritePng(output, width, height, rgba32);
    }

    public static void WritePng(Stream destination, int width, int height, ReadOnlySpan<byte> rgba32)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ValidateArguments(width, height, rgba32);

        int stride = checked(width * 4);
        int filteredHeight = checked(height * (stride + 1));
        var filtered = new byte[filteredHeight];
        var cursor = filtered.AsSpan();
        var previous = (ReadOnlySpan<byte>)[];
        // One scratch row, lifted out of the y-loop (and the stackalloc out of any loop,
        // which the CA2014 warning guards) so a wide image allocates a single buffer
        // instead of one per row. The filter score only looks at the current row.
        var scratch = new byte[stride];
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = rgba32.Slice(y * stride, stride);
            int best = BestFilter(row, previous, stride, scratch);
            cursor[0] = (byte)best;
            ApplyFilter(best, row, previous, cursor.Slice(1, stride));
            cursor = cursor.Slice(stride + 1);
            previous = row;
        }

        Span<byte> signature = stackalloc byte[8] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        destination.Write(signature);

        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr[4..], (uint)height);
        ihdr[8] = 8;  // bit depth
        ihdr[9] = 6;  // color type: truecolor-alpha
        ihdr[10] = 0; // compression: deflate/zlib
        ihdr[11] = 0; // filter method 0 (the adaptive per-row byte above is inside the IDAT)
        ihdr[12] = 0; // no interlace
        WriteChunk(destination, "IHDR", ihdr);

        using var compressed = new MemoryStream();
        // CompressionLevel.Optimal, not SmallestSize. SmallestSize measured 2.3x slower for
        // 1.07% smaller output over the 1,703 textures this tool exports, and PNG is written
        // here to be *read* - by the editor's preview pane and by a human in an image viewer -
        // not to be shipped as a compressed asset. Paying 2.3x the time for 1% is the wrong
        // trade for that purpose. The adaptive per-row filtering above does most of the size
        // work either way; the measurements behind this are in docs/formats/txfl.md.
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(filtered);
        // GetBuffer avoids the ToArray copy; the stream must be left open above for this.
        WriteChunk(destination, "IDAT", compressed.GetBuffer().AsSpan(0, (int)compressed.Length));

        WriteChunk(destination, "IEND", []);
    }

    // The in-memory form, for callers that need bytes rather than a file: the exporter hands
    // artifacts to the manifest as byte arrays, and slice 1's preview pane needs the same.
    public static byte[] Encode(int width, int height, ReadOnlySpan<byte> rgba32)
    {
        using var buffer = new MemoryStream();
        WritePng(buffer, width, height, rgba32);
        return buffer.ToArray();
    }

    private static void ValidateArguments(int width, int height, ReadOnlySpan<byte> rgba32)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(width <= 0 ? nameof(width) : nameof(height), width <= 0 ? width : height, "A PNG must be at least 1x1.");
        if (rgba32.Length != checked(width * height) * 4)
            throw new ArgumentException($"The RGBA buffer length {rgba32.Length} does not match {width}x{height}.", nameof(rgba32));
    }

    private static void WriteChunk(Stream stream, string kind, ReadOnlySpan<byte> data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
        stream.Write(length);

        Span<byte> kindBytes = stackalloc byte[4];
        System.Text.Encoding.ASCII.GetBytes(kind, kindBytes);

        // The CRC covers the chunk type and the data, not the length; continuing the same
        // running value over both keeps that true without concatenating the two buffers.
        uint running = Crc32Append(0xFFFFFFFF, kindBytes);
        running = Crc32Append(running, data);

        stream.Write(kindBytes);
        stream.Write(data);
        Span<byte> crcBuffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBuffer, running ^ 0xFFFFFFFF);
        stream.Write(crcBuffer);
    }

    private static int BestFilter(ReadOnlySpan<byte> row, ReadOnlySpan<byte> previous, int stride, Span<byte> scratch)
    {
        // Scores every filter on the current row and returns the one whose output has the
        // fewest set sign bits when treated as signed bytes (that is, deltas nearest zero).
        // Filter 0 (None) is always legal, so the loop defaults to it and can only improve.
        int best = 0;
        ulong bestScore = ulong.MaxValue;
        scratch = scratch[..stride];
        for (int filter = 0; filter < 5; filter++)
        {
            ApplyFilter(filter, row, previous, scratch);
            ulong score = 0;
            for (int i = 0; i < stride; i++)
                score += (ulong)Math.Abs((int)(sbyte)scratch[i]);
            if (score < bestScore)
            {
                bestScore = score;
                best = filter;
            }
        }
        return best;
    }

    private static void ApplyFilter(int filter, ReadOnlySpan<byte> row, ReadOnlySpan<byte> previous, Span<byte> target)
    {
        int stride = row.Length;
        switch (filter)
        {
            case 0: // None
                row.CopyTo(target);
                break;
            case 1: // Sub: raw minus left pixel
                for (int i = 0; i < stride; i++)
                    target[i] = (byte)(row[i] - (i >= 4 ? row[i - 4] : 0));
                break;
            case 2: // Up: raw minus pixel above
                for (int i = 0; i < stride; i++)
                    target[i] = (byte)(row[i] - (previous.Length > i ? previous[i] : 0));
                break;
            case 3: // Average: raw minus rounded mean of left and above
                for (int i = 0; i < stride; i++)
                {
                    int left = i >= 4 ? row[i - 4] : 0;
                    int up = previous.Length > i ? previous[i] : 0;
                    target[i] = (byte)(row[i] - ((left + up) >> 1));
                }
                break;
            case 4: // Paeth
                for (int i = 0; i < stride; i++)
                {
                    int left = i >= 4 ? row[i - 4] : 0;
                    int up = previous.Length > i ? previous[i] : 0;
                    int upLeft = i >= 4 && previous.Length > i - 4 ? previous[i - 4] : 0;
                    target[i] = (byte)(row[i] - Paeth(left, up, upLeft));
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(filter));
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static uint Crc32Append(uint running, ReadOnlySpan<byte> data)
    {
        uint value = running;
        foreach (byte item in data)
        {
            value ^= item;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? (value >> 1) ^ 0xEDB88320u : value >> 1;
        }
        return value;
    }
}