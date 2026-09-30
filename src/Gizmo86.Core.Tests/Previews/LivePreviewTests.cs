using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Images;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests.Previews;

// The provider against the installed D:\Games\Pitfall - TLE, read only. The unit facts build their
// own files; these decode the bytes the game shipped, which is the only way to know that the
// provider is handed something real and that its PNG carries that something's pixels.
//
// Sampled rather than exhaustive, and the count is asserted so a fact cannot go green having
// decoded nothing: textures.arc holds 1,703 entries and all 1,703 of them decode - measured
// 2026-09-30, as 929 Dxt1, 746 BytePalette, 18 Dxt3 and 10 Rgba32 - so twelve spread across the
// table is a sample of a uniform population rather than of its difficult cases. The four standalone
// images are the whole set and are not sampled.
public sealed class LivePreviewTests
{
    private const int SampledTextures = 12;

    // The whole-image budgets for the reference comparison below, the same two LiveTxflParityTests
    // settled on for the same file. Generous against what it measured: worst 1, mean 0.2121.
    private const int WorstPerChannel = 12;

    private const double MeanPerChannel = 2.0;

    // The first offset at which two equal-length buffers differ, or -1.
    private static int FirstDifference(byte[] left, byte[] right)
    {
        int limit = Math.Min(left.Length, right.Length);
        for (int i = 0; i < limit; i++)
            if (left[i] != right[i]) return i;
        return left.Length == right.Length ? -1 : limit;
    }

    [GameFact]
    public async Task TwelveSampledGameTexturesPreviewToPngsWhosePixelsAreTheDecodesOwn()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("textures.arc");
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("textures.arc");
        var provider = new TexturePreviewProvider();

        int sampled = 0;
        for (int i = 0; i < SampledTextures; i++)
        {
            ArcEntry entry = archive.Entries[i * archive.Entries.Count / SampledTextures];
            byte[] bytes = ReadEntry(reader, entry);
            byte[] expected = TxflCodec.Decode(bytes).Rgba32;
            var (header, _) = TxflHeader.Parse(bytes);
            AssetFormat format = AssetFormatDetector.Detect(bytes.AsSpan(0, Math.Min(AssetFormatDetector.ProbeLength, bytes.Length)));
            Assert.True(provider.CanPreview(format), $"{entry.Name} probed as {format.Kind} {format.Name}, which this provider does not claim.");

            var result = await provider.LoadAsync(
                new PreviewRequest(bytes, entry.Name, format), CancellationToken.None);

            Assert.Equal(PreviewResultKind.Ready, result.Kind);
            Assert.Null(result.Detail);
            Assert.Equal(header.Width, result.Width);
            Assert.Equal(header.Height, result.Height);
            var (width, height, pixels) = PreviewPng.Read(result.Png!);
            Assert.Equal((header.Width, header.Height), (width, height));
            // The first differing byte, not just that the buffers differ: a whole 64K-pixel equality
            // failure produces a diff nobody reads, while an offset names the pixel and lets a
            // reader say which end of the image moved.
            int difference = FirstDifference(expected, pixels);
            Assert.True(difference < 0,
                $"{entry.Name} is {header.Width}x{header.Height} {header.Format} and its preview differs from the decode at byte {difference}, which is pixel {difference / 4} at ({(difference / 4) % header.Width}, {(difference / 4) / header.Width}), channel {difference % 4}.");
            sampled++;
        }

        Assert.Equal(SampledTextures, sampled);
    }

    [GameTheory]
    [InlineData("brush.arc", 64, 64)]
    [InlineData("Splash.arc", 512, 512)]
    public async Task AGameBitmapPreviewsToPngsWhosePixelsAreTheDecodesOwn(string name, int width, int height)
    {
        var fixture = GameFixture.Discover();
        byte[] file = File.ReadAllBytes(fixture.ArchivePath(name));
        var decoded = BmpImage.Decode(file);
        var provider = new TexturePreviewProvider();
        AssetFormat format = AssetFormatDetector.Detect(file.AsSpan(0, Math.Min(AssetFormatDetector.ProbeLength, file.Length)));

        var result = await provider.LoadAsync(new PreviewRequest(file, name, format), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        Assert.Equal(width, result.Width);
        Assert.Equal(height, result.Height);
        var (decodedWidth, decodedHeight, pixels) = PreviewPng.Read(result.Png!);
        Assert.Equal((width, height), (decodedWidth, decodedHeight));
        Assert.Equal(decoded.Rgba, pixels);
    }

    [GameFact]
    public async Task TheFirstPreviewedPixelOfTheSplashBitmapIsTheFileOwnFirstRowReadAsBgr()
    {
        // The byte-order and row-order evidence, checked against the game's own bytes rather than
        // against the decoder, and it is Splash.arc that can carry it: measured 2026-09-30,
        // brush.arc holds exactly one distinct channel triple across all 4,096 pixels, so a flat
        // colour cannot tell BGR from RGB or a channel swap from a correct decode. Splash.arc holds
        // 118,099 distinct triples over 512x512, and the numbers below come from it.
        //
        // Count it with a key wide enough to hold three bytes, and check the key's own type: a
        // [byte] shifted left by 16 comes back a [byte] and truncates to its low 8 bits, which
        // collapses most of these triples and reports 256 - the count of distinct red values, not
        // of distinct colours. That mistake was made here once and is the reason this note exists.
        //
        // The arithmetic: a 512-pixel row is 512*3 = 1,536 bytes with no padding, the rows are
        // stored in the image's own order, and 14 + 40 = 54 bytes of header precede them - so the
        // first image row is the file's FIRST, at offset 54, and its first pixel's three bytes are
        // B, G, R. Read from the installed file on 2026-09-30, those bytes are 30, 53 and 60.
        //
        // The row order was settled by looking at the picture, not by these bytes: a preview whose
        // rows are reversed is byte-identical to its own input, so no comparison can see it. Run
        // through this codec on 2026-09-30, Splash.arc rendered with the PITFALL logo, the
        // ACTIVISION mark and every line of body text upside down, and a game's own title screen is
        // not stored that way - so the file is top-down despite biHeight +512, which the BMP format
        // says means bottom-up. See docs/formats/arc.md for the reasoning and its provenance.
        const int firstRowOffset = 54;
        const int lastRowOffset = 784_950; // 54 + 511 * 1,536
        var fixture = GameFixture.Discover();
        byte[] file = File.ReadAllBytes(fixture.ArchivePath("Splash.arc"));
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(
            new PreviewRequest(file, "Splash.arc", new AssetFormat(AssetKind.Image, "BMP image", "512x512 - 24-bit")),
            CancellationToken.None);
        var (_, _, pixels) = PreviewPng.Read(result.Png!);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        Assert.Equal(30, file[firstRowOffset + 0]);
        Assert.Equal(53, file[firstRowOffset + 1]);
        Assert.Equal(60, file[firstRowOffset + 2]);
        // The outer channels differ, so this is the assertion that fails on a byte order or a row
        // order rather than passing on a coincidence.
        Assert.Equal(60, pixels[0]);
        Assert.Equal(53, pixels[1]);
        Assert.Equal(30, pixels[2]);
        Assert.Equal(255, pixels[3]);
        // The row this came from, named against the file's own last row. Red happens to be 60 in
        // both, so the witness is green and blue, which are 53 and 30 here against 94 and 54 there.
        Assert.Equal(94, file[lastRowOffset + 1]);
        Assert.Equal(54, file[lastRowOffset + 0]);
        Assert.NotEqual(file[lastRowOffset + 1], pixels[1]);
        Assert.NotEqual(file[lastRowOffset + 0], pixels[2]);
    }

    [GameTheory]
    [InlineData("damp.arc", 128)]
    [InlineData("fade.arc", 128)]
    public async Task AGameGreyscaleImagePreviewsAsTheLevelsTheCodecReturned(string name, int edge)
    {
        var fixture = GameFixture.Discover();
        byte[] file = File.ReadAllBytes(fixture.ArchivePath(name));
        var decoded = GreyscaleImage.Decode(file);
        var provider = new TexturePreviewProvider();
        AssetFormat format = AssetFormatDetector.Detect(file.AsSpan(0, Math.Min(AssetFormatDetector.ProbeLength, file.Length)));

        var result = await provider.LoadAsync(new PreviewRequest(file, name, format), CancellationToken.None);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        Assert.Equal(edge, result.Width);
        Assert.Equal(edge, result.Height);
        var (_, _, pixels) = PreviewPng.Read(result.Png!);
        // The expected buffer is built here rather than taken from the provider: one byte a level
        // repeated into the three colour channels with an opaque alpha, in the order the codec
        // returned. That is the whole conversion, and saying nothing about which way up the game
        // draws these rows is deliberate - docs/formats/arc.md records it as open question 6, and
        // a round trip cannot settle it.
        Assert.Equal(edge * edge * 4, pixels.Length);
        for (int i = 0; i < decoded.Levels.Length; i++)
        {
            byte level = decoded.Levels[i];
            Assert.Equal(level, pixels[i * 4 + 0]);
            Assert.Equal(level, pixels[i * 4 + 1]);
            Assert.Equal(level, pixels[i * 4 + 2]);
            Assert.Equal(255, pixels[i * 4 + 3]);
        }
    }

    [GameTheory]
    // firstLevel and lastLevel are the decoder's first and last level; firstRowByte and lastRowByte
    // are what the file holds at the two offsets below. All four measured on 2026-09-30 against the
    // installed files, and the two files differ: fade.arc's ends are 1 and 0 where damp.arc's are
    // 21 and 26, so a single pair of numbers written for both would have been a guess.
    [InlineData("damp.arc", 0x15, 0x1A, 0x15, 0x1A)]
    [InlineData("fade.arc", 0x01, 0x00, 0x01, 0x00)]
    public async Task TheFirstAndLastPreviewedLevelsTraceBackToTheFilesOwnBytes(
        string name, int firstLevel, int lastLevel, int firstRowByte, int lastRowByte)
    {
        // The level data starts at offset 18 and runs 128*128 = 16,384 bytes to 16,401, so the
        // file's first level row is 18..145 and its last is 16,274..16,401. The codec's row order
        // puts the image's first row at 16,274 and its last at 18 - which is a statement about
        // GreyscaleImage's own behaviour, the same one its comments make, and settles nothing about
        // which way up the game draws the file (docs/formats/arc.md, open question 6). What is
        // checked here is the narrower thing this provider is answerable for: it writes the
        // decoder's levels in the order the decoder returned them, and reorders nothing itself.
        const int fileFirstRowPixel = 18 + 127;       // 145
        const int fileLastRowStart = 18 + 127 * 128;  // 16,274
        var fixture = GameFixture.Discover();
        byte[] file = File.ReadAllBytes(fixture.ArchivePath(name));
        var decoded = GreyscaleImage.Decode(file);
        var provider = new TexturePreviewProvider();

        var result = await provider.LoadAsync(
            new PreviewRequest(file, name, new AssetFormat(AssetKind.Image, "Targa greyscale image", "128x128 - 8-bit")),
            CancellationToken.None);
        var (_, _, pixels) = PreviewPng.Read(result.Png!);

        Assert.Equal(firstLevel, decoded.Levels[0]);
        Assert.Equal(lastLevel, decoded.Levels[^1]);
        Assert.Equal(firstRowByte, file[fileLastRowStart]);
        Assert.Equal(lastRowByte, file[fileFirstRowPixel]);
        Assert.Equal(file[fileLastRowStart], decoded.Levels[0]);
        Assert.Equal(file[fileFirstRowPixel], decoded.Levels[^1]);
        Assert.Equal(new byte[] { (byte)firstLevel, (byte)firstLevel, (byte)firstLevel, 255 }, pixels[..4]);
        Assert.Equal(new byte[] { (byte)lastLevel, (byte)lastLevel, (byte)lastLevel, 255 }, pixels[^4..]);
    }

    // The one oracle here that is not this repository. LiveTxflParityTests already proved that a
    // decode of this file matches the reference converter's PNG within budget; this asks the
    // provider's own output to hold to the same budget, so the whole chain - a real texture file,
    // the provider, a PNG, and a decode of that PNG - is compared against bytes a different tool
    // produced. The budgets are the ones LiveTxflParityTests settled on, which are generous against
    // what it measured for this file: a worst per-channel delta of 1 and a mean of 0.2121.
    [LooseTreeResearchFact]
    public async Task ARealTexturePreviewMatchesTheReferenceConverterPngWithinBudget()
    {
        var fixture = GameFixture.Discover();
        byte[] file = File.ReadAllBytes(Path.Combine(fixture.LooseTree!, "textures", "quickclaw_body"));
        var provider = new TexturePreviewProvider();
        AssetFormat format = AssetFormatDetector.Detect(file.AsSpan(0, Math.Min(AssetFormatDetector.ProbeLength, file.Length)));

        var result = await provider.LoadAsync(new PreviewRequest(file, "quickclaw_body", format), CancellationToken.None);
        var (width, height, ours) = PreviewPng.Read(result.Png!);
        var (_, _, reference) = TestPngReader.Read(Path.Combine(fixture.ResearchTree!, "quickclaw_body.png"));

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        Assert.Equal(256, width);
        Assert.Equal(256, height);

        long worst = 0, total = 0;
        for (int i = 0; i < width * height; i++)
            for (int channel = 0; channel < 3; channel++) // alpha is 255 on both sides
            {
                int delta = Math.Abs(ours[(i * 4) + channel] - reference[(i * 4) + channel]);
                worst = Math.Max(worst, delta);
                total += delta;
            }
        Assert.True(worst <= WorstPerChannel,
            $"The preview differs from the reference converter's PNG by up to {worst} per channel (budget {WorstPerChannel}).");
        Assert.True((double)total / (width * height * 3) <= MeanPerChannel,
            $"The preview's mean channel error {(double)total / (width * height * 3):F4} exceeds the {MeanPerChannel} budget.");
        // The comparison above is row-for-row, which is what stops a whole-image flip from passing:
        // measured 2026-09-30 on exactly this comparison, the worst per-channel delta is 1
        // unflipped and 223 flipped, so a flipped result is three orders of magnitude outside the
        // budget. The single pixel below is the hand-checkable one, and both hold 0xAD7921FF.
        Assert.Equal(ours[..4], reference[..4]);
    }

    [GameFact]
    public void TheFourNonArchivesAreClassifiedAsImagesAndClaimedByThisProvider()
    {
        // What the provider is handed for each of the four, measured against the installed files:
        // an AssetKind the provider does not claim would be a listing that says "no preview
        // available" about the four files a person opens the tool to see.
        var fixture = GameFixture.Discover();
        var provider = new TexturePreviewProvider();
        (string Name, string Geometry)[] expected =
        [
            ("brush.arc", "64x64"),
            ("Splash.arc", "512x512"),
            ("damp.arc", "128x128"),
            ("fade.arc", "128x128"),
        ];

        foreach ((string name, string geometry) in expected)
        {
            byte[] file = File.ReadAllBytes(fixture.ArchivePath(name));
            AssetFormat format = AssetFormatDetector.Detect(file.AsSpan(0, Math.Min(AssetFormatDetector.ProbeLength, file.Length)));

            Assert.Equal(AssetKind.Image, format.Kind);
            Assert.Contains(geometry, format.Detail, StringComparison.Ordinal);
            Assert.True(provider.CanPreview(format), $"{name} probes as {format.Kind} {format.Name}, which this provider does not claim.");
        }
    }

    [GameFact]
    public async Task ARealTextureAtTheThumbnailBoundKeepsItsAspectAndFitsInsideIt()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("textures.arc");
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("textures.arc");
        var provider = new TexturePreviewProvider(TexturePreviewProvider.ThumbnailEdge);
        int bound = TexturePreviewProvider.ThumbnailEdge;

        // A non-square entry, chosen by its header rather than by name so a rename cannot quietly
        // turn this into a fact about a square one. It matters: on a square image a bound applied
        // to each edge on its own and a bound driven by the longer edge give the same answer, so
        // the largest entry in the table - 512x512, measured - could not tell them apart at all.
        // Measured 2026-09-30, the archive's largest non-square entries are 512x256, which halve to
        // 128x64: the longer edge keeps the bound and the shorter one follows the ratio, where
        // capping each edge separately would have produced a stretched 128x128.
        (ArcEntry Entry, TxflHeader Header) chosen = default!;
        foreach (ArcEntry candidate in archive.Entries)
        {
            TxflHeader header = Probe(reader, candidate);
            if (header.Width == header.Height) continue;
            if (Math.Max(header.Width, header.Height) <= bound) continue;
            chosen = (candidate, header);
            break;
        }
        Assert.True(chosen.Entry is not null, $"No non-square texture larger than a {bound}px bound was found in {archive.Entries.Count} entries.");

        byte[] bytes = ReadEntry(reader, chosen.Entry);
        var result = await provider.LoadAsync(
            new PreviewRequest(bytes, chosen.Entry.Name, new AssetFormat(AssetKind.Texture, "TXFL texture", null)),
            CancellationToken.None);

        Assert.Equal(PreviewResultKind.Ready, result.Kind);
        Assert.Equal((128, 64), (result.Width, result.Height));
        var (width, height, _) = PreviewPng.Read(result.Png!);
        Assert.Equal((128, 64), (width, height));
        Assert.True(width <= bound && height <= bound, $"The thumbnail is {width}x{height}, which does not fit inside a {bound}px bound.");
    }

    // The header alone, from a 256-byte probe, so picking an entry does not read the whole texture
    // twice. TxflHeader.Parse reads within the probe and throws on a truncated one, which the
    // detector's own comment already relies on.
    private static TxflHeader Probe(ArcArchiveReader reader, ArcEntry entry)
    {
        var probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, entry.Size)];
        using Stream payload = reader.OpenEntry(entry);
        payload.ReadExactly(probe);
        var (header, _) = TxflHeader.Parse(probe);
        return header;
    }

    private static byte[] ReadEntry(ArcArchiveReader reader, ArcEntry entry)
    {
        var buffer = new byte[checked((int)entry.Size)];
        using Stream payload = reader.OpenEntry(entry);
        payload.ReadExactly(buffer);
        return buffer;
    }
}
