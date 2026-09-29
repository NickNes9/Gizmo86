using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public sealed class DdsWriterTests
{
    [Fact]
    public void BuildsAValidSingleMipDxt1DdsThatCopiesTheDxtBody()
    {
        var rgba = new byte[8 * 8 * 4];
        rgba[0] = rgba[1] = rgba[2] = 120; rgba[3] = 255;
        byte[] txfl = TxflCodec.EncodeDxt1(rgba, 8, 8, "probe", writeAlpha: false);
        var (header, payloadOffset) = TxflHeader.Parse(txfl);
        Assert.False(header.HasMipmaps);

        byte[] dds = DdsWriter.BuildDds(header, txfl.AsSpan(payloadOffset));

        Assert.Equal(0x20534444u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(0)));            // "DDS "
        Assert.Equal(124u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(4)));                   // dwSize
        Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(12)));                    // height
        Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(16)));                    // width
        Assert.Equal((uint)txfl.Length - (uint)payloadOffset, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(20))); // linear size
        Assert.Equal(32u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(76)));                    // ddspf.dwSize
        Assert.Equal(0x4u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(80)));                   // DDPF_FOURCC
        Assert.Equal("DXT1", Encoding.ASCII.GetString(dds, 84, 4));                                    // ddspf.dwFourCC
        Assert.Equal(0x1000u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(108)));              // dwCaps = DDSCAPS_TEXTURE
        Assert.Equal(128u + txfl.Length - (uint)payloadOffset, (uint)dds.Length);
        Assert.True(txfl.AsSpan(payloadOffset).SequenceEqual(dds.AsSpan(128)));                      // body copied verbatim
    }

    [Fact]
    public void RejectsNonDxtFormats()
    {
        var header = new TxflHeader("probe", TxflPixelFormat.Rgba32, 8, 8, 0, 0, 0);
        Assert.Throws<ArgumentException>(() => DdsWriter.BuildDds(header, new byte[8 * 8 * 4]));
    }

    [Fact]
    public void RejectsMipmappedHeaders()
    {
        var header = new TxflHeader("probe", TxflPixelFormat.Dxt1, 8, 8, 0, flags: 0x20, mipmaps: 2);
        Assert.Throws<ArgumentException>(() => DdsWriter.BuildDds(header, new byte[8 * 8 / 4 * 8]));
    }

    [Fact]
    public void RejectsABodyWhoseLengthDoesNotMatchTheFormat()
    {
        var header = new TxflHeader("probe", TxflPixelFormat.Dxt1, 8, 8, 0, 0, 0);
        Assert.Throws<ArgumentException>(() => DdsWriter.BuildDds(header, new byte[99]));
    }
}
