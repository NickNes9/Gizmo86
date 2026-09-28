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
}
