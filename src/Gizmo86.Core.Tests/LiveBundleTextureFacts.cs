using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Tests;

// Pins the bundle texture lister to values measured from the installed game, the same way
// BinkReaderTests and LiveModelGeometryFacts pin their readers.
//
// These exist because a synthetic fixture cannot tell you whether the walk is right. An earlier
// draft of the documentation claimed HarryPlayer held 50 texture items and ui_page_bomberman 56.
// Both numbers were offsets in a debug dump read as counts. The real counts are 3 and 1, and they
// agree with each bundle's own count field - which is how the false claim was caught.
public class LiveBundleTextureFacts
{
    private static byte[] Read(string entryName)
    {
        string path = GameFixture.Discover().ArchivePath("datasets.arc");
        using var file = File.OpenRead(path);
        ArcArchive archive = new ArcArchiveReader(file).Read(path);
        ArcEntry entry = archive.Entries.First(e => e.Name == entryName);
        file.Position = entry.Offset;
        byte[] data = new byte[entry.Size];
        int got = 0;
        for (int n; (n = file.Read(data, got, data.Length - got)) > 0;)
        {
            got += n;
        }
        return data;
    }

    private static int CountRawTags(byte[] data)
    {
        int count = 0;
        for (int i = 0; i + 4 <= data.Length; i++)
        {
            if (data[i] == 'T' && data[i + 1] == 'X' && data[i + 2] == 'F' && data[i + 3] == 'L')
            {
                count++;
            }
        }
        return count;
    }

    [GameFact]
    public void HarryPlayerListsItsThreeTextures()
    {
        byte[] data = Read("HarryPlayer");

        IReadOnlyList<BundleTexture> textures = BundleTextureLister.List(data);

        // Independently counted, not taken from the lister.
        Assert.Equal(3, CountRawTags(data));
        Assert.Equal(3, textures.Count);
        Assert.Equal(["harry_boots&pack", "harrybodyparts", "harry_face_clean"],
                     textures.Select(t => t.Name));
    }

    [GameFact]
    public void TheSecondItemSitsWhereTheStridePredicts()
    {
        IReadOnlyList<BundleTexture> textures = BundleTextureLister.List(Read("HarryPlayer"));

        BundleTexture second = textures[1];
        // first.Offset + first.Size + 12, which is how the stride was confirmed in the first
        // place. If this ever moves, the walk is fitting rather than reading.
        Assert.Equal(42 + 65_577 + 12, second.Offset);
    }

    [GameFact]
    public void UiPageBombermanListsItsSingleTexture()
    {
        byte[] data = Read("ui_page_bomberman");

        IReadOnlyList<BundleTexture> textures = BundleTextureLister.List(data);

        Assert.Equal(1, CountRawTags(data));
        BundleTexture only = Assert.Single(textures);
        Assert.Equal("book_page_bomberman", only.Name);
    }

    [GameFact]
    public void ABundleWithNoSectionYieldsNothing()
    {
        byte[] data = Read("ui_page_journal_17");

        Assert.Equal(0, CountRawTags(data));
        Assert.Empty(BundleTextureLister.List(data));
    }

    [GameFact]
    public void AScriptsBundleYieldsNoTextures()
    {
        // a01 opens with a Scripts section, whose items are not TXFL records. The lister must
        // return nothing rather than misread script bytes as textures - though it cannot yet tell
        // "no textures here" apart from "this is not a texture section", which stays a known gap.
        byte[] data = Read("a01");

        Assert.Empty(BundleTextureLister.List(data));
    }
}
