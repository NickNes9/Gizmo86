using StbImageSharp;

namespace Gizmo86.Core.Tests;

// The single door for decoding encoded rasters in tests. StbImageSharp is a Public Domain
// port of stb_image.h with no dependencies, and it is a different codebase from the
// StbImageWriteSharp encoder under test, so a round trip through the two is evidence rather
// than the library agreeing with itself. Everything is normalised to RGBA on the way out.
internal static class StbImages
{
    public static (int Width, int Height, byte[] Rgba) Decode(byte[] encoded)
    {
        // ImageResult holds its pixels in a managed array it owns outright rather than a view
        // over the caller's buffer, so FromMemory is safe and there is nothing to dispose.
        var image = ImageResult.FromMemory(encoded, ColorComponents.RedGreenBlueAlpha);
        return (image.Width, image.Height, image.Data);
    }
}
