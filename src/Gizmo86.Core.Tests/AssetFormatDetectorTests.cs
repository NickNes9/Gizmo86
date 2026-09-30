using Gizmo86.Core.Assets;
using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Tests;

public class AssetFormatDetectorTests
{
    [Fact]
    public void AValidTxflHeaderClassifiesAsATextureWithDetails()
    {
        var bytes = new byte[AssetFormatDetector.ProbeLength];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 0x4C465854); // "TXFL"
        byte[] name = Encoding.ASCII.GetBytes("splash_wall");
        name.CopyTo(bytes, 4);
        bytes[4 + name.Length] = 0;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4 + name.Length + 1), 0x048E); // Dxt1
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4 + name.Length + 3), 256);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4 + name.Length + 5), 256);

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Texture, format.Kind);
        Assert.Equal("TXFL texture", format.Name);
        Assert.Contains("256x256", format.Detail, StringComparison.Ordinal);
        Assert.Contains("Dxt1", format.Detail, StringComparison.Ordinal);
        Assert.Contains("splash_wall", format.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void APngSignatureClassifiesAsAnImage()
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        var bytes = signature.ToArray();

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.Equal("PNG image", format.Name);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(64)]
    public void ArbitraryBytesClassifyAsUnknownData(int length)
    {
        var bytes = new byte[length];
        for (int index = 0; index < length; index++)
            bytes[index] = (byte)(index * 31 + 7);

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Unknown, format.Kind);
        Assert.Equal("data", format.Name);
    }

    [Fact]
    public void TxflMagicWithBrokenHeaderStillClassifiesAsATexture()
    {
        // Magic present but the name is never NUL-terminated, so TxflHeader.Parse rejects
        // the header: it is still a texture payload, never mislabeled as generic data.
        var bytes = new byte[AssetFormatDetector.ProbeLength];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 0x4C465854);
        Array.Fill(bytes, (byte)0x61, 4, bytes.Length - 4);

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Texture, format.Kind);
        Assert.Equal("TXFL texture", format.Name);
        Assert.NotNull(format.Detail);
        Assert.Contains("name", format.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DetectNeverThrowsOnShortOrEmptyInput()
    {
        // Any slice length below every format's minimum must yield a value, never an
        // exception: the GUI probes thousands of entries and one throw kills the list.
        for (int length = 0; length <= AssetFormatDetector.ProbeLength; length++)
        {
            var bytes = new byte[length];
            new Random(length).NextBytes(bytes);
            AssetFormat format = AssetFormatDetector.Detect(bytes);
            Assert.NotNull(format.Name);
        }
    }

    [Fact]
    public void ABmpIsClassifiedAsAnImage()
    {
        AssetFormat format = AssetFormatDetector.Detect(ABmpHeader(64, 64));

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.Contains("64x64", format.Detail, StringComparison.Ordinal);
        Assert.Contains("24", format.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ABitmapThisBuildCannotDecodeIsStillReportedAsABitmap()
    {
        // Eight bits a pixel is a palette-indexed bitmap rather than the 24-bit BI_RGB the codec
        // reads, and reporting it as data would hide a real image from the browser. The kind is a
        // statement about the file; whether this build can decode it is a separate question, and
        // the Detail is where a consumer learns the depth it found.
        AssetFormat format = AssetFormatDetector.Detect(ABmpHeader(64, 64, bitCount: 8));

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.Contains("8-bit", format.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileThatMerelyStartsWithBmIsNotCalledABitmap()
    {
        // "BM" is two bytes and a bitmap is a 14-byte file header followed by a DIB header, so the
        // two bytes cannot carry the answer on their own. biSize at offset 14 is 8 here, which is
        // no DIB header the format defines, and a rule that stopped at the magic would report a
        // data file as an image.
        AssetFormat format = AssetFormatDetector.Detect(ABmpHeader(infoHeaderSize: 8));

        AssertARefusalNaming(format, "biSize", 14, "8");
    }

    [Fact]
    public void ABitmapHeaderWithNoWidthIsRefusedRatherThanReportedAtZero()
    {
        AssetFormat format = AssetFormatDetector.Detect(ABmpHeader(width: 0));

        AssertARefusalNaming(format, "biWidth", 18, "0");
    }

    [Fact]
    public void ABitmapHeaderWithNoHeightIsRefusedRatherThanReportedAtZero()
    {
        AssetFormat format = AssetFormatDetector.Detect(ABmpHeader(height: 0));

        AssertARefusalNaming(format, "biHeight", 22, "0");
    }

    [Fact]
    public void ABitmapHeaderTruncatedAtEveryLengthClassifiesRatherThanThrows()
    {
        // The rule reads biSize at 14 and then, for the 40-byte header it declares, biWidth at 18,
        // biHeight at 22, biBitCount at 28 and biCompression at 30, so a probe cut anywhere inside
        // that span has to be answered rather than thrown at. A throw is not a failed
        // classification here: callers probe thousands of entries at once and one exception kills
        // the listing.
        byte[] header = ABmpHeader();

        // Every length is classified before any of them is asserted, so a length that throws stops
        // the test at the length rather than behind the first assertion that would have failed.
        var classified = new AssetFormat[header.Length + 1];
        for (int length = 0; length <= header.Length; length++)
            classified[length] = AssetFormatDetector.Detect(header.AsSpan(0, length));

        for (int length = 0; length <= header.Length; length++)
        {
            Assert.NotNull(classified[length].Name);
            if (length < 34)
            {
                // Short of the 34 bytes through which the fields above extend, so there is nothing
                // to read and nothing to blame.
                Assert.NotEqual(AssetKind.Image, classified[length].Kind);
                Assert.Null(classified[length].Detail);
            }
            else
            {
                Assert.Equal(AssetKind.Image, classified[length].Kind);
                Assert.Equal("BMP image", classified[length].Name);
                Assert.Contains("64x64", classified[length].Detail, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void AProbeTooShortToReachADibHeaderIsNotCalledABitmap()
    {
        // Two bytes of magic cannot answer the question, where the PNG rule reads eight and the
        // RIFF/WAVE rule twelve before it claims anything. The bitmap's answer is the DIB header
        // at offset 14 and the dword that names it, so a probe that stops before 18 bytes leaves
        // it unclassified rather than calling the two bytes an image.
        byte[] header = ABmpHeader();

        for (int length = 2; length < 18; length++)
        {
            AssetFormat format = AssetFormatDetector.Detect(header.AsSpan(0, length));

            Assert.NotEqual(AssetKind.Image, format.Kind);
            Assert.Null(format.Detail);
        }
    }

    [Fact]
    public void ATopDownBitmapAtTheMostNegativeHeightClassifiesRatherThanThrows()
    {
        // A negative height is how the format declares top-down rows and the geometry reports the
        // row count, so the negation is taken in 64-bit arithmetic: Math.Abs throws at
        // int.MinValue, and a header declaring that height must classify rather than throw.
        AssetFormat format = AssetFormatDetector.Detect(ABmpHeader(height: int.MinValue));

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.Contains("2147483648", format.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(64, 0)]
    [InlineData(0, 3)]
    public void ABitmapHeaderWhoseBitCountTheFormatDoesNotDefineIsRefused(int bitCount, int compression)
    {
        // The bit counts a bitmap's pixels are stored at are 1, 4, 8, 16, 24 and 32, so neither 0
        // nor 64 is one of them and the bytes past the header cannot be read as pixels. Both game
        // files declare 24. A header carrying 0 beside BI_RGB is a zeroed header rather than an
        // image, and reporting one would put "0-bit" in a browser listing - which is why the case
        // below, where the compression field does explain the zero, is a different answer.
        //
        // The third case is the one that had been reversed: a zero beside 3, which wingdi.h calls
        // BI_BITFIELDS. That compression is uncompressed pixels described by colour masks at 16 or
        // 32 a pixel, so it carries its own depth and a zero beside it is unexplained rather than
        // implied. An earlier revision of this file exempted 3 and 6 as if they were the JPEG and
        // PNG values, which accepted this header as an "Image" labelled "0-bit" and refused the
        // genuine JPEG and PNG headers instead. The numbers come from wingdi.h, cited below; this
        // case is here so that a wrong number in either direction fails.
        AssetFormat format = AssetFormatDetector.Detect(ABmpHeader(64, 64, bitCount, compression));

        AssertARefusalNaming(format, "biBitCount", 28, bitCount.ToString());
    }

    [Theory]
    // The two values the format pairs with a zero bit count, BI_JPEG and BI_PNG, where the pixel
    // data is a JPEG or a PNG stream rather than rows of BGR. The numbers are not from the game:
    // both installed bitmaps declare 24 beside compression 0, so a probe of their bytes cannot
    // exercise this. They are from the Windows SDK, read 2026-09-30 from the "constants for the
    // biCompression field" block of wingdi.h as published at
    // generation/WinSDK/RecompiledIdlHeaders/um/wingdi.h in github.com/microsoft/win32metadata:
    // BI_RGB 0, BI_RLE8 1, BI_RLE4 2, BI_BITFIELDS 3, BI_JPEG 4, BI_PNG 5. That header defines no
    // compression 6. The pairing itself is Microsoft Learn's BITMAPV5HEADER bV5BitCount table,
    // whose value 0 means "specified or implied by the JPEG or PNG file format". An earlier
    // revision of this file pinned 3 and 6 and said they had been read from the format; they had
    // not been, and the fact recorded below is that the game cannot catch that mistake.
    [InlineData(4)]
    [InlineData(5)]
    public void AZeroBitCountBesideJpegOrPngCompressionIsABitmapRatherThanARefusal(int compression)
    {
        // A JPEG or PNG payload declared beside one of those two compressions is exactly the case
        // the format gives a zero biBitCount to, so refusing that combination reports a genuine
        // image as "data" and blames a field that another field has already explained. It is what
        // makes the reading of the two fields together a rule rather than two independent checks: 0
        // with BI_RGB is a zeroed header, 0 with BI_JPEG is an image this build cannot show, and
        // only the first is a fault.
        AssetFormat format = AssetFormatDetector.Detect(ABmpHeader(64, 64, bitCount: 0, compression));

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.Equal("BMP image", format.Name);
        // The compression is named, because that is what a consumer reads to decide whether this
        // build can show the file - and 0-bit beside a JPEG stream is not a geometry.
        Assert.Contains("offset 30", format.Detail, StringComparison.Ordinal);
        Assert.Contains($"is {compression}", format.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ACompressedBitmapSaysSoRatherThanClaimingItIsUncompressed()
    {
        // Both game files declare BI_RGB, so a probe of their bytes cannot exercise this and a
        // Detail that left compression out would call a run-length-encoded bitmap plain BGR.
        AssetFormat format = AssetFormatDetector.Detect(ABmpHeader(64, 64, compression: 1));

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.Contains("offset 30", format.Detail, StringComparison.Ordinal);
        Assert.Contains("is 1", format.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGamesGreyscaleImagesAreClassifiedFromTheirHeaderAlone()
    {
        // The 18 bytes are all a Targa header carries before its first level, and they name the
        // image without any of it: 128x128 at offsets 12 and 14, pixel_depth 8 at 16, and a
        // colour_map_type of 0 at 1 that leaves no palette for those eight bits to index. Eight
        // bits a pixel is greyscale because there is no palette to select a colour from, and
        // image_type 3 says the same thing - so the name is built from the depth and the colour
        // map rather than from that byte.
        AssetFormat format = AssetFormatDetector.Detect(ATargaHeader(128, 128, pixelDepth: 8, imageType: 3));

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.Contains("greyscale", format.Name, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnEightBitTargaThatCarriesAColourMapIsNotCalledGreyscale()
    {
        // The same eight bits a pixel are a palette index when a colour map is present, and the
        // colour is then in the map rather than in the levels, so the name has to say which of the
        // two it found. Both game files declare colour_map_type 0, and both are greyscale because
        // of that byte and not in spite of their depth.
        AssetFormat format = AssetFormatDetector.Detect(ATargaHeader(pixelDepth: 8, imageType: 1, colourMapType: 1));

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.DoesNotContain("greyscale", format.Name, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AColourTargaIsNamedForTheDepthItDeclaresRatherThanForGreyscale()
    {
        AssetFormat format = AssetFormatDetector.Detect(ATargaHeader(64, 64, pixelDepth: 24, imageType: 2));

        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.DoesNotContain("greyscale", format.Name, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("64x64", format.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ATargaHeaderWhosePixelDepthTheFormatDoesNotDefineIsRefused()
    {
        // The format declares 8, 16, 24 or 32 bits a pixel, so 12 is not a depth it defines and
        // the bytes after the header cannot be read as anything. Both game files declare 8.
        AssetFormat format = AssetFormatDetector.Detect(ATargaHeader(pixelDepth: 12));

        AssertARefusalNaming(format, "pixel_depth", 16, "12");
    }

    [Fact]
    public void ATargaHeaderWithNoWidthOrHeightIsRefused()
    {
        AssertARefusalNaming(AssetFormatDetector.Detect(ATargaHeader(width: 0)), "width", 12, "0");
        AssertARefusalNaming(AssetFormatDetector.Detect(ATargaHeader(height: 0)), "height", 14, "0");
    }

    [Fact]
    public void AHeaderWhoseImageTypeIsNotOneTheFormatDefinesIsNotRefusedAtAll()
    {
        // There is no field to name: the byte at offset 2 is where a Targa's image_type would be,
        // and it is not a value the format defines, so the file is not a Targa this rule can speak
        // about. Blaming some other field would be a reason invented for a file the rule never
        // recognised, and it would then sit on every unknown asset in a listing.
        AssetFormat format = AssetFormatDetector.Detect(ATargaHeader(imageType: 4));

        Assert.Equal(AssetKind.Unknown, format.Kind);
        Assert.Equal("data", format.Name);
        Assert.Null(format.Detail);
    }

    [Fact]
    public void AHeaderCarryingAnIdFieldIsNotRefusedEitherBecauseItsOffsetsThenMeanNothing()
    {
        // id_length is how the format carries a text field ahead of the header, so a non-zero
        // value puts the image data past offset 18 and every field this rule would read is
        // somewhere else. Silence is the only honest answer.
        AssetFormat format = AssetFormatDetector.Detect(ATargaHeader(idLength: 4));

        Assert.Equal(AssetKind.Unknown, format.Kind);
        Assert.Equal("data", format.Name);
        Assert.Null(format.Detail);
    }

    [Fact]
    public void TheImageRulesDoNotClaimAFileTheStructuralHeuristicsAlreadyDescribe()
    {
        // Six zero bytes then a NUL-terminated printable name is a model, and a leading dword of
        // 1..43 is a tagged script. Both open with bytes a Targa header also uses, so if either
        // were read as an image header the heuristics below the image rules would never run.
        var model = new byte[AssetFormatDetector.ProbeLength];
        Encoding.ASCII.GetBytes("harry").CopyTo(model, 6);
        Assert.Equal(AssetKind.Model, AssetFormatDetector.Detect(model).Kind);

        var tagged = new byte[AssetFormatDetector.ProbeLength];
        BinaryPrimitives.WriteUInt32LittleEndian(tagged, 12);
        Assert.Equal(AssetKind.Script, AssetFormatDetector.Detect(tagged).Kind);
    }

    // A 54-byte bitmap probe, written field by field rather than through BmpWriter, because a
    // fixture built by the code under test can only show the code agreeing with itself. The bytes
    // are the 14-byte file header then the fields of a 40-byte BITMAPINFOHEADER at the offsets
    // docs/formats/arc.md records, and the defaults are the ones the installed brush.arc declares:
    // 64x64, one plane, 24 bits, BI_RGB, rows at offset 54. Each argument breaks exactly one of
    // them. biSizeImage at 34 and the two resolution fields at 38 and 42 stay zero, which is what
    // the installed Splash.arc declares; brush.arc declares 12,288 and 3,779 for the same three
    // fields, and this fixture does not reproduce those because nothing in the classification
    // reads them. bfSize at offset 2 is left zero, which the format allows and nothing here reads
    // either. No payload is written past 54, because classification stops at the header.
    private static byte[] ABmpHeader(
        int width = 64,
        int height = 64,
        int bitCount = 24,
        int compression = 0,
        int infoHeaderSize = 40)
    {
        var bytes = new byte[54];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14), infoHeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), height);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), (ushort)bitCount);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(30), compression);
        return bytes;
    }

    // The 18-byte Targa header, written field by field. The defaults are the bytes offsets 0..17
    // carry in the installed damp.arc and fade.arc, and offsets 3..11 are the array's own zeros
    // rather than writes, so it is visible which fields here are assertions and which are absence.
    private static byte[] ATargaHeader(
        int width = 128,
        int height = 128,
        int pixelDepth = 8,
        int imageType = 3,
        int idLength = 0,
        int colourMapType = 0)
    {
        var bytes = new byte[18];
        bytes[0] = (byte)idLength;
        bytes[1] = (byte)colourMapType;
        bytes[2] = (byte)imageType;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(12), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(14), (ushort)height);
        bytes[16] = (byte)pixelDepth;
        bytes[17] = 0x08;
        return bytes;
    }

    // Every refusal the detector reports says which field, where it is and what was found there,
    // because a classification that cannot explain itself is indistinguishable from a guess.
    // Asserted in three parts rather than as one sentence, so rewording the message around them
    // does not have to change this.
    private static void AssertARefusalNaming(AssetFormat format, string field, int offset, string value)
    {
        Assert.NotEqual(AssetKind.Image, format.Kind);
        Assert.NotNull(format.Detail);
        Assert.Contains(field, format.Detail, StringComparison.Ordinal);
        Assert.Contains($"offset {offset}", format.Detail, StringComparison.Ordinal);
        Assert.Contains($"is {value}", format.Detail, StringComparison.Ordinal);
    }
}
