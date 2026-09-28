using Gizmo86.Core.Archives;
using Gizmo86.Core.Indexing;

namespace Gizmo86.Core.Tests;

// The four platforms disagree about an entry's name, and the direction reverses by category:
// the GameCube restores the case on 456 sounds entries that the PC build lower-cased, while the
// PC build is the one that keeps the case on shaders and samples that the GameCube and the Wii
// both lower-case. There is therefore no single authoritative source, and a merge has to be keyed
// on storedCrc - which is identical across all four - with a per-category preference.
public class AssetNameIndexTests
{
    private static ArcArchive Archive(params (uint Crc, string Name)[] entries) =>
        new("t.arc", 1024, new ArcHeader(512),
            entries.Select(e => new ArcEntry(e.Name, 4, 1, e.Crc, 0)).ToArray());

    [Fact]
    public void KeysAnAssetByItsStoredCrcRatherThanItsName()
    {
        var index = AssetNameIndex.FromArchive("PC", "Sounds", Archive((0xABCD1234, "scene61harryline5")));

        var found = Assert.Single(index);
        Assert.Equal("PC", found.Platform);
        Assert.Equal("Sounds", found.Category);
        Assert.Equal("scene61harryline5", found.Name);
    }

    [Fact]
    public void ResolvesACrcThatOnlyAnotherPlatformCarries()
    {
        // The case a CRC-named reference file needs: it is absent from the primary platform's
        // archives and present in the secondary's.
        var primary = AssetNameIndex.FromArchive("PC", "Sounds", Archive((0x1111, "scene10leechline2")));
        var secondary = AssetNameIndex.FromArchive("GC", "Sounds", Archive((0x1111, "Scene10LeechLine2")));

        var name = AssetNameIndex.Resolve(0x1111, [primary, secondary]);

        Assert.NotNull(name);
        Assert.Equal("GC", name!.Platform);
        Assert.Equal("Scene10LeechLine2", name.Name);
    }

    [Fact]
    public void PrefersTheCategorysDesignatedPlatformOverInputOrder()
    {
        // Input order must not decide the winner. Sounds favour the GameCube; shaders and samples
        // favour the PC build.
        var pc = AssetNameIndex.FromArchive("PC", "Shaders", Archive((0x2222, "gp_KH_Gyro85")));
        var gc = AssetNameIndex.FromArchive("GC", "Shaders", Archive((0x2222, "gp_kh_gyro85")));

        var merged = AssetNameIndex.Merge([gc, pc]);

        var found = Assert.Single(merged);
        Assert.Equal("PC", found.Platform);
        Assert.Equal("gp_KH_Gyro85", found.Name);
    }

    [Fact]
    public void FAVoursTheGameCubeForSoundsEvenWhenThePcTreeIsListedFirst()
    {
        var pc = AssetNameIndex.FromArchive("PC", "Sounds", Archive((0x3333, "scene61harryline5")));
        var gc = AssetNameIndex.FromArchive("GC", "Sounds", Archive((0x3333, "Scene61HarryLine5")));

        var merged = AssetNameIndex.Merge([pc, gc]);

        Assert.Equal("GC", Assert.Single(merged).Platform);
    }

    [Fact]
    public void KeepsTheOnlyNameWhenOnePlatformHasTheAssetAndTheOtherDoesNot()
    {
        var pc = AssetNameIndex.FromArchive("PC", "Models", Archive((0x4444, "quickclaw"), (0x5555, "FlareGun")));
        var wii = AssetNameIndex.FromArchive("Wii", "Models", Archive((0x4444, "Quickclaw")));

        var merged = AssetNameIndex.Merge([pc, wii]);

        Assert.Equal(2, merged.Count);
        Assert.Equal("Quickclaw", merged.Single(e => e.StoredCrc == 0x4444).Name);
        Assert.Equal("FlareGun", merged.Single(e => e.StoredCrc == 0x5555).Name);
    }

    [Fact]
    public void DoesNotInventANameForACrcNoPlatformCarries()
    {
        var merged = AssetNameIndex.Merge([AssetNameIndex.FromArchive("PC", "Sounds", Archive((1, "a")))]);

        Assert.Null(AssetNameIndex.Resolve(0xDEAD_BEEF, merged));
    }

    [Fact]
    public void ReportsHowManyNamesTheMergeWouldChangeForAGivenPlatform()
    {
        // The numbers a browse view needs for one platform: how many assets it shares with the
        // merge, how many of its own names the merge replaces, and how many of the merged names
        // come from somewhere else. Here the GameCube wins both sounds entries, so the PC build's
        // case on the first is an improvement and its naming on the second is unchanged.
        var pc = AssetNameIndex.FromArchive("PC", "Sounds", Archive((1, "scene61harryline5"), (2, "bushninjaanimfall_2")));
        var gc = AssetNameIndex.FromArchive("GC", "Sounds", Archive((1, "Scene61HarryLine5"), (2, "bushninjaanimfall_2")));

        AssetNameComparison comparison = AssetNameIndex.Compare([pc, gc], "PC");

        Assert.Equal(2, comparison.Shared);
        Assert.Equal(1, comparison.Differing);
        Assert.Equal(2, comparison.WonByOthers);
    }

    [Fact]
    public void ComparesNamesCaseInsensitivelySoCaseIsTheOnlyThingThatCounts()
    {
        var pc = AssetNameIndex.FromArchive("PC", "Sounds", Archive((1, "abc")));
        var gc = AssetNameIndex.FromArchive("GC", "Sounds", Archive((1, "ABC")));

        Assert.Equal(0, AssetNameIndex.Compare([pc, gc], "GC").Differing);
    }

    [Fact]
    public void AnEmptyMergeIsEmptyRatherThanAnError()
    {
        Assert.Empty(AssetNameIndex.Merge([]));
    }

    [Fact]
    public void AMissingCategoryFallsBackToAnyPlatformRatherThanLosingTheAsset()
    {
        // No measured preference exists for a category this build does not know, and dropping the
        // asset would be worse than picking arbitrarily.
        var ps2 = AssetNameIndex.FromArchive("PS2", "QuickDatas", Archive((9, "bookmapconnections")));

        var merged = AssetNameIndex.Merge([ps2]);

        Assert.Equal("bookmapconnections", Assert.Single(merged).Name);
    }
}
