using System.Buffers.Binary;
using Gizmo86.Core.Images;

namespace Gizmo86.Core.Tests.Images;

public sealed class StandaloneImageDecoderTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), "gizmo-standalone-image-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void KnownBmpNamesDecodeAsBitmaps()
    {
        byte[] bytes = BmpWriter.Write24(BmpImage.Create(2, 1,
            [0x11, 0x22, 0x33, 0xFF, 0x44, 0x55, 0x66, 0xFF]));

        foreach (string name in new[] { "brush.arc", "Splash.arc" })
        {
            StandaloneDecodedImage image = StandaloneImageDecoder.Decode(name, bytes);
            Assert.Equal("24-bit BI_RGB BMP", image.Format);
            Assert.Equal((2, 1), (image.Width, image.Height));
            Assert.Equal(8, image.Rgba32.Length);
        }
    }

    [Fact]
    public void KnownTargaNamesDecodeAsGreyscaleTarga()
    {
        byte[] bytes = GreyscaleWriter.Write(GreyscaleImage.Create(2, 1, [0x30, 0xA0]));

        foreach (string name in new[] { "damp.arc", "fade.arc" })
        {
            StandaloneDecodedImage image = StandaloneImageDecoder.Decode(name, bytes);
            Assert.Equal("8-bit greyscale Targa 2.0", image.Format);
            Assert.Equal((2, 1), (image.Width, image.Height));
            Assert.Equal(new byte[] { 0x30, 0x30, 0x30, 0xFF, 0xA0, 0xA0, 0xA0, 0xFF }, image.Rgba32);
        }
    }

    [Fact]
    public void UnknownArcNameIsNeverSniffedIntoAnImage()
    {
        byte[] bytes = BmpWriter.Write24(BmpImage.Create(1, 1, [1, 2, 3, 255]));

        InvalidDataException error = Assert.Throws<InvalidDataException>(() =>
            StandaloneImageDecoder.Decode("unlisted.arc", bytes));

        Assert.Contains("not one of the four known", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AKnownImageWithTheWrongFormatFailsByNameAndFormat()
    {
        byte[] bytes = GreyscaleWriter.Write(GreyscaleImage.Create(1, 1, [0x80]));

        InvalidDataException error = Assert.Throws<InvalidDataException>(() =>
            StandaloneImageDecoder.Decode("Splash.arc", bytes));

        Assert.Contains("Splash.arc", error.Message, StringComparison.Ordinal);
        Assert.Contains("malformed standalone BMP", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OversizedBmpDimensionsFailBeforePixelAllocation()
    {
        byte[] bytes = BmpWriter.Write24(BmpImage.Create(1, 1, [1, 2, 3, 255]));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), 4097);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), 4097);

        BmpFormatException error = Assert.Throws<BmpFormatException>(() => BmpImage.Decode(bytes));

        Assert.Contains("safe decode limit", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OversizedTargaDimensionsFailBeforeLevelAllocation()
    {
        byte[] bytes = GreyscaleWriter.Write(GreyscaleImage.Create(1, 1, [0x80]));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(12), 4097);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(14), 4097);

        GreyscaleFormatException error = Assert.Throws<GreyscaleFormatException>(() => GreyscaleImage.Decode(bytes));

        Assert.Contains("safe decode limit", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OversizedStandaloneFileIsRejectedBeforeItIsReadIntoMemory()
    {
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "Splash.arc");
        using (var file = File.Create(path)) file.SetLength(StandaloneImageDecoder.MaximumFileBytes + 1);

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => StandaloneImageDecoder.ReadFile(path));

        Assert.Contains("safe limit", error.Message, StringComparison.Ordinal);
    }
}
