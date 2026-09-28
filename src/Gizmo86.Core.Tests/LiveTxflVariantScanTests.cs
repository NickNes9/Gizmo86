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
}
