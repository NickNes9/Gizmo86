using Gizmo86.Core.Archives;
using Gizmo86.Core.Catalog;

namespace Gizmo86.Core.Tests.Catalog;

public sealed class CatalogSearchTests : IDisposable
{
    private readonly string _data;
    private readonly IReadOnlyList<ArchiveDiscovery> _catalog;

    public CatalogSearchTests()
    {
        _data = Path.Combine(Path.GetTempPath(), "gizmo-search-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_data);
        WriteArchive("textures.arc",
            ("quickclaw_body", 0x10),
            ("quickclaw_claw", 0x11),
            ("harold_face", 0x12));
        WriteArchive("fonts.arc", ("systemfont", 0x13));
        _catalog = GameDataCatalog.Discover(_data);
    }

    public void Dispose() { if (Directory.Exists(_data)) Directory.Delete(_data, recursive: true); }

    [Fact]
    public void FindsNamesByCaseInsensitiveSubstring()
    {
        var hits = CatalogSearch.Search(_catalog, text: "QUICKCLAW");
        Assert.Equal(["quickclaw_body", "quickclaw_claw"], hits.Select(e => e.EntryName).ToArray());
    }

    [Fact]
    public void AllowsCategoryFilterThatAlsoAcceptsArchiveStem()
    {
        // "Textures" matches ArchiveDiscovery.Category; "fonts.arc" is the literal
        // ArchiveDiscovery.Archive file name and is not the category ("Fonts"), so only the
        // archive-file-name comparison can match it. The category filter narrows archives, not
        // entries, so all three texture entries come back for "Textures".
        Assert.Equal(3, CatalogSearch.Search(_catalog, category: "Textures").Count);
        Assert.Equal(["quickclaw_body", "quickclaw_claw", "harold_face"],
                     CatalogSearch.Search(_catalog, category: "Textures").Select(e => e.EntryName).ToArray());
        Assert.Single(CatalogSearch.Search(_catalog, category: "fonts.arc"));
    }

    [Fact]
    public void CategoryFilterAlsoAcceptsTheBareArchiveStem()
    {
        // "characte" is the eight-character stem the game's own archive file carries, and it is
        // neither of the two spellings already compared: AssetCategory maps characte.arc to the
        // category "Characters", and the discovery's Archive is "characte.arc" with the extension.
        // Only the stem spelling reaches this archive, which is the third of the three spellings
        // AssetExporter accepts, so `export --category characte` and `--search x --category
        // characte` cannot disagree about whether the category exists. The other two archives in
        // _data are stem-equal to their categories, so nothing else in this file sees the clause.
        WriteArchive("characte.arc", ("Head", 0x14));
        var catalog = GameDataCatalog.Discover(_data);

        var hits = CatalogSearch.Search(catalog, category: "characte");

        Assert.Equal(["Head"], hits.Select(e => e.EntryName).ToArray());
    }

    [Fact]
    public void EmptyTextAndCategoryReturnsEverythingInCatalogOrder()
    {
        var all = CatalogSearch.Search(_catalog, limit: int.MaxValue);
        Assert.Equal(4, all.Count);
        // Discover orders .arc paths with StringComparer.Ordinal, which is case-sensitive, and
        // 'f' (0x66) sorts before 't' (0x74): fonts.arc comes before textures.arc.
        Assert.Equal("systemfont", all[0].EntryName);
        Assert.Equal("harold_face", all[3].EntryName);
    }

    [Fact]
    public void AppliesLimitAfterFiltering()
    {
        var hit = CatalogSearch.Search(_catalog, text: "quickclaw", limit: 1);
        Assert.Equal(["quickclaw_body"], hit.Select(e => e.EntryName).ToArray());
    }

    [Fact]
    public void CategoryFilterIsCaseInsensitive()
    {
        // The three comparisons at CatalogSearch.cs:23-25 are the only case-insensitive ones, and
        // every other test in this file passes a spelling that compares equal, so an Ordinal
        // mutant on any of the three lines left the whole suite green. Each assert below differs
        // from the one value it must match in case alone, and each is a spelling only one of the
        // three clauses can answer - which is what characte.arc is for: in _data every category
        // is spelled as its own stem, so "FONTS" would be answered by the Category clause and
        // "CHARACTE" by the stem alone, which is what tells the two apart.
        WriteArchive("characte.arc", ("Head", 0x14));
        var catalog = GameDataCatalog.Discover(_data);

        Assert.Equal(["Head"], SearchNames(catalog, "CHARACTERS"));     // category "Characters" - not the stem "characte"
        Assert.Equal(["Head"], SearchNames(catalog, "CHARACTE"));       // stem of characte.arc - neither of the other two spellings
        Assert.Equal(["systemfont"], SearchNames(catalog, "FONTS.ARC")); // archive file name - neither of the other two spellings
    }

    private static string[] SearchNames(IReadOnlyList<ArchiveDiscovery> catalog, string category) =>
        CatalogSearch.Search(catalog, category: category).Select(e => e.EntryName).ToArray();

    [Fact]
    public void NoMatchReturnsEmptyWithoutThrowing()
        => Assert.Empty(CatalogSearch.Search(_catalog, text: "zzz_nope"));

    private void WriteArchive(string name, params (string EntryName, long Size)[] items)
    {
        var payloads = items.ToDictionary(x => x.EntryName, x => new byte[x.Size]);
        using var destination = File.Create(Path.Combine(_data, name));
        ArcArchiveWriter.Write(destination,
            items.Select(x => new ArcWriteEntry(x.EntryName, x.Size, 0, 0)).ToArray(),
            blockSize: 1, entryName => new MemoryStream(payloads[entryName], writable: false));
    }
}
