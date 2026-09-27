using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

public class LiveArcVariantScanTests
{
    // The single source for the real archives, so the two-column count theory and the
    // name-only theories can never drift apart: a name dropped here would silently
    // narrow the coverage these tests exist to provide.
    private static readonly (string Name, int Entries)[] RealArchiveTable =
    [
        ("animatio.arc", 1518),
        ("audiostr.arc", 68),
        ("binaries.arc", 3),
        ("characte.arc", 268),
        ("datasets.arc", 266),
        ("fonts.arc", 2),
        ("levels.arc", 90),
        ("models.arc", 1797),
        ("particle.arc", 650),
        ("quickdat.arc", 72),
        ("samples.arc", 2084),
        ("scripts.arc", 3584),
        ("shaders.arc", 2404),
        ("sounds.arc", 1813),
        ("textures.arc", 1703),
    ];

    public static TheoryData<string, int> RealArchives
    {
        get
        {
            var data = new TheoryData<string, int>();
            foreach (var (name, entries) in RealArchiveTable)
                data.Add(name, entries);
            return data;
        }
    }

    // xUnit1038 (an error, not a warning) refuses to bind a two-column TheoryData to a
    // one-parameter method, so the theories that only need the archive name read this
    // same table rather than RealArchives.
    public static TheoryData<string> RealArchiveNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var (name, _) in RealArchiveTable)
                data.Add(name);
            return data;
        }
    }

    public static TheoryData<string> PaddedArchives => new()
    {
        "audiostr.arc",
        "datasets.arc",
        "samples.arc",
        "sounds.arc",
    };

    [GameTheory]
    [MemberData(nameof(RealArchives))]
    public void RealArchiveParsesToTheDocumentedEntryCount(string name, int expectedEntries)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        var archive = new ArcArchiveReader(file).Read(name);

        Assert.Equal(expectedEntries, archive.Entries.Count);

        // The last payload ends where the entry table begins. It does NOT end at the
        // end of the file: the table itself still has to be accounted for.
        Assert.Equal(archive.Header.TableOffset, archive.Entries[^1].Offset + archive.Entries[^1].Size);
    }

    [GameTheory]
    [MemberData(nameof(RealArchiveNames))]
    public void TheEntryTableEndsExactlyAtEndOfFile(string name)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        var archive = new ArcArchiveReader(file).Read(name);

        Assert.Equal(archive.Length, ArcTableMath.EndOffset(archive.Header.TableOffset, archive.Entries));
    }

    [GameTheory]
    [MemberData(nameof(RealArchiveNames))]
    public void EntryNamesAreUniqueOrdinalComparisons(string name)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        var archive = new ArcArchiveReader(file).Read(name);
        var names = archive.Entries.Select(entry => entry.Name).ToArray();

        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
    }

    [GameTheory]
    [MemberData(nameof(PaddedArchives))]
    public void PaddedArchivesAreNotContiguousAndStillParseFully(string name)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        var archive = new ArcArchiveReader(file).Read(name);

        for (int i = 1; i < archive.Entries.Count; i++)
        {
            long previousEnd = archive.Entries[i - 1].Offset + archive.Entries[i - 1].Size;
            if (archive.Entries[i].Offset > previousEnd)
                return; // Found a gap, which is the point of this test.
        }

        Assert.Fail($"{name} was expected to contain alignment padding but every payload is contiguous.");
    }

    [GameFact]
    public void MoviesArcIsAnEmptyArchiveRatherThanAnError()
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly("movies.arc");

        var archive = new ArcArchiveReader(file).Read("movies.arc");

        Assert.Empty(archive.Entries);
        Assert.Equal(0, archive.Length);
    }

    [GameTheory]
    [InlineData("brush.arc", "424D3630")]
    [InlineData("damp.arc", "00000300")]
    [InlineData("fade.arc", "00000300")]
    [InlineData("Splash.arc", "424D3600")]
    public void MisnamedImageFilesAreRejectedWithTheirLeadingBytesNamed(string name, string expectedHex)
    {
        var fixture = GameFixture.Discover();
        using var file = fixture.OpenArchiveReadOnly(name);

        var error = Assert.Throws<ArcFormatException>(() => new ArcArchiveReader(file).Read(name));

        Assert.Contains(expectedHex, error.Message, StringComparison.Ordinal);
    }

    [GameFact]
    public void TheDataDirectoryHoldsTwentyFilesEndingInArc()
    {
        var fixture = GameFixture.Discover();

        var archives = Directory.EnumerateFiles(fixture.ArchivePath(""))
            .Where(path => string.Equals(Path.GetExtension(path), ".arc", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.Equal(20, archives.Length);
    }
}
