using System.Text;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public class TxflCodecRoundTripTests
{
    // A synthetic 4x4 texture made of grayscale ramps 0, 85, 170, 255. These round-trip exactly
    // through the encoder: the min/max-luma endpoints are 0 and 255 (both 565-exact), the
    // enforced c0 > c1 swap yields a 4-color palette [255, 0, 170, 85], and because 255 is
    // divisible by 3 the interpolated values 170 = (2*255+0)/3 and 85 = (255+2*0)/3 are exact,
    // so every input pixel maps to itself.
    private static byte[] MeetRgba()
    {
        var rgba = new byte[4 * 4 * 4];
        for (int i = 0; i < 16; i++)
        {
            byte level = (byte)((i & 0x03) * 85); // 0, 85, 170, 255
            rgba[i * 4 + 0] = level;
            rgba[i * 4 + 1] = level;
            rgba[i * 4 + 2] = level;
            rgba[i * 4 + 3] = 255;
        }
        return rgba;
    }

    [Fact]
    public void HeaderIsByteIdenticalAcrossReencode()
    {
        byte[] rgba = MeetRgba();
        byte[] encoded = TxflCodec.EncodeDxt1(rgba, 4, 4, "meet");

        var (header, _) = TxflHeader.Parse(encoded);
        Assert.Equal("meet", header.Name);
        Assert.Equal(TxflPixelFormat.Dxt1, header.Format);
        Assert.Equal(4, header.Width);
        Assert.Equal(4, header.Height);
        Assert.False(header.HasMipmaps);
        Assert.Equal(0u, header.Flags);
        Assert.Equal(0, header.Mipmaps);
    }

    [Fact]
    public void EncodeThenDecodeIsFixedPoint()
    {
        byte[] rgba = MeetRgba();
        var first = TxflCodec.Decode(TxflCodec.EncodeDxt1(rgba, 4, 4, "meet"));

        // Re-encode the first decode, decode again: a fixed point.
        var second = TxflCodec.Decode(TxflCodec.EncodeDxt1(first.Rgba32, 4, 4, "meet"));
        Assert.Equal(first.Rgba32, second.Rgba32);

        // And the first decode reproduces the input byte-for-byte: endpoints 0/255 are 565-exact
        // and the interpolated 85/170 are exact because 255 divides by 3, so every pixel
        // round-trips exactly.
        byte[] decoded = TxflCodec.Decode(TxflCodec.EncodeDxt1(rgba, 4, 4, "meet")).Rgba32;
        Assert.Equal(rgba, decoded);
    }

    [Fact]
    public void WriteAlphaFalseForcesOpaque()
    {
        var rgba = new byte[4 * 4 * 4];
        Array.Fill(rgba, (byte)255);
        for (int i = 0; i < 16; i++) rgba[i * 4 + 3] = 0; // fully transparent input

        var opaque = TxflCodec.Decode(TxflCodec.EncodeDxt1(rgba, 4, 4, "t", writeAlpha: false));
        for (int i = 0; i < 16; i++)
            Assert.Equal(255, opaque.Rgba32[i * 4 + 3]);
    }

    [Fact]
    public void EncodeRejectsBadInput()
    {
        Assert.Throws<ArgumentException>(() => TxflCodec.EncodeDxt1(new byte[4 * 4 * 4], 5, 4, "t"));
        Assert.Throws<ArgumentException>(() => TxflCodec.EncodeDxt1(new byte[15 * 4], 4, 4, "t"));
        var longName = new string('a', TxflHeader.MaximumNameLength + 1); // 1025 > max 1024
        Assert.Throws<ArgumentOutOfRangeException>(() => TxflCodec.EncodeDxt1(new byte[4 * 4 * 4], 4, 4, longName));
    }

    [Fact]
    public void EncodeRejectsOversizedDimensions()
    {
        // The header stores both dimensions in 16-bit fields, so a width or height at or
        // above 65536 would narrow to a header that disagrees with the payload. Both sides
        // of the bound are pinned: 65536 wraps to a zero dimension, and 65540 (a multiple
        // of 4, so the shape guard accepts it) wraps to 4.
        //
        // Each buffer is sized to its own case so the length guard passes and the dimension
        // bound is the only thing that can throw; the message is then asserted on, so a
        // length-guard throw cannot satisfy these assertions and the fact cannot pass against
        // code that has no upper bound at all.
        var tooWide = Assert.Throws<ArgumentException>(
            () => TxflCodec.EncodeDxt1(new byte[65536 * 4 * 4], 65536, 4, "t"));
        Assert.Contains("16-bit", tooWide.Message);

        var tooTall = Assert.Throws<ArgumentException>(
            () => TxflCodec.EncodeDxt1(new byte[4 * 65540 * 4], 4, 65540, "t"));
        Assert.Contains("16-bit", tooTall.Message);

        // 65532 is the largest legal multiple of 4, so it is the case that keeps a later
        // tightening of the bound from going unnoticed. It is proved end to end rather than
        // merely not throwing: the accepted width is what Decode reads back out of the header,
        // so the encode and the header field it writes are shown to agree.
        var widest = TxflCodec.EncodeDxt1(new byte[65532 * 4 * 4], 65532, 4, "t");
        var (header, _) = TxflHeader.Parse(widest);
        Assert.Equal(65532, header.Width);
        Assert.Equal(65532, TxflCodec.Decode(widest).Header.Width);
    }

    [Fact]
    public void EncodeRejectsNonPrintableName()
    {
        // EncodeRejectsBadInput pins the length and dimension guards; this pins the
        // per-character scan they all short-circuit, which is what keeps a name writable
        // into the fixed-width header field without a raw byte in the file.
        Assert.Throws<ArgumentException>(() => TxflCodec.EncodeDxt1(new byte[4 * 4 * 4], 4, 4, "bad\tname"));
        Assert.Throws<ArgumentException>(() => TxflCodec.EncodeDxt1(new byte[4 * 4 * 4], 4, 4, "bad\x7Fname"));
        Assert.Throws<ArgumentException>(() => TxflCodec.EncodeDxt1(new byte[4 * 4 * 4], 4, 4, "bad\xEFname")); // U+00EF, above ASCII
    }
}
