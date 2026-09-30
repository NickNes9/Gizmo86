using Gizmo86.Core.Images;

namespace Gizmo86.Core.Tests.Images;

public class LiveGreyscaleRoundTripTests
{
    // The acceptance criterion for this codec: decode a real game file and re-encode it to the
    // same bytes. Read from the installed D:\Games\Pitfall - TLE on 2026-09-30, damp.arc and
    // fade.arc are each exactly 16,428 bytes laid out as:
    //
    //   0..17       18-byte header: 00 00 03 00 00 00 00 00 00 00 00 00 80 00 80 00 08 08
    //   18..16401   16,384 level bytes = 128 * 128, so one byte a pixel and no second channel
    //   16402..16427 26 trailing bytes: eight zero bytes then "TRUEVISION-XFILE." and its NUL
    //
    // Two things make a spec-conformant writer wrong here. image_type 3 is uncompressed greyscale
    // in the Truevision table and pixel_depth 8 is the one byte a pixel that type means, so a
    // reader is right to read the depth - but a writer that rebuilds the header from the format's
    // own description of type 2 rather than from the bytes would ask for three a pixel and want
    // 49,152 where these files hold 16,384. And the 26 trailing bytes are part of the file: a
    // writer that stops after the pixel data
    // emits 16,402 bytes and the round trip fails at 16,402. Reproducing the game bytes exactly
    // is the only acceptable proof that the format was read rather than assumed.
    //
    // The 26 trailing bytes are not alignment padding. 16402 and 16410 are both 2 past a
    // four-byte boundary, so the region does not move the trailer onto one; 26 is the length of
    // the Targa 2.0 footer, which is a 4-byte extension-area offset, a 4-byte developer-directory
    // offset, the 17-byte signature and a NUL. Both offsets are zero in both files.
    [GameTheory]
    [InlineData("damp.arc")]
    [InlineData("fade.arc")]
    public void ReEncodingAGameGreyscaleImageReproducesItExactly(string name)
    {
        var fixture = GameFixture.Discover();
        byte[] original = File.ReadAllBytes(fixture.ArchivePath(name));

        Assert.Equal(16_428, original.Length);
        // Every one of the 18 declared bytes, asserted as a hex string so a field this codec
        // derived instead of carried shows up here rather than as a round-trip failure further on.
        Assert.Equal("000003000000000000000000800080000808", Convert.ToHexString(original.AsSpan(0, 18)));

        var image = GreyscaleImage.Decode(original);
        Assert.Equal(128, image.Width);
        Assert.Equal(128, image.Height);
        Assert.Equal(128 * 128, image.Levels.Length);
        // The descriptor is 0x08 on both files: the origin bit (0x20) is clear, so the rows run
        // bottom-up, and the low nibble claims 8 attribute bits that the 1-byte payload does not
        // actually carry. It is a declared field, so it is carried rather than recomputed.
        Assert.Equal(0x08, image.Descriptor);
        Assert.Equal(26, image.Trailer.Length);
        Assert.Equal("0000000000000000", Convert.ToHexString(image.Trailer.AsSpan(0, 8)));
        Assert.Equal("54525545564953494F4E2D5846494C452E00", Convert.ToHexString(image.Trailer.AsSpan(8, 18)));

        byte[] written = GreyscaleWriter.Write(image);

        Assert.Equal(original.Length, written.Length);
        int firstDifference = FirstDifference(original, written);
        if (firstDifference >= 0)
        {
            Assert.Fail(
                $"Re-encoding {name} does not reproduce it: byte {firstDifference} is 0x{original[firstDifference]:X2} in the game file and 0x{written[firstDifference]:X2} in our output. That offset is in the {RegionOf(firstDifference)}.");
        }
    }

    // The first offset at which two equal-length files differ, or -1. Asserting equality on two
    // 16,428-byte arrays produces a diff no one reads; naming the offset and the region it falls
    // in points at the field - header, levels or trailer.
    private static int FirstDifference(byte[] left, byte[] right)
    {
        for (int i = 0; i < left.Length; i++)
            if (left[i] != right[i]) return i;
        return -1;
    }

    private static string RegionOf(int offset) => offset switch
    {
        < 18 => "18-byte header",
        < 16_402 => "level data",
        _ => "26-byte trailer",
    };
}
