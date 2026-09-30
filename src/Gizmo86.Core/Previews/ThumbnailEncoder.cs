using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Previews;

// Reduces an RGBA image to a PNG that fits inside a square bound, for the catalog browser's
// thumbnail grid. BCL only, as PngWriter is: Core carries one imaging package, and this is not
// a general-purpose resampler.
//
// A box filter is chosen over anything sharper deliberately. It is a handful of integer
// operations, it has no state, and it is exactly reproducible run to run, which matters
// because the browser caches the bytes it returns. A thumbnail is a 128px navigation aid for
// telling two textures apart, not an image anyone judges on quality, so a filter that would
// need explaining is not worth the pixels.
//
// An image already inside the bound is not resampled: the caller gets the same bytes it would
// have got by encoding the pixels directly, and no pixel is averaged with its neighbour for
// nothing.
public static class ThumbnailEncoder
{
    public static byte[] Encode(ReadOnlySpan<byte> rgba, int width, int height, int maxEdge)
    {
        // Validated here rather than left to PngWriter, because the downscale path indexes the
        // buffer by destination pixel first: a caller whose buffer length disagrees with its
        // dimensions has to be told so, not met with an index out of range.
        Validate(rgba, width, height, maxEdge);

        if (width <= maxEdge && height <= maxEdge)
            return PngWriter.Encode(width, height, rgba);

        int destinationWidth = ScaleEdge(width, Math.Max(width, height), maxEdge);
        int destinationHeight = ScaleEdge(height, Math.Max(width, height), maxEdge);
        return PngWriter.Encode(destinationWidth, destinationHeight, Downscale(rgba, width, height, destinationWidth, destinationHeight));
    }

    private static void Validate(ReadOnlySpan<byte> rgba, int width, int height, int maxEdge)
    {
        if (maxEdge < 1)
            throw new ArgumentOutOfRangeException(nameof(maxEdge), maxEdge, "A thumbnail bound must be at least 1.");
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(width <= 0 ? nameof(width) : nameof(height), width <= 0 ? width : height, "An image must be at least 1x1.");
        if (rgba.Length != (long)width * height * 4)
            throw new ArgumentException($"The RGBA buffer length {rgba.Length} does not match {width}x{height}.", nameof(rgba));
    }

    // The longer edge drives the scale, so the thumbnail fits the bound on both edges and the
    // shorter one is derived from it: capping each edge against the bound on its own would turn
    // a 16x8 image into a stretched 8x8. Rounded half up on the same rule the pixel average
    // below uses, in long arithmetic so edge * bound cannot overflow an int.
    private static int ScaleEdge(int edge, int longerEdge, int maxEdge) =>
        (int)Math.Max(1, ((long)edge * maxEdge + longerEdge / 2) / longerEdge);

    // Destination pixel (dx, dy) owns the source columns [dx*width/destinationWidth,
    // (dx+1)*width/destinationWidth) and rows likewise. Floor division at those boundaries
    // partitions the source exactly - every source pixel falls in one destination pixel and
    // none is dropped or counted twice - and because the destination is never larger than the
    // source, every destination pixel covers at least one column and one row.
    private static byte[] Downscale(ReadOnlySpan<byte> rgba, int width, int height, int destinationWidth, int destinationHeight)
    {
        // No overflow guard is needed: both destination edges are at most the source edge they
        // came from, so the buffer below is never larger than the rgba buffer Validate already
        // matched to width*height*4, and every partial product on the way there is smaller still.
        var destination = new byte[destinationWidth * destinationHeight * 4];

        for (int dy = 0; dy < destinationHeight; dy++)
        {
            int sourceYStart = (int)((long)dy * height / destinationHeight);
            int sourceYEnd = (int)((long)(dy + 1) * height / destinationHeight);
            for (int dx = 0; dx < destinationWidth; dx++)
            {
                int sourceXStart = (int)((long)dx * width / destinationWidth);
                int sourceXEnd = (int)((long)(dx + 1) * width / destinationWidth);
                int samples = (sourceXEnd - sourceXStart) * (sourceYEnd - sourceYStart);
                int target = (dy * destinationWidth + dx) * 4;

                for (int channel = 0; channel < 4; channel++)
                {
                    // long, not int: one box can hold as many samples as the source has pixels,
                    // so the sum reaches 255 * width * height, and an int overflows that above
                    // 8,421,505 samples. The largest game texture is 512x512 - 262,144 samples,
                    // 66,846,720 at the extreme - but the encoder is public and a caller is not
                    // obliged to hand it game data.
                    long sum = 0;
                    for (int y = sourceYStart; y < sourceYEnd; y++)
                        for (int x = sourceXStart; x < sourceXEnd; x++)
                            sum += rgba[((y * width) + x) * 4 + channel];
                    // Round half up: (sum + samples/2) / samples. The divisor is positive, and
                    // a long sum narrowed here is at most 255 so the cast cannot wrap.
                    // Truncating instead would bias every box down by up to half a level, which
                    // is visible as a systematic darkening over a whole grid.
                    destination[target + channel] = (byte)((sum + samples / 2) / samples);
                }
            }
        }
        return destination;
    }
}
