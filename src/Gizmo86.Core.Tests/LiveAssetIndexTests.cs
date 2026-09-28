using Gizmo86.Core.Archives;
using Gizmo86.Core.Indexing;

namespace Gizmo86.Core.Tests;

public class LiveAssetIndexTests
{
    // The game truncates archive names to eight characters, so a category cannot be turned into
    // a file name by rule: "Animations" is animatio.arc and "Fonts" stays five letters. The
    // pairing is recorded here rather than derived, and the count test below is what notices
    // when the install has an archive this table has never seen.
    private static readonly (string Category, string Archive)[] CategoryArchives =
    [
        ("Levels", "levels.arc"),
        ("QuickDatas", "quickdat.arc"),
        ("Characters", "characte.arc"),
        ("Models", "models.arc"),
        ("Animations", "animatio.arc"),
        ("Fonts", "fonts.arc"),
        ("Movies", "movies.arc"),
        ("ParticleTypes", "particle.arc"),
        ("Shaders", "shaders.arc"),
        ("Textures", "textures.arc"),
        ("Sounds", "sounds.arc"),
        ("Binaries", "binaries.arc"),
        ("Samples", "samples.arc"),
        ("AudioStreams", "audiostr.arc"),
        ("Scripts", "scripts.arc"),
        ("Datasets", "datasets.arc"),
    ];

    private static AssetIndex ReadInstalledIndex()
    {
        var fixture = GameFixture.Discover();
        using var file = new FileStream(fixture.ArchivePath("index.ind"), FileMode.Open, FileAccess.Read, FileShare.Read);
        return new AssetIndexReader(file).Read("index.ind");
    }

    [GameTheory]
    [InlineData("Levels", 90)]
    [InlineData("QuickDatas", 72)]
    [InlineData("Characters", 268)]
    [InlineData("Models", 1797)]
    [InlineData("Animations", 1518)]
    [InlineData("Fonts", 2)]
    [InlineData("Movies", 4)]
    [InlineData("ParticleTypes", 650)]
    [InlineData("Shaders", 2404)]
    [InlineData("Textures", 1703)]
    [InlineData("Sounds", 1813)]
    [InlineData("Binaries", 3)]
    [InlineData("Samples", 2084)]
    [InlineData("AudioStreams", 68)]
    [InlineData("Scripts", 3584)]
    [InlineData("Datasets", 266)]
    public void TheInstalledIndexListsTheKnownCategoriesInTableOrder(string name, int count)
    {
        var index = ReadInstalledIndex();

        Assert.Equal(16, index.Categories.Count);
        Assert.Equal(196_280, index.Length);
        Assert.Equal(CategoryArchives.Select(pair => pair.Category), index.Categories.Select(category => category.Name));

        var category = Assert.Single(index.Categories.Where(candidate => candidate.Name == name));
        Assert.Equal(count, category.Entries.Count);
    }

    [GameFact]
    public void EveryCategoryAgreesWithItsArchiveOnEveryEntriesCrcOffsetAndSize()
    {
        // This is the property that makes the index worth parsing: it is a second, independent
        // record of what each archive should contain, so a mismatch localises a damaged or
        // edited entry without hashing the payload. The index carries no names, so entry N of a
        // category is entry N of its archive and the two lists are compared positionally.
        var fixture = GameFixture.Discover();
        AssetIndex index = ReadInstalledIndex();
        var problems = new List<string>();
        int compared = 0;

        foreach ((string categoryName, string archiveName) in CategoryArchives)
        {
            AssetIndexCategory category = index.Categories.Single(candidate => candidate.Name == categoryName);

            using var file = fixture.OpenArchiveReadOnly(archiveName);
            var archive = new ArcArchiveReader(file).Read(archiveName);

            // movies.arc ships as a 0-byte file while the index still lists four entries for
            // it, so the counts differ for a real reason rather than by a parse mistake. Every
            // other category has to match exactly.
            if (archive.Entries.Count == 0)
            {
                if (category.Entries.Count != 4 || archiveName != "movies.arc")
                    problems.Add($"{categoryName}: archive is empty but the index lists {category.Entries.Count} entries");
                continue;
            }

            if (category.Entries.Count != archive.Entries.Count)
            {
                problems.Add($"{categoryName}: index lists {category.Entries.Count} entries but {archiveName} has {archive.Entries.Count}");
                continue;
            }

            for (int position = 0; position < category.Entries.Count; position++)
            {
                AssetIndexEntry expected = category.Entries[position];
                ArcEntry actual = archive.Entries[position];

                if (expected.StoredCrc != actual.StoredCrc || expected.Offset != actual.Offset || expected.Size != actual.Size)
                {
                    problems.Add($"{categoryName} entry {position} '{actual.Name}': index has crc 0x{expected.StoredCrc:X8} at [{expected.Offset}, +{expected.Size}) " +
                        $"but the archive has crc 0x{actual.StoredCrc:X8} at [{actual.Offset}, +{actual.Size})");
                    continue;
                }

                compared++;
            }
        }

        Assert.Empty(problems);
        // The index lists 16,326 entries across the sixteen categories, and four of them are the
        // Movies entries that movies.arc does not carry, so this counts the other 16,322. Stated
        // as a number rather than derived from the index so that a category quietly losing
        // entries in a future install fails here instead of passing a tautology.
        Assert.Equal(16_322, compared);
    }

    [GameFact]
    public void TheEmptyMoviesArchiveIsTheOnlyCategoryTheIndexOutnumbers()
    {
        // Named as its own test so that a future change to movies.arc - shipping the movies, or
        // dropping them from the index - is reported as what it is, rather than as the mismatch
        // above having grown a new entry.
        var fixture = GameFixture.Discover();
        AssetIndex index = ReadInstalledIndex();
        var empty = new List<string>();
        var mismatched = new List<string>();

        foreach ((string categoryName, string archiveName) in CategoryArchives)
        {
            using var file = fixture.OpenArchiveReadOnly(archiveName);
            var archive = new ArcArchiveReader(file).Read(archiveName);
            int indexed = index.Categories.Single(candidate => candidate.Name == categoryName).Entries.Count;

            if (archive.Entries.Count == 0)
                empty.Add(categoryName);
            else if (archive.Entries.Count != indexed)
                mismatched.Add(categoryName);
        }

        Assert.Equal(["Movies"], empty);
        Assert.Empty(mismatched);
    }
}
