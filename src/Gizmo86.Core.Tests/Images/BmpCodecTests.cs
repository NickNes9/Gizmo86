using System.Buffers.Binary;
using Gizmo86.Core.Images;

namespace Gizmo86.Core.Tests.Images;

public class BmpCodecTests
{
    // The game ships only two widths and neither needs a padding byte, so the stride rule is
    // untested by brush.arc and Splash.arc. At 3 wide the row is 9 bytes and pads to 12, at 5 wide
    // it is 15 and pads to 16: a writer or decoder that drops the padding, or that derives the
    // stride from the file length instead of the width, fails here and nowhere else.
    [Theory]
    [InlineData(3, 12, "302010605040908070000000")]
    [InlineData(5, 16, "302010605040908070C0B0A0F0E0D000")]
    public void EachRowIsPaddedUpToAFourByteBoundary(int width, int stride, string expectedRow)
    {
        // Pixel x is red 0x10 + 0x30x, green 0x20 + 0x30x, blue 0x30 + 0x30x, so the row's BGR
        // triples read out of the file are the same three values in reverse.
        byte[] rgba = new byte[width * 4];
        for (int x = 0; x < width; x++)
        {
            rgba[x * 4 + 0] = (byte)(0x10 + 0x30 * x);
            rgba[x * 4 + 1] = (byte)(0x20 + 0x30 * x);
            rgba[x * 4 + 2] = (byte)(0x30 + 0x30 * x);
            rgba[x * 4 + 3] = 0xFF;
        }

        byte[] written = BmpWriter.Write24(BmpImage.Create(width, 1, rgba));

        Assert.Equal(54 + stride, written.Length);
        Assert.Equal(expectedRow, Convert.ToHexString(written.AsSpan(54, stride)));
        // A bitmap this codec writes from scratch declares its real payload size, which at one
        // row is the stride. This is the value the game's own files do not carry.
        Assert.Equal(stride, (int)BinaryPrimitives.ReadUInt32LittleEndian(written.AsSpan(34)));

        var decoded = BmpImage.Decode(written);
        Assert.Equal(width, decoded.Width);
        Assert.Equal(1, decoded.Height);
        Assert.Equal(rgba, decoded.Rgba);
    }

    [Fact]
    public void RowsAreWrittenInTheOrderTheImageHoldsThemAndInBlueGreenRedOrder()
    {
        // Two rows of two distinct pixels, top row first as an image is indexed. Both the reader and
        // the writer pass the rows straight through, so the file carries the first row first - which
        // is what the two game bitmaps do, and is measured rather than assumed: see BmpImage.Decode.
        byte[] rgba =
        {
            0x11, 0x22, 0x33, 0xFF, 0x44, 0x55, 0x66, 0xFF,
            0x77, 0x88, 0x99, 0xFF, 0xAA, 0xBB, 0xCC, 0xFF,
        };

        byte[] written = BmpWriter.Write24(BmpImage.Create(2, 2, rgba));

        // 2 wide is 6 bytes a row, padded to 8, so the file is 14 + 40 + 2*8 = 70 bytes: the
        // image's first row first (33 22 11 66 55 44, then two padding bytes), the second row
        // second (99 88 77 CC BB AA, then two more).
        Assert.Equal(70, written.Length);
        Assert.Equal("3322116655440000", Convert.ToHexString(written.AsSpan(54, 8)));
        Assert.Equal("998877CCBBAA0000", Convert.ToHexString(written.AsSpan(62, 8)));

        var decoded = BmpImage.Decode(written);
        Assert.Equal(2, decoded.Width);
        Assert.Equal(2, decoded.Height);
        Assert.Equal(rgba, decoded.Rgba);
    }

    [Fact]
    public void TheFirstRowInTheFileIsTheFirstRowOfTheImageAndNotItsMirror()
    {
        // The one test here that can fail if the row order is reversed on EITHER side, and it is
        // built to fail loudly rather than by comparison. A round trip cannot see a reversal: the
        // reader and the writer both reversing makes a decode/encode pair the identity, so
        // Assert.Equal(rgba, decoded.Rgba) above stays green with every bitmap upside down. What
        // catches it is asking which physical row of the FILE the image's first row came from, and
        // this file has only one row that can answer: two rows, so the two orders differ, and a
        // decode that reversed would put the second row's colour where the first belongs.
        byte[] rgba =
        {
            0x11, 0x22, 0x33, 0xFF, 0x44, 0x55, 0x66, 0xFF,   // row 0
            0x77, 0x88, 0x99, 0xFF, 0xAA, 0xBB, 0xCC, 0xFF,   // row 1
        };
        byte[] file = BmpWriter.Write24(BmpImage.Create(2, 2, rgba));

        var decoded = BmpImage.Decode(file);

        // The image's first pixel is 0x11,0x22,0x33, and the file's first pixel is stored B, G, R -
        // so 33, 22, 11 at offsets 54, 55, 56 - the same pixel, in the file's FIRST row rather than
        // its second. A reversal would put the second row's colour where the first belongs, which
        // here is 8 bytes of stride away.
        Assert.Equal(0x11, decoded.Rgba[0]);
        Assert.Equal(0x33, file[BmpWriter.PixelOffset + 0]);
        Assert.Equal(0x11, file[BmpWriter.PixelOffset + 2]);
        Assert.Equal(0x77, decoded.Rgba[8]);
        Assert.Equal(0x99, file[BmpWriter.PixelOffset + BmpWriter.RowStride(2) + 0]);
        Assert.Equal(0x77, file[BmpWriter.PixelOffset + BmpWriter.RowStride(2) + 2]);
    }

    [Fact]
    public void ASinglePixelImageRoundTrips()
    {
        // The smallest image there is, and the smallest row that still needs a padding byte: 3
        // bytes of BGR padded to 4, so a 58-byte file. A stride or row count that is off by one
        // shows up here as a length or a pixel that does not come back.
        byte[] rgba = { 0x12, 0x34, 0x56, 0xFF };

        byte[] written = BmpWriter.Write24(BmpImage.Create(1, 1, rgba));

        Assert.Equal(58, written.Length);
        Assert.Equal("56341200", Convert.ToHexString(written.AsSpan(54, 4)));

        var decoded = BmpImage.Decode(written);
        Assert.Equal(1, decoded.Width);
        Assert.Equal(1, decoded.Height);
        Assert.Equal(rgba, decoded.Rgba);
    }

    // An image whose dimensions and buffer disagree cannot be written as a bitmap: the writer
    // would read past the end of the buffer, or emit a zero-width file that no reader accepts.
    // The buffer length is the one that matters in practice, because that is what a caller
    // computes wrong.
    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(1, 1, 3)]
    public void AnImageThatCannotBeWrittenIsRejected(int width, int height, int bufferLength)
    {
        Assert.Throws<ArgumentException>(() => BmpImage.Create(width, height, new byte[bufferLength]));
    }

    // One rejection per field the game sets, each with the offset that field occupies and the
      // value a reader has to be able to see. A decoder that says "unsupported" without naming what
      // it found leaves the next person reading the file to work out which field is wrong. Every
      // header field the writer cannot derive is in here, so a file this codec accepts is a file
      // whose header it can write back unchanged.
      //
      // "Every header field" is load-bearing and is not the same as "the whole file": the 4-byte
      // reserved word at offset 6 is required to be zero and is written as zero, and row padding
      // bytes are skipped on read and zero-filled on write, since their content is legally
      // undefined. Both are zero in the game's own files, which is why the byte-exact round trip
      // holds, but a BMP that put something there would come back with zeros rather than intact.
    [Theory]
    [InlineData("bfType", 0, "bfType", "4241")]            // "BA" instead of "BM"
    [InlineData("bfOffBitsPastEnd", 10, "bfOffBits", "4096")]
    [InlineData("bfOffBitsInsideHeader", 10, "bfOffBits", "8")]
    [InlineData("bfOffBitsAfterHeader", 10, "bfOffBits", "62")]
    [InlineData("biSize", 14, "biSize", "12")]             // BITMAPCOREHEADER, not BITMAPINFOHEADER
    [InlineData("biWidthZero", 18, "biWidth", "0")]
    [InlineData("biWidthNegative", 18, "biWidth", "-8")]
    [InlineData("biHeightZero", 22, "biHeight", "0")]
    [InlineData("biHeightTopDown", 22, "biHeight", "-2")]
    [InlineData("biPlanes", 26, "biPlanes", "2")]
    [InlineData("biBitCount", 28, "biBitCount", "8")]
    [InlineData("biCompression", 30, "biCompression", "1")]
    [InlineData("biClrUsed", 46, "biClrUsed", "4")]
    [InlineData("biClrImportant", 50, "biClrImportant", "4")]
    [InlineData("payloadTruncated", 75, "pixel data", "21")]
    [InlineData("headerTruncated", 0, "header", "20")]
    public void AMalformedFieldIsRejectedNamingItsValue(
        string field, int expectedOffset, string expectedField, string expectedValue)
    {
        byte[] file = AValidFourByTwoBitmap();
        switch (field)
        {
              case "bfType": file[1] = (byte)'A'; break;
              case "bfOffBitsPastEnd": BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 4096); break;
            case "bfOffBitsInsideHeader": BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 8); break;
            case "bfOffBitsAfterHeader": BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 62); break;
            case "biSize": BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), 12); break;
            case "biWidthZero": BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), 0); break;
            case "biWidthNegative": BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), -8); break;
            case "biHeightZero": BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), 0); break;
            case "biHeightTopDown": BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), -2); break;
            case "biPlanes": BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(26), 2); break;
            case "biBitCount": BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(28), 8); break;
            case "biCompression": BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(30), 1); break;
            case "biClrUsed": BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(46), 4); break;
            case "biClrImportant": BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(50), 4); break;
            // 78 - 3 bytes, with bfSize cut to match so the file is self-consistent everywhere
            // except its payload: it needs 24 bytes from offset 54 and only 21 are left.
            case "payloadTruncated":
                Array.Resize(ref file, 75);
                BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), 75);
                break;
            case "headerTruncated": Array.Resize(ref file, 20); break;
            default: throw new ArgumentException($"No mutation is named '{field}'.", nameof(field));
        }

        var error = Assert.Throws<BmpFormatException>(() => BmpImage.Decode(file));

        Assert.Equal(expectedOffset, error.Offset);
        Assert.Contains(expectedField, error.Message, StringComparison.Ordinal);
        Assert.Contains(expectedValue, error.Message, StringComparison.Ordinal);
    }

    // bfSize and biSizeImage are declared fields, not derived ones, and the game uses them
    // inconsistently: brush.arc states its true payload in biSizeImage (12,288) while
    // Splash.arc states 0. A codec meant to write files back therefore reproduces whatever was
    // declared instead of correcting it - correcting would silently rewrite the file it was asked
    // to preserve. These two cases are the ones the old rejection theory used to cover, inverted
    // from "refused" to "carried".
    [Theory]
    [InlineData(0)]
    [InlineData(999_999)]
    public void ADeclaredFileSizeIsCarriedRatherThanCorrected(int declared)
    {
        byte[] file = AValidFourByTwoBitmap();
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), declared);

        var image = BmpImage.Decode(file);

        Assert.Equal(declared, image.FileSize);
        Assert.Equal(file, BmpWriter.Write24(image));
    }

    [Fact]
    public void AnImageWithNoDeclaredFileSizeEmitsTheLengthItBuilt()
    {
        var image = BmpImage.Create(4, 2, new byte[4 * 2 * 4]);

        byte[] file = BmpWriter.Write24(image);

        Assert.Equal(file.Length, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(2)));
    }

    // A 4x2 24-bit BI_RGB bitmap written field by field from the BITMAPINFOHEADER layout rather
    // than through BmpWriter: a fixture built by the code under test can only show that the
    // writer agrees with itself. 4 wide is 12 bytes a row, already a multiple of 4, so the 24
    // bytes of payload are two unpadded rows and the file is 14 + 40 + 24 = 78 bytes.
    private static byte[] AValidFourByTwoBitmap()
    {
        var file = new byte[78];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length); // bfSize
        // Bytes 6..9 are the two reserved words and stay zero.
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), 54);        // bfOffBits
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), 40);        // biSize
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), 4);         // biWidth
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), 2);         // biHeight
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(26), 1);        // biPlanes
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(28), 24);       // biBitCount
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(30), 0);         // biCompression
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(34), 24);        // biSizeImage
        for (int i = 0; i < 24; i++)
            file[54 + i] = (byte)i; // two rows of BGR, no alpha byte and no palette
        return file;
    }
}
