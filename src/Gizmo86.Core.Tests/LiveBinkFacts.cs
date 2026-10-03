using System.Text;
using Gizmo86.Core.Media;

namespace Gizmo86.Core.Tests;

// The Bink header reader against the game's own files. Every .dee and .smo on the installed disc
// is Bink 1, so these assert the count as well as the facts - a future install carrying a
// different Bink version would be a change the reader's premise does not cover.
public sealed class LiveBinkFacts
{
    private const int InstalledDeeCount = 68;
    private const int InstalledSmoCount = 6;

    // Measured 2026-10-02 by reading the headers directly from Game\data. The .dee clips are 4x4,
    // which is the case a masked or over-eager dimension read turns into 262,148; the .smo files
    // are not all the same size, which is the case that catches a reader generalised from the
    // first file it saw.
    [GameTheory]
    [InlineData("Dee", "0009ab59.dee", 4, 4)]
    [InlineData("Dee", "0533a286.dee", 4, 4)]
    [InlineData("Dee", "06f6407f.dee", 4, 4)]
    [InlineData("smo", "001.smo", 640, 480)]
    [InlineData("smo", "002.smo", 512, 448)]
    public void InstalledBinkFilesReadWithSaneDimensions(string folder, string fileName, int width, int height)
    {
        byte[] bytes = ReadLive(folder, fileName);

        Assert.True(BinkReader.IsBink(bytes));
        BinkHeader? header = BinkReader.Read(bytes);

        Assert.NotNull(header);
        Assert.Equal("BIKi", header.Magic);
        Assert.Equal(width, header.Width);
        Assert.Equal(height, header.Height);
        Assert.True(header.FrameCount > 0);
        // A guard rather than a specific number: whatever the dimensions decode to, they have to
        // be dimensions, not a packed 32-bit field.
        Assert.True(header.Width is > 0 and < 4096, $"width {header.Width} looks unmasked");
        Assert.True(header.Height is > 0 and < 4096, $"height {header.Height} looks unmasked");
        Assert.True(header.FileSize > 0);
    }

    [GameFact]
    public void EveryInstalledBinkFileIsBinkOne()
    {
        GameFixture fixture = GameFixture.Discover();
        string data = Path.Combine(fixture.RequireRoot(), "Game", "data");

        string[] dee = Directory.GetFiles(data, "*.dee", SearchOption.AllDirectories);
        string[] smo = Directory.GetFiles(data, "*.smo", SearchOption.AllDirectories);

        Assert.Equal(InstalledDeeCount, dee.Length);
        Assert.Equal(InstalledSmoCount, smo.Length);

        foreach (string file in dee.Concat(smo))
        {
            Assert.True(BinkReader.IsBink(ReadHead(file, 4)), $"{Path.GetFileName(file)} is not BIKi");
        }
    }

    [GameFact]
    public void EveryInstalledBinkFileDescribesItselfAndClaimsNoDuration()
    {
        // The point of the reader: no installed movie file should reach the browser as a bare
        // "unreadable" when its own header can answer for it - and none should acquire a duration
        // the header cannot support.
        GameFixture fixture = GameFixture.Discover();
        string data = Path.Combine(fixture.RequireRoot(), "Game", "data");

        foreach (string file in Directory.GetFiles(data, "*.smo", SearchOption.AllDirectories))
        {
            byte[] bytes = File.ReadAllBytes(file);
            string? description = BinkReader.Describe(bytes);

            Assert.NotNull(description);
            Assert.Contains("Bink video", description);
            Assert.Contains("no Bink decoder", description);

            BinkHeader header = BinkReader.Read(bytes)!;
            Assert.Null(header.Duration);
            Assert.True(header.Width is > 0 and < 4096, $"{Path.GetFileName(file)} width {header.Width}");
        }
    }

    private static byte[] ReadLive(string folder, string fileName)
    {
        string path = Path.Combine(GameFixture.Discover().RequireRoot(), "Game", "data", folder, fileName);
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