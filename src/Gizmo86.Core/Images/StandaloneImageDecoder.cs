using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Images;

/// <summary>Decoded pixels for one of the four standalone image files in PC data/.</summary>
public sealed record StandaloneDecodedImage(string Format, int Width, int Height, byte[] Rgba32);

/// <summary>
/// Reads the four known game images that carry an .arc suffix but no ARC table. Dispatch is
/// deliberately name-keyed: an arbitrary malformed archive must never be reclassified as an image.
/// </summary>
public static class StandaloneImageDecoder
{
    // Plenty for the shipped 512x512 splash; keeps a corrupt or replaced file from causing an
    // unbounded whole-file allocation before the image decoder can validate its header.
    public const long MaximumFileBytes = 64L * 1024 * 1024;

    public static StandaloneDecodedImage ReadFile(string path)
        => Decode(Path.GetFileName(path), ReadFileBytes(path));

    public static byte[] ReadFileBytes(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var source = File.OpenRead(path);
        if (source.Length > MaximumFileBytes)
            throw new InvalidDataException($"The standalone image is {source.Length:N0} bytes; the safe limit is {MaximumFileBytes:N0} bytes.");
        if (source.Length > int.MaxValue)
            throw new InvalidDataException($"The standalone image is too large to read into one buffer ({source.Length:N0} bytes).");

        var bytes = new byte[(int)source.Length];
        try { source.ReadExactly(bytes); }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("The standalone image changed or ended before its declared file length was read.", error);
        }
        if (source.ReadByte() != -1)
            throw new InvalidDataException("The standalone image grew while it was being read; retry after the file is stable.");
        return bytes;
    }

    public static StandaloneDecodedImage Decode(string fileName, ReadOnlySpan<byte> file)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        if (file.Length > MaximumFileBytes)
            throw new InvalidDataException($"The standalone image is {file.Length:N0} bytes; the safe limit is {MaximumFileBytes:N0} bytes.");

        string? category = AssetCategory.ForStandaloneImageFileName(fileName);
        if (category is null)
            throw new InvalidDataException($"'{fileName}' is not one of the four known standalone PC images.");

        string stem = Path.GetFileNameWithoutExtension(fileName);
        try
        {
            if (stem.Equals("brush", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("Splash", StringComparison.OrdinalIgnoreCase))
            {
                BmpImage image = BmpImage.Decode(file);
                return new("24-bit BI_RGB BMP", image.Width, image.Height, image.Rgba);
            }

            GreyscaleImage grey = GreyscaleImage.Decode(file);
            var rgba = new byte[checked(grey.Levels.Length * 4)];
            for (int i = 0; i < grey.Levels.Length; i++)
            {
                byte level = grey.Levels[i];
                int p = i * 4;
                rgba[p] = rgba[p + 1] = rgba[p + 2] = level;
                rgba[p + 3] = 255;
            }
            return new("8-bit greyscale Targa 2.0", grey.Width, grey.Height, rgba);
        }
        catch (BmpFormatException error)
        {
            throw new InvalidDataException($"{fileName} is a malformed standalone BMP at byte {error.Offset}: {error.Message}", error);
        }
        catch (GreyscaleFormatException error)
        {
            throw new InvalidDataException($"{fileName} is a malformed standalone greyscale Targa image at byte {error.Offset}: {error.Message}", error);
        }
    }
}
