using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Decoding;

namespace Gizmo86.Core.Tests;

public class Rgba32DecoderTests
{
    private static TxflHeader Header(ushort w, ushort h) =>
        new("t", TxflPixelFormat.Rgba32, w, h, 0, 0, 0);

    [Fact]
    public void MortonPixelsAreDeinterleavedToRowMajor()
    {
        // 4x4 fixture: every pixel stores its own Morton payload offset in R, so a correct decode
        // yields R = ToPayloadIndex(scanline). For most scanlines the Z-order slot differs from
        // the row-major offset, so this separates a real deinterleave from a plain copy.
        var payload = new byte[4 * 4 * 4];
        for (int i = 0; i < 16; i++)
        {
            int morton = Morton.ToPayloadIndex(i, 4, 4);
            payload[morton * 4 + 0] = (byte)morton;
            payload[morton * 4 + 1] = (byte)(morton * 2);
            payload[morton * 4 + 2] = 0;
            payload[morton * 4 + 3] = 255;
        }

        var rgba = new byte[16 * 4];
        Rgba32Decoder.Decode(payload, Header(4, 4), rgba);
        Assert.Equal(0, rgba[0]);          // scanline 0 = payload 0
        // Scanline 4 is (x=0,y=1), whose Z-order slot is 2, not 4 - so a decoder that skipped
        // the deinterleave and copied row-major would land on payload[16] == 4 instead.
        Assert.Equal(2, rgba[4 * 4]);      // scanline 4 -> morton 2 -> R=2
    }

    [Fact]
    public void MustRejectWrongLength()
    {
        var error = Assert.Throws<TxflException>(() => Rgba32Decoder.Decode(new byte[5 * 4], Header(4, 4), new byte[64]));
        Assert.Contains("payload", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MustRejectWideTextureOutsideZOrderMapping()
    {
        // Width > height (never seen in shipped data): the Z-order offset for some scanline
        // lands past the payload bytes, which must throw instead of blowing the span.
        var payload = new byte[32 * 1 * 4];
        var error = Assert.Throws<TxflException>(() => Rgba32Decoder.Decode(payload, Header(32, 1), new byte[32 * 4]));
        Assert.Contains("Z-order", error.Message, StringComparison.Ordinal);
    }
}
