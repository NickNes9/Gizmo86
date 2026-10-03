using System.Text;
using Gizmo86.Core.Audio;

namespace Gizmo86.Core.Tests;

// Confirms the Core reader against the game's own files rather than against a synthetic header
// built to match it. The fixture-free tests in GebReaderTests cover the container rules; this
// covers the one thing a hand-built fixture cannot: that the claim in
// docs/formats/external-media.md is still true of the installed game.
// GameFact and GameTheory are method-only attributes, so these are plain classes and every
// member carries its own skip attribute.
public sealed class LiveGebFacts
{
    // The count measured on 2026-09-30 by the Python research and re-confirmed on 2026-10-02.
    private const int InstalledGebCount = 2061;

    // Header facts recorded from these three files on 2026-10-02: all mono, 16 kHz, 16-bit PCM,
    // with the data-chunk sizes below. Note the sizes are the *declared* chunk sizes and all
    // three are even, as 16-bit stereo-frame PCM at these lengths must be - the earlier draft of
    // this file used whole file sizes and was wrong by 44 and 44 bytes.
    [GameTheory]
    [InlineData("003970b6.geb", 110080L)]
    [InlineData("004ec972.geb", 332160L)]
    [InlineData("005e91bc.geb", 30208L)]
    public void InstalledGebFilesAreRiffWavePcm(string fileName, long expectedDataBytes)
    {
        byte[] bytes = ReadLiveGeb(fileName);

        GebAudio? audio = GebReader.Read(bytes);

        Assert.NotNull(audio);
        Assert.True(audio.Format.IsPcm);
        Assert.Equal(16000u, audio.Format.SampleRate);
        Assert.Equal(16, audio.Format.BitsPerSample);
        Assert.Equal(1, audio.Format.Channels);
        Assert.Equal(expectedDataBytes, audio.DataBytes);
        Assert.NotNull(audio.Duration);
    }

    [GameFact]
    public void EveryInstalledGebIsRiffWave()
    {
        // The assertion is on the count, not merely on "some", because the reader's whole
        // premise is that the extension means RIFF/WAVE on this install. A changed count means
        // the install changed and every description GebReader produces is now suspect.
        GameFixture fixture = GameFixture.Discover();
        string dataDirectory = Path.Combine(fixture.RequireRoot(), "Game", "data");

        string[] files = Directory.GetFiles(dataDirectory, "*.geb", SearchOption.AllDirectories);

        Assert.Equal(InstalledGebCount, files.Length);

        foreach (string file in files)
        {
            byte[] head = ReadHead(file, 12);
            Assert.True(
                head.Length >= 12 &&
                Encoding.ASCII.GetString(head, 0, 4) == "RIFF" &&
                Encoding.ASCII.GetString(head, 8, 4) == "WAVE",
                $"{Path.GetFileName(file)} does not begin RIFF....WAVE");
        }
    }

    [GameFact]
    public void TheThreeMislengthedFilesStillDescribeHonestly()
    {
        // external-media.md records three files whose declared RIFF length does not equal their
        // physical length, and says not to repair them. The reader must therefore tolerate the
        // mismatch rather than reject those files - which is what the clamp in Read does.
        foreach (string fileName in new[] { "067a7436.geb", "73349c06.geb", "9a573933.geb" })
        {
            byte[] bytes = ReadLiveGeb(fileName);
            GebAudio? audio = GebReader.Read(bytes);

            Assert.NotNull(audio);
            Assert.True(audio.DataBytes > 0);
            Assert.NotNull(audio.Duration);
        }
    }

    private static byte[] ReadLiveGeb(string fileName)
    {
        string path = Path.Combine(GameFixture.Discover().RequireRoot(), "Game", "data", "Geb", fileName);
        Assert.True(File.Exists(path), $"missing fixture {path}");
        return File.ReadAllBytes(path);
    }

    private static byte[] ReadHead(string path, int count)
    {
        using FileStream stream = File.OpenRead(path);
        var buffer = new byte[count];
        int read = stream.ReadAtLeast(buffer, count, throwOnEndOfStream: false);
        return buffer.AsSpan(0, read).ToArray();
    }
}