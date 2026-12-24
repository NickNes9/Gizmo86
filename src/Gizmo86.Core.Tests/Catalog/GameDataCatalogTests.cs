using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Images;

namespace Gizmo86.Core.Tests.Catalog;

public sealed class GameDataCatalogTests : IDisposable
{
    private readonly string _root;
    private readonly string _data;

    public GameDataCatalogTests()
    {
        // _data must live under _root so the tests that build the full layout (MapsAllSixteen)
        // and the resolver test can find it; a field initializer cannot reference _root, so both
        // are assigned here.
        _root = Path.Combine(Path.GetTempPath(), "gizmo-catalog-" + Guid.NewGuid().ToString("N"));
        _data = Path.Combine(_root, "Game", "data");
        Directory.CreateDirectory(_data);
        WriteArchive("textures.arc",
            ("quickclaw_body", new byte[] { 0x54, 0x58, 0x46, 0x4C, 1, 2, 3 }, 0x5BD8A6CC));
        WriteArchive("fonts.arc",
            ("systemfont", new byte[] { 9, 8, 7, 6 }, 0x87764092),
            ("pitfall_harry", new byte[] { 1, 1, 1 }, 0x12345678));
        WriteGarbage("bedrock.bmp.arc");   // an image behind an .arc name, like the real data dir
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    [Fact]
    public void DiscoversReadableArchivesWithExactStoredNames()
    {
        var discoveries = GameDataCatalog.Discover(_data);

        var textures = Assert.Single(discoveries, d => d.Archive == "textures.arc");
        Assert.Equal("Textures", textures.Category);
        Assert.Null(textures.Note);
        var entry = Assert.Single(textures.Entries);
        Assert.Equal("quickclaw_body", entry.EntryName);          // the real name, verbatim
        // 4, not 0: Compute seeds previousEnd = 4 and the first payload is aligned, so
        // RoundUp(4, blockSize: 1) == 4. Offset and Size are positionally adjacent in the
        // record; only this assert tells a swap of the two apart.
        Assert.Equal(4, entry.PayloadOffset);
        Assert.Equal(7, entry.PayloadSize);
        Assert.Equal(0x5BD8A6CCu, entry.StoredCrc);               // identity is a field, not the name
        Assert.Equal("Textures", entry.Category);
        Assert.Equal("textures.arc", entry.Archive);
    }

    [Fact]
    public void MapsAllSixteenCanonicalCategories()
    {
        var data = Path.Combine(_root, "Game", "data");
        string[] canonical = ["Levels", "QuickDatas", "Characters", "Models", "Animations", "Fonts",
                              "Movies", "ParticleTypes", "Shaders", "Textures", "Sounds", "Binaries",
                              "Samples", "AudioStreams", "Scripts", "Datasets"];
        foreach (string category in canonical)
            WriteArchiveFirst(AssetCategory.ArchiveFileNameFor(category)!);

        var discovered = GameDataCatalog.Discover(data);
        Assert.Equal(canonical.Order(StringComparer.Ordinal).ToArray(),
                     discovered.Where(d => d.Note is null).Select(d => d.Category).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void MapsTheEightCharacterArchiveStemToItsCategory()
    {
        WriteArchiveFirst("animatio.arc");
        var animations = GameDataCatalog.Discover(_data).Single(d => d.Archive == "animatio.arc");
        Assert.Equal("Animations", animations.Category);
    }

    [Fact]
    public void SkipsNonArchiveArcFilesWithANote()
    {
        var skipped = GameDataCatalog.Discover(_data).Single(d => d.Archive == "bedrock.bmp.arc");
        Assert.Null(skipped.Category);
        Assert.Empty(skipped.Entries);
        Assert.NotNull(skipped.Note);
        Assert.Contains("bedrock.bmp.arc", skipped.Note);
    }

    [Fact]
    public void DiscoversTheFourKnownStandaloneImagesOnlyAfterCodecValidation()
    {
        byte[] bmp = BmpWriter.Write24(BmpImage.Create(1, 1, [0x12, 0x34, 0x56, 0xFF]));
        byte[] tga = GreyscaleWriter.Write(GreyscaleImage.Create(1, 1, [0x7F]));
        File.WriteAllBytes(Path.Combine(_data, "brush.arc"), bmp);
        File.WriteAllBytes(Path.Combine(_data, "Splash.arc"), bmp);
        File.WriteAllBytes(Path.Combine(_data, "damp.arc"), tga);
        File.WriteAllBytes(Path.Combine(_data, "fade.arc"), tga);

        var images = GameDataCatalog.Discover(_data)
            .Where(discovery => discovery.IsStandaloneImage)
            .OrderBy(discovery => discovery.Archive, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Assert.Equal(["brush.arc", "damp.arc", "fade.arc", "Splash.arc"], images.Select(image => image.Archive).ToArray());
        Assert.All(images, image =>
        {
            Assert.Equal(AssetCategory.ImagesCategory, image.Category);
            Assert.Empty(image.Entries); // standalone files do not invent an ARC entry table
            Assert.Null(image.Note);
        });
    }

    [Fact]
    public void CorruptKnownStandaloneImageFailsClearlyAndIsNotCataloguedAsReadable()
    {
        File.WriteAllBytes(Path.Combine(_data, "Splash.arc"), [0x42, 0x4D, 0x01, 0x02]);

        var splash = GameDataCatalog.Discover(_data).Single(discovery => discovery.Archive == "Splash.arc");

        Assert.False(splash.IsStandaloneImage);
        Assert.Null(splash.Category);
        Assert.Empty(splash.Entries);
        Assert.Contains("Splash.arc", splash.Note, StringComparison.Ordinal);
        Assert.Contains("corrupt or unsupported", splash.Note, StringComparison.Ordinal);
        Assert.Contains("malformed standalone BMP", splash.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void StoredCrcIsNeverSynthesizedIntoAName()
    {
        // The one place a hex-looking string is legitimate: it is the archive's *stored* name.
        WriteArchiveFirst("samples.arc", ("003970b6", new byte[] { 4, 4 }, 0x000DEF01));
        var samples = GameDataCatalog.Discover(_data).Single(d => d.Archive == "samples.arc");
        var entry = Assert.Single(samples.Entries);
        Assert.Equal("003970b6", entry.EntryName);      // stored verbatim
        Assert.Equal(0x000DEF01u, entry.StoredCrc);     // never substituted for the name
    }

    [Fact]
    public void MissingDataDirectoryThrowsDirectoryNotFound()
    {
        Assert.Throws<DirectoryNotFoundException>(() =>
            GameDataCatalog.Discover(Path.Combine(_root, "nope")));
    }

    [Fact]
    public void ResolveDataDirectoryFindsDataUnderSelectedOrGameFolder()
    {
        string selected = Path.Combine(_root, "selected");
        Directory.CreateDirectory(selected);
        string underSelected = Path.Combine(selected, "data");
        Directory.CreateDirectory(underSelected);
        string underGame = Path.Combine(selected, "Game", "data");
        Directory.CreateDirectory(underGame);
        File.WriteAllBytes(Path.Combine(underSelected, "probe.arc"), [1]);

        // With "PITFALL The Lost Expedition.exe" in selected, the data dir is selected\data,
        // not selected\Game\data.
        File.WriteAllBytes(Path.Combine(selected, "PITFALL The Lost Expedition.exe"), [1]);
        Assert.Equal(underSelected, GameInstallScanner.ResolveDataDirectory(selected));
        Assert.Equal(underSelected, GameInstallScanner.ResolveDataDirectory(selected));
        // Delete it to force the Game subfolder branch.
        File.Delete(Path.Combine(selected, "PITFALL The Lost Expedition.exe"));
        Assert.Equal(underGame, GameInstallScanner.ResolveDataDirectory(selected));
    }

    [Fact]
    public void UnknownReadableArchiveFallsBackToItsStemAsCategory()
    {
        // The readable-but-unknown case. bedrock.bmp.arc is unknown too, but unreadable, so it
        // takes the Category = null branch instead and never reaches the stem fallback.
        WriteArchiveFirst("bonk.arc");

        var bonk = GameDataCatalog.Discover(_data).Single(d => d.Archive == "bonk.arc");

        Assert.Null(bonk.Note);                                    // read successfully, so no skip note
        Assert.NotEmpty(bonk.Entries);
        Assert.Equal("bonk", bonk.Category);                       // stem, not the file name
    }

    [Fact]
    public void ResolveDataDirectoryDoesNotCheckForExistence()
    {
        // Every other resolver assertion builds its target first, so the suite would pass either
        // way if a later edit added an existence check. Task 6's CLI owns that validation.
        string ghost = Path.Combine(_root, "ghost");
        Assert.False(Directory.Exists(ghost));

        Assert.Equal(Path.Combine(Path.Combine(ghost, "Game"), "data"),
                     GameInstallScanner.ResolveDataDirectory(ghost));
    }

    private void WriteArchive(string name, params (string EntryName, byte[] Payload, uint Crc)[] items)
    {
        var entries = items.Select(x => new ArcWriteEntry(x.EntryName, x.Payload.Length, x.Crc, 0)).ToArray();
        using var destination = File.Create(Path.Combine(_data, name));
        ArcArchiveWriter.Write(destination, entries, blockSize: 1,
            entryName => new MemoryStream(items.Single(x => x.EntryName == entryName).Payload, writable: false));
    }

    private void WriteArchiveFirst(string name, params (string EntryName, byte[] Payload, uint Crc)[] items)
    {
        if (name.Contains("textures") || name.Contains("fonts")) return; // already written above
        int files = Directory.EnumerateFiles(_data, name).Count();
        if (files == 0) WriteArchive(name, items.Length == 0 ? [("probe", new byte[] { 0, 1 }, 0u)] : items);
    }

    private void WriteGarbage(string name) => File.WriteAllBytes(Path.Combine(_data, name), new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
}
