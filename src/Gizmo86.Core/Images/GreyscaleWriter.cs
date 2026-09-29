using System.Buffers.Binary;

namespace Gizmo86.Core.Images;

public static class GreyscaleWriter
{
    // The header both game files carry, read at offsets 0..17 of damp.arc and fade.arc:
    //
    //   0        id_length        1 byte   0
    //   1        colour_map_type  1 byte   0
    //   2        image_type       1 byte   3
    //   3..4     colour_map_origin 2 bytes 0
    //   5..6     colour_map_length 2 bytes 0
    //   7        colour_map_depth 1 byte   0
    //   8..9     x_origin         2 bytes  0
    //   10..11   y_origin         2 bytes  0
    //   12..13   width            2 bytes  128
    //   14..15   height           2 bytes  128
    //   16       pixel_depth      1 byte   8
    //   17       descriptor       1 byte   0x08
    //
    // which is 1+1+1+2+2+1+2+2+2+2+1+1 = 18 bytes, the distance from the first byte of the file
    // to the first level. Only the descriptor is carried from the source rather than written as a
    // constant; the other eleven are either the width and height the levels themselves give, or a
    // value this codec requires and refuses any other declaration of, which together is what lets
    // it write a header that matches the file it read.
    public const int HeaderLength = 18;

    // "TRUEVISION-XFILE." is 17 characters and its NUL makes 18 - the last 18 bytes of both game
    // files, at offsets 16,410..16,427.
    public const int SignatureLength = 18;

    // 26 bytes: a 4-byte extension-area offset, a 4-byte developer-directory offset, the
    // 17-byte signature and a NUL, which is the Targa 2.0 footer's own layout. Both offsets are
    // zero in both game files, so the run at 16,402..16,409 is eight zero bytes and the whole
    // trailer is 16,428 - 16,402, each file's exact length.
    public const int GameTrailerLength = 26;

    public const byte GameImageType = 3;

    public const byte GamePixelDepth = 8;

    // 0x08: the origin bit is clear, so the rows run bottom-up, and the low nibble claims eight
    // attribute bits that a one-byte-a-pixel payload cannot carry. Both game files declare it.
    public const byte GameDescriptor = 0x08;

    public static ReadOnlySpan<byte> Signature => "TRUEVISION-XFILE.\0"u8;

    public static byte[] Write(in GreyscaleImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        // Width and height are two-byte header fields, so an image beyond 65,535 in either
        // direction cannot be written: the value would be truncated and the file would declare a
        // geometry other than the one whose levels it holds.
        if (image.Width > ushort.MaxValue)
            throw new ArgumentException($"A width of {image.Width} does not fit the two-byte width field at offset 12, so writing it would declare a width the levels do not have.", nameof(image));
        if (image.Height > ushort.MaxValue)
            throw new ArgumentException($"A height of {image.Height} does not fit the two-byte height field at offset 14, so writing it would declare a height the levels do not have.", nameof(image));

        long levelCount = (long)image.Width * image.Height;
        long total = HeaderLength + levelCount + image.Trailer.Length;
        if (total > int.MaxValue)
            throw new ArgumentException($"A {image.Width}x{image.Height} image is {total} bytes, which is more than a single array can hold.", nameof(image));
        var file = new byte[(int)total];

        // id_length stays 0 at offset 0 and colour_map_type 0 at offset 1, so the level data
        // begins at offset 18; the decoder refuses anything else rather than following an offset
        // it could not write back.
        file[2] = GameImageType;
        // Bytes 3..11 are the colour map's origin, length and depth and the image's two origins.
        // They stay zero: image_type 3 carries no colour map, and both game files have all six
        // bytes zero, so a writer that filled them in from the image would be inventing a
        // declaration the file never made.
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), (ushort)image.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(14), (ushort)image.Height);
        file[16] = GamePixelDepth;
        // The descriptor is written as the image declares it. Recomputing it would be the same
        // mistake as correcting a bitmap's biSizeImage: 0x08 on both game files, and 0x08's low
        // nibble claims attribute bits the single-byte payload does not have, so "fixing" it
        // would rewrite bytes the game shipped.
        file[17] = image.Descriptor;

        for (int row = 0; row < image.Height; row++)
        {
            // The image's first row is its top row and the file's first row is its bottom, so the
            // two run in opposite directions. Each row is width bytes and the next one starts
            // immediately after: nothing pads the level data, since in both game files it ends at
            // 16,402 and the trailer starts there rather than at the next four-byte boundary.
            image.Levels.AsSpan((image.Height - 1 - row) * image.Width, image.Width)
                .CopyTo(file.AsSpan(HeaderLength + row * image.Width, image.Width));
        }

        // The trailer is copied verbatim, all 26 of its bytes: the eight zero bytes and the
        // signature and its NUL. This is the part a writer built to the Targa specification drops,
        // and dropping it is a 26-byte difference at offset 16,402 that the game would see.
        image.Trailer.CopyTo(file.AsSpan(HeaderLength + (int)levelCount));

        return file;
    }
}
