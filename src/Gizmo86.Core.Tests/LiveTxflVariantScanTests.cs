using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests;

public class LiveTxflVariantScanTests
{
    // The measured distribution from the full 1703-TXFL loose tree (1704 files total; the one
    // non-TXFL file is `files.list`, excluded below by the TxflException catch). A drift here
    // means the catalog's shape changed (a new variant, a damaged file), not that the codec is wrong.
    [LooseTreeTheory]
    [InlineData(TxflPixelFormat.Dxt1, 929)]
    [InlineData(TxflPixelFormat.BytePalette, 746)]
    [InlineData(TxflPixelFormat.Dxt3, 18)]
    [InlineData(TxflPixelFormat.Rgba32, 10)]
    public void LooseTreeFormatCountsHold(TxflPixelFormat format, int expected)
    {
        var fixture = GameFixture.Discover();
        string texturesDir = Path.Combine(fixture.LooseTree!, "textures");
        int count = 0;
        foreach (string path in Directory.EnumerateFiles(texturesDir))
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                var texture = TxflCodec.Decode(bytes);
                if (texture.Header.Format == format)
                    count++;
            }
            catch (TxflException)
            {
                // unsupported junk stays out of the count; the malformed test catches it
            }
        }
        Assert.Equal(expected, count);
    }

    [LooseTreeFact]
    public void AllLooseTexturesDecode()
    {
        var fixture = GameFixture.Discover();
        string texturesDir = Path.Combine(fixture.LooseTree!, "textures");
        var failures = new List<string>();
        int decoded = 0;
        foreach (string path in Directory.EnumerateFiles(texturesDir))
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < 4 || bytes[0] != 0x54 || bytes[1] != 0x58 || bytes[2] != 0x46 || bytes[3] != 0x4C)
                continue; // the loose tree's `files.list` is not a TXFL; skip rather than fail
            try
            {
                TxflCodec.Decode(bytes);
                decoded++;
            }
            catch (TxflException error)
            {
                failures.Add($"{Path.GetFileName(path)}: {error.Message}");
            }
        }
        Assert.True(failures.Count == 0, $"Failed to decode {failures.Count} of {decoded + failures.Count}:\n" + string.Join("\n", failures.Take(60)));
        // The 4-byte magic filter above could in principle reject every file, which would leave
        // failures empty and the assertion above vacuously true. Pin the population this fact
        // actually covers: 929 + 746 + 18 + 10, the same split LooseTreeFormatCountsHold asserts.
        Assert.Equal(1703, decoded);
    }

    // Why a texture can look invisible in the preview and be nothing wrong with the codec: measured
    // 2026-09-30 over all 1,703 decoded textures, 21 store alpha 0 in EVERY pixel while their colour
    // plane is fully populated. `wall_stone_brace` is one - a 128x128 DXT3 whose alpha plane is zero
    // across all 1,024 blocks - and so are the `___null` placeholders, the two sky backgrounds and ten
    // lightmaps. The game draws those without consulting alpha; what it does is not measurable here
    // because the repository has no copy of the executable. See docs/formats/txfl.md (Alpha).
    [LooseTreeFact]
    public void TheGameStoresTwentyOneTexturesWithNoAlphaAtAll()
    {
        var fixture = GameFixture.Discover();
        string texturesDir = Path.Combine(fixture.LooseTree!, "textures");
        var zeroAlpha = new List<string>();
        int decoded = 0;

        foreach (string path in Directory.EnumerateFiles(texturesDir))
        {
            TxflTexture texture;
            try { texture = TxflCodec.Decode(File.ReadAllBytes(path)); }
            catch (TxflException) { continue; }
            decoded++;

            bool allZero = true;
            for (int i = 3; i < texture.Rgba32.Length; i += 4)
            {
                if (texture.Rgba32[i] != 0) { allZero = false; break; }
            }
            if (allZero)
                zeroAlpha.Add(Path.GetFileName(path));
        }

        Assert.Equal(1703, decoded);
        Assert.Equal(21, zeroAlpha.Count);
        // Named rather than counted alone, because a count of 21 could be satisfied by 21 different
        // files if the data changed. The two named here are the one a person reported and the
        // placeholder, and the format split is the part that tells a reader where to look.
        Assert.Contains("wall_stone_brace", zeroAlpha);
        Assert.Contains("___null", zeroAlpha);
    }
}