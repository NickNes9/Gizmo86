using Gizmo86.Core.Images;

namespace Gizmo86.Core.Tests.Images;

public class LiveBmpRoundTripTests
{
    // The acceptance criterion for this codec: decode a real game BMP and re-encode it to the
    // same bytes. Read from the installed D:\Games\Pitfall - TLE on 2026-09-30, both files are a
    // 14-byte file header plus a 40-byte BITMAPINFOHEADER plus height*stride payload bytes, 24-bit
    // BI_RGB, a positive height, BGR triples, no palette and no trailing
    // bytes: 14 + 40 + 64*192 = 12,342 and 14 + 40 + 512*1536 = 786,486, each file's exact length.
    // A writer that got the byte order or a header field wrong cannot pass here. It does NOT catch
    // a reversed row order, and the reason is the trap this file's own history records: a reader and
    // a writer that both reverse are the identity on each other, so a consistent pair reproduces
    // the file exactly. Both halves of this codec did that until 2026-09-30, and this test was green
    // throughout while every preview rendered upside down. The row order is pinned instead by
    // BmpCodecTests.TheFirstRowInTheFileIsTheFirstRowOfTheImageAndNotItsMirror, which names a
    // physical row of the file, and by looking at the splash screen - see docs/formats/arc.md.
    // Neither width needs a padding byte - 192 and 1536 are both already multiples of 4 - so the
    // row padding is covered by BmpCodecTests instead, on widths the game does not ship.
    [GameTheory]
    [InlineData("brush.arc", 64, 64, 12_342, 12_288u, 3779)]
    [InlineData("Splash.arc", 512, 512, 786_486, 0u, 0)]
    public void ReEncodingAGameBmpReproducesItExactly(
        string name, int width, int height, int size, uint declaredImageSize, int pixelsPerMetre)
    {
        var fixture = GameFixture.Discover();
        byte[] original = File.ReadAllBytes(fixture.ArchivePath(name));

        Assert.Equal(size, original.Length);

        var image = BmpImage.Decode(original);
        Assert.Equal(width, image.Width);
        Assert.Equal(height, image.Height);

        // What the file *declares*, not what its geometry implies. brush.arc declares a
        // 12,288-byte biSizeImage, which is exactly its 64*192 payload, and 3779 pixels per metre
        // (96 dpi truncated: 96 / 0.0254 = 3779.5). Splash.arc declares zero for both, though its
        // payload is 786,432 bytes. A decoder that filled either in from the geometry would be a
        // decoder that cannot reproduce the file it just read.
        Assert.Equal(declaredImageSize, image.SizeImage);
        Assert.Equal(pixelsPerMetre, image.XPixelsPerMeter);
        Assert.Equal(pixelsPerMetre, image.YPixelsPerMeter);

        byte[] written = BmpWriter.Write24(image);

        Assert.Equal(original.Length, written.Length);
        int firstDifference = FirstDifference(original, written);
        if (firstDifference >= 0)
        {
            Assert.Fail(
                $"Re-encoding {name} does not reproduce it: byte {firstDifference} is 0x{original[firstDifference]:X2} in the game file and 0x{written[firstDifference]:X2} in our output.");
        }
    }

    // The first offset at which two equal-length files differ, or -1. Asserting equality on two
    // 786,486-byte arrays produces a diff no one reads; naming the offset points at the field.
    private static int FirstDifference(byte[] left, byte[] right)
    {
        for (int i = 0; i < left.Length; i++)
            if (left[i] != right[i]) return i;
        return -1;
    }
}
