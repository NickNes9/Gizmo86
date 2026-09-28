using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Decoding;

namespace Gizmo86.Core.Tests;

public class Dxt3DecoderTests
{
    private static byte[] DecodeSingleBlock(byte[] payload, int width = 4, int height = 4)
    {
        var rgba = new byte[width * height * 4];
        Dxt3Decoder.Decode(payload, width, height, rgba);
        return rgba;
    }

    [Fact]
    public void AlphaNibbleIsScaledAndApplied()
    {
        // 16-bit alpha word: pixel 0 gets nibble with value 8 -> alpha 8*17 = 136.
        var payload = new byte[16];
        payload[0] = 0x08; // pixel 0 nibble (LSB 4 bits)
        payload[1] = 0x00;
        // color sub-block: opaque black (c0=0x0000,c1=0xFFFE -> 3-color+transparent, but index 0 = black).
        // A BC2 block is 8 alpha bytes then 8 color bytes, so c0/c1 live at offset 8, not 2.
        payload[8] = 0x00; payload[9] = 0x00;
        payload[10] = 0xFE; payload[11] = 0xFF;

        byte[] rgba = DecodeSingleBlock(payload);
        Assert.Equal(136, rgba[0 * 4 + 3]); // alpha of pixel 0
    }

    [Fact]
    public void ColorHalfReusesBc1Block()
    {
        var payload = new byte[16];
        payload[0] = 0x0F;
        payload[1] = 0x00;
        // c0=0xFFFF (white), c1=0x0000 (black) -> 4-color, index 0 -> white, at the trailing color offset.
        payload[8] = 0xFF; payload[9] = 0xFF;
        payload[10] = 0x00; payload[11] = 0x00;

        byte[] rgba = DecodeSingleBlock(payload);
        Assert.Equal(255, rgba[0]);          // R: c0 white
        Assert.Equal(255, rgba[0 * 4 + 3]); // alpha nibble 0x0F * 17 = 255
    }

    [Fact]
    public void TruncationThrows()
    {
        var error = Assert.Throws<TxflException>(() => Dxt3Decoder.Decode(new byte[12], 4, 4, new byte[64]));
        Assert.Contains("payload", error.Message, StringComparison.Ordinal);
    }
}
