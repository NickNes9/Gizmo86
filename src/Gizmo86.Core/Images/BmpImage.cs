using System.Buffers.Binary;

namespace Gizmo86.Core.Images;

// A decoded 24-bit BI_RGB bitmap: the pixels as RGBA, top row first, plus the three header
// values a decoder cannot derive from the pixels. It is not a general image type and does not
// try to be one - it is what a bitmap reader hands a writer, and a writer that recomputes these
// three values cannot reproduce the file it was given.
public sealed class BmpImage
{
    // 16 Mi pixels keeps the RGBA result bounded at 64 MiB even when a file declares enormous
    // dimensions. The actual game splash is 512x512 and the other BMP is 64x64.
    public const long MaximumDecodedPixels = 16L * 1024 * 1024;

    public BmpImage(int width, int height, byte[] rgba, uint sizeImage, int xPixelsPerMeter, int yPixelsPerMeter, int fileSize = 0, bool declaresFileSize = false)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        if (width <= 0 || height <= 0)
            throw new ArgumentException($"A bitmap needs at least one pixel in each direction, so {width}x{height} is not one.", nameof(width));
        // Checked in 64-bit arithmetic because the product overflows an int for a header declaring
        // 1 x 600,000,000, and the failure should be about the buffer rather than about the sum.
        if ((long)width * height * 4 != rgba.Length)
            throw new ArgumentException($"A {width}x{height} RGBA buffer is {(long)width * height * 4} bytes, but this one is {rgba.Length}.", nameof(rgba));

        Width = width;
        Height = height;
        Rgba = rgba;
        SizeImage = sizeImage;
        XPixelsPerMeter = xPixelsPerMeter;
        YPixelsPerMeter = yPixelsPerMeter;
        FileSize = fileSize;
        DeclaresFileSize = declaresFileSize;
    }

    public int Width { get; }

    public int Height { get; }

    // bfSize as the source declared it: 12,342 and 786,486 in the game's two files, which are
    // the exact lengths. The field is legally 0 in a bitmap, so this is carried rather than
    // checked, for the same reason SizeImage is. DeclaresFileSize is a separate flag because 0
    // is itself a legal declaration, and using the value as its own sentinel would make a file
    // that declares 0 indistinguishable from one that declares nothing.
    public int FileSize { get; }

    // False only for an image this repository built rather than read, where there is no
    // declaration to reproduce and the writer should emit the length of what it produced.
    public bool DeclaresFileSize { get; }

    // Four bytes per pixel, red first, the first row the top one. A 24-bit bitmap carries no
    // alpha byte, so every decoded pixel is opaque and a caller that sets one here is writing
    // something the format cannot store.
    public byte[] Rgba { get; }

    // biSizeImage as the source declared it. brush.arc declares 12,288 for its 12,288-byte
    // payload; Splash.arc declares 0 for its 786,432-byte payload. Both are read here as found.
    public uint SizeImage { get; }

    // biXPelsPerMeter and biYPelsPerMeter: 3779 in brush.arc (96 dpi truncated), 0 in Splash.arc.
    public int XPixelsPerMeter { get; }

    public int YPixelsPerMeter { get; }

    // An image this repository has not read from a file, so there is nothing to copy: it declares
    // its real payload size and no resolution, which is what a fresh bitmap should carry.
    public static BmpImage Create(int width, int height, byte[] rgba) =>
        new(width, height, rgba, (uint)((long)BmpWriter.RowStride(width) * height), 0, 0);

    public static BmpImage Decode(ReadOnlySpan<byte> file)
    {
        if (file.Length < BmpWriter.PixelOffset)
            throw new BmpFormatException(0, $"A bitmap needs its {BmpWriter.FileHeaderLength}-byte file header and its {BmpWriter.InfoHeaderLength}-byte info header ({BmpWriter.PixelOffset} bytes) before it has a single pixel, and this one is {file.Length} bytes long.");

        if (file[0] != (byte)'B' || file[1] != (byte)'M')
        {
            string text = System.Text.Encoding.Latin1.GetString(file[..2]);
            throw new BmpFormatException(0, $"bfType is 0x{Convert.ToHexString(file[..2])} ('{text}'), not the \"BM\" a bitmap starts with.");
        }

        // bfSize is carried, not checked, for the same reason biSizeImage is: the game declares
        // 12,342 and 786,486 in both files, but the field is legally 0 in a bitmap and some
        // writers append trailing data the format does not describe. Reproducing what was
        // declared is what keeps a decode/encode pair honest; correcting it would silently
        // rewrite the file. BmpImage.Create declares the real length.
        int declaredSize = BinaryPrimitives.ReadInt32LittleEndian(file.Slice(2));

        int pixelOffset = BinaryPrimitives.ReadInt32LittleEndian(file.Slice(10));
        if (pixelOffset != BmpWriter.PixelOffset)
            throw new BmpFormatException(10, $"bfOffBits is {pixelOffset}; a 24-bit bitmap carries no palette, so its rows start at {BmpWriter.PixelOffset}, immediately after the {BmpWriter.InfoHeaderLength}-byte info header, which is where both game files put them. Honouring an offset elsewhere would decode the pixels and change this field on the way back out.");

        int infoHeaderLength = BinaryPrimitives.ReadInt32LittleEndian(file.Slice(14));
        if (infoHeaderLength != BmpWriter.InfoHeaderLength)
            throw new BmpFormatException(14, $"biSize is {infoHeaderLength}; this codec reads the {BmpWriter.InfoHeaderLength}-byte BITMAPINFOHEADER, which is the one carrying the biSizeImage and pixels-per-metre fields.");

        int width = BinaryPrimitives.ReadInt32LittleEndian(file.Slice(18));
        if (width <= 0)
            throw new BmpFormatException(18, $"biWidth is {width}; a bitmap is at least one pixel wide.");

        int height = BinaryPrimitives.ReadInt32LittleEndian(file.Slice(22));
        if (height == 0)
            throw new BmpFormatException(22, "biHeight is 0; a bitmap is at least one pixel tall.");
        if (height < 0)
            throw new BmpFormatException(22, $"biHeight is {height}, which is how a bitmap declares top-down rows: the height is the negation of the row count. This codec passes the rows through in the order the file stores them, and neither game file declares a negative one, so there is no evidence here about which order a negative height would arrive in.");

        ushort planes = BinaryPrimitives.ReadUInt16LittleEndian(file.Slice(26));
        if (planes != 1)
            throw new BmpFormatException(26, $"biPlanes is {planes}; a bitmap has a single colour plane.");

        ushort bitsPerPixel = BinaryPrimitives.ReadUInt16LittleEndian(file.Slice(28));
        if (bitsPerPixel != 24)
            throw new BmpFormatException(28, $"biBitCount is {bitsPerPixel}; this codec reads the 24-bit BGR of three bytes a pixel that the game ships.");

        int compression = BinaryPrimitives.ReadInt32LittleEndian(file.Slice(30));
        if (compression != 0)
            throw new BmpFormatException(30, $"biCompression is {compression}; this codec reads BI_RGB (0) only, so the payload is read as rows of BGR rather than as something a codec would have to expand.");

        long pixels = (long)width * height;
        if (pixels > MaximumDecodedPixels)
            throw new BmpFormatException(18, $"A {width}x{height} bitmap contains {pixels:N0} pixels; the safe decode limit is {MaximumDecodedPixels:N0} pixels.");

        // The stride is the row's three-bytes-a-pixel length rounded up to a four-byte boundary,
        // so it is a property of the width alone and does not depend on anything the file declares.
        long stride = ((long)width * 3 + 3) & ~3L;
        long payload = stride * height;
        if (file.Length - pixelOffset < payload)
            throw new BmpFormatException(file.Length, $"The pixel data needs {payload} bytes from offset {pixelOffset}, but only {file.Length - pixelOffset} remain in the file.");
        // The decoded buffer is four bytes a pixel where the payload holds three plus any row
        // padding, so this is the size that decides whether the image fits in an array - not the
        // file's own length, which bounds the payload.
        long rgbaBytes = (long)width * height * 4;
        if (rgbaBytes > int.MaxValue)
            throw new BmpFormatException(18, $"A {width}x{height} bitmap decodes to {rgbaBytes} bytes of RGBA, which is more than a single array can hold.");

        uint sizeImage = BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(34));
        int xPixelsPerMeter = BinaryPrimitives.ReadInt32LittleEndian(file.Slice(38));
        int yPixelsPerMeter = BinaryPrimitives.ReadInt32LittleEndian(file.Slice(42));
        // The last two fields count palette entries, and a 24-bit bitmap has no palette. They are
        // read rather than skipped so that a file claiming entries here is refused instead of
        // being decoded and then written back with them zeroed.
        uint coloursUsed = BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(46));
        if (coloursUsed != 0)
            throw new BmpFormatException(46, $"biClrUsed is {coloursUsed}, but a 24-bit bitmap has no palette for it to count.");
        uint coloursImportant = BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(50));
        if (coloursImportant != 0)
            throw new BmpFormatException(50, $"biClrImportant is {coloursImportant}, but a 24-bit bitmap has no palette for it to point at.");

        var rgba = new byte[rgbaBytes];
        for (int row = 0; row < height; row++)
        {
            // Rows are read in the order the file stores them, with no reversal. The BMP format says
            // a positive biHeight means the rows are stored bottom-up, and this codec's writer acted
            // on that: both reversed, which made a decode/encode round trip byte-exact while
            // rendering every bitmap vertically flipped. Measured 2026-09-30 on the installed
            // Splash.arc, whose biHeight is +512: previewed through this codec, the PITFALL logo, the
            // ACTIVISION mark and the body text all render upside down, and a game's own title
            // screen is not stored that way. The two game bitmaps are therefore stored TOP-DOWN
            // despite the positive height, and this is the only way to see it: the round trip agrees
            // with itself either way, so no byte comparison can settle it. The reasoning and its
            // provenance are in docs/formats/arc.md; the open question over the two greyscale
            // Targa files is separate and is still open.
            //
            // Each row's stride includes its padding, which is why the row below starts at
            // pixelOffset + row*stride and not at the end of the last one.
            int source = pixelOffset + (int)(row * stride);
            int target = row * width * 4;
            for (int x = 0; x < width; x++)
            {
                rgba[target++] = file[source + 2];
                rgba[target++] = file[source + 1];
                rgba[target++] = file[source];
                rgba[target++] = 0xFF; // a 24-bit bitmap has no alpha byte; its pixels are opaque
                source += 3;
            }
        }

        return new BmpImage(width, height, rgba, sizeImage, xPixelsPerMeter, yPixelsPerMeter, declaredSize, declaresFileSize: true);
    }

    // Decode's mirror, named for callers that think of the codec as one thing. The writer is where
    // the bytes are built, so there is one implementation of it rather than two that can drift.
    public static byte[] Encode(in BmpImage image) => BmpWriter.Write24(image);
}
