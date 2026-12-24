using System.IO;
using System.Text;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public class PpmWriterTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"ppm_{Guid.NewGuid():N}.ppm");

    public void Dispose() { if (File.Exists(_path)) File.Delete(_path); }

    [Fact]
    public void WritesAsciiP3WithExpectedHeader()
    {
        PpmWriter.WritePpm(_path, 2, 1, new byte[] { 255, 0, 0, 255, 0, 255, 0, 255 });
        string text = File.ReadAllText(_path);
        string[] lines = text.Split('\n');
        Assert.Equal("P3", lines[0]);
        Assert.Equal("2 1", lines[1]);
        Assert.Equal("255", lines[2]);
        Assert.Contains("255 0 0", lines[3]);
        Assert.Contains("0 255 0", lines[3]); // second pixel (0,255,0) green
    }

    [Fact]
    public void RowsAreTopToBottom()
    {
        PpmWriter.WritePpm(_path, 1, 2, new byte[] { 1, 0, 0, 255, 2, 0, 0, 255 });
        string text = File.ReadAllText(_path);
        Assert.True(text.IndexOf("1 0 0", StringComparison.Ordinal) < text.IndexOf("2 0 0", StringComparison.Ordinal));
    }

    [Fact]
    public void PpmWriterRejectsLengthMismatch()
    {
        // The pixel loop reads four bytes per pixel, so a buffer that does not match
        // width*height*4 is either truncated or over-long. A mismatch must be refused
        // before the file is written rather than throwing mid-serialisation.
        Assert.Throws<ArgumentException>(() => PpmWriter.WritePpm(_path, 4, 4, new byte[4 * 4 * 4 - 1]));
        Assert.Throws<ArgumentException>(() => PpmWriter.WritePpm(_path, 4, 4, new byte[4 * 4 * 4 + 4]));
        Assert.False(File.Exists(_path));
    }
}
