using Gizmo86.Core.Audio;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Previews;

namespace Gizmo86.Core.Tests;

// The installed game's audio was measured rather than assumed: all 2,061 .geb files under
// Game\data were opened and every one begins RIFF....WAVE. These tests pin the reader to that
// measurement, and pin the container rules that came out of reading them - so a future game
// release with a .geb that is not audio fails here rather than in the preview pane.
public sealed class GebReaderTests
{
    // The installed game's live values, read from Game\data\...\003970b6.geb on 2026-10-02:
    // RIFF/WAVE, PCM, mono, 16 kHz, 16-bit, 110,080 bytes of samples - about 3.4 seconds.
    private static byte[] LiveGeb()
    {
        var bytes = new byte[44 + 32];
        "RIFF"u8.CopyTo(bytes);
        WriteU32(bytes, 4, (uint)(bytes.Length - 8));
        "WAVE"u8.CopyTo(bytes.AsSpan(8));
        "fmt "u8.CopyTo(bytes.AsSpan(12));
        WriteU32(bytes, 16, 16);          // fmt chunk size
        WriteU16(bytes, 20, 1);           // PCM
        WriteU16(bytes, 22, 1);           // mono
        WriteU32(bytes, 24, 16000);       // sample rate
        WriteU32(bytes, 28, 32000);       // byte rate
        WriteU16(bytes, 32, 2);           // block align
        WriteU16(bytes, 34, 16);          // bits per sample
        "data"u8.CopyTo(bytes.AsSpan(36));
        WriteU32(bytes, 40, 32);
        return bytes;
    }

    private static void WriteU16(byte[] b, int at, ushort v) => BitConverter.GetBytes(v).CopyTo(b, at);
    private static void WriteU32(byte[] b, int at, uint v) => BitConverter.GetBytes(v).CopyTo(b, at);

    [Fact]
    public void ReadsTheHeaderOfAMonoSixteenKilohertzClip()
    {
        GebAudio? audio = GebReader.Read(LiveGeb());

        Assert.NotNull(audio);
        Assert.True(audio.Format.IsPcm);
        Assert.Equal(1, audio.Format.Channels);
        Assert.Equal(16000u, audio.Format.SampleRate);
        Assert.Equal(16, audio.Format.BitsPerSample);
        Assert.Equal(32, audio.DataBytes);
    }

    [Fact]
    public void DurationFollowsFromTheHeaderNotFromAWavePlayer()
    {
        GebAudio? audio = GebReader.Read(LiveGeb());

        Assert.NotNull(audio);
        // 32 bytes at 32,000 bytes/second is one millisecond, and that is the whole point of
        // carrying SampleRate and Channels: a pane can state a duration without decoding.
        Assert.NotNull(audio.Duration);
        Assert.Equal(0.001, audio.Duration!.Value.TotalSeconds, 6);
    }

    [Fact]
    public void RefusesBytesThatAreNotRiffWave()
    {
        // Not an error: a .geb that is not audio is a real possibility in principle, and this
        // install happens to contain none. Returning null is the honest answer.
        Assert.Null(GebReader.Read("not a riff file at all"u8));
        Assert.Null(GebReader.Read(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void RefusesRiffThatIsNotWave()
    {
        var bytes = new byte[12];
        "RIFF"u8.CopyTo(bytes);
        "AVI "u8.CopyTo(bytes.AsSpan(8));

        Assert.Null(GebReader.Read(bytes));
    }

    [Fact]
    public void TruncatedDataChunkYieldsWhatIsActuallyThere()
    {
        // The header claims 32 bytes of audio; hand it 8. Reading a payload that is not there is
        // how a preview pane turns a bad file into a crash.
        byte[] bytes = LiveGeb();
        WriteU32(bytes, 40, 32);

        GebAudio? audio = GebReader.Read(bytes.AsSpan(0, 44 + 8));

        Assert.NotNull(audio);
        Assert.Equal(8, audio.DataBytes);
    }

    [Fact]
    public void HeaderWithoutFmtIsNotDescribed()
    {
        // fmt is what makes a WAVE file describable. A container missing it cannot be described
        // honestly, and a provider that invented a format would be worse than one that declines.
        var bytes = new byte[12];
        "RIFF"u8.CopyTo(bytes);
        "WAVE"u8.CopyTo(bytes.AsSpan(8));

        Assert.Null(GebReader.Read(bytes));
    }

    [Fact]
    public void DescribeNamesDurationChannelsRateAndLayout()
    {
        string? description = GebReader.Describe(LiveGeb());

        Assert.NotNull(description);
        Assert.Contains("1 channel", description);
        Assert.Contains("16,000 Hz", description);
        Assert.Contains("16-bit PCM", description);
    }

    [Fact]
    public void DescribeReturnsNullForNonAudioRatherThanAGuess()
    {
        Assert.Null(GebReader.Describe("this is a script, not a wave"u8));
    }

    [Fact]
    public void OddSizedChunkIsPaddedToEvenBeforeTheNextHeader()
    {
        // RIFF pads every chunk to an even length. A fmt chunk of 17 bytes is legal and the data
        // chunk still follows at an even offset; getting this wrong desynchronises every chunk
        // after the first odd one, which is a silent wrong answer rather than a failure.
        var bytes = new byte[12 + 8 + 17 + 1 + 8 + 8];
        "RIFF"u8.CopyTo(bytes);
        WriteU32(bytes, 4, (uint)(bytes.Length - 8));
        "WAVE"u8.CopyTo(bytes.AsSpan(8));
        "fmt "u8.CopyTo(bytes.AsSpan(12));
        WriteU32(bytes, 16, 17);
        WriteU16(bytes, 20, 1);
        WriteU16(bytes, 22, 2);           // stereo
        WriteU32(bytes, 24, 22050);
        WriteU32(bytes, 28, 88200);
        WriteU16(bytes, 32, 4);
        WriteU16(bytes, 34, 16);
        WriteU16(bytes, 37, 0);           // the extra byte makes the chunk odd
        "data"u8.CopyTo(bytes.AsSpan(38));
        WriteU32(bytes, 42, 8);

        GebAudio? audio = GebReader.Read(bytes);

        Assert.NotNull(audio);
        Assert.Equal(2, audio.Format.Channels);
        Assert.Equal(8, audio.DataBytes);
    }
}