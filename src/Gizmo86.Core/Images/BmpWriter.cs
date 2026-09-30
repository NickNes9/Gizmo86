using System.Buffers.Binary;

namespace Gizmo86.Core.Images;

public static class BmpWriter
{
    public const int FileHeaderLength = 14;
    public const int InfoHeaderLength = 40;
    public const int PixelOffset = FileHeaderLength + InfoHeaderLength;

    // Every row of a bitmap starts on a four-byte boundary, so a row of width*3 bytes is padded
    // up to the next multiple of 4. At the two widths the game ships - 64 and 512 - the row is
    // 192 and 1536 bytes, both already multiples of 4, so neither game file contains a padding
    // byte and neither of them can prove this rule: a width of 3 pads a 9-byte row to 12.
    public static int RowStride(int width) => (width * 3 + 3) & ~3;

    public static byte[] Write24(in BmpImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        int stride = RowStride(image.Width);
        long total = PixelOffset + (long)image.Height * stride;
        if (total > int.MaxValue)
            throw new ArgumentException($"A {image.Width}x{image.Height} bitmap is {total} bytes, which is more than a single array can hold.", nameof(image));
        var file = new byte[(int)total];

        file[0] = (byte)'B';
        file[1] = (byte)'M';
    // bfSize is reproduced from the source when the image came from a file, because that is what
    // "declared, not recomputed" means and because the field is legally 0 in a bitmap. Both game
    // files state their own exact length - 12,342 and 786,486 - so this agrees with computing it,
    // and BmpImage.Create leaves FileSize at 0 to mean "emit the length of what was built".
    BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), image.DeclaresFileSize ? image.FileSize : file.Length);
        // Bytes 6..9 are the two reserved words and stay zero: both game files have them zero and
        // nothing in the format gives them a meaning.
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), PixelOffset);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), InfoHeaderLength);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), image.Width);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), image.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(26), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(28), 24);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(30), 0);
        // biSizeImage and the two resolution fields are written as the image declares them, not as
        // this writer recomputes them. Measured from the installed files: brush.arc declares
        // 12,288, which is its exact 64*192 payload, and 3779 pixels per metre (96 dpi truncated),
        // while Splash.arc declares 0 for all three and its payload is 786,432 bytes. Filling
        // Splash.arc's zeros in is what a general BMP writer is supposed to do, and doing it makes
        // our output differ from the game file first at byte 36 - so this writer writes the value
        // it was given. A bitmap built through BmpImage.Create declares its real payload size, so
        // the only thing this rule could have made worse is a bitmap this project writes itself.
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(34), image.SizeImage);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(38), image.XPixelsPerMeter);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(42), image.YPixelsPerMeter);
        // biClrUsed and biClrImportant stay zero at 46..53: they count palette entries, and a
        // 24-bit BI_RGB bitmap has no palette. Both game files have them zero.

        for (int row = 0; row < image.Height; row++)
        {
            // Rows are written in the order the image holds them, with no reversal, matching the
            // reader and the two game files - see BmpImage.Decode for why, and for the measurement
            // that settled it. The BMP format's bottom-up rule for a positive biHeight does not
            // describe these files, and honouring it on this side while the reader also honoured it
            // is what made a round trip byte-exact and every preview upside down. The padding that
            // fills the rest of each stride stays zero: the array is zero-initialised and nothing
            // writes past the last pixel.
            int source = row * image.Width * 4;
            int target = PixelOffset + row * stride;
            for (int x = 0; x < image.Width; x++)
            {
                file[target++] = image.Rgba[source + 2];
                file[target++] = image.Rgba[source + 1];
                file[target++] = image.Rgba[source];
                source += 4; // step over the alpha byte a 24-bit bitmap has no room for
            }
        }

        return file;
    }
}
