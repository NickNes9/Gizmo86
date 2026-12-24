using Gizmo86.Core.Archives;
using Gizmo86.Core.Catalog;

namespace Gizmo86.Core.Tests;

// The catalog knows which archive an entry came from, which is what BundleTextureReader needs.
// Nothing in the preview path used that: a bundle is AssetKind.Archive, the same kind as every
// models.arc entry, so no IPreviewProvider can claim bundles without also claiming every archive in
// the game. This reader is the seam instead - it takes the catalog's own entry and answers.
public class BundleTextureReaderTests
{
    private static IReadOnlyList<BundleTexture> Read(string archiveName, string entryName)
    {
        using FileStream file = File.OpenRead(GameFixture.Discover().ArchivePath(archiveName));
        ArcArchive archive = new ArcArchiveReader(file).Read(archiveName);
        ArcEntry entry = archive.Entries.First(e => e.Name == entryName);
        return BundleTextureReader.Read(file, entry);
    }

    [GameFact]
    public void ReadsTheTexturesInsideABundle()
    {
        IReadOnlyList<BundleTexture> textures = Read("datasets.arc", "HarryPlayer");

        Assert.Equal(3, textures.Count);
        Assert.Equal("harry_boots&pack", textures[0].Name);
    }

    [GameFact]
    public void ReturnsNothingForAnEntryThatIsNotABundle()
    {
        // Same reader, an archive that holds no bundles. It must say nothing rather than throw or,
        // worse, report a model entry as textureless.
        Assert.Empty(Read("models.arc", "a50"));
    }

    [Fact]
    public void ReturnsNothingForBytesThatAreNotABundle()
    {
        Assert.Empty(BundleTextureReader.List("no bundle here"u8));
    }
}
