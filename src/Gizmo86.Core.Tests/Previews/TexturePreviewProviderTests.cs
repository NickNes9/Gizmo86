using System.Buffers.Binary;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Images;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests.Previews;

// The one IPreviewProvider implementation, exercised without a UI in the loop: every assertion is
// on a PreviewResult, and the PNG inside it is decoded back by the repository's own independent
// reader so a provider that framed the image wrongly cannot pass by comparing bytes to itself.
//
// Three things are pinned here beyond the codec plumbing, because they are the ones a pane
// actually gets wrong. CanPreview answers about a kind and not about a per-entry label, so the
// GameCube name comes back true and the LFXT payload then arrives as Undecodable with the
// header's own message. Cancellation produces a cancelled task rather than a reported failure. And
// a payload that no decoder here can read is Undecodable - a claimed format the decoder refused -
// which is a different thing from Unsupported (nothing claimed it) and from Failed (the claimed
// work itself went wrong).
public sealed class TexturePreviewProviderTests
{
    // A deterministic per-pixel pattern. No value here is chosen for how it survives a codec: the
    // oracle for every parity assertion below is the decoder's own output, so a ramp is enough and
    // a permutation or a channel swap in the provider cannot pass. firstRampRow moves the window
    // read, and exists because the ramp's own (0,0) is (0,0,0): on a black pixel red and blue are
    // the same byte, so nothing asserted about that pixel can tell the two channels apart.
    private static byte[] Ramp(int width, int height, int firstRampRow = 0)
    {
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int row = y + firstRampRow;
                int i = (y * width + x) * 4;
                rgba[i + 0] = (byte)(x * 7 + row * 3);
                rgba[i + 1] = (byte)(x ^ (row * 5));
                rgba[i + 2] = (byte)(x + row);
                rgba[i + 3] = (byte)(row == 0 ? 255 : 200);
            }
        return rgba;
    }

    private static byte[] Dxt1File(int width, int height) =>
        TxflCodec.EncodeDxt1(Ramp(width, height), width, height, "meet");

    private static byte[] BmpFile(int width, int height, int firstRampRow = 0) =>
        BmpWriter.Write24(BmpImage.Create(width, height, Ramp(width, height, firstRampRow)));

    private static byte[] GreyscaleFile(int width, int height, byte[] levels) =>
        GreyscaleImage.Encode(GreyscaleImage.Create(width, height, levels));

    // The format a Targa-carrying entry is probed as, and the one a bitmap is. Only the kind
    // matters to this provider, but the rest of the record is filled in as the detector fills it
    // so a future change that starts reading Name is visible here rather than invisible.
    private static readonly AssetFormat TextureFormat =
        new(AssetKind.Texture, "TXFL texture", "meet - 8x8 - Dxt1");

    private static readonly AssetFormat BmpFormat =
        new(AssetKind.Image, "BMP image", "4x4 - 24-bit");

    private static readonly AssetFormat GreyscaleFormat =
        new(AssetKind.Image, "Targa greyscale image",
            "4x2 - 8-bit levels rather than palette indices, because colour_map_type at offset 1 is 0 - image_type 3 at offset 2");

    private static PreviewRequest Request(byte[] bytes, string name, AssetFormat format) =>
        new(bytes, name, format);

    // The decoder's own message, taken by decoding the same bytes and catching what it threw. Using
    // the decoder as the oracle rather than a restatement of the text is the point: a provider that
    // wrote its own explanation would still pass an assertion written by copying it, and would
    // fail this one.
    private static string TxflMessage(byte[] file)
    {
        try
        {
            TxflCodec.Decode(file);
        }
        catch (TxflException error)
        {
            return error.Message;
        }
        throw new InvalidOperationException("The fixture decodes, so there is no message to compare against.");
    }

    private static string BmpMessage(byte[] file)
    {
        try
        {
            BmpImage.Decode(file);
        }
        catch (BmpFormatException error)
        {
            return error.Message;
        }
        throw new InvalidOperationException("The fixture decodes, so there is no message to compare against.");
    }

    private static string GreyscaleMessage(byte[] file)
    {
        try
        {
            GreyscaleImage.Decode(file);
        }
        catch (GreyscaleFormatException error)
        {
            return error.Message;
        }
        throw new InvalidOperationException("The fixture decodes, so there is no message to compare against.");
    }

    private static string HeaderMessage(byte[] file)
    {
        try
        {
            TxflHeader.Parse(file);
        }
        catch (TxflException error)
        {
            return error.Message;
        }
        throw new InvalidOperationException("The fixture parses, so there is no message to compare against.");
    }

    [Theory]
    [InlineData(AssetKind.Texture, true)]
    [InlineData(AssetKind.Image, true)]
    [InlineData(AssetKind.Unknown, false)]
    [InlineData(AssetKind.Model, false)]
    [InlineData(AssetKind.Geometry, false)]
    [InlineData(AssetKind.Audio, false)]
    [InlineData(AssetKind.Script, false)]
    [InlineData(AssetKind.Font, false)]
    [InlineData(AssetKind.Data, false)]
    public void CanPreviewClaimsExactlyTheTwoKindsThisProviderDecodes(AssetKind kind, bool expected)
    {
        var provider = new TexturePreviewProvider();

        Assert.Equal(expected, provider.CanPreview(new AssetFormat(kind, "a label", "a detail")));
    }

    [Theory]
    // The two names the detector returns for AssetKind.Texture. A provider keying on one of them
    // answers about a label rather than about a kind, and the second row is the one it gets wrong.
    [InlineData(AssetKind.Texture, "TXFL texture", null)]
    [InlineData(AssetKind.Texture, "GameCube TXFL texture", null)]
    // Neither of these two names is one the detector returns. They are here because a per-entry
    // label is the wrong axis to key on whatever it happens to say, and a provider that compared
    // whole records would refuse both.
    [InlineData(AssetKind.Texture, "not a label the detector returns", "256x256 - Dxt1")]
    [InlineData(AssetKind.Image, "BMP image", "64x64 - 24-bit")]
    [InlineData(AssetKind.Image, "Targa greyscale image", "128x128 - 8-bit levels rather than palette indices, because colour_map_type at offset 1 is 0 - image_type 3 at offset 2")]
    [InlineData(AssetKind.Image, "PNG image", null)]
    [InlineData(AssetKind.Image, "Targa 24-bit colour image", "128x128 - 24 bits a pixel - colour_map_type at offset 1 is 0 - image_type 2 at offset 2")]
    public void OnlyTheKindDecidesWhetherAFormatIsClaimed(AssetKind kind, string name, string? detail)
    {
        var provider = new TexturePreviewProvider();

        Assert.True(provider.CanPreview(new AssetFormat(kind, name, detail)));
    }

    [Fact]
    public async Task AFormatNothingClaimsIsUnsupportedAndQueuesNoWork()
    {
        var provider = new TexturePreviewProvider();
        var request = Request([1, 2, 3, 4], "quickdat.dat", new AssetFormat(AssetKind.Script, "Script or typed data", "Leading type tag 1."));

        Task<PreviewResult> task = provider.LoadAsync(request, CancellationToken.None);

        // Synchronously complete, before the await: a format no provider claims has nothing to
        // decode, and the test distinguishes that from a task that merely finished quickly.
        Assert.True(task.IsCompletedSuccessfully);
        var result = await task;
        Assert.Equal(PreviewResultKind.Unsupported, result.Kind);
        Assert.Null(result.Png);
        Assert.Null(result.Width);
        Assert.Null(result.Height);
        Assert.Null(result.Detail);
    }

    [Fact]
    public async Task AFullSizeTextureBecomesAPngWhosePixelsAreTheDecodesOwn()
    {
        byte[] file = Dxt1File(8, 8);
        byte[] expected = TxflCodec.Decode(file).Rgba32;
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "meet", TextureFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        // Nothing to explain about a success, so Detail is null rather than a restatement.
        Assert.Null(result.Detail);
        Assert.NotNull(result.Png);
        Assert.Equal(8, result.Width);
        Assert.Equal(8, result.Height);
        var (width, height, pixels) = PreviewPng.Read(result.Png!);
        Assert.Equal((8, 8), (width, height));
        Assert.Equal(expected, pixels);
    }

    [Fact]
    public async Task AFullSizePreviewIsExactlyTheBytesPngWriterProducesForTheSamePixels()
    {
        byte[] file = Dxt1File(8, 8);
        byte[] expected = TxflCodec.Decode(file).Rgba32;
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "meet", TextureFormat), CancellationToken.None);

        // Byte equality, not pixel equality: the full-size case is the encoder's own pass-through,
        // so anything a second encode path added would show up here as a difference in the file
        // and not merely as a difference in the picture.
        Assert.Equal(PngWriter.Encode(8, 8, expected), result.Png);
    }

    [Fact]
    public async Task ABitmapBecomesAPngWhosePixelsAreTheDecodesOwn()
    {
        byte[] file = BmpFile(4, 4);
        byte[] expected = BmpImage.Decode(file).Rgba;
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "brush.arc", BmpFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        Assert.Equal(4, result.Width);
        Assert.Equal(4, result.Height);
        var (_, _, pixels) = PreviewPng.Read(result.Png!);
        Assert.Equal(expected, pixels);
    }

    [Fact]
    public async Task TheFirstPreviewedBitmapPixelIsTheFirstRowOfTheFileReadAsBgr()
    {
        // Read from the ramp's second row, because the ramp's (0,0) is (0,0,0) and on a black pixel
        // red and blue are the same byte - the channel assertions below would compare 0 with 0 and
        // hold under a swap, so the fact would be named for a check it could not make. Ramp's (0,1)
        // is 3, 5, 1 in colour, red 3 against blue 1. The geometry is untouched by the shift: still
        // four rows, still 54 bytes of header, still a 12-byte stride.
        byte[] file = BmpFile(4, 4, firstRampRow: 1);
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "brush.arc", BmpFormat), CancellationToken.None);
        var (_, _, pixels) = PreviewPng.Read(result.Png!);

        // The arithmetic, so the assertion is checkable by hand: a 4-pixel row is 12 bytes after
        // padding, the rows are stored in the image's own order, and the file header and the 40-byte
        // DIB header occupy 14 + 40 = 54 bytes - so the file's first image row starts at 54, and its
        // first pixel's three bytes are B, G, R, which is why the R byte is two further in.
        // At 54..56 that is the pixel 1, 5, 3, and the preview has to answer 3, 5, 1.
        //
        // The row this reads is the assertion that matters. A preview whose rows are reversed is
        // still byte-identical to its own input, so nothing above can see it: this names the
        // physical row in the FILE and requires the preview's first pixel to come from the file's
        // FIRST row. A reversal would answer with the row at 54 + 3*12 = 90 instead.
        int firstRowOffset = BmpWriter.PixelOffset;
        Assert.Equal(3, file[firstRowOffset + 2]);
        Assert.Equal(5, file[firstRowOffset + 1]);
        Assert.Equal(1, file[firstRowOffset + 0]);
        Assert.Equal(file[firstRowOffset + 2], pixels[0]);
        Assert.Equal(file[firstRowOffset + 1], pixels[1]);
        Assert.Equal(file[firstRowOffset + 0], pixels[2]);
        // The previewed first row is the file's first row, and the file's LAST row is a different
        // pixel - so this fails on a reversal rather than passing by symmetry.
        Assert.NotEqual(
            file[firstRowOffset + 2],
            file[BmpWriter.PixelOffset + 3 * BmpWriter.RowStride(4) + 2]);
        // 255 rather than the ramp's 200: a 24-bit bitmap carries no alpha byte a pixel, so
        // BmpImage.Decode writes 0xFF into that fourth byte of every pixel it decodes.
        Assert.Equal(255, pixels[3]);
    }

    [Fact]
    public async Task AGreyscaleImageBecomesGreyscalePixelsWithAnOpaqueAlpha()
    {
        byte[] levels = [0, 17, 85, 128, 170, 200, 255, 64];
        byte[] file = GreyscaleFile(4, 2, levels);
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "damp.arc", GreyscaleFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        Assert.Equal(4, result.Width);
        Assert.Equal(2, result.Height);
        var (_, _, pixels) = PreviewPng.Read(result.Png!);
        // One level byte a pixel, repeated into the three colour channels, with an opaque alpha:
        // the four-byte runs below are 0,0,0,255 / 17,17,17,255 / 85,85,85,255 / 128,128,128,255
        // and so on, ending 255,255,255,255 / 64,64,64,255.
        for (int i = 0; i < levels.Length; i++)
        {
            Assert.Equal(levels[i], pixels[i * 4 + 0]);
            Assert.Equal(levels[i], pixels[i * 4 + 1]);
            Assert.Equal(levels[i], pixels[i * 4 + 2]);
            Assert.Equal(255, pixels[i * 4 + 3]);
        }
    }

    [Fact]
    public async Task TheGreyscalePreviewWritesTheLevelsInTheOrderTheDecoderReturnsThem()
    {
        byte[] levels = [0, 17, 85, 128, 170, 200, 255, 64];
        byte[] file = GreyscaleFile(4, 2, levels);
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "damp.arc", GreyscaleFormat), CancellationToken.None);
        var (_, _, pixels) = PreviewPng.Read(result.Png!);

        // Which way up the game draws these rows is not settled, and this says nothing about it:
        // docs/formats/arc.md records it as open question 6, because a decoder and a writer
        // agreeing on the wrong order still round-trip exactly. What is pinned is the narrower
        // claim this provider can support - it adds no reordering of its own, so the preview's
        // first pixel is the decoder's first level and its last is the decoder's last.
        Assert.Equal(levels[0], pixels[0]);
        Assert.Equal(levels[^1], pixels[(levels.Length - 1) * 4]);
    }

    [Fact]
    public async Task AnImageAtTheThumbnailBoundIsReducedToThatBound()
    {
        byte[] file = Dxt1File(256, 256);
        var provider = new TexturePreviewProvider(TexturePreviewProvider.ThumbnailEdge);

        var result = await provider.LoadAsync(Request(file, "meet", TextureFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        var (width, height, _) = PreviewPng.Read(result.Png!);
        Assert.Equal((128, 128), (width, height));
    }

    [Fact]
    public async Task AThumbnailReportsTheEdgesOfItsOwnPngRatherThanTheSourceTexture()
    {
        byte[] file = Dxt1File(256, 64);
        var provider = new TexturePreviewProvider(64);

        var result = await provider.LoadAsync(Request(file, "meet", TextureFormat), CancellationToken.None);

        // The longer edge drives the scale, which is ThumbnailEncoder's own rule, so a 256x64
        // texture at a 64px bound is a 64x16 thumbnail. The reported pair and the decoded image
        // are asserted together because asserting either alone would pass if both were wrong in
        // the same way - and a provider that reported the source's 256x64 while producing a
        // 64x16 PNG is exactly the defect PreviewResult's own comment rules out.
        Assert.Equal((64, 16), (result.Width, result.Height));
        var (width, height, _) = PreviewPng.Read(result.Png!);
        Assert.Equal((64, 16), (width, height));
    }

    [Fact]
    public async Task ATextureAlreadyInsideTheBoundIsNotResampled()
    {
        byte[] file = Dxt1File(8, 8);
        byte[] expected = TxflCodec.Decode(file).Rgba32;
        var provider = new TexturePreviewProvider(TexturePreviewProvider.ThumbnailEdge);

        var result = await provider.LoadAsync(Request(file, "meet", TextureFormat), CancellationToken.None);

        Assert.Equal((8, 8), (result.Width, result.Height));
        var (_, _, pixels) = PreviewPng.Read(result.Png!);
        Assert.Equal(expected, pixels);
    }

    [Fact]
    public async Task ATextureTheDecoderRefusesComesBackUndecodableCarryingTheDecodersOwnMessage()
    {
        // A complete 8x8 DXT1 texture with its last two blocks removed: 4 blocks is 32 payload
        // bytes, so 24 remain and the block decoder refuses the file rather than reading past it.
        byte[] file = Dxt1File(8, 8)[..^8];
        string expected = TxflMessage(file);
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "meet", TextureFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.Equal(expected, result.Detail);
        Assert.Null(result.Png);
        Assert.Null(result.Width);
        Assert.Null(result.Height);
    }

    [Fact]
    public async Task AGameCubeTextureIsUndecodableWithTheHeadersOwnMessage()
    {
        // The minor Task 3 deferred made this load-bearing. A GameCube LFXT texture is also
        // AssetKind.Texture, so a provider that keys on Kind claims it, and the honest outcome from
        // a codec that reads the PC format only is Undecodable naming the magic it found. If this
        // were Allowed to escape as an exception, one entry would take a listing down with it.
        byte[] file = "LFXT"u8.ToArray();
        string expected = HeaderMessage(file);
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "cubble", TextureFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.Equal(expected, result.Detail);
        Assert.Contains("LFXT", result.Detail, StringComparison.Ordinal);
        Assert.Null(result.Png);
        Assert.Null(result.Width);
        Assert.Null(result.Height);
    }

    [Fact]
    public async Task AClaimedTextureCarryingNoTextureMagicIsUndecodable()
    {
        byte[] file = new byte[64];
        string expected = TxflMessage(file);
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "not-a-texture", TextureFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.Equal(expected, result.Detail);
    }

    [Fact]
    public async Task AnAnRgba32TexturePreviewsThePayloadsOwnBytes()
    {
        // Hand-built through TxflHeader.Save so nothing stands between the file and its payload:
        // four distinct quadruples, which is enough that a row flip, a transpose or a channel
        // swap in the provider would all show up as a different picture.
        var header = new TxflHeader("direct", TxflPixelFormat.Rgba32, 2, 2, 0, 0, 0);
        byte[] headerBytes = header.Save("direct");
        byte[] file = new byte[headerBytes.Length + 16];
        headerBytes.CopyTo(file, 0);
        for (int i = 0; i < 4; i++)
        {
            file[headerBytes.Length + i * 4 + 0] = (byte)(i * 40 + 1);
            file[headerBytes.Length + i * 4 + 1] = (byte)(i * 40 + 2);
            file[headerBytes.Length + i * 4 + 2] = (byte)(i * 40 + 3);
            file[headerBytes.Length + i * 4 + 3] = (byte)(i * 40 + 4);
        }
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "direct", TextureFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        var (_, _, pixels) = PreviewPng.Read(result.Png!);
        Assert.Equal(TxflCodec.Decode(file).Rgba32, pixels);
        // The end-to-end hand check, measured on 2026-09-30 rather than derived: the header is 31
        // bytes, so the payload starts there, and for a 2x2 the decoder returns those 16 payload
        // bytes in the payload's own order - 01020304 292A2B2C 51525354 797A7B7C - which is what
        // the PNG carries. The two assertions together trust nothing: the first checks the provider
        // against the decoder, and this one checks both against bytes a person can read. A change
        // to the decoder's ordering would fail here, and the hex is what it would be measured
        // against.
        Assert.Equal(31, headerBytes.Length);
        Assert.Equal("01020304292A2B2C51525354797A7B7C", Convert.ToHexString(file.AsSpan(headerBytes.Length)));
        Assert.Equal(new byte[]
        {
            1, 2, 3, 4,
            41, 42, 43, 44,
            81, 82, 83, 84,
            121, 122, 123, 124,
        }, pixels);
    }

    [Fact]
    public async Task AnImagePayloadThatIsTargaShapedButNotGreyscaleIsUndecodable()
    {
        // An 18-byte Targa header declaring image_type 2 and pixel_depth 24 with no pixels behind
        // it. The two leading bytes identify the container and the decoder owns what is inside
        // it, so a true-colour Targa is reported with the greyscale codec's own message about the
        // field it will not read - not as a failure to recognise anything.
        byte[] file = new byte[18];
        file[2] = 2;
        file[16] = 24;
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(14), 4);
        file[17] = 0x28;
        string expected = GreyscaleMessage(file);
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "colour.tga", GreyscaleFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.Equal(expected, result.Detail);
    }

    [Fact]
    public async Task AColourMappedTargaIsHandedToTheGreyscaleDecoderToo()
    {
        // colour_map_type 1 rather than 0: the format defines it as a container carrying a palette,
        // so this is still a Targa header and still not something the greyscale decoder can read.
        // A provider that demanded a zero here would report Failed instead, which would be a
        // statement about the container where the truth is about the image inside it.
        byte[] file = new byte[18];
        file[1] = 1;
        file[2] = 1;
        file[16] = 8;
        string expected = GreyscaleMessage(file);
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "indexed.tga", GreyscaleFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.Equal(expected, result.Detail);
        Assert.Contains("colour_map_type", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APayloadWhoseSecondByteIsNotAColourMapTypeIsUndecodable()
    {
        // 0x00 0x02: the second byte is neither 0 nor 1, so it is not the colour map type of a
        // Targa header and there is no container here to hand to a decoder. This is the boundary
        // of the dispatch rule, and the state it reports is Undecodable rather than Failed because
        // what happened is that no decoder claimed the bytes - which is what Undecodable is for -
        // and not that reading them went wrong. The colour-mapped case above is Undecodable too,
        // and the two are told apart by the Detail rather than by the state: that one names a
        // field inside a Targa the greyscale codec owns, this one names the bytes it was handed.
        byte[] file = [0x00, 0x02, 0x03, 0x00, 0x00];
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "damp.arc", GreyscaleFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.NotNull(result.Detail);
        Assert.Contains("5 bytes are neither", result.Detail, StringComparison.Ordinal);
        // Four leading bytes, which is what NotDecodable quotes: 00 02 03 00.
        Assert.Contains("0x00020300", result.Detail, StringComparison.Ordinal);
        Assert.Null(result.Png);
        Assert.Null(result.Width);
        Assert.Null(result.Height);
    }

    [Fact]
    public async Task ABitmapShapedPayloadItsOwnHeaderRefusesIsUndecodable()
    {
        // "BM" and a 40-byte DIB header declaring 8 bits a pixel, with no pixels behind it. The two
        // magic bytes are enough to pick the bitmap decoder and no more: the DIB header's own
        // fields are what that decoder checks, so an 8-bit bitmap arrives as Undecodable with the
        // bit count named rather than being mis-routed to the greyscale decoder.
        byte[] file = new byte[54];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), BmpWriter.PixelOffset);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(14), BmpWriter.InfoHeaderLength);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(18), 4);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(22), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(26), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(28), 8);
        string expected = BmpMessage(file);
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "8bit.bmp", BmpFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.Equal(expected, result.Detail);
    }

    [Fact]
    public async Task APayloadNeitherDecoderRecognisesIsUndecodableAndTheDetailNamesWhatWasFound()
    {
        // Claimed as an image by the format that travelled in with the request, and a zip local
        // file header rather than anything either decoder reads. Undecodable rather than Failed,
        // because a format was claimed and the decoder refused the bytes - which is what
        // PreviewResult defines Undecodable as - and not because the work went wrong. A PNG is the
        // case that makes the distinction matter: the detector calls one Image, CanPreview claims
        // it, and reporting Failed would tell the user their file could not be read when the truth
        // is that this build does not decode that family.
        byte[] file = [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00];
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "brush.arc", BmpFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.Null(result.Png);
        Assert.Null(result.Width);
        Assert.Null(result.Height);
        Assert.NotNull(result.Detail);
        // The length and the leading bytes, so the pane can say what it was handed rather than
        // only what it wanted.
        Assert.Contains("6 bytes are neither", result.Detail, StringComparison.Ordinal);
        Assert.Contains("0x504B0304", result.Detail, StringComparison.Ordinal);
        Assert.Contains("\"BM\"", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APngClaimedAsAnImageIsUndecodableBecauseThisBuildDoesNotReadThatFamily()
    {
        // The defect this fact exists for. AssetFormatDetector returns AssetKind.Image for a PNG
        // signature, CanPreview claims AssetKind.Image - and it has to, because keying on anything
        // finer is keying on a per-entry label - while the two decoders here read a bitmap and an
        // 8-bit greyscale Targa and nothing else. So a PNG reaches the dispatch, matches neither
        // container, and its outcome has to be the state that says "a format a provider claims, and
        // the decoder refused them". Reported as Failed it would reach the pane's default branch
        // and be titled "Could not be read", which is a statement about the user's file.
        //
        // No archive entry in the installed game is a PNG - NoArchiveEntryIsClaimedAsAnImage
        // sweeps all 16,322 and finds none - so this is a hand-built payload and says so. The
        // classification is the detector's own rather than restated, which is what makes the fact
        // about the provider's routing rather than about a fixture.
        byte[] file = PngWriter.Encode(2, 2, [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255]);
        AssetFormat format = AssetFormatDetector.Detect(file.AsSpan(0, Math.Min(AssetFormatDetector.ProbeLength, file.Length)));
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(Request(file, "logo.png", format), CancellationToken.None);

        // Both halves of the premise, asserted rather than assumed: the detector does call a PNG an
        // image, and the provider does claim that kind. A change to either would make this fact
        // pass for the wrong reason.
        Assert.Equal(AssetKind.Image, format.Kind);
        Assert.Equal("PNG image", format.Name);
        Assert.True(provider.CanPreview(format), "The premise is that a PNG-shaped entry is claimed.");

        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.Null(result.Png);
        Assert.Null(result.Width);
        Assert.Null(result.Height);
        // The refusal names both families this provider does read, so the pane can tell the user
        // what its build can show rather than only that something went wrong.
        Assert.NotNull(result.Detail);
        Assert.Contains("a bitmap and an 8-bit greyscale Targa", result.Detail, StringComparison.Ordinal);
        // And the bytes it was actually handed, as far as NotDecodable quotes them - four leading
        // bytes, 89 50 4E 47, which are the first four of the eight-byte PNG signature and are
        // neither a bitmap's "BM" nor a Targa's zero id length.
        Assert.Contains("0x89504E47", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEmptyClaimedPayloadIsUndecodableRatherThanThrowingOrReadingPastTheEnd()
    {
        // A zero-length ReadOnlyMemory is a legal request, and CanPreview has already said yes to
        // it, so the dispatch has to look at the length before it reads the two bytes its rules
        // compare. An index-out-of-range caught on the way out would report the same state as the
        // refusal below, so the assertion is on the message: it has to name what was found, not how
        // the read went wrong.
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(
            new PreviewRequest(ReadOnlyMemory<byte>.Empty, "empty", BmpFormat), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Undecodable, result.Kind);
        Assert.NotNull(result.Detail);
        Assert.Contains("0 bytes are neither", result.Detail, StringComparison.Ordinal);
        // An empty payload says it is empty, rather than describing leading bytes it does not have
        // or reporting how an index-out-of-range on one of them went.
        Assert.Contains("The payload is empty", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAlreadyCancelledTokenYieldsACancelledTaskAndNoResult()
    {
        // The pre-check in LoadAsync is what makes this prompt, and the measurement that forced it
        // is worth keeping in the report: handed an already-cancelled token, Task.Run returns a
        // task still in WaitingToRun, which only becomes Canceled when the scheduler reaches the
        // work item. Asserting IsCanceled before the await is therefore also what distinguishes
        // "no work was started" from "the work ran and then noticed". The await pins the other
        // half: a cancel that arrived as a PreviewResult would be a cancel reported as something
        // else.
        byte[] file = Dxt1File(8, 8);
        var provider = new TexturePreviewProvider();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Task<PreviewResult> task = provider.LoadAsync(Request(file, "meet", TextureFormat), cancellation.Token);

        Assert.True(task.IsCanceled);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    [Fact]
    public async Task ARepeatedLoadOfTheSameBytesProducesTheSamePng()
    {
        // The browser caches the bytes it is handed, so a second load of one entry has to return
        // the same file or the cache is a source of visible jitter. The two calls are concurrent,
        // so this also says the provider holds nothing between them.
        byte[] file = Dxt1File(64, 64);
        var provider = new TexturePreviewProvider(TexturePreviewProvider.ThumbnailEdge);

        PreviewResult[] results = await Task.WhenAll(
            provider.LoadAsync(Request(file, "meet", TextureFormat), CancellationToken.None),
            provider.LoadAsync(Request(file, "meet", TextureFormat), CancellationToken.None),
            provider.LoadAsync(Request(file, "meet", TextureFormat), CancellationToken.None));

        Assert.Equal(PreviewResultKind.Ready, results[0].Kind);
        Assert.Equal(results[0].Png, results[1].Png);
        Assert.Equal(results[1].Png, results[2].Png);
    }

    [Fact]
    public void ANullRequestIsRejected()
    {
        var provider = new TexturePreviewProvider();

        // The null check is synchronous, before any task exists, which is why the lambda discards
        // the result rather than awaiting it: xUnit binds a Task-returning lambda to ThrowsAsync,
        // and what is under test here is the throw and not a faulted task.
        Assert.Throws<ArgumentNullException>(
            () => { _ = provider.LoadAsync(null!, CancellationToken.None); });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ABoundBelowOneIsRejected(int maxEdge)
    {
        // ThumbnailEncoder refuses the same bound, but refusing it in the constructor means a
        // provider cannot be built one that would throw on every load.
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => new TexturePreviewProvider(maxEdge));

        Assert.Equal("maxEdge", error.ParamName);
    }
}

// TestPngReader takes a path, and a preview hands over bytes. The file is a unique name under TEMP
// and is deleted in a finally, so a parallel run of these facts does not collide and a failing
// assertion does not leave anything behind.
internal static class PreviewPng
{
    public static (int Width, int Height, byte[] Rgba) Read(byte[] png)
    {
        string path = Path.Combine(Path.GetTempPath(), "gizmo86-preview-" + Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(path, png);
        try
        {
            return TestPngReader.Read(path);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
