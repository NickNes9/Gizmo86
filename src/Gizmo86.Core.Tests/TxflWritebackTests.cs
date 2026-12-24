using Gizmo86.Core.Textures;
using Xunit;

namespace Gizmo86.Core.Tests;

public sealed class TxflWritebackTests
{
    private static byte[] Solid(byte r, byte g, byte b, byte a = 255)
    {
        byte[] pixels = new byte[64];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r;
            pixels[i + 1] = g;
            pixels[i + 2] = b;
            pixels[i + 3] = a;
        }
        return pixels;
    }

    [Fact]
    public void ReplacesPixelsWithoutChangingHeaderTailOrInput()
    {
        byte[] raw = [.. TxflCodec.EncodeDxt1(Solid(255, 0, 0), 4, 4, "test"), 0xCA, 0xFE];
        byte[] original = raw.ToArray();
        var (_, offset) = TxflHeader.Parse(raw);
        raw[4 + "test".Length + 1 + 7] = 0x42; // reserved header byte
        original = raw.ToArray();
        byte[] patched = TxflWriteback.ReplaceDxt1(raw, Solid(0, 255, 0));
        Assert.Equal(original, raw);
        Assert.Equal(raw[..offset], patched[..offset]);
        Assert.Equal(raw[^2..], patched[^2..]);
        Assert.Equal(Solid(0, 255, 0), TxflCodec.DecodeForView(patched));
    }

    [Fact]
    public void UnchangedImagePreservesCompressedBytes()
    {
        byte[] raw = TxflCodec.EncodeDxt1(Solid(123, 45, 67), 4, 4, "test");
        Assert.Equal(raw, TxflWriteback.ReplaceDxt1(raw, TxflCodec.DecodeForView(raw)));
    }

    [Fact]
    public void OnlyChangedBlockIsReencoded()
    {
        byte[] image = new byte[8 * 4 * 4];
        for (int i = 0; i < image.Length; i += 4)
        {
            image[i] = 255;
            image[i + 3] = 255;
        }
        byte[] raw = TxflCodec.EncodeDxt1(image, 8, 4, "two");
        var (_, offset) = TxflHeader.Parse(raw);
        // Use a distinct, valid BC1 encoding for the first block.
        raw.AsSpan(offset, 8).Clear();
        byte[] edited = TxflCodec.DecodeForView(raw);
        for (int y = 0; y < 4; y++)
            for (int x = 4; x < 8; x++)
            {
                int i = (y * 8 + x) * 4;
                edited[i] = 0;
                edited[i + 1] = 255;
            }
        byte[] patched = TxflWriteback.ReplaceDxt1(raw, edited);
        Assert.Equal(raw.AsSpan(offset, 8).ToArray(), patched.AsSpan(offset, 8).ToArray());
        Assert.False(raw.AsSpan(offset + 8, 8).SequenceEqual(patched.AsSpan(offset + 8, 8)));
        Assert.Equal(edited, TxflCodec.DecodeForView(patched));
    }

    [Fact]
    public void RejectsUnsupportedOrIncompleteInput()
    {
        byte[] raw = TxflCodec.EncodeDxt1(Solid(0, 0, 0), 4, 4, "test");
        Assert.Throws<ArgumentException>(() => TxflWriteback.ReplaceDxt1(raw, new byte[4]));
        Assert.Throws<InvalidDataException>(() => TxflWriteback.ReplaceDxt1(raw[..^1], Solid(0, 0, 0)));
        var (_, offset) = TxflHeader.Parse(raw);
        raw[offset - 10] |= 0x20; // flags at fixed header + 10
        Assert.Throws<InvalidDataException>(() => TxflWriteback.ReplaceDxt1(raw, Solid(0, 0, 0)));
    }
}
