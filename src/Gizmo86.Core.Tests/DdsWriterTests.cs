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
    public void BuildsAValidSingleMipDxt3DdsThatCopiesTheDxtBody()
    {
        // A BC2 block is 8 bytes of explicit 4-bit alpha followed by the 8-byte BC1 color
        // block, so a DXT3 body is the Dxt1 encoder's blocks widened to 16 bytes apiece.
        var rgba = new byte[8 * 8 * 4];
        rgba[0] = rgba[1] = rgba[2] = 120; rgba[3] = 255;
        byte[] colors = Dxt1Encoder.EncodeBody(rgba, 8, 8, writeAlpha: true);
        Assert.Equal(32, colors.Length);
        var body = new byte[colors.Length * 2];
        for (int block = 0; block < colors.Length / 8; block++)
        {
            Array.Fill(body, (byte)0xFF, block * 16, 8);                                  // opaque alpha plane
            colors.AsSpan(block * 8, 8).CopyTo(body.AsSpan(block * 16 + 8));              // BC1 color plane
        }
        var header = new TxflHeader("probe", TxflPixelFormat.Dxt3, 8, 8, 0, 0, 0);

        byte[] dds = DdsWriter.BuildDds(header, body);

        Assert.Equal("DXT3", Encoding.ASCII.GetString(dds, 84, 4));
        Assert.Equal(64u, BinaryPrimitives.ReadUInt32LittleEndian(dds.AsSpan(20)));        // 4 blocks x 16 bytes
        Assert.Equal(128u + (uint)body.Length, (uint)dds.Length);
        Assert.True(body.AsSpan().SequenceEqual(dds.AsSpan(128)));                        // body copied verbatim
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

    [Fact]
    public void RejectsDimensionsThatAreNotMultiplesOfFour()
    {
        // The body is a well-formed 8x8 BC1 payload; only the header's 7x8 is under test, since
        // TxflCodec.EncodeDxt1 refuses a non-multiple-of-4 size before it can produce one.
        var rgba = new byte[8 * 8 * 4];
        rgba[0] = rgba[1] = rgba[2] = 120; rgba[3] = 255;
        byte[] txfl = TxflCodec.EncodeDxt1(rgba, 8, 8, "probe", writeAlpha: false);
        var (_, payloadOffset) = TxflHeader.Parse(txfl);
        var header = new TxflHeader("probe", TxflPixelFormat.Dxt1, 7, 8, 0, 0, 0);
        Assert.Throws<ArgumentException>(() => DdsWriter.BuildDds(header, txfl.AsSpan(payloadOffset)));
    }
}
