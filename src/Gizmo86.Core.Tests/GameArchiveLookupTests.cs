using System.Text;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class GameArchiveLookupTests : IDisposable
{
    private readonly List<string> _paths = [];

    public void Dispose()
    {
        foreach (string path in _paths)
            if (File.Exists(path))
                File.Delete(path);
    }

    [Theory]
    [InlineData("textures", "textures.arc")]
    [InlineData("textures.arc", "textures.arc")]
    [InlineData("TEXTURES", "textures.arc")]
    public void ResolvesAnAssetByCategoryAndName(string category, string archive)
    {
        string path = WriteArchive(archive, ("quickclaw_body", "original bytes"));
        using var lookup = new GameArchiveLookup([(archive, path)]);

        Assert.Equal("original bytes", Encoding.ASCII.GetString(lookup.ReadOriginal(category, "quickclaw_body")));
    }

    [Fact]
    public void RefusesAnUnknownCategoryAndListsWhatIsThere()
    {
        string path = WriteArchive("textures.arc", ("quickclaw_body", "original bytes"));
        using var lookup = new GameArchiveLookup([("textures.arc", path)]);

        var error = Assert.Throws<ModPackageException>(() => lookup.ReadOriginal("nope", "quickclaw_body"));

        // The message has to name the real archives. Game archive names are truncated to eight
        // characters, so a recipe author who writes "character" has to be told the file is called
        // "characte.arc" rather than left to guess what the category should be.
        Assert.Contains("nope", error.Message);
        Assert.Contains("textures.arc", error.Message);
    }

    [Fact]
    public void RefusesAnUnknownEntryAndNamesTheCategory()
    {
        string path = WriteArchive("textures.arc", ("quickclaw_body", "original bytes"));
        using var lookup = new GameArchiveLookup([("textures.arc", path)]);

        var error = Assert.Throws<ModPackageException>(() => lookup.ReadOriginal("textures", "absent"));
        Assert.Contains("absent", error.Message);
        Assert.Contains("textures", error.Message);
    }

    [Fact]
    public void ReadsTwoAssetsFromTheSameArchive()
    {
        string path = WriteArchive(
            "textures.arc",
            ("quickclaw_body", "first payload"),
            ("quickclaw_claw", "second payload"));
        using var lookup = new GameArchiveLookup([("textures.arc", path)]);

        // This fact pins correctness across two lookups on one lookup instance, not the caching.
        // It is named for what it proves: a second read returns the right entry rather than a
        // stale one. Removing the _tables cache leaves it green, because the table is cheap to
        // re-read when it is this small - the cache is justified by datasets.arc being 485 MB,
        // which no test here can exercise. A test named for the cache that does not pin it would
        // be a claim the suite cannot back.
        Assert.Equal("first payload", Encoding.ASCII.GetString(lookup.ReadOriginal("textures", "quickclaw_body")));
        Assert.Equal("second payload", Encoding.ASCII.GetString(lookup.ReadOriginal("textures", "quickclaw_claw")));
    }

    [Fact]
    public void ReleasesEveryArchiveItOpenedWhenConstructionFails()
    {
        string first = WriteArchive("textures.arc", ("quickclaw_body", "original bytes"));
        string absent = Path.Combine(Path.GetTempPath(), $"absent_{Guid.NewGuid():N}.arc");

        Assert.Throws<FileNotFoundException>(() =>
            new GameArchiveLookup([("textures.arc", first), ("absent.arc", absent)]));

        // The constructor failed on the second archive, so Dispose was never reachable: a
        // partially-constructed object is never handed to a caller, so there is no reference to
        // dispose with and nothing else will ever close these handles. Both checks below are
        // denied on Windows while the first archive is still open - the exclusive reopen is a
        // sharing violation and the delete is refused - so either one failing is the leak. Before
        // the fix both threw IOException; the CLI opens all twenty game archives from a single
        // call, so that is twenty stranded handles rather than one.
        using (FileStream reopened = new(first, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.True(reopened.CanRead);

        File.Delete(first);
        Assert.False(File.Exists(first));
    }

    [Fact]
    public void RefusesTwoArchivesWhoseNamesDifferOnlyByCase()
    {
        // Unreachable on Windows and macOS, where one directory cannot hold both names. Linux
        // allows it, and this repo targets Linux. Without the guard the second assignment replaces
        // the first, so a category in both resolves to whichever opened last - the wrong bytes,
        // silently - and the displaced stream is dropped from _files, so Dispose never closes it.
        // The two failures are one line of code, and this fact is the only thing that sees them.
        string lower = WriteArchive("dup.arc", ("alpha", "from lower"), ("beta", "lower only"));
        string upper = WriteArchive("DUP.arc", ("alpha", "from upper"), ("gamma", "upper only"));

        var error = Assert.Throws<ModPackageException>(() => new GameArchiveLookup([("dup.arc", lower), ("DUP.arc", upper)]));

        Assert.Contains("DUP.arc", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("case", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    // Block size 1, because that is what textures.arc uses: the eleven byte-tight containers
    // carry no padding at all, and only audiostr (2048), datasets (4096), samples (4) and
    // sounds (64) are padded. 2048 is audiostr's value, so writing a textures.arc fixture
    // with it would produce a layout no real container has. Nothing in the lookup depends on
    // the value - the entry table is what is read - but a fixture that claims to be a
    // textures.arc should be laid out like one.
    private string WriteArchive(string name, params (string Entry, string Content)[] entries)
    {
        string path = Path.Combine(Path.GetTempPath(), $"lookup_{Guid.NewGuid():N}.arc");
        _paths.Add(path);

        var write = new List<ArcWriteEntry>();
        var payloads = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach ((string entry, string content) in entries)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(content);
            write.Add(new ArcWriteEntry(entry, bytes.Length, 0, 0));
            payloads[entry] = bytes;
        }

        using FileStream file = new(path, FileMode.Create, FileAccess.Write, FileShare.None);
        ArcArchiveWriter.Write(file, write, 1, entryName =>
        {
            var stream = new MemoryStream(payloads[entryName], writable: false);
            return stream;
        });

        return path;
    }
}
