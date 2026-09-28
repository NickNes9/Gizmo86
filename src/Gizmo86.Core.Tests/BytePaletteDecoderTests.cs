using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Decoding;

namespace Gizmo86.Core.Tests;

public class BytePaletteDecoderTests
{
    private static TxflHeader Header(ushort w, ushort h, ushort mipmaps = 0) =>
        new("t", TxflPixelFormat.BytePalette, w, h, 0, mipmaps > 0 ? 0x20u : 0u, mipmaps);

    [Fact]
    public void PaletteIndexMapAppliesTailPalette()
    {
        // 4x4. Build a palette where entry 0 = red, entry 1 = green; everything else blue.
        var palette = new byte[256 * 4];
        for (int i = 0; i < 256; i++)
        {
            palette[i * 4 + 0] = 0;
            palette[i * 4 + 1] = 0;
            palette[i * 4 + 2] = 255;
            palette[i * 4 + 3] = 255;
        }
        palette[0 * 4 + 0] = 255; palette[0 * 4 + 1] = 0; palette[0 * 4 + 2] = 0;
        palette[1 * 4 + 0] = 0; palette[1 * 4 + 1] = 255; palette[1 * 4 + 2] = 0;

        // Index stream for a 4x4 square, Morton-ordered, pinned to each scanline's Morton slot.
        var indices = new byte[16];
        indices[Morton.ToPayloadIndex(0, 4, 4)] = 0; // scanline 0 -> index 0 -> red
        indices[Morton.ToPayloadIndex(1, 4, 4)] = 1; // scanline 1 -> index 1 -> green

        // Assemble: 16 index bytes + 1024-byte palette.
        var payload = new byte[16 + 1024];
        Array.Copy(indices, 0, payload, 0, 16);
        Array.Copy(palette, 0, payload, 16, 1024);

        var rgba = new byte[16 * 4];
        BytePaletteDecoder.Decode(payload, Header(4, 4), rgba);
        Assert.Equal(255, rgba[0]); // scanline 0: R red
        Assert.Equal(0, rgba[1]);
        Assert.Equal(0, rgba[4]);   // scanline 1: R green (0)
        Assert.Equal(255, rgba[5]); // scanline 1: G green (255)
    }

    [Fact]
    public void TallTextureDecodesEveryPixelThroughTheMortonTranspose()
    {
        // 4 wide x 8 tall: the transpose path in Morton.BuildTable (height > width) feeds
        // every decoder output, so every pixel must land by the transposed table, not get
        // lucky on one hand-computed scanline.
        int width = 4, height = 8, pixelCount = width * height;
        var palette = new byte[256 * 4];
        for (int i = 0; i < 256; i++)
        {
            palette[i * 4 + 0] = (byte)(i * 3);
            palette[i * 4 + 1] = (byte)(i * 5);
            palette[i * 4 + 2] = (byte)(i * 7);
            palette[i * 4 + 3] = 255;
        }

        // Distinct index per scanline, pinned to the transposed Morton slot.
        var indices = new byte[pixelCount];
        for (int scanline = 0; scanline < pixelCount; scanline++)
            indices[Morton.ToPayloadIndex(scanline, width, height)] = (byte)scanline;

        var payload = new byte[pixelCount + 256 * 4];
        Array.Copy(indices, 0, payload, 0, pixelCount);
        Array.Copy(palette, 0, payload, pixelCount, 256 * 4);

        var rgba = new byte[pixelCount * 4];
        BytePaletteDecoder.Decode(payload, Header(4, 8), rgba);

        for (int scanline = 0; scanline < pixelCount; scanline++)
        {
            int index = scanline;
            Assert.Equal(palette[index * 4 + 0], rgba[scanline * 4 + 0]);
            Assert.Equal(palette[index * 4 + 1], rgba[scanline * 4 + 1]);
            Assert.Equal(palette[index * 4 + 2], rgba[scanline * 4 + 2]);
            Assert.Equal(255, rgba[scanline * 4 + 3]);
        }
    }

    [Fact]
    public void MustRejectShortPalette()
    {
        var error = Assert.Throws<TxflException>(() => BytePaletteDecoder.Decode(new byte[100], Header(4, 4), new byte[64]));
        Assert.Contains("palette", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MustRejectWideTextureOutsideZOrderMapping()
    {
        // Width > height (never seen in shipped data): the Z-order offset for some
        // scanline lands past the index stream, which must throw, not read the palette.
        var payload = new byte[BytePaletteDecoder.RequiredPayloadSize(32, 1, 0)];
        Array.Fill(payload, (byte)0); // palette tail at 32..1055
        var error = Assert.Throws<TxflException>(() => BytePaletteDecoder.Decode(payload, Header(32, 1), new byte[32 * 4]));
        Assert.Contains("Z-order", error.Message, StringComparison.Ordinal);
    }
}
