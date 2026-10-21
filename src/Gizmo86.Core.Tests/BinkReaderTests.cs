using System.Text;
using Gizmo86.Core.Media;

namespace Gizmo86.Core.Tests;

// These pin the Bink header reader to values measured from the installed game rather than to the
// specification alone.
//
// Two of them exist because a first draft got Bink wrong in a way that produced plausible-looking
// numbers. It assumed width and height were dwords whose upper 16 bits repeat the dimension and
// masked them off; the files do not do that. It then read the dword at offset 32 as a frame rate,
// which gave 100 fps for a clip an external probe measured at 30 and 1 fps for clips measured at
// 15. Both mistakes would have passed a test written against the reader's own output, so the
// assertions below are per-file facts from the installed game and one of them is the absence of a
// duration - a field the reader deliberately does not claim.
public sealed class BinkReaderTests
{
    private static byte[] Header(
        uint frames = 323,
        uint frameBytes = 25744,
        uint components = 1,
        uint width = 640,
        uint height = 480,
        uint pixelFormat = 3,
        uint fileSize = 3636428)
    {
        var bytes = new byte[BinkReader.HeaderLength];
        "BIKi"u8.CopyTo(bytes);
        BitConverter.GetBytes(fileSize).CopyTo(bytes, 4);
        BitConverter.GetBytes(frames).CopyTo(bytes, 8);
        BitConverter.GetBytes(frameBytes).CopyTo(bytes, 12);
        BitConverter.GetBytes(components).CopyTo(bytes, 16);
        BitConverter.GetBytes(width).CopyTo(bytes, 20);
        BitConverter.GetBytes(height).CopyTo(bytes, 24);
        BitConverter.GetBytes(pixelFormat).CopyTo(bytes, 28);
        BitConverter.GetBytes(100u).CopyTo(bytes, 32);   // the field the reader will not name
        return bytes;
    }

    [Fact]
    public void ReadsTheHeaderOfA640x480Clip()
    {
        // Measured from Game\data\smo\001.smo on 2026-10-02.
        BinkHeader? header = BinkReader.Read(Header());

        Assert.NotNull(header);
        Assert.Equal("BIKi", header.Magic);
        Assert.Equal(640, header.Width);
        Assert.Equal(480, header.Height);
        Assert.Equal(323u, header.FrameCount);
        Assert.Equal(25744u, header.FrameDataBytes);
    }

    [Fact]
    public void DimensionsAreReadAsPlainDwords()
    {
        // 002.smo is 512x448, not 640x480. A reader that masked the upper bits, or that took the
        // first clip's numbers as general, fails here.
        BinkHeader? header = BinkReader.Read(Header(width: 512, height: 448));

        Assert.NotNull(header);
        Assert.Equal(512, header.Width);
        Assert.Equal(448, header.Height);
    }

    [Fact]
    public void ReadsFourByFourWithoutTurningItIntoALargeNumber()
    {
        // Dee/0009ab59.dee is 4x4. The masked read turned this into 262,148.
        BinkHeader? header = BinkReader.Read(Header(width: 4, height: 4));

        Assert.NotNull(header);
        Assert.Equal(4, header.Width);
        Assert.Equal(4, header.Height);
    }

    [Fact]
    public void ClaimsNoDurationBecauseTheFrameRateFieldIsNotUnderstood()
    {
        // Offset 32 holds 100 for smo/001.smo and 1 for the .dee files, none of which is the rate
        // those files were externally measured at. The field is therefore left off the record
        // rather than published under a name that would be wrong.
        BinkHeader? header = BinkReader.Read(Header(frames: 323));

        Assert.NotNull(header);
        Assert.Null(header.Duration);
    }

    [Fact]
    public void DescribeNamesTheCodecAndSaysThereIsNoDecoder()
    {
        string? description = BinkReader.Describe(Header());

        Assert.NotNull(description);
        Assert.Contains("Bink video", description);
        Assert.Contains("640x480", description);
        Assert.Contains("no Bink decoder", description);
        // A refusal that carried a made-up duration would be worse than none.
        Assert.DoesNotContain("fps", description);
    }

    [Fact]
    public void PixelFormatNamesAreRenderedOrReportedAsUnknown()
    {
        Assert.Equal("YUV420 (bi-level)", new BinkHeader("BIKi", 0, 0, 0, 4, 4, 0, 1).PixelFormatName);
        Assert.Equal("YUV444", new BinkHeader("BIKi", 0, 0, 0, 4, 4, 3, 1).PixelFormatName);
        Assert.Equal("pixel format 42", new BinkHeader("BIKi", 0, 0, 0, 4, 4, 42, 1).PixelFormatName);
    }

    [Fact]
    public void RefusesBytesThatAreNotBink()
    {
        Assert.Null(BinkReader.Read("this is a script, not a movie"u8));
        Assert.Null(BinkReader.Read(ReadOnlySpan<byte>.Empty));
        Assert.False(BinkReader.IsBink("nope"u8));
    }

    [Fact]
    public void RefusesATruncatedHeader()
    {
        // The reader consumes fields through byte 31. A truncated buffer that claims to be
        // readable and then throws is worse than one that declines.
        foreach (int length in new[] { 19, 20, 27, 31 })
            Assert.Null(BinkReader.Read(Header().AsSpan(0, length)));
    }
}
