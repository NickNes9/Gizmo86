using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Tests;

// Pins the classification census against the real PC install. These numbers are the whole point
// of the detector, so a change that shifts them is either a format finding or a regression, and
// the test says which archive moved.
public class LiveAssetKindCensusTests
{
    [GameFact]
    public void TheDetectedKindsMatchTheMeasuredCensus()
    {
        var fixture = GameFixture.Discover();
        var byKind = new Dictionary<AssetKind, int>();
        var modelSources = new List<string>();
        var textureSources = new List<string>();
        int total = 0;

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

                AssetKind kind = AssetFormatDetector.Detect(probe, entry.Name).Kind;
                byKind[kind] = byKind.GetValueOrDefault(kind) + 1;
                if (kind == AssetKind.Model)
                    modelSources.Add($"{name}.arc/{entry.Name}");
                if (kind == AssetKind.Texture)
                    textureSources.Add($"{name}.arc/{entry.Name}");
                total++;
            }
        }

        Assert.Equal(16_322, total);

        // Stated per category rather than in total. The only measured non-PC-model addition is
        // the PS2 save icon embedded in binaries.arc; two Xbox XPR save icons are textures too.
        Assert.Equal(1_798, byKind[AssetKind.Model]);
        Assert.Equal(["binaries.arc/memory card icon_ps2.ICN"],
            modelSources.Where(source => !source.StartsWith("models.arc/", StringComparison.Ordinal)).ToArray());
        Assert.Equal(1_705, byKind[AssetKind.Texture]);
        Assert.Equal(new[] { "binaries.arc/xbox_memcard_icon.xbx", "binaries.arc/xbox_memcard_icon_small.xbx" },
            textureSources.Where(source => !source.StartsWith("textures.arc/", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(266, byKind[AssetKind.Data]);          // datasets.arc bundles; includes six named zero-section bundles
        Assert.True(byKind[AssetKind.Script] > 10_000, $"Expected the majority to be scripts but found {byKind[AssetKind.Script]}.");

        // The residue is dominated by samples.arc, whose codec is unresolved; see
        // docs/formats/assets.md. Reported rather than pinned, so adding a recognizer lowers it.
        Assert.True(byKind[AssetKind.Unknown] >= 2_000,
            $"Expected the unresolved residue to stay large but found {byKind[AssetKind.Unknown]}.");
    }

    [GameFact]
    public void NoEntryInAnyArchiveIsReportedAsAKindItCannotBe()
    {
        // A sound cue and a model share an opening shape, so this walks both archives and checks
        // the discriminator on every entry rather than on a sample. A mispair here is silent in a
        // census - the total stays right - and is exactly what makes a per-kind count meaningful.
        var fixture = GameFixture.Discover();

        foreach (string archiveName in new[] { "models.arc", "sounds.arc" })
        {
            using var file = fixture.OpenArchiveReadOnly(archiveName);
            var reader = new ArcArchiveReader(file);
            ArcArchive archive = reader.Read(archiveName);

            var wrong = new List<string>();
            foreach (ArcEntry entry in archive.Entries)
            {
                byte[] probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, entry.Size)];
                if (probe.Length > 0)
                {
                    using Stream payload = reader.OpenEntry(entry);
                    payload.ReadExactly(probe);
                }

                AssetKind expected = archiveName == "models.arc" ? AssetKind.Model : AssetKind.Script;
                if (AssetFormatDetector.Detect(probe, entry.Name).Kind != expected && wrong.Count < 10)
                    wrong.Add(entry.Name);
            }

            Assert.Empty(wrong);
        }
    }
}
