using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Tests;

// Pins the display-extension census against the real PC install.
//
// The extension is a display aid on a browser row and never a rename, so the two things worth
// pinning are that it is only ever appended where the stored name has none, and that the set of
// extensions actually handed out is the set this repository intended. A format gaining a recogniser
// later will change the second number, and that is a change to look at rather than absorb.
public class LiveAssetExtensionCensusTests
{
    private static readonly string[] Archives =
    [
        "levels", "quickdat", "characte", "models", "animatio", "fonts", "particle", "shaders",
        "textures", "sounds", "binaries", "samples", "audiostr", "scripts", "datasets",
    ];

    [GameFact]
    public void EveryAppendedExtensionBelongsToTheSetThisRepositoryIntended()
    {
        var fixture = GameFixture.Discover();
        var byExtension = new Dictionary<string, int>(StringComparer.Ordinal);
        int entries = 0;
        int appended = 0;
        var dotNamed = new List<string>();

        foreach (string name in Archives)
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
                entries++;

                string extension = format.Extension;
                // The same rule the row applies, not a stricter one: an entry is only given a suffix
                // when its stored name carries none. Checking the stricter rule here would have failed
                // on a_aj_trench_edge.no_alpha, a real texture whose name genuinely ends dot-shaped.
                bool alreadyHasOne = Path.GetExtension(entry.Name).Length > 0;
                if (alreadyHasOne)
                {
                    if (extension.Length > 0) dotNamed.Add(entry.Name);
                    continue;
                }

                if (extension.Length == 0)
                    continue;
                appended++;
                byExtension[extension] = byExtension.GetValueOrDefault(extension) + 1;
            }
        }

        Assert.Equal(16_322, entries);

        // Only the texture family carries an extension on this install, and it is all of textures.arc.
        // Asserted as the whole set rather than a total, so a recogniser appearing for, say, Bink or
        // RIFF/WAVE fails here and gets a line in docs/formats/assets.md instead of passing quietly.
        Assert.Equal([".txfl"], byExtension.Keys.Order(StringComparer.Ordinal).ToArray());

        // 1,703 textures, of which exactly one keeps its bare name: a_aj_trench_edge.no_alpha, whose
        // stored name already ends in something dot-shaped and is not a suffix. Asserting the pair
        // rather than the total is what makes a second such entry a failure instead of a smaller
        // number nobody would notice.
        Assert.Equal(1_703, appended + dotNamed.Count);
        Assert.Equal(["a_aj_trench_edge.no_alpha"], dotNamed.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(1_702, byExtension[".txfl"]);
        Assert.Equal(appended, byExtension.Values.Sum());
    }

    [GameFact]
    public void TheExtensionIsNeverAppendedToAnEntryWhoseNameIsUsedVerbatimByAnExport()
    {
        // The reason the extension is a separate property rather than baked into Name: exports write
        // the stored name, and the thumbnail cache keys on it. Asserted here over the real names so a
        // future change that appends to Name itself cannot pass by looking right in the browser.
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("textures.arc");
        ArcArchive archive = new ArcArchiveReader(file).Read("textures.arc");

        ArcEntry quickclaw = Assert.Single(archive.Entries, e => e.Name == "quickclaw_body");
        AssetFormat format = AssetFormatDetector.Detect(
            ReadProbe(file, archive, quickclaw), quickclaw.Name);

        Assert.Equal(".txfl", format.Extension);
        // The stored name is what every write path uses, and it has no dot in it.
        Assert.Equal("quickclaw_body", quickclaw.Name);
        Assert.DoesNotContain('.', quickclaw.Name);
    }

    private static byte[] ReadProbe(Stream stream, ArcArchive archive, ArcEntry entry)
    {
        var reader = new ArcArchiveReader(stream);
        byte[] probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, entry.Size)];
        using Stream payload = reader.OpenEntry(entry);
        payload.ReadExactly(probe);
        return probe;
    }
}
