using System.Buffers.Binary;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Decoding;

namespace Gizmo86.Core.Tests;

public class Dxt1DecoderTests
{
    private static byte[] Block(ushort c0, ushort c1, uint indices) =>
        new[] { (byte)c0, (byte)(c0 >> 8), (byte)c1, (byte)(c1 >> 8) }
            .Concat(new[] { (byte)indices, (byte)(indices >> 8), (byte)(indices >> 16), (byte)(indices >> 24) })
            .ToArray();

    private static byte[] DecodeSingleBlock(byte[] payload, int width = 4, int height = 4)
    {
        var rgba = new byte[width * height * 4];
        Dxt1Decoder.Decode(payload, width, height, rgba);
        return rgba;
    }

    [Fact]
    public void OpaqueFourColorBlockWithAllZeroIndices()
    {
        // c0=0x0000 (black), c1=0xFFFF (white): c0 < c1, so this would be 3-color+transparent.
        // Use c0 > c1 with c0=0xFFFF (white), c1=0x0000 (black) -> 4-color.
        byte[] rgba = DecodeSingleBlock(Block(0xFFFF, 0x0000, 0)); // all indices 0
        for (int p = 0; p < 16; p++)
        {
            Assert.Equal(255, rgba[p * 4 + 0]); // R, all white
            Assert.Equal(255, rgba[p * 4 + 1]);
            Assert.Equal(255, rgba[p * 4 + 2]);
            Assert.Equal(255, rgba[p * 4 + 3]);
        }
    }

    [Fact]
    public void TransparentModeIndexThreeIsAlphaZero()
    {
        // c0=0x0000, c1=0x0001 -> 3-color+transparent (c0 <= c1).
        // indices = 3 for pixel 0 (bit pair 00 -> value 3), 0 elsewhere.
        byte[] rgba = DecodeSingleBlock(Block(0x0000, 0x0001, 3));
        Assert.Equal(0, rgba[0 * 4 + 3]);
        Assert.Equal(255, rgba[1 * 4 + 3]);
    }

    [Fact]
    public void IntermediateColorUsesTruncatedBlend()
    {
        // 4-color mode, c0=0xFFFF (white),(255,255,255) and c1=0x0000 (black).
        // index 2 -> (2*255 + 0)/3 = 170. Expand sees (0xFFFF) expands to (255,255,255).
        byte[] rgba = DecodeSingleBlock(Block(0xFFFF, 0x0000, 2u << (2 * 1))); // index 2 at pixel 1
        Assert.Equal(255, rgba[0]);     // c0 white
        Assert.Equal(255, rgba[1]);
        Assert.Equal(255, rgba[2]);
        Assert.Equal(170, rgba[4]);     // c2 = (2*255+0)/3 = 170
        Assert.Equal(170, rgba[5]);
        Assert.Equal(170, rgba[6]);
    }

    [Fact]
    public void SecondBlockIsPlacedAtOffset()
    {
        // Two 4x4 blocks side by side: width 8, height 4. First block all-white (c0=0xFFFF, c1=0x0000
        // -> 4-color mode), second block all-black (c0=0x0000, c1=0xFFFE -> 3-color+transparent mode,
        // but index 0 selects c0 = black, so the assert below still reads 0).
        var payload = new List<byte>();
        payload.AddRange(Block(0xFFFF, 0x0000, 0));                 // block at payload offset 0
        payload.AddRange(Block(0x0000, 0xFFFE, 0));                 // block at payload offset 8
        byte[] rgba = DecodeSingleBlock(payload.ToArray(), 8, 4);
        // Left 4x4 = white
        Assert.Equal(255, rgba[(0 * 4 + 0) * 4]);
        // Right 4x4 = black
        Assert.Equal(0, rgba[(0 * 4 + 4) * 4]);
    }

    [Fact]
    public void TruncationThrows()
    {
        var error = Assert.Throws<TxflException>(() => Dxt1Decoder.Decode(new byte[7], 4, 4, new byte[64]));
        Assert.Contains("payload", error.Message, StringComparison.Ordinal);
    }
}
