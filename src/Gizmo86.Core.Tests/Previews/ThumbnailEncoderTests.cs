using Gizmo86.Core.Previews;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests.Previews;

// The thumbnail filter's arithmetic, on inputs small enough to work out by hand. The values
// asserted here were derived from the rounding rule the implementation states - round half up
// over an exact box average - before the implementation existed, and a mutation of that rule
// fails the facts below.
public sealed class ThumbnailEncoderTests
{
    // Fills a buffer from two per-pixel functions, so a failing fact names the pixel that
    // moved rather than a whole blob. Green and blue are left at zero: every expectation here
    // is about red, except the two that are about alpha.
    private static byte[] RampRgba(int width, int height, Func<int, int, int> red, Func<int, int, int> alpha)
    {
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                rgba[i + 0] = (byte)red(x, y);
                rgba[i + 1] = 0;
                rgba[i + 2] = 0;
                rgba[i + 3] = (byte)alpha(x, y);
            }
        return rgba;
    }

    // TestPngReader only takes a path, so the encoded bytes go to a unique temp file first: a
    // shared name would collide with a parallel run of the same test. The file is deleted in a
    // finally, so a failing assertion does not leave it behind in TEMP.
    private static (int Width, int Height, byte[] Rgba) Decode(byte[] png)
    {
        string path = Path.Combine(Path.GetTempPath(), "gizmo86-thumb-" + Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(path, png);
        try
        {
            return TestPngReader.Read(path);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void AnImageAlreadyWithinTheBoundIsReturnedUnchanged()
    {
        // 64x64 is inside a 128px bound, so there is nothing to downscale and the caller gets
        // the full-size PNG rather than a resampled one. Byte equality against PngWriter.Encode
        // is the assertion: it is the same bytes a caller would have got by encoding directly,
        // not merely the same pixels.
        byte[] rgba = RampRgba(64, 64, (x, y) => (x * 4) ^ (y * 4), (_, _) => 255);

        byte[] thumbnail = ThumbnailEncoder.Encode(rgba, 64, 64, 128);

        Assert.Equal(PngWriter.Encode(64, 64, rgba), thumbnail);
    }

    [Fact]
    public void ASinglePixelImageIsReturnedUnchanged()
    {
        // 1x1 cannot be reduced without producing a 0x0, and it is inside any legal bound, so it
        // takes the pass-through path rather than the downscale path.
        byte[] rgba = RampRgba(1, 1, (_, _) => 77, (_, _) => 33);

        byte[] thumbnail = ThumbnailEncoder.Encode(rgba, 1, 1, 1);

        Assert.Equal(PngWriter.Encode(1, 1, rgba), thumbnail);
        var (width, height, _) = Decode(thumbnail);
        Assert.Equal((1, 1), (width, height));
    }

    [Fact]
    public void AnImageExactlyAtTheBoundKeepsEveryPixel()
    {
        // 8x8 at maxEdge 8 lands in a place where the two ways of reading the bound are
        // indistinguishable: passing the image through and averaging each pixel against a box
        // of one pixel both yield 8x8 and the same bytes, because a one-sample box average
        // returns its sample. So what this pins is the outcome the caller can see - the full
        // size encode, not a resample of it - and that one step past the bound does reduce.
        byte[] rgba = RampRgba(8, 8, (x, y) => x + y, (_, _) => 255);

        byte[] atBound = ThumbnailEncoder.Encode(rgba, 8, 8, 8);
        byte[] belowBound = ThumbnailEncoder.Encode(rgba, 8, 8, 7);

        Assert.Equal(PngWriter.Encode(8, 8, rgba), atBound);
        var (width, height, decoded) = Decode(belowBound);
        Assert.Equal((7, 7), (width, height));
        // 7 does not divide 8, so the seven destination columns cover 1, 1, 1, 1, 1, 1 and 2
        // source columns. The first pixel is still its own value, the second is 1+1 = 2, and
        // the last averages the 2x2 block of source 12, 13, 13, 14: a mean of 13, which is
        // the value the wide box produces rather than either of its extremes.
        Assert.Equal(0, decoded[0]);
        Assert.Equal(2, decoded[(1 * 7 + 1) * 4]);
        Assert.Equal(13, decoded[(6 * 7 + 6) * 4]);
    }

    [Fact]
    public void ADownscaleIsAnExactBoxAverageOnKnownValues()
    {
        // 2x2 -> 1x1 is the smallest reduction there is, and its four red values sum to 60 over
        // four samples: an exact mean of 15, with no rounding involved. This fact therefore
        // pins what the filter computes, and the next two pin how it rounds.
        byte[] rgba = new byte[] { 0, 0, 0, 255, 10, 0, 0, 255, 20, 0, 0, 255, 30, 0, 0, 255 };

        byte[] thumbnail = ThumbnailEncoder.Encode(rgba, 2, 2, 1);

        var (width, height, decoded) = Decode(thumbnail);
        Assert.Equal((1, 1), (width, height));
        Assert.Equal(15, decoded[0]);
    }

    [Fact]
    public void TheBoxAverageRoundsHalfUpRatherThanTruncating()
    {
        // Red 0, 10, 22, 30 over four samples sums to 62, an exact mean of 15.5. Rounding
        // half-up gives 16; dividing and truncating would give 15, so this is the case that
        // distinguishes the two and it is pinned rather than averaged into the 2x2 test above.
        byte[] rgba = new byte[] { 0, 0, 0, 255, 10, 0, 0, 255, 22, 0, 0, 255, 30, 0, 0, 255 };

        byte[] thumbnail = ThumbnailEncoder.Encode(rgba, 2, 2, 1);

        Assert.Equal(16, Decode(thumbnail).Rgba[0]);
    }

    [Fact]
    public void ANineSampleBoxRoundsHalfUpRatherThanTruncating()
    {
        // Red in tens from 0 to 70 with the last at 76, summing to 356 over nine samples. Nine
        // into 39 leaves a remainder of 5, so the exact mean is 39.55...: rounding half up
        // gives 40 and truncating gives 39. The count is 9 because every source pixel of a 3x3
        // falls into the one destination pixel, and the 76 is what carries the remainder past a
        // half - at the ramp's own 80 the sum is 360, the mean is exactly 40, and both rules
        // return it, so nothing would separate them. What this pins is the rounding; the fact
        // below pins the summing, because 40 here is also the centre pixel and so cannot tell
        // the two apart.
        byte[] rgba =
        [
            0, 0, 0, 255, 10, 0, 0, 255, 20, 0, 0, 255,
            30, 0, 0, 255, 40, 0, 0, 255, 50, 0, 0, 255,
            60, 0, 0, 255, 70, 0, 0, 255, 76, 0, 0, 255,
        ];

        byte[] thumbnail = ThumbnailEncoder.Encode(rgba, 3, 3, 1);

        var (width, height, decoded) = Decode(thumbnail);
        Assert.Equal((1, 1), (width, height));
        Assert.Equal(40, decoded[0]);
    }

    [Fact]
    public void AThreefoldReductionSumsEverySourcePixelInTheBox()
    {
        // Red in steps of nine: the rows are 0, 0, 0 / 9, 18, 27 / 36, 45, 54, summing to 189
        // over nine samples. 189 is nine times 21, so the mean is exactly 21 and no rounding is
        // involved. The point of the grid is that 21 is not one of its pixels: the values it
        // holds are 0, 9, 18, 27, 36, 45 and 54, and 21 falls in the gap between 18 and 27,
        // while the centre pixel is 18. A filter that read a single pixel out of the box,
        // whichever one it picked, could not produce the value asserted here - which is the
        // property the name claims and the rounding fact above cannot show, because its
        // expected value of 40 is its own centre pixel and a centre-sampling downscale would
        // return 40 and pass.
        byte[] rgba =
        [
            0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255,
            9, 0, 0, 255, 18, 0, 0, 255, 27, 0, 0, 255,
            36, 0, 0, 255, 45, 0, 0, 255, 54, 0, 0, 255,
        ];

        byte[] thumbnail = ThumbnailEncoder.Encode(rgba, 3, 3, 1);

        var (width, height, decoded) = Decode(thumbnail);
        Assert.Equal((1, 1), (width, height));
        Assert.Equal(21, decoded[0]);
    }

    [Fact]
    public void AnEightPixelImageAtAFourPixelBoundDividesIntoTwoByTwoBlocks()
    {
        // 8x8 is the smallest edge in the game's texture archive: measured over all 1,703
        // entries of textures.arc on 2026-09-30, the minimum width and the minimum height are
        // both 8, the maximum of each is 512, and 58 entries are exactly 8x8. So 8 is a real
        // input and not an arbitrary small case.
        //
        // Red is x + y, so a destination pixel covering source x in {2dx, 2dx+1} and y in
        // {2dy, 2dy+1} sees 2dx+2dy, 2dx+2dy+1, 2dx+2dy+1 and 2dx+2dy+2. The four sum to
        // 8dx + 8dy + 4, an exact mean of 2dx + 2dy + 1, and the 16 expectations below are
        // that formula written out. Rounding is not exercised by an exact mean; it is pinned
        // by the 2x2 and 3x3 facts above.
        byte[] rgba = RampRgba(8, 8, (x, y) => x + y, (_, _) => 255);

        byte[] thumbnail = ThumbnailEncoder.Encode(rgba, 8, 8, 4);

        var (width, height, decoded) = Decode(thumbnail);
        Assert.Equal((4, 4), (width, height));
        int[] expected =
        [
            1, 3, 5, 7,
            3, 5, 7, 9,
            5, 7, 9, 11,
            7, 9, 11, 13,
        ];
        for (int i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i], decoded[i * 4]);
    }

    [Fact]
    public void ANonSquareImageIsFittedInsideTheBoundOnBothEdges()
    {
        // 16x8 at a bound of 8 is halved on both edges, so the thumbnail is 8x4 and not a
        // stretched 8x8. A thumbnail that distorts the aspect makes a texture harder to
        // recognise, which is the only job it has.
        byte[] rgba = RampRgba(16, 8, (x, y) => x + y, (_, _) => 255);

        var (width, height, _) = Decode(ThumbnailEncoder.Encode(rgba, 16, 8, 8));

        Assert.Equal((8, 4), (width, height));
    }

    [Fact]
    public void AnAspectThatDoesNotDivideStillFitsInsideTheBound()
    {
        // 12x8 is 3:2, and 8x5 is 1.6:1. An exact ratio was available - 6x4 is 3:2 and still
        // fits inside an 8px bound - but it fills 6 of the bound's 8 columns and 4 of its 8 rows.
        // The longer edge drives the scale, so the result fills all 8 columns and takes the most
        // rows the ratio allows: the bound stays full on both edges, at the cost of the exact
        // ratio.
        byte[] rgba = RampRgba(12, 8, (x, y) => x + y, (_, _) => 255);

        var (width, height, _) = Decode(ThumbnailEncoder.Encode(rgba, 12, 8, 8));

        Assert.Equal((8, 5), (width, height));
    }

    [Fact]
    public void UniformAlphaSurvivesTheDownscaleUnchanged()
    {
        // Every source pixel is alpha 200, so every averaged pixel is too. A filter that
        // dropped or clamped the fourth channel would still pass the colour facts above.
        byte[] rgba = RampRgba(8, 8, (x, y) => x * 8 + y, (_, _) => 200);

        var (_, _, decoded) = Decode(ThumbnailEncoder.Encode(rgba, 8, 8, 4));

        for (int i = 0; i < 16; i++)
            Assert.Equal(200, decoded[i * 4 + 3]);
    }

    [Fact]
    public void AlphaIsAveragedByTheSameRuleAsColour()
    {
        // Alpha 0, 10, 20, 36 over four samples sums to 66, an exact mean of 16.5: round
        // half-up is 17, truncation is 16. The four channels are independent accumulations,
        // so a colour channel is a statement about the filter, not about alpha.
        byte[] rgba = new byte[] { 0, 0, 0, 0, 10, 0, 0, 10, 20, 0, 0, 20, 30, 0, 0, 36 };

        var (_, _, decoded) = Decode(ThumbnailEncoder.Encode(rgba, 2, 2, 1));

        Assert.Equal(17, decoded[3]);
        Assert.Equal(15, decoded[0]);
    }

    [Fact]
    public void RepeatedRunsProduceIdenticalBytes()
    {
        // The PNG bytes are cached in the browser, so a second encode of the same pixels has to
        // be the same bytes or the cache is a source of visible jitter. Encode is a pure
        // function of the buffer and the three arguments - no clock, no RNG, no hashing, and
        // PngWriter picks its per-row filter on a strict less-than, so a tie resolves to the
        // lower filter number rather than to whatever ran last - which is why this holds the
        // property against regression instead of sampling three runs for it.
        byte[] rgba = RampRgba(37, 23, (x, y) => (x * 5) ^ (y * 3), (x, y) => (x * 3) + y);

        byte[] first = ThumbnailEncoder.Encode(rgba, 37, 23, 16);
        byte[] second = ThumbnailEncoder.Encode(rgba, 37, 23, 16);
        byte[] third = ThumbnailEncoder.Encode(rgba, 37, 23, 16);

        Assert.Equal(first, second);
        Assert.Equal(second, third);
    }

    [Fact]
    public void ABoxTooLargeForAnIntAccumulatorStillAveragesCorrectly()
    {
        // 4096 x 2057 is 8,425,472 source pixels, one more box than an int accumulator can sum
        // at 255 per sample: 255 * 8,425,472 is 2,148,495,360, and int.MaxValue is
        // 2,147,483,647. A single destination pixel covers the whole image at maxEdge 1, so
        // every channel sums all of them and then averages back to 255. The buffer is 32 MiB
        // and is the price of the arithmetic being right; an int accumulator wraps here and
        // writes a byte that is nothing like the average.
        byte[] rgba = new byte[4096 * 2057 * 4];
        Array.Fill(rgba, (byte)255);

        byte[] thumbnail = ThumbnailEncoder.Encode(rgba, 4096, 2057, 1);

        var (width, height, decoded) = Decode(thumbnail);
        Assert.Equal((1, 1), (width, height));
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, decoded);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void ABoundBelowOneIsRejected(int maxEdge)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(
            () => ThumbnailEncoder.Encode(new byte[4], 1, 1, maxEdge));
        Assert.Equal("maxEdge", error.ParamName);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 0)]
    public void ANonPositiveDimensionIsRejected(int width, int height)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(
            () => ThumbnailEncoder.Encode(new byte[16], width, height, 8));
        Assert.Equal(width <= 0 ? "width" : "height", error.ParamName);
    }

    [Fact]
    public void ABufferThatDoesNotMatchTheDimensionsIsRejected()
    {
        // The downscale path indexes the buffer by destination pixel, so a length that disagrees
        // with the dimensions has to be refused before that arithmetic runs rather than after.
        var error = Assert.Throws<ArgumentException>(
            () => ThumbnailEncoder.Encode(new byte[15], 4, 4, 2));
        Assert.Contains("15", error.Message, StringComparison.Ordinal);
        Assert.Contains("4x4", error.Message, StringComparison.Ordinal);
    }
}
