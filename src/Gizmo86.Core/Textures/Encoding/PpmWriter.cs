using System.IO;

namespace Gizmo86.Core.Textures.Encoding;

// Minimal ASCII P3 PPM writer so a human can eyeball a decoded texture without any image
// library. Core stays BCL-only; PNG is not produced here.
public static class PpmWriter
{
    public static void WritePpm(string path, int width, int height, ReadOnlySpan<byte> rgba32)
    {
        if (rgba32.Length != width * height * 4)
            throw new ArgumentException($"The RGBA buffer length {rgba32.Length} does not match {width}x{height}.", nameof(rgba32));

        var builder = new System.Text.StringBuilder();
        builder.Append("P3\n").Append(width).Append(' ').Append(height).Append("\n255\n");
        for (int i = 0; i < width * height; i++)
        {
            builder.Append(rgba32[i * 4 + 0]).Append(' ');
            builder.Append(rgba32[i * 4 + 1]).Append(' ');
            builder.Append(rgba32[i * 4 + 2]).Append(' ');
            if (i % width == width - 1)
                builder.Append('\n');
        }
        File.WriteAllText(path, builder.ToString());
    }
}
