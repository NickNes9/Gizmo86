using Gizmo86.Core.Archives;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public class LiveImageExporterParityTests
{
    // The three encoders over real decoded game textures, which is the only evidence that
    // matters for replacing a library. The synthetic buffers in ImageExporterTests are opaque;
    // the first twelve textures here by name are palette-alpha particle sheets that composite
    // to nearly black, which is the hard case for a DCT. All 1,701 entries of textures.arc at
    // least 64 bytes long decode (measured 2026-09-29 against the installed game), but the
    // loop still skips a failure rather than failing on it, and the count assertion is what
    // stops this passing having checked nothing.
    [GameFact]
    public void EveryFormatSurvivesARealGameTexture()
    {
        var fixture = GameFixture.Discover();
        string archivePath = fixture.ArchivePath("textures.arc");
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read(archivePath);

        int checkedTextures = 0;
        foreach (var entry in archive.Entries.OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            if (checkedTextures >= 12) break;
            if (entry.Size < 64) continue;

            byte[] bytes;
            using (Stream source = reader.OpenEntry(entry))
            using (var buffer = new MemoryStream())
            {
                source.CopyTo(buffer);
                bytes = buffer.ToArray();
            }

            TxflTexture texture;
            try { texture = TxflCodec.Decode(bytes); }
            catch (TxflException) { continue; }

            int width = texture.Header.Width, height = texture.Header.Height;
            Assert.Equal(width * height * 4, texture.Rgba32.Length);

            // PNG: PngWriter is lossless and TestPngReader is an independent decoder, so
            // this is an exact equality, not a budget.
            string pngPath = Path.Combine(Path.GetTempPath(), $"gizmo86-parity-{Guid.NewGuid():N}.png");
            try
            {
                File.WriteAllBytes(pngPath, ImageExporter.EncodePng(width, height, texture.Rgba32));
                var (pngWidth, pngHeight, pngPixels) = TestPngReader.Read(pngPath);
                Assert.Equal((width, height), (pngWidth, pngHeight));
                Assert.Equal(texture.Rgba32, pngPixels);
            }
            finally
            {
                try { File.Delete(pngPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            // BMP: 32bpp with an alpha mask, so translucency survives exactly.
            var (bmpWidth, bmpHeight, bmpPixels) = StbImages.Decode(ImageExporter.EncodeBmp(width, height, texture.Rgba32));
            Assert.Equal((width, height), (bmpWidth, bmpHeight));
            Assert.Equal(texture.Rgba32, bmpPixels);

            // JPEG: lossy by construction, so this is a measured bound rather than an equality.
            // The reference is CompositeOverBlack of the source pixels below, not any buffer the
            // encoder itself built on the way there.
            var (jpegWidth, jpegHeight, jpegPixels) = StbImages.Decode(ImageExporter.EncodeJpeg(width, height, texture.Rgba32));
            Assert.Equal((width, height), (jpegWidth, jpegHeight));
            byte[] expected = CompositeOverBlack(texture.Rgba32);

            long worst = 0, total = 0;
            for (int i = 0; i < width * height; i++)
            {
                for (int channel = 0; channel < 3; channel++)
                {
                    // expected is 3 bytes per pixel and jpegPixels is 4: StbImages normalises
                    // every decode to RGBA. Stepping both at their own stride is what keeps
                    // the comparison against the decoded pixels rather than against the
                    // decoder's opaque alpha bytes.
                    int delta = Math.Abs(expected[i * 3 + channel] - jpegPixels[i * 4 + channel]);
                    worst = Math.Max(worst, delta);
                    total += delta;
                }
            }
            double mean = (double)total / expected.Length;
            Assert.True(
                worst <= JpegWorstPerChannel,
                $"{entry.Name}: JPEG differs from the over-black composite by up to {worst} per channel (budget {JpegWorstPerChannel}).");
            Assert.True(
                mean <= JpegMeanPerChannel,
                $"{entry.Name}: JPEG mean channel error {mean:F3} exceeds the {JpegMeanPerChannel} budget.");

            checkedTextures++;
        }

        Assert.True(checkedTextures > 0, "No texture in textures.arc decoded, so this fact proved nothing.");
    }

    // The same arithmetic ImageExporter.EncodeJpeg applies, restated here so the comparison
    // is against the source pixels rather than against the encoder's own output.
    private static byte[] CompositeOverBlack(byte[] rgba)
    {
        var rgb = new byte[rgba.Length / 4 * 3];
        for (int i = 0; i < rgba.Length / 4; i++)
        {
            byte a = rgba[i * 4 + 3];
            rgb[i * 3 + 0] = (byte)((rgba[i * 4 + 0] * a + 127) / 255);
            rgb[i * 3 + 1] = (byte)((rgba[i * 4 + 1] * a + 127) / 255);
            rgb[i * 3 + 2] = (byte)((rgba[i * 4 + 2] * a + 127) / 255);
        }
        return rgb;
    }

    // Measured over the 12 alphabetically-first decodable textures of textures.arc, at stb
    // baseline JPEG quality 94, against the over-black composite of their source pixels:
    // worst per-channel delta 26 (Pusca_Mini) and a worst per-texture mean of 2.5309
    // (Pusca_ShockCloudLrg), pooled 1.3256 across the twelve. These are the numbers this
    // sample actually produces, so a change in them is a change in the encoder's output,
    // which is what a budget is for.
    private const int JpegWorstPerChannel = 26;
    private const double JpegMeanPerChannel = 2.6;
}
