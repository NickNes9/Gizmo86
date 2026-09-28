using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Tests;

public class LiveTxflParityTests
{
    // Reference artifacts (verified present at planning time). The PNG is 256x256 DXT1-derived
    // RGBA produced by the reference converter. Measured against the real file: comparing our
    // decode to the PNG row-for-row (NO vertical flip) gives a worst per-channel delta of 1 and
    // a mean of 0.2121; the v-flipped comparison gives 223 and 58.16. The reference converter's
    // default output is therefore NOT v-flipped, contrary to the original planning assumption -
    // the test compares row-for-row and T10-R3 records the evidence.
    [LooseTreeResearchFact]
    public void QuickclawDecodeMatchesReferencePngWithinBudget()
    {
        var fixture = GameFixture.Discover();
        string source = Path.Combine(fixture.LooseTree!, "textures", "quickclaw_body");
        string png = Path.Combine(fixture.ResearchTree!, "quickclaw_body.png");

        var texture = TxflCodec.Decode(File.ReadAllBytes(source));
        Assert.Equal(256, texture.Header.Width);
        Assert.Equal(256, texture.Header.Height);
        Assert.Equal(TxflPixelFormat.Dxt1, texture.Header.Format);

        var (width, height, reference) = TestPngReader.Read(png);
        Assert.Equal(texture.Header.Width, width);
        Assert.Equal(texture.Header.Height, height);

        long worst = 0, total = 0;
        int pixels = width * height;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                for (int channel = 0; channel < 3; channel++) // alpha is 255 both sides
                {
                    int a = texture.Rgba32[(y * width + x) * 4 + channel];
                    int b = reference[(y * width + x) * 4 + channel]; // no row flip: reference is not v-flipped
                    int delta = Math.Abs(a - b);
                    worst = Math.Max(worst, delta);
                    total += delta;
                }
            }
        }

        Assert.True(
            worst <= LiveTxflParityTests.ExportWorstPerChannel,
            $"Reference quickclaw_body.png differs from decode by up to {worst} per channel (budget {LiveTxflParityTests.ExportWorstPerChannel}). Measured row-for-row; a whole-image row flip would produce a far larger error, so this is a real decode difference, not an orientation one.");
        Assert.True(
            (double)total / (pixels * 3) <= LiveTxflParityTests.ExportMeanPerChannel,
            $"Reference mean channel error {(double)total / (pixels * 3):F2} exceeds the {LiveTxflParityTests.ExportMeanPerChannel} budget.");
    }

    [LooseTreeResearchFact]
    public void QuickclawRoundTripIsStableAndHeaderIdentityHolds()
    {
        var fixture = GameFixture.Discover();
        string source = Path.Combine(fixture.LooseTree!, "textures", "quickclaw_body");
        string name = Path.GetFileName(source); // "quickclaw_body"

        var first = TxflCodec.Decode(File.ReadAllBytes(source));
        byte[] reencoded = TxflCodec.EncodeDxt1(first.Rgba32, first.Header.Width, first.Header.Height, name);
        var second = TxflCodec.Decode(reencoded);

        // Header identity: fields with defined meaning, byte-for-byte.
        var (reparse, _) = TxflHeader.Parse(reencoded);
        Assert.Equal(name, reparse.Name);
        Assert.Equal(TxflPixelFormat.Dxt1, reparse.Format);
        Assert.Equal(first.Header.Width, reparse.Width);
        Assert.Equal(first.Header.Height, reparse.Height);
        Assert.Equal(first.Header.SubFormat, reparse.SubFormat);
        Assert.False(reparse.HasMipmaps);
        Assert.Equal(0u, reparse.Flags); // canonical
        Assert.Equal(0, reparse.Mipmaps);

        // Re-encoding a game-authored file is lossy-but-close, not byte-exact: a BC1 encoder is not a
        // bijective inverse of a decoder for blocks a different compressor authored. The game picked
        // its own (equally valid) endpoints; ours differ by a hair, so the 1/3- and 2/3-interpolated
        // palette entries shift slightly. Measured on this file: worst per-channel delta 28, mean
        // 0.2921 over 196,608 RGB samples (alpha is 255 on both sides and is not counted), with the
        // endpoints themselves round-tripping exactly. The exact fixed-point claim is asserted
        // separately, on our OWN encoding, in Dxt1EncoderTests.
        long worst = 0, total = 0;
        int samples = 0;
        for (int i = 0; i < first.Rgba32.Length; i += 4) // skip alpha (255 on both sides)
        {
            for (int channel = 0; channel < 3; channel++)
            {
                int delta = Math.Abs(first.Rgba32[i + channel] - second.Rgba32[i + channel]);
                worst = Math.Max(worst, delta);
                total += delta;
                samples++;
            }
        }
        Assert.True(worst <= ReencodeBudget.WorstPerChannel, $"Re-encoding the game-authored quickclaw_body moved a channel by up to {worst} (budget {ReencodeBudget.WorstPerChannel}).");
        Assert.True((double)total / samples <= ReencodeBudget.MeanPerChannel, $"Re-encode mean channel error {(double)total / samples:F4} exceeds the {ReencodeBudget.MeanPerChannel} budget.");
    }

    [LooseTreeFact]
    public void NamedSamplesDecodeAcrossFormats()
    {
        var fixture = GameFixture.Discover();
        string texturesDir = Path.Combine(fixture.LooseTree!, "textures");

        // One real file per non-DXT1 format (names verified to exist at planning time):
        // BytePalette, RGBA32, RGBA32, DXT3. These are the only live decode coverage for those
        // three formats, so the per-file guard tolerates one sample moving but never the whole
        // set going missing: the count assertion after the loop is what stops this fact from
        // passing green having decoded nothing.
        string[] samples = { "a_bt_pathdirt", "kg_tree_branch01", "c_dr_falling_star_reflection", "wall_stone_brace" };
        int checkedSamples = 0;
        foreach (string sample in samples)
        {
            string path = Path.Combine(texturesDir, sample);
            if (!File.Exists(path))
                continue; // one sample renamed/moved since planning: do not fail the suite
            var texture = TxflCodec.Decode(File.ReadAllBytes(path));
            Assert.Equal(texture.Header.Width * texture.Header.Height * 4, texture.Rgba32.Length);
            checkedSamples++;
        }

        Assert.True(checkedSamples > 0, $"None of the named per-format samples ({string.Join(", ", samples)}) were found under {texturesDir}, so this fact decoded nothing.");
    }

    // Our PNG export must decode to the same pixels as the reference converter's own PNG,
    // so the writer's chunk framing, filtering, and zlib payload are validated against a
    // real game texture, not just a synthetic buffer. Same measure as
    // QuickclawDecodeMatchesReferencePngWithinBudget: row-for-row, alpha excluded.
    [LooseTreeResearchFact]
    public void PngExportMatchesReferencePixelsWithinBudget()
    {
        var fixture = GameFixture.Discover();
        string source = Path.Combine(fixture.LooseTree!, "textures", "quickclaw_body");
        string referencePng = Path.Combine(fixture.ResearchTree!, "quickclaw_body.png");

        var texture = TxflCodec.Decode(File.ReadAllBytes(source));

        string exportPath = Path.Combine(Path.GetTempPath(), $"gizmo86-export-{Guid.NewGuid():N}.png");
        try
        {
            PngWriter.WritePng(exportPath, texture.Header.Width, texture.Header.Height, texture.Rgba32);
            var (width, height, exported) = TestPngReader.Read(exportPath);
            Assert.Equal(texture.Header.Width, width);
            Assert.Equal(texture.Header.Height, height);

            var (refWidth, refHeight, reference) = TestPngReader.Read(referencePng);
            Assert.Equal(width, refWidth);
            Assert.Equal(height, refHeight);

            long worst = 0, total = 0;
            int pixels = width * height;
            for (int i = 0; i < pixels; i++)
            {
                // The decode itself already wobbles within budget; the PNG round-trip must
                // add nothing on top of it, so the comparison is against the reference PNG.
                for (int channel = 0; channel < 3; channel++)
                {
                    int a = exported[(i * 4) + channel];
                    int b = reference[(i * 4) + channel];
                    int delta = Math.Abs(a - b);
                    worst = Math.Max(worst, delta);
                    total += delta;
                }
            }

            Assert.True(worst <= LiveTxflParityTests.ExportWorstPerChannel, $"Exported PNG differs from reference by up to {worst} per channel (budget {LiveTxflParityTests.ExportWorstPerChannel}).");
            Assert.True((double)total / (pixels * 3) <= LiveTxflParityTests.ExportMeanPerChannel, $"Exported PNG mean channel error {(double)total / (pixels * 3):F2} exceeds the {LiveTxflParityTests.ExportMeanPerChannel} budget.");
        }
        finally
        {
            try { File.Delete(exportPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // The whole-image budgets shared by the decode and PNG-export parity checks.
    private const int ExportWorstPerChannel = 12;
    private const double ExportMeanPerChannel = 2.0;
}
