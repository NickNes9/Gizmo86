using System.Buffers.Binary;

namespace Gizmo86.Core.Images;

// A decoded 8-bit greyscale image: one level byte a pixel, the first row the top one, plus the
// two things a decoder cannot derive from the levels - the descriptor byte the header declares
// and the bytes that follow the pixel data.
//
// The game's damp.arc and fade.arc are Targa 2.0 containers whose *image* is 8-bit greyscale.
// The 18-byte header is a Targa header, and the 26 bytes after the level data are a Targa 2.0
// footer (extension_area_offset 0, developer_area_offset 0, developer_directory
// "TRUEVISION-XFILE\0") - not padding, and not a string appended by this repository's tools.
// What is wrong with the files is nothing: image_type is 3, which is uncompressed greyscale in
// the Truevision table, and pixel_depth 8 is what that type says in the payload - one byte a
// pixel - so the two agree. This codec reads pixel_depth because that is the field which states
// how many bytes a pixel is, and refuses any other image_type because a header declaring one would
// carry pixels this codec cannot read. The trailer is carried
// verbatim rather than parsed, because a real Targa 2.0 file may place an extension area between
// the pixel data and the footer, and skipping the two offsets to reach a fixed 26 bytes would
// corrupt such a file.
public sealed class GreyscaleImage
{
    // Bound decoded allocations even though the dimensions fit their 16-bit header fields.
    // The game's images are only 128x128.
    public const long MaximumDecodedPixels = 16L * 1024 * 1024;

    // Bit 5 of the descriptor, which the format sets for a file whose first row is its top row.
    private const byte TopDownBit = 0x20;

    public GreyscaleImage(int width, int height, byte[] levels, byte descriptor, byte[] trailer)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(trailer);
        if (width <= 0 || height <= 0)
            throw new ArgumentException($"A greyscale image needs at least one level in each direction, so {width}x{height} is not one.", nameof(width));
        // Checked in 64-bit arithmetic because the product overflows an int for a header declaring
        // 1 x 600,000,000, and the failure should be about the buffer rather than about the sum.
        if ((long)width * height != levels.Length)
            throw new ArgumentException($"A {width}x{height} image is {(long)width * height} level bytes, but this buffer holds {levels.Length}.", nameof(levels));
        // The origin bit is clear in both game files, which is how the format declares a
        // bottom-left origin and so a bottom-up first row; a descriptor that sets it declares rows
        // this codec does not write, and accepting one would produce a file whose header disagrees
        // with the data behind it.
        if ((descriptor & TopDownBit) != 0)
            throw new ArgumentException($"The descriptor is 0x{descriptor:X2}, whose 0x{TopDownBit:X2} bit declares top-down rows. This codec writes the bottom-up rows a clear origin bit means, and both game files declare 0x{GreyscaleWriter.GameDescriptor:X2}.", nameof(descriptor));
        // Without the signature a file is not identifiable as one of these, and a writer that
        // filled one in would be inventing bytes rather than reproducing a file it was given.
        if (trailer.Length < GreyscaleWriter.SignatureLength ||
            !trailer.AsSpan(trailer.Length - GreyscaleWriter.SignatureLength).SequenceEqual(GreyscaleWriter.Signature))
            throw new ArgumentException($"A greyscale image ends with the {GreyscaleWriter.SignatureLength}-byte \"TRUEVISION-XFILE.\" signature and its NUL, so its trailing {trailer.Length} bytes cannot be one.", nameof(trailer));

        Width = width;
        Height = height;
        Levels = levels;
        Descriptor = descriptor;
        Trailer = trailer;
    }

    public int Width { get; }

    public int Height { get; }

    // One level byte a pixel, the first row the top one. Kept as levels rather than expanded to
    // RGBA because a level has exactly one inverse - the same level - whereas only a pixel whose
    // three colour channels are equal collapses back to a level at all, and a pixel of any other
    // shade has no inverse, so an RGBA round trip would either refuse it or quietly average the
    // three channels and change the image. The two game files hold 16,384 bytes for 128x128, so
    // there is no second byte a pixel to be an alpha channel: the descriptor's 0x08 claims eight
    // attribute bits that the payload does not carry.
    public byte[] Levels { get; }

    // The header's descriptor byte, as declared: 0x08 in both game files. It is carried rather
    // than recomputed, because a writer that emitted a constant would rewrite a file that
    // declared something else. Note that 0x08 in the low nibble claims eight attribute bits per
    // pixel, which a one-byte-per-pixel payload cannot carry - so the descriptor is internally
    // odd even though the file's image_type and pixel_depth agree. See the correction in
    // docs/formats/arc.md: image_type 3 is uncompressed GREYSCALE, not true-colour.
    public byte Descriptor { get; }

    // Every byte from the end of the level data to the end of the file, unmodified: 26 bytes in
    // both game files, being eight zero bytes and "TRUEVISION-XFILE." with its NUL. It is carried
    // whole rather than parsed, for three measured reasons. The eight bytes are not alignment
    // padding: the levels end at 16,402 and the signature starts at 16,410, and both offsets are
    // 2 past a four-byte boundary, so nothing here is being aligned to anything. The 26 is the
    // length of the Targa 2.0 footer, which is a 4-byte extension-area offset, a 4-byte
    // developer-directory offset, the 17-byte signature and a NUL - the eight zero bytes are
    // those two offsets. And a string model would have to scan for the NUL and would lose
    // anything before it, which is the half of the region a spec-conformant writer drops.
    public byte[] Trailer { get; }

    // An image this repository has not read from a file, so there is nothing to copy: it carries
    // the descriptor and the trailer both game files declare, which is the form a new file of this
    // shape gets. 18 + width*height + 26 is 16,428 for 128x128, each of their exact lengths.
    public static GreyscaleImage Create(int width, int height, byte[] levels)
    {
        var trailer = new byte[GreyscaleWriter.GameTrailerLength];
        GreyscaleWriter.Signature.CopyTo(trailer.AsSpan(GreyscaleWriter.GameTrailerLength - GreyscaleWriter.SignatureLength));
        return new GreyscaleImage(width, height, levels, GreyscaleWriter.GameDescriptor, trailer);
    }

    public static GreyscaleImage Decode(ReadOnlySpan<byte> file)
    {
        if (file.Length < GreyscaleWriter.HeaderLength)
            throw new GreyscaleFormatException(0, $"A greyscale image needs its {GreyscaleWriter.HeaderLength}-byte header before it has a single level, and this one is {file.Length} bytes long.");

        if (file[0] != 0)
            throw new GreyscaleFormatException(0, $"id_length is {file[0]}, which is how the format carries a text field ahead of the header. Both game files declare 0, and any other value moves the level data, so this codec reads the levels from offset {GreyscaleWriter.HeaderLength} or not at all.");

        if (file[1] != 0)
            throw new GreyscaleFormatException(1, $"colour_map_type is {file[1]}; the game's files declare 0, because what follows their header is 128*128 level bytes and not entries of a colour map.");

        if (file[2] != GreyscaleWriter.GameImageType)
            throw new GreyscaleFormatException(2, $"image_type is {file[2]}; this codec reads image_type {GreyscaleWriter.GameImageType}, which in the Truevision table is uncompressed black-and-white - greyscale - and is the value both game files declare alongside pixel_depth {GreyscaleWriter.GamePixelDepth}. The two agree. An image_type of 2 would be uncompressed true-colour, three bytes a pixel, and 128*128 of those would be 49,152 bytes where these files hold 16,384.");

        // Bytes 3..11 are the colour map's origin, length and depth and the image's two origins.
        // image_type 3 carries no colour map and needs no origin, and both game files zero all
        // six. They are read rather than skipped so that a file declaring a value here is refused
        // instead of being decoded and written back with the value removed.
        ushort colourMapOrigin = BinaryPrimitives.ReadUInt16LittleEndian(file.Slice(3));
        if (colourMapOrigin != 0)
            throw new GreyscaleFormatException(3, $"colour_map_origin is {colourMapOrigin}; with colour_map_type 0 there is no colour map for it to place, and both game files declare 0.");

        ushort colourMapLength = BinaryPrimitives.ReadUInt16LittleEndian(file.Slice(5));
        if (colourMapLength != 0)
            throw new GreyscaleFormatException(5, $"colour_map_length is {colourMapLength}, which is how many entries the colour map would hold; both game files declare 0, because image_type {GreyscaleWriter.GameImageType} carries no colour map.");

        if (file[7] != 0)
            throw new GreyscaleFormatException(7, $"colour_map_depth is {file[7]} bits an entry; both game files declare 0, because image_type {GreyscaleWriter.GameImageType} carries no colour map.");

        ushort xOrigin = BinaryPrimitives.ReadUInt16LittleEndian(file.Slice(8));
        if (xOrigin != 0)
            throw new GreyscaleFormatException(8, $"x_origin is {xOrigin}; both game files declare 0, and an origin this codec cannot write back is refused rather than dropped.");

        ushort yOrigin = BinaryPrimitives.ReadUInt16LittleEndian(file.Slice(10));
        if (yOrigin != 0)
            throw new GreyscaleFormatException(10, $"y_origin is {yOrigin}; both game files declare 0, and an origin this codec cannot write back is refused rather than dropped.");

        int width = BinaryPrimitives.ReadUInt16LittleEndian(file.Slice(12));
        if (width == 0)
            throw new GreyscaleFormatException(12, $"width is 0; both game files declare 128, and an image is at least one level wide.");

        int height = BinaryPrimitives.ReadUInt16LittleEndian(file.Slice(14));
        if (height == 0)
            throw new GreyscaleFormatException(14, $"height is 0; both game files declare 128, and an image is at least one level tall.");

        if (file[16] != GreyscaleWriter.GamePixelDepth)
            throw new GreyscaleFormatException(16, $"pixel_depth is {file[16]} bits a pixel; this codec reads the {GreyscaleWriter.GamePixelDepth}-bit single-byte levels the game ships, and a 24- or 32-bit reading would take three or four bytes from every level.");

        // Bit 5 is the origin bit: clear means the first row in the file is the bottom row of the
        // image, which is how both game files store their 128 rows. The rest of the byte is kept
        // as declared rather than rebuilt, since 0x08's low nibble claims eight attribute bits
        // that a one-byte-a-pixel payload cannot carry and a general writer would "correct".
        byte descriptor = file[17];
        if ((descriptor & TopDownBit) != 0)
            throw new GreyscaleFormatException(17, $"descriptor is 0x{descriptor:X2}, whose 0x{TopDownBit:X2} bit declares top-down rows. This codec reads the bottom-up rows a clear origin bit means, and both game files declare 0x{GreyscaleWriter.GameDescriptor:X2}.");

        // One byte a pixel, and nothing else: 128*128 = 16,384 is both game files' exact payload
        // length between the header and the trailer, so there is no second channel to skip past.
        long levelCount = (long)width * height;
        if (levelCount > MaximumDecodedPixels)
            throw new GreyscaleFormatException(12, $"A {width}x{height} image contains {levelCount:N0} pixels; the safe decode limit is {MaximumDecodedPixels:N0} pixels.");
        if (levelCount > int.MaxValue)
            throw new GreyscaleFormatException(12, $"A {width}x{height} image is {levelCount} level bytes, which is more than a single array can hold.");
        if (file.Length - GreyscaleWriter.HeaderLength < levelCount)
            throw new GreyscaleFormatException(file.Length, $"The level data needs {levelCount} bytes from offset {GreyscaleWriter.HeaderLength}, but only {file.Length - GreyscaleWriter.HeaderLength} remain in the file.");

        // The signature is the last 18 bytes, so it both identifies the file and says where the
        // trailer begins: 16,410 in both game files, which start their 26-byte trailers at 16,402.
        ReadOnlySpan<byte> signature = GreyscaleWriter.Signature;
        int signatureStart = file.Length - signature.Length;
        for (int i = 0; i < signature.Length; i++)
        {
            if (file[signatureStart + i] != signature[i])
                throw new GreyscaleFormatException(signatureStart + i, $"Byte {signatureStart + i} of the file's last {signature.Length} is 0x{file[signatureStart + i]:X2}, not 0x{signature[i]:X2}. A greyscale image ends with \"TRUEVISION-XFILE.\" and its NUL, and both game files end with those 18 bytes, so this is not a file of this shape.");
        }

        int levelStart = GreyscaleWriter.HeaderLength;
        var levels = new byte[levelCount];
        for (int row = 0; row < height; row++)
        {
            // The descriptor's origin bit is clear, so the file's first row is the image's last and
            // the two run in opposite directions. Nothing separates the rows: the level data ends
            // where the trailer starts, at 16,402 in both game files, and neither is on a
            // four-byte boundary, so there is no stride to compute and no padding to skip.
            file.Slice(levelStart + row * width, width).CopyTo(levels.AsSpan((height - 1 - row) * width, width));
        }

        int trailerStart = levelStart + (int)levelCount;
        return new GreyscaleImage(width, height, levels, descriptor, file[trailerStart..].ToArray());
    }

    // Decode's mirror, named for callers that think of the codec as one thing. The writer is where
    // the bytes are built, so there is one implementation of it rather than two that can drift.
    public static byte[] Encode(in GreyscaleImage image) => GreyscaleWriter.Write(image);
}
