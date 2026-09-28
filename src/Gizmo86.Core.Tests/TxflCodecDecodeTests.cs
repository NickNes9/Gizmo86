using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class TxflCodecDecodeTests
{
    // Builds a minimal DXT1 TXFL: header + one 4x4 block (all-zero color0/color1 gives a
    // well-formed 3-color+transparent block; indices 0 everywhere -> black opaque).
    private static byte[] Dxt1Txfl(ushort width, ushort height)
    {
        var result = new List<byte>();
        result.AddRange(new byte[] { 0x54, 0x58, 0x46, 0x4C });
        result.AddRange(System.Text.Encoding.Latin1.GetBytes("t"));
        result.Add(0);
        result.AddRange(new byte[] { 0x8E, 0x04, (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        result.AddRange(new byte[8]);
        return result.ToArray();
    }

    [Fact]
    public void DecodeDxt1RunsAndReturnsKnownLayout()
    {
        var texture = TxflCodec.Decode(Dxt1Txfl(4, 4));
        Assert.Equal(4, texture.Header.Width);
        Assert.Equal(TxflPixelFormat.Dxt1, texture.Header.Format);
        Assert.Equal(4 * 4 * 4, texture.Rgba32.Length);
    }

    [Fact]
    public void DecodeRejectsNonMultipleOfFourDxt()
    {
        var error = Assert.Throws<TxflException>(() => TxflCodec.Decode(Dxt1Txfl(3, 4)));
        Assert.Contains("multiple of 4", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DecodeRejectsUnknownFormat()
    {
        var bytes = Dxt1Txfl(4, 4);
        bytes[6] = 0x55; bytes[7] = 0x55; // corrupt formatId (offset 6) to 0x5555; bytes[4..5] are the name "t\0" and must stay intact
        var error = Assert.Throws<TxflException>(() => TxflCodec.Decode(bytes));
        Assert.Contains("Unsupported", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DecodeRejectsTruncatedPayload()
    {
        var bytes = Dxt1Txfl(4, 4);
        Array.Resize(ref bytes, bytes.Length - 3);
        var error = Assert.Throws<TxflException>(() => TxflCodec.Decode(bytes));
        Assert.Contains("payload", error.Message, StringComparison.Ordinal);
    }
}
