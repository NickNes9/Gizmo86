using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Images;

namespace Gizmo86.Core.Tests.Images;

public class GreyscaleCodecTests
{
    // Two rows of two distinct pixels, written bottom row first, so the level region reads
    // 11 22 33 44 in the file and the image's own order is 33 44 (top) then 11 22. A codec that
    // stored the rows top-down would reverse the level region and fail here.
    private static readonly byte[] TwoByTwoBottomUp =
    {
        0x11, 0x22, 0x33, 0x44,
    };

    [Fact]
    public void AHandBuiltFileIsReadFieldByField()
    {
        // Built byte by byte from the measured layout rather than through GreyscaleWriter: a
        // fixture the code under test produced can only show the codec agrees with itself.
        byte[] file = ATwoByTwoFile();

        var image = GreyscaleImage.Decode(file);

        Assert.Equal(2, image.Width);
        Assert.Equal(2, image.Height);
        Assert.Equal(0x08, image.Descriptor);
        // The image's first row is its top one, so the file's bottom row comes last.
        Assert.Equal([0x33, 0x44, 0x11, 0x22], image.Levels);
        Assert.Equal(26, image.Trailer.Length);
        Assert.Equal("0000000000000000", Convert.ToHexString(image.Trailer.AsSpan(0, 8)));
        Assert.Equal("54525545564953494F4E2D5846494C452E00", Convert.ToHexString(image.Trailer.AsSpan(8, 18)));
    }

    [Fact]
    public void RowsAreWrittenBottomUp()
    {
        var image = GreyscaleImage.Create(2, 2, [0x33, 0x44, 0x11, 0x22]);

        byte[] written = GreyscaleWriter.Write(image);

        // 18 + 4 + 26 = 48. The four level bytes sit at 18..21 in the file's own order, so a
        // writer that emitted the image's order unchanged would put 33 44 11 22 here.
        Assert.Equal(48, written.Length);
        Assert.Equal("11223344", Convert.ToHexString(written.AsSpan(18, 4)));

        var decoded = GreyscaleImage.Decode(written);
        Assert.Equal(image.Levels, decoded.Levels);
    }

    // 1 x 1 is one level byte, so the file is 18 + 1 + 26 = 45 bytes: the smallest image there
    // is, and the one where a header, a level count or a trailer length that is off by one
    // shows up as a length that does not come back.
    [Fact]
    public void ASingleLevelRoundTrips()
    {
        var image = GreyscaleImage.Create(1, 1, [0x9C]);

        byte[] written = GreyscaleWriter.Write(image);

        Assert.Equal(45, written.Length);
        Assert.Equal("9C", Convert.ToHexString(written.AsSpan(18, 1)));

        var decoded = GreyscaleImage.Decode(written);
        Assert.Equal(1, decoded.Width);
        Assert.Equal(1, decoded.Height);
        Assert.Equal([0x9C], decoded.Levels);
        Assert.Equal(written, GreyscaleWriter.Write(decoded));
    }

    // Both game files hold 128 * 128 = 16,384 levels, which is already a multiple of four, so
    // neither can show whether this codec aligns anything. 3 x 3 is nine levels, so the level
    // data ends at offset 27 - one past a four-byte boundary, which is the case that separates
    // "carries the trailer verbatim" from "pads the levels and then writes the trailer". A
    // padding writer would insert one byte at 27 and push the trailer to 28, and a decoder that
    // skipped for the boundary would read the trailer from 28; either mistake moves the
    // TRUEVISION-XFILE signature and fails the byte offsets asserted below. An earlier version of
    // this test used 3 x 2, whose six levels end at 24 - already aligned - and so could not fail
    // either mistake. The game's own layout needs no padding: its levels end at 16,402, which is
    // 2 past a four-byte boundary, and its 26-byte Targa 2.0 footer starts exactly there.
    [Fact]
    public void ALevelCountThatIsNotAMultipleOfFourIsWrittenWithNothingBetweenItAndTheTrailer()
    {
        // Three rows of three, the image's top row 01 02 03, then 04 05 06, then 07 08 09.
        var image = GreyscaleImage.Create(3, 3, [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09]);

        byte[] written = GreyscaleWriter.Write(image);

        // 18 header + 9 levels + 26 footer = 53, with the footer starting at 27.
        Assert.Equal(53, written.Length);
        Assert.Equal("070809040506010203", Convert.ToHexString(written.AsSpan(18, 9)));
        Assert.Equal("0000000000000000", Convert.ToHexString(written.AsSpan(27, 8)));
        Assert.Equal("54525545564953494F4E2D5846494C452E00", Convert.ToHexString(written.AsSpan(35, 18)));

        var decoded = GreyscaleImage.Decode(written);
        Assert.Equal(image.Levels, decoded.Levels);
        Assert.Equal(written, GreyscaleWriter.Write(decoded));
    }

    // The descriptor is a declared field, not a derived one. 0x08 on both game files, but a
    // writer that emitted a constant would rewrite byte 17 of a file that declared something else
    // and lose the difference.
    [Fact]
    public void TheDescriptorIsCarriedRatherThanRecomputed()
    {
        byte[] file = ATwoByTwoFile();
        file[17] = 0x00; // no attribute bits, still a bottom-left origin

        var image = GreyscaleImage.Decode(file);

        Assert.Equal(0x00, image.Descriptor);
        Assert.Equal(file, GreyscaleWriter.Write(image));
    }

    // The eight bytes before the signature are carried with it rather than written as zeros.
    // This is the case that decides the whole trailer model: if they are "padding", a writer
    // that zeroed them reproduces the game files and loses everything else, and the round trip
    // would still pass on both of them.
    [Fact]
    public void TheTrailerIsCarriedVerbatimRatherThanRebuilt()
    {
        byte[] file = ATwoByTwoFile();
        for (int i = 0; i < 8; i++)
            file[22 + i] = (byte)(0x11 * (i + 1)); // 11 22 .. 88, in place of eight zero bytes

        var image = GreyscaleImage.Decode(file);

        Assert.Equal(26, image.Trailer.Length);
        Assert.Equal("1122334455667788", Convert.ToHexString(image.Trailer.AsSpan(0, 8)));
        Assert.Equal(file, GreyscaleWriter.Write(image));
    }

    // A file this repository has not read carries the form the game ships: a 26-byte trailer of
    // eight zero bytes and the signature, which is the Targa 2.0 footer's two zeroed offsets and
    // its 17-byte signature plus NUL. 16,402 + 26 = 16,428 is damp.arc's and fade.arc's exact
    // length, so the default is the game file's shape and not a guess at one.
    [Fact]
    public void ANewImageCarriesTheGamesTrailerForm()
    {
        byte[] file = GreyscaleWriter.Write(GreyscaleImage.Create(2, 2, TwoByTwoBottomUp));

        Assert.Equal(48, file.Length);
        Assert.Equal("0000000000000000", Convert.ToHexString(file.AsSpan(22, 8)));
        Assert.Equal("54525545564953494F4E2D5846494C452E00", Convert.ToHexString(file.AsSpan(30, 18)));
    }

    // One rejection per field the game declares, each naming the offset the field occupies and
    // the value a reader has to be able to see. Every header field the writer cannot derive is in
    // here, along with the one descriptor value this codec refuses rather than carries, so a file
    // this codec accepts is one whose header it writes back unchanged.
    [Theory]
    [InlineData("idLength", 0, "id_length", "1")]
    [InlineData("colourMapType", 1, "colour_map_type", "1")]
    [InlineData("imageTypeRle", 2, "image_type", "10")]
    [InlineData("imageTypeUncompressedRgb", 2, "image_type", "2")]
    [InlineData("colourMapOrigin", 3, "colour_map_origin", "1")]
    [InlineData("colourMapLength", 5, "colour_map_length", "4")]
    [InlineData("colourMapDepth", 7, "colour_map_depth", "24")]
    [InlineData("xOrigin", 8, "x_origin", "10")]
    [InlineData("yOrigin", 10, "y_origin", "20")]
    [InlineData("widthZero", 12, "width", "0")]
    [InlineData("heightZero", 14, "height", "0")]
    [InlineData("levelsOverflowArray", 12, "level bytes", "4294836225")]
    [InlineData("pixelDepth", 16, "pixel_depth", "24")]
    [InlineData("descriptorTopDown", 17, "descriptor", "0x28")]
    [InlineData("headerTruncated", 0, "header", "17")]
    [InlineData("levelsTruncated", 20, "level data", "2")]
    [InlineData("signatureBroken", 30, "TRUEVISION-XFILE.", "58")]
    public void AMalformedFieldIsRejectedNamingItsValue(
        string field, int expectedOffset, string expectedField, string expectedValue)
    {
        byte[] file = ATwoByTwoFile();
        switch (field)
        {
            case "idLength": file[0] = 1; break;
            case "colourMapType": file[1] = 1; break;
            case "imageTypeRle": file[2] = 10; break;
            case "imageTypeUncompressedRgb": file[2] = 2; break;
            case "colourMapOrigin": BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(3), 1); break;
            case "colourMapLength": BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(5), 4); break;
            case "colourMapDepth": file[7] = 24; break;
            case "xOrigin": BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(8), 10); break;
            case "yOrigin": BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(10), 20); break;
            case "widthZero": BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), 0); break;
            case "heightZero": BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(14), 0); break;
            // 65,535 x 65,535 is 4,294,836,225 levels, which no array can hold. The two dimensions
            // are read from two-byte fields, so the product is the first thing to overflow and the
            // failure is about the buffer rather than about a 4 GB file that is not here.
            case "levelsOverflowArray":
                BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), 65_535);
                BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(14), 65_535);
                break;
            case "pixelDepth": file[16] = 24; break;
            // 0x28 is 0x08 with the origin bit set, which is how a top-down file declares that
            // its first row is the top one - the opposite of the row order this codec reads.
            case "descriptorTopDown": file[17] = 0x28; break;
            case "headerTruncated": Array.Resize(ref file, 17); break;
            // 20 bytes leaves two of the four level bytes and no trailer at all, and the level
            // count is the first thing to fail.
            case "levelsTruncated": Array.Resize(ref file, 20); break;
            case "signatureBroken": file[30] = (byte)'X'; break;
            default: throw new ArgumentException($"No mutation is named '{field}'.", nameof(field));
        }

        var error = Assert.Throws<GreyscaleFormatException>(() => GreyscaleImage.Decode(file));

        Assert.Equal(expectedOffset, error.Offset);
        Assert.Contains(expectedField, error.Message, StringComparison.Ordinal);
        Assert.Contains(expectedValue, error.Message, StringComparison.Ordinal);
    }

    // Width and height are two-byte fields, so an image larger than 65,535 in either direction
    // cannot be written: the value would be truncated in the header and the file would claim a
    // different geometry from the one whose levels it holds.
    [Theory]
    [InlineData(65_536, 1)]
    [InlineData(1, 65_536)]
    public void ADimensionTooLargeForTheTwoByteHeaderFieldIsRefused(int width, int height)
    {
        var image = GreyscaleImage.Create(width, height, new byte[width * height]);

        Assert.Throws<ArgumentException>(() => GreyscaleWriter.Write(image));
    }

    // An image whose dimensions and level buffer disagree cannot be written: the writer would
    // read past the end of the buffer, or emit a file whose header does not match its payload.
    // A trailer without the signature is refused too, because then the file is not identifiable
    // as one of these and a writer that filled one in would be inventing bytes.
    [Fact]
    public void AnImageThatCannotBeWrittenIsRejected()
    {
        Assert.Throws<ArgumentException>(() => GreyscaleImage.Create(0, 1, new byte[0]));
        Assert.Throws<ArgumentException>(() => GreyscaleImage.Create(1, 0, new byte[0]));
        Assert.Throws<ArgumentException>(() => GreyscaleImage.Create(2, 2, new byte[3]));
        Assert.Throws<ArgumentException>(
            () => new GreyscaleImage(2, 2, new byte[4], 17, new byte[17]));
    }

    // A 2 x 2 file written field by field from the measured layout rather than through
    // GreyscaleWriter: 18 header bytes, four levels bottom row first, then 26 trailer bytes -
    // eight zero bytes and "TRUEVISION-XFILE." with its NUL. 18 + 4 + 26 = 48.
    private static byte[] ATwoByTwoFile()
    {
        var file = new byte[48];
        file[0] = 0;                                                      // id_length
        file[1] = 0;                                                      // colour_map_type
        file[2] = 3;                                                      // image_type, as installed
        // Bytes 3..11 are the colour map's origin, length and depth and the two image origins;
        // all six are zero on both game files, because image_type 3 carries no colour map.
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), 2);      // width
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(14), 2);      // height
        file[16] = 8;                                                     // pixel_depth
        file[17] = 0x08;                                                  // descriptor
        TwoByTwoBottomUp.CopyTo(file, 18);
        // Bytes 22..29 are the trailer's two zeroed offsets and stay zero; the signature and its
        // NUL land at 30..47, the last 18 bytes of the file.
        Encoding.ASCII.GetBytes("TRUEVISION-XFILE.").CopyTo(file, 30);
        return file;
    }
}
