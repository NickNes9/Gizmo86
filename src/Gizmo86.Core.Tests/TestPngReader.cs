using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Gizmo86.Core.Tests;

// Minimal BCL-only PNG decoder for 8-bit RGB (color type 2) and RGBA (color type 6),
// used to pixel-diff against the reference converter's PNG without any image library.
internal static class TestPngReader
{
    public static (int Width, int Height, byte[] Rgba) Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 24 || bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47 ||
            bytes[4] != 0x0D || bytes[5] != 0x0A || bytes[6] != 0x1A || bytes[7] != 0x0A)
            throw new InvalidDataException("Not a PNG file.");

        int width = 0, height = 0, bitDepth = 0, colorType = 0;
        var idat = new List<byte>();
        int position = 8;

        while (position < bytes.Length)
        {
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(position));
            string kind = Encoding.ASCII.GetString(bytes, position + 4, 4);
            int dataStart = position + 8;
            switch (kind)
            {
                case "IHDR":
                    width = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(dataStart));
                    height = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(dataStart + 4));
                    bitDepth = bytes[dataStart + 8];
                    colorType = bytes[dataStart + 9];
                    break;
                case "IDAT":
                    idat.AddRange(bytes.Skip(dataStart).Take(length));
                    break;
            }
            position = dataStart + length + 4; // the 4 bytes after the chunk data are its CRC: this step only works while length check correct
        }

        if (width == 0 || height == 0)
            throw new InvalidDataException("PNG missing IHDR dimensions.");
        if ((colorType != 2 && colorType != 6) || bitDepth != 8)
            throw new NotSupportedException($"Unsupported PNG: bit depth {bitDepth}, color type {colorType}.");

        using var ms = new MemoryStream(idat.ToArray());
        using var zlib = new ZLibStream(ms, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zlib.CopyTo(raw);
        byte[] unfiltered = raw.ToArray();

        int channels = colorType == 6 ? 4 : 3;
        int stride = width * channels;
        var scanlines = new List<byte[]>();
        for (int y = 0; y < height; y++)
        {
            int filter = unfiltered[y * (1 + stride)];
            var row = unfiltered.AsSpan(y * (1 + stride) + 1, stride).ToArray();
            var previous = scanlines.Count > 0 ? scanlines[^1] : null;
            scanlines.Add(Unfilter(filter, row, previous, stride, channels));
        }

        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            var row = scanlines[y];
            for (int x = 0; x < width; x++)
            {
                int src = x * channels;
                int dst = (y * width + x) * 4;
                rgba[dst + 0] = row[src + 0];
                rgba[dst + 1] = row[src + 1];
                rgba[dst + 2] = row[src + 2];
                rgba[dst + 3] = channels == 4 ? row[src + 3] : (byte)255;
            }
        }
        return (width, height, rgba);
    }

    private static byte[] Unfilter(int filter, byte[] row, byte[]? previous, int stride, int channels)
    {
        var result = new byte[stride];
        for (int i = 0; i < stride; i++)
        {
            int left = i >= channels ? result[i - channels] : 0;
            int up = previous is null ? 0 : previous[i];
            int upLeft = previous is not null && i >= channels ? previous[i - channels] : 0;
            int value = filter switch
            {
                0 => row[i],
                1 => row[i] + left,
                2 => row[i] + up,
                3 => row[i] + ((left + up) / 2),
                4 => row[i] + Paeth(left, up, upLeft),
                _ => throw new NotSupportedException($"Unsupported PNG filter {filter}."),
            };
            result[i] = (byte)(value & 0xFF);
        }
        return result;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return (pa <= pb && pa <= pc) ? a : (pb <= pc ? b : c);
    }
}
