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
                total++;
            }
        }

        Assert.Equal(16_322, total);

        // Stated per category rather than in total, because the totals hide the failure that
        // matters: sounds.arc and models.arc both open with six zero bytes and a name, and only
        // the discriminator added for it keeps Model at exactly the models.arc count.
        Assert.Equal(1_797, byKind[AssetKind.Model]);       // models.arc, and nothing else
        Assert.Equal(1_703, byKind[AssetKind.Texture]);     // textures.arc, and nothing else
        Assert.Equal(260, byKind[AssetKind.Data]);          // datasets.arc bundles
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
