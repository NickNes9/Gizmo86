using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Audio;

// Already established by earlier read-only research on 2026-09-30 and re-measured on 2026-10-02:
// every one of the installed game's 2,061 .geb files opens RIFF....WAVE. See
// docs/formats/external-media.md. This file is the Core-side reader for that finding, not its
// source, and the two disagree nowhere: the header facts below are the same ones that research
// recorded from Python's wave reader.
//
// A RIFF container's chunk header: a four-character id, a size, and the bytes that follow.
// Size is read as-is, including the RIFF convention that a chunk is padded to an even length,
// so a chunk whose size is odd is followed by one pad byte the next header starts after.
public sealed record RiffChunk(string Id, long Offset, long Size, long DataOffset)
{
    /// <summary>Total bytes this chunk occupies, pad byte included.</summary>
    public long TotalLength => 8 + Size + (Size % 2);
}

// A RIFF/WAVE file's header facts, read without touching the sample data. Enough to describe a
// clip in a list, to transcode it, and to decide whether the payload is decodable at all.
public sealed record WaveFormat(
    ushort AudioFormat,
    ushort Channels,
    uint SampleRate,
    uint ByteRate,
    ushort BlockAlign,
    ushort BitsPerSample)
{
    /// <summary>PCM when the format tag is 1, which is what the whole installed game's audio uses.</summary>
    public bool IsPcm => AudioFormat == 1;

    /// <summary>Bytes of sample data per second of audio, which is what a duration needs.</summary>
    public long BytesPerSecond => Channels * (BitsPerSample / 8) * SampleRate;

    public TimeSpan? Duration(long dataBytes) =>
        BytesPerSecond <= 0 ? null : TimeSpan.FromSeconds((double)dataBytes / BytesPerSecond);

    /// <summary>The WAVEFORMAT tag rendered the way a person would name it.</summary>
    public string LayoutName => (AudioFormat, BitsPerSample) switch
    {
        (1, 8) => "8-bit PCM (unsigned)",
        (1, 16) => "16-bit PCM (signed)",
        (1, 24) => "24-bit PCM (signed)",
        (1, 32) => "32-bit PCM (signed)",
        (1, 0) => "PCM",
        (1, _) => $"{BitsPerSample}-bit PCM",
        (3, _) => $"{BitsPerSample}-bit IEEE float",
        (2, _) => "Microsoft ADPCM",
        (6, _) => "ITU G.711 A-law",
        (7, _) => "ITU G.711 mu-law",
        _ => $"format tag {AudioFormat}, {BitsPerSample}-bit",
    };
}

// What a .geb file turned out to be.
//
// The extension is the game's, not a format: there is no GEB magic in the wild, so every file in
// the installed game was probed rather than assumed. All 2,061 of them open with RIFF....WAVE,
// so "GEB audio" is a statement about this install and about the game's own extension - not a
// claim that the suffix identifies the container. See docs/formats/audio.md.
public sealed record GebAudio(WaveFormat Format, long DataOffset, long DataBytes, IReadOnlyList<RiffChunk> Chunks)
{
    public TimeSpan? Duration => Format.Duration(DataBytes);
}

// Reads RIFF/WAVE containers. Every method is bounds-checked and returns a result rather than
// throwing, because callers are pointed at thousands of user-chosen files.
public static class GebReader
{
    public const int HeaderLength = 12;

    private static bool Tag(ReadOnlySpan<byte> bytes, int at, string tag) =>
        at >= 0 && at + 4 <= bytes.Length &&
        bytes.Slice(at, 4).SequenceEqual(Encoding.ASCII.GetBytes(tag));

    /// <summary>
    /// Reads a file's header facts. Returns null when the bytes are not a RIFF/WAVE container,
    /// which is a legitimate answer for a .geb that is not audio rather than an error.
    /// </summary>
    public static GebAudio? Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderLength) return null;
        if (!Tag(bytes, 0, "RIFF") || !Tag(bytes, 8, "WAVE")) return null;

        var chunks = new List<RiffChunk>();
        WaveFormat? format = null;
        long dataOffset = -1, dataBytes = 0;

        long at = HeaderLength;
        while (at + 8 <= bytes.Length)
        {
            var id = Encoding.ASCII.GetString(bytes.Slice((int)at, 4));
            var size = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice((int)at + 4, 4));
            long dataAt = at + 8;

            // A declared size running past the end is a truncated or lying header. Stop at the
            // last chunk that actually fits rather than reading a payload that is not there.
            if (dataAt + size > bytes.Length)
            {
                size = (uint)Math.Max(0, bytes.Length - dataAt);
                chunks.Add(new RiffChunk(id, at, size, dataAt));
                if (id == "data") { dataOffset = dataAt; dataBytes = size; }
                break;
            }

            chunks.Add(new RiffChunk(id, at, size, dataAt));
            if (id == "fmt " && size >= 16 && dataAt + 16 <= bytes.Length)
            {
                var f = bytes.Slice((int)dataAt, 16);
                format = new WaveFormat(
                    BinaryPrimitives.ReadUInt16LittleEndian(f),
                    BinaryPrimitives.ReadUInt16LittleEndian(f[2..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(f[4..]),
                    BinaryPrimitives.ReadUInt32LittleEndian(f[8..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(f[12..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(f[14..]));
            }
            else if (id == "data")
            {
                dataOffset = dataAt;
                dataBytes = size;
            }

            at = dataAt + size + (size % 2);
        }

        if (format is null) return null;
        return new GebAudio(format, dataOffset, dataBytes, chunks);
    }

    /// <summary>
    /// A one-line description for a list row, or null when the bytes are not audio. Used by the
    /// preview provider, which has to say something rather than show a picture.
    /// </summary>
    public static string? Describe(ReadOnlySpan<byte> bytes)
    {
        GebAudio? audio = Read(bytes);
        if (audio is null) return null;

        TimeSpan? duration = audio.Duration;
        string length = duration is { } d ? $"{d.TotalSeconds:0.0}s" : "unknown length";
        return $"{length}, {audio.Format.Channels} channel{(audio.Format.Channels == 1 ? "" : "s")}, " +
               $"{audio.Format.SampleRate:N0} Hz, {audio.Format.LayoutName}";
    }
}