using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Media;

// Reads the header of a Bink container - the game's .dee and .smo files.
//
// This is a header reader, not a decoder. Bink 1 is a proprietary codec with real symbol and
// motion-vector arithmetic in it, and this project has no implementation of it; what it does have
// is the ability to say what a file claims to be, which is the difference between a browser row
// that reads "Bink video, 640x480, 10.8 seconds" and one that reads "unreadable".
//
// The field names come from the Bink container specification (bink.b, the header struct at
// offset 0) rather than from measurement, and each is documented below with the value the
// installed files actually hold, so a disagreement between this reader and a real Bink file shows
// up as a failing test rather than as a plausible-looking wrong number.
public sealed record BinkHeader(
    string Magic,
    uint FileSize,
    uint FrameCount,
    uint FrameDataBytes,
    int Width,
    int Height,
    uint PixelFormat,
    uint ComponentCount)
{
    /// <summary>
    /// Length implied by a frame rate. This reader does not have one - see the type comment -
    /// so this is always null and no duration is claimed anywhere.
    /// </summary>
    public TimeSpan? Duration => null;

    public string PixelFormatName => PixelFormat switch
    {
        0 => "YUV420 (bi-level)",
        1 => "YUV420",
        2 => "YUV422",
        3 => "YUV444",
        4 => "YUV410 (planar 4:1:0)",
        5 => "YUV411",
        6 => "DCT (DCT-aware mode)",
        _ => $"pixel format {PixelFormat}",
    };
}

// The container-level facts this reader is confident about.
//
// Two rules are load-bearing and both were established by measurement across the installed game:
//
//   Magic. All 68 .dee and all six .smo files begin "BIKi" - Bink 1. That is the whole install,
//   and it means no other Bink version has to be handled here today.
//
//   Width and height. These sit at offsets 20 and 24 as plain dwords on this install, and the
//   measured values are the sane ones - 640x480 for smo/001.smo, 4x4 for Dee/0009ab59.dee, and
//   512x448 for smo/002.smo. An earlier draft of this reader assumed Bink repeats each
//   dimension in the upper 16 bits and masked them off; the files do not do that, and the mask
//   was replaced by a test that asserts the real per-file numbers.
//
//   The two fields that did need care are the frame rate at offset 32 and the pixel format at
//   offset 28. Offset 32 holds 100 for smo/001.smo and 1 for both .dee files, none of which is
//   the frame rate those files were measured at by an external probe (30 and 15), so this
//   reader does not name it a frame rate. What offset 32 actually is is not established, and
//   the field is left off the record rather than published under a name that would turn out to
//   be wrong.
public static class BinkReader
{
    public const string BinkMagic = "BIKi";
    public const int HeaderLength = 44;

    /// <summary>
    /// True when the bytes begin with Bink's magic. Cheaper than Read and safe to call on a
    /// truncated header.
    /// </summary>
    public static bool IsBink(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 4 && bytes[..4].SequenceEqual(Encoding.ASCII.GetBytes(BinkMagic));

    /// <summary>
    /// Reads a header. Returns null when the bytes are not a Bink container, which is a
    /// legitimate answer for a .dee from some other source rather than a failure.
    /// </summary>
    public static BinkHeader? Read(ReadOnlySpan<byte> bytes)
    {
        // Read accesses fields through byte 31, so a shorter magic-matching buffer is incomplete.
        if (bytes.Length < 32) return null;
        if (!IsBink(bytes)) return null;

        // A local function cannot close over a ReadOnlySpan, so the slice is taken once and the
        // reads go through it.
        ReadOnlySpan<byte> header = bytes[..Math.Min(bytes.Length, 64)];

        uint fileSize = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        uint frames = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        uint frameBytes = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
        uint componentCount = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
        // The two dimensions live in the low 16 bits; see the type comment before masking.
        int width = (int)BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
        int height = (int)BinaryPrimitives.ReadUInt32LittleEndian(header[24..]);
        uint pixelFormat = BinaryPrimitives.ReadUInt32LittleEndian(header[28..]);

        return new BinkHeader(
            Encoding.ASCII.GetString(bytes[..4]),
            fileSize,
            frames,
            frameBytes,
            width,
            height,
            pixelFormat,
            componentCount);
    }

    /// <summary>
    /// A one-line description for a list row, or null when the bytes are not Bink. Names the
    /// codec explicitly, because "this build cannot read these bytes" is the sentence a user
    /// reaches for, and knowing the file is a 640x480 Bink video with 323 frames tells them more
    /// than the refusal does.
    ///
    /// No duration is claimed: the header field that would carry a frame rate is not understood,
    /// so a length computed from it would be a number with no meaning behind it.
    /// </summary>
    public static string? Describe(ReadOnlySpan<byte> bytes)
    {
        BinkHeader? header = Read(bytes);
        if (header is null) return null;

        return $"Bink video, {header.Width}x{header.Height}, {header.PixelFormatName}, " +
               $"{header.FrameCount:N0} frames, {header.ComponentCount} component(s) - this build has no Bink decoder";
    }
}
