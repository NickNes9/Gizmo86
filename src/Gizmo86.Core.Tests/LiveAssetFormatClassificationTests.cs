using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Tests;

public class LiveAssetFormatClassificationTests
{
    [GameFact]
    public void EveryTextureArchiveEntryProbesToASaneFormat()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("textures.arc");
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read("textures.arc");

        Assert.NotEmpty(archive.Entries);

        int textures = 0, named = 0;
        foreach (ArcEntry entry in archive.Entries)
        {
            byte[] probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, entry.Size)];
            using Stream payload = reader.OpenEntry(entry);
            payload.ReadExactly(probe);

            AssetFormat format = AssetFormatDetector.Detect(probe);
            Assert.NotNull(format.Name);
            if (format.Kind is AssetKind.Texture)
                textures++;
            if (!string.IsNullOrEmpty(format.Detail))
                named++;
        }

        Assert.True(textures > archive.Entries.Count / 2,
            $"Expected most textures.arc entries to probe as textures but {textures} of {archive.Entries.Count} were.");
        Assert.True(named > 0, "Expected at least one entry to carry recognizable TXFL detail.");
    }

    // The two bitmaps the game keeps behind .arc names, probed from the installed
    // D:\Games\Pitfall - TLE on 2026-09-30. Both declare a 40-byte BITMAPINFOHEADER at offset 14,
    // 24 bits a pixel and BI_RGB, and their geometry closes on their own lengths:
    // 14 + 40 + 64*192 = 12,342 and 14 + 40 + 512*1536 = 786,486. The unit tests build their
    // headers by hand, so this is the side that cannot be the detector agreeing with itself.
    [GameFact]
    public void BothGameBitmapsAreClassifiedAsImages()
    {
        var fixture = GameFixture.Discover();
        (string Name, string Geometry)[] bitmaps = [("brush.arc", "64x64"), ("Splash.arc", "512x512")];

        foreach ((string name, string geometry) in bitmaps)
        {
            byte[] probe = Probe(fixture.ArchivePath(name));

            AssetFormat format = AssetFormatDetector.Detect(probe);

            Assert.Equal(AssetKind.Image, format.Kind);
            Assert.Equal("BMP image", format.Name);
            Assert.Contains(geometry, format.Detail, StringComparison.Ordinal);
            Assert.Contains("24-bit", format.Detail, StringComparison.Ordinal);
        }
    }

    // The other two, and the pair whose format is easy to state wrongly: 8-bit greyscale in a
    // Targa 2.0 container, 128x128, both 16,428 bytes, whose 18-byte headers carry image_type 3,
    // pixel_depth 8 and descriptor 0x08. No name here may claim a colour the files do not carry.
    [GameFact]
    public void BothGameGreyscaleImagesAreClassifiedAsImages()
    {
        var fixture = GameFixture.Discover();

        foreach (string name in new[] { "damp.arc", "fade.arc" })
        {
            byte[] probe = Probe(fixture.ArchivePath(name));

            AssetFormat format = AssetFormatDetector.Detect(probe);

            Assert.Equal(AssetKind.Image, format.Kind);
            Assert.Contains("greyscale", format.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("colour", format.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("true-colour", format.Name, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("128x128", format.Detail, StringComparison.Ordinal);
        }
    }

    // The other side of the new rules: they claim nothing inside the fifteen containers. All four
    // of the game's images sit outside them, behind .arc names, so an entry reported as an image
    // would mean the rules had reached for one. The kind census already pins the per-kind counts,
    // which is what would move if a rule took an entry; this says which rule did it.
    [GameFact]
    public void NoArchiveEntryIsClaimedAsAnImage()
    {
        var fixture = GameFixture.Discover();
        var claimed = new List<string>();

        foreach (string name in new[] { "levels", "quickdat", "characte", "models", "animatio", "fonts",
                                        "particle", "shaders", "textures", "sounds", "binaries",
                                        "samples", "audiostr", "scripts", "datasets" })
        {
            using var file = fixture.OpenArchiveReadOnly(name + ".arc");
            var reader = new ArcArchiveReader(file);
            ArcArchive archive = reader.Read(name + ".arc");

            foreach (ArcEntry entry in archive.Entries)
            {
                byte[] probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, entry.Size)];
                if (probe.Length > 0)
                {
                    using Stream payload = reader.OpenEntry(entry);
                    payload.ReadExactly(probe);
                }

                AssetFormat format = AssetFormatDetector.Detect(probe, entry.Name);
                if (format.Kind is AssetKind.Image && claimed.Count < 10)
                    claimed.Add($"{name}: {entry.Name} probed as {format.Name} ({format.Detail})");
            }
        }

        Assert.Empty(claimed);
    }

    // The same 256-byte probe the rest of the detector is given, so a live result here is the one
    // the browser will meet rather than a whole-file read the detector is never handed.
    private static byte[] Probe(string path)
    {
        using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var probe = new byte[AssetFormatDetector.ProbeLength];
        file.ReadExactly(probe);
        return probe;
    }
}
