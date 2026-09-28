using System.IO;

namespace Gizmo86.Core.Textures.Encoding;

// Minimal ASCII P3 PPM writer so a human can eyeball a decoded texture without any image
// library. Core stays BCL-only; PNG is produced by PngWriter. Streams line by line instead
// of building a whole-image string: a 256x256 texture at three ASCII values per channel
// approaches a megabyte, so StringBuilder would hold it all in RAM before the first byte
// reaches disk.
public static class PpmWriter
{
    public static void WritePpm(string path, int width, int height, ReadOnlySpan<byte> rgba32)
    {
        if (rgba32.Length != width * height * 4)
            throw new ArgumentException($"The RGBA buffer length {rgba32.Length} does not match {width}x{height}.", nameof(rgba32));

        using var writer = new StreamWriter(path, append: false, new System.Text.UTF8Encoding(false));
        writer.Write("P3\n");
        writer.Write(width);
        writer.Write(' ');
        writer.Write(height);
        writer.Write("\n255\n");
        for (int i = 0; i < width * height; i++)
        {
            writer.Write(rgba32[i * 4 + 0]);
            writer.Write(' ');
            writer.Write(rgba32[i * 4 + 1]);
            writer.Write(' ');
            writer.Write(rgba32[i * 4 + 2]);
            if (i % width == width - 1)
                writer.Write('\n');
            else
                writer.Write(' ');
        }
    }
}
