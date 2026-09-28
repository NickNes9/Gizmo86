using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Decoding;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public class Dxt1EncoderTests
{
    private static byte[] SolidBlock(byte r, byte g, byte b, byte a = 255)
    {
        var pixels = new byte[16 * 4];
        for (int i = 0; i < 16; i++)
        {
            pixels[i * 4 + 0] = r;
            pixels[i * 4 + 1] = g;
            pixels[i * 4 + 2] = b;
            pixels[i * 4 + 3] = a;
        }
        return pixels;
    }

    [Fact]
    public void SolidBlockEncodesToEightBytes()
    {
        byte[] encoded = Dxt1Encoder.CompressBlock(SolidBlock(0, 0, 0));
        Assert.Equal(8, encoded.Length);
    }

    [Fact]
    public void SolidBlockDecodesBackExact()
    {
        byte[] block = SolidBlock(132, 65, 33); // 565-exact: R=132 = (16<<3)|(16>>2), G=65 = (16<<2)|(16>>4), B=33 = (4<<3)|(4>>2)
        byte[] encoded = Dxt1Encoder.CompressBlock(block);
        var decoded = new byte[16 * 4];
        Dxt1Decoder.Decode(encoded, 4, 4, decoded);
        Assert.Equal(block, decoded);
    }

    [Fact]
    public void FullyTransparentBlockIsCanonical()
    {
        byte[] encoded = Dxt1Encoder.CompressBlock(SolidBlock(0, 0, 0, 0));
        // All indices are 3 (0xFFFF...), endpoints c0=0x0000,c1=0x0001 -> 3-color+transparent.
        Assert.Equal(new byte[] { 0x00, 0x00, 0x01, 0x00, 0xFF, 0xFF, 0xFF, 0xFF }, encoded);
    }

    [Fact]
    public void TransparentModeKeepsIndexThreeOnTransparentPixels()
    {
        var block = SolidBlock(200, 100, 50, 0);
        byte[] encoded = Dxt1Encoder.CompressBlock(block);
        var decoded = new byte[16 * 4];
        Dxt1Decoder.Decode(encoded, 4, 4, decoded);
        for (int i = 0; i < 16; i++)
            Assert.Equal(0, decoded[i * 4 + 3]); // all transparent
    }

    [Fact]
    public void TransparentBlockOpaquePixelsAlwaysDecodeOpaque()
    {
        // A transparent block forces the transparent palette [c0, c1, (c0+c1)/2, (0,0,0,0)].
        // Opaque pixels are matched against the three color entries only — never the transparent
        // slot — so every source-opaque pixel decodes with alpha 255. The opaque colors span
        // hues far from the dark endpoint, which is the arrangement most likely to accidentally
        // favour (0,0,0,0). This pins the plan's "never assign index 3 to an opaque pixel"
        // contract (T7-R1).
        var block = new byte[16 * 4];
        for (int i = 1; i < 16; i++)
        {
            block[i * 4 + 0] = (byte)(i * 12);
            block[i * 4 + 1] = (byte)(200 - i * 10);
            block[i * 4 + 2] = (byte)(40 + i * 10);
            block[i * 4 + 3] = 255;
        }
        // Pixel 0 stays all-zero: the one transparent pixel.

        byte[] encoded = Dxt1Encoder.CompressBlock(block);
        var decoded = new byte[16 * 4];
        Dxt1Decoder.Decode(encoded, 4, 4, decoded);
        for (int i = 0; i < 16; i++)
            Assert.Equal(i == 0 ? 0 : 255, decoded[i * 4 + 3]);
    }

    [Fact]
    public void DeterministicForSameInput()
    {
        byte[] first = Dxt1Encoder.CompressBlock(SolidBlock(55, 66, 77));
        byte[] second = Dxt1Encoder.CompressBlock(SolidBlock(55, 66, 77));
        Assert.Equal(first, second);
    }

    [Fact]
    public void OpaqueBlockIgnoresAlphaWhenWriteAlphaFalse()
    {
        var block = SolidBlock(200, 100, 50, 0);
        byte[] withAlpha = Dxt1Encoder.EncodeBody(block, 4, 4, true);
        byte[] noAlpha = Dxt1Encoder.EncodeBody(block, 4, 4, false);
        var decodedOpaque = new byte[16 * 4];
        Dxt1Decoder.Decode(noAlpha, 4, 4, decodedOpaque);
        for (int i = 0; i < 16; i++)
            Assert.Equal(255, decodedOpaque[i * 4 + 3]); // forced opaque
        Assert.NotEqual(withAlpha, noAlpha);
    }

    [Fact]
    public void EncodeBodyRejectsBadDimensions()
    {
        Assert.Throws<ArgumentException>(() => Dxt1Encoder.EncodeBody(new byte[16 * 4], 5, 4, true));
        Assert.Throws<ArgumentException>(() => Dxt1Encoder.EncodeBody(new byte[16 * 4], 4, 5, true));
        Assert.Throws<ArgumentException>(() => Dxt1Encoder.EncodeBody(new byte[15 * 4], 4, 4, true));
    }
}
