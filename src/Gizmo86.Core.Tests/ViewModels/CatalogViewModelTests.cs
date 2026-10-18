using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Images;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Tests.Previews;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;
using Gizmo86.Desktop;
using Gizmo86.Desktop.Controls;
using Gizmo86.Desktop.ViewModels;

namespace Gizmo86.Core.Tests.ViewModels;

// The catalog browser's model, exercised with no Avalonia application running. That is the whole
// point of keeping it free of Avalonia types, so these facts are also the evidence for it: the
// model hands out PNG bytes and two dimensions and never a Bitmap, which is why PreviewImage
// exists and why the window is the only place an image type appears.
//
// Every fixture here is built from Core's own writers, so a payload is real rather than a plausible
// pile of bytes: a DXT1 texture that decodes, the same texture with its last eight bytes removed so
// the block decoder refuses it, a payload whose leading type tag makes the detector call it a
// script, and a 24-bit bitmap for the standalone .arc file the game ships that is not an archive.
// The live facts at the end read the installed game read-only.
public sealed class CatalogViewModelTests : IDisposable
{
    private readonly string _root;
    private readonly string _data;

    public CatalogViewModelTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "gizmo-catalogvm-" + Guid.NewGuid().ToString("N"));
        _data = Path.Combine(_root, "Game", "data");
        Directory.CreateDirectory(_data);

        // A complete 8x8 DXT1 texture, and the same file with its last eight bytes gone. Four DXT1
        // blocks are 32 payload bytes, so 24 remain and the block decoder refuses it rather than
        // reading past the end - which is how a real entry arrives as Undecodable.
        WriteArchive("textures.arc",
            ("tex_ok", Texture("meet")),
            ("tex_cut", Texture("meet")[..^8]),
            ("tex_third", Texture("third")));

        // A payload whose first dword is the type tag 4 and whose next bytes are not zero, so the
        // zero-run heuristics do not claim it and the detector's tag rule does: AssetKind.Script.
        WriteArchive("scripts.arc", ("m01a_ambi_sound", [4, 0, 0, 0, 0x11, 0x22, 0x33, 0x44, 0x55]));

        // A real PNG written by this repository's own writer, behind an archive name. The detector
        // calls its eight signature bytes AssetKind.Image, the provider claims that kind, and the
        // codecs read a bitmap and an 8-bit greyscale Targa - so this entry is the one shape that
        // exercises "a claimed format this build does not decode" end to end. The installed game
        // ships no such entry (NoArchiveEntryIsClaimedAsAnImage sweeps all 16,322 and finds none),
        // which is exactly why it has to be built here.
        WriteArchive("sprites.arc", ("logo", PngWriter.Encode(2, 2, [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255])));

        WriteArchive("fonts.arc", ("systemfont", [9, 8, 7, 6]), ("pitfall_harry", [1, 1, 1]));

        // A zero-length file parses as an archive with no entries, which is the shape movies.arc
        // has on the installed game: readable, empty, and carrying no note.
        File.WriteAllBytes(Path.Combine(_data, "movies.arc"), []);

        // An .arc file that is not an archive and is not one of the game's four standalone images,
        // so the catalog gives it a note and no category.
        File.WriteAllBytes(Path.Combine(_data, "garbage.arc"), [1, 2, 3, 4, 5, 6, 7, 8]);

        // brush.arc is one of the four files the game ships behind an .arc name without being one.
        File.WriteAllBytes(Path.Combine(_data, "brush.arc"), Bitmap(8, 8));

        // Loose files: everything under Game/data that is not an .arc, which the whole-install search
        // covers and an archive's entry table cannot. One nested, so the recursive walk is exercised
        // rather than only the top level.
        Directory.CreateDirectory(Path.Combine(_data, "Geb"));
        File.WriteAllBytes(Path.Combine(_data, "index.ind"), [0x10, 0x20, 0x30, 0x40]);
        File.WriteAllBytes(Path.Combine(_data, "Geb", "aa2c667b.geb"), [0x52, 0x49, 0x46, 0x46, 0x20, 0x00, 0x00, 0x00, 0x57, 0x41, 0x56, 0x45]);
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    // ---- one node per archive, with the right counts ------------------------------------------

    [Fact]
    public async Task LoadingADataFolderProducesOneNodePerArchiveUnderACategoryNode()
    {
        using var vm = new CatalogViewModel();

        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);

        // Seven .arc files were written, so seven leaves whatever happened to any of them.
        var leaves = vm.Roots.SelectMany(root => root.Children).ToArray();
        Assert.Equal(7, leaves.Length);
        Assert.Equal(
            new[] { "brush.arc", "fonts.arc", "garbage.arc", "movies.arc", "scripts.arc", "sprites.arc", "textures.arc" },
            leaves.Select(leaf => leaf.Name).Order(StringComparer.Ordinal).ToArray());
        // One node per distinct category, plus one for the four-file group and one for the file that
        // is neither. The names are the ones the assertions below read, so a tree that lost its
        // grouping fails rather than quietly matching. "sprites" is lower case because the catalog
        // names an uncatalogued archive after its own file stem rather than capitalising it.
        Assert.Equal(
            new[] { "Fonts", "Images", "Movies", "Scripts", "Textures", "Unreadable", "sprites" },
            vm.Roots.Select(root => root.Name).Order(StringComparer.Ordinal).ToArray());
        // An archive leaf's count is that discovery's own Entry count, read back from the catalog
        // rather than restated, so a fixture whose counts drifted fails here.
        IReadOnlyList<ArchiveDiscovery> discovered = GameDataCatalog.Discover(_data);
        foreach (CatalogTreeNode leaf in leaves.Where(leaf => leaf.Kind == CatalogNodeKind.Archive))
        {
            ArchiveDiscovery own = Assert.Single(discovered, d => d.Archive == leaf.Name);
            string expected = own.Entries.Count == 1 ? "1 entry" : $"{own.Entries.Count:N0} entries";
            Assert.Equal(expected, leaf.Summary);
        }
        Assert.Equal("0 entries", Assert.Single(leaves, l => l.Name == "movies.arc").Summary);
        // The two files that are not archives carry no entry count at all, and the one that could be
        // read says what it is instead.
        Assert.Equal("could not be read", Assert.Single(leaves, l => l.Name == "garbage.arc").Summary);
        Assert.StartsWith("BMP image", Assert.Single(leaves, l => l.Name == "brush.arc").Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchFiltersBothDetailsAndThumbnailBandsWithoutLosingRows()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));

        // The sweep is asynchronous - it is debounced and it probes each match off the thread pool -
        // so the box is set and then awaited. Asserting straight after the assignment would be reading
        // the previous query's rows, which is the mistake this test exists to make impossible.
        vm.SearchText = "THIRD";
        await vm.PendingSearch;
        Assert.Equal("tex_third", Assert.Single(vm.Entries).Name);
        Assert.Equal("tex_third", Assert.Single(vm.ThumbnailBands.SelectMany(b => b.Cells)).Name);
        // A global result says which archive it came from, because it need not be the open one.
        Assert.Equal("textures.arc", vm.Entries[0].ArchiveText);
        Assert.True(vm.Entries[0].IsGlobalResult);
        Assert.Equal("1 match in 1 archive", vm.FilterSummary);

        vm.SearchText = "no match";
        await vm.PendingSearch;
        Assert.Empty(vm.Entries);
        Assert.Empty(vm.ThumbnailBands);

        // Emptying the box puts the pane back on the archive the user was browsing.
        vm.SearchText = "";
        Assert.Equal(3, vm.Entries.Count);
        Assert.Equal("3 / 3 in this archive", vm.FilterSummary);
        Assert.All(vm.Entries, row => Assert.False(row.IsGlobalResult));
    }

    [Fact]
    public async Task SearchFindsEntriesInArchivesThatWereNeverOpened()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        // The archive that holds the hit is never selected - not here and not through the tree - which
        // is the whole point: the old filter could only ever see the open archive's entries.
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        Assert.DoesNotContain(vm.Entries, row => row.Name == "m01a_ambi_sound");

        vm.SearchText = "ambi_sound";
        await vm.PendingSearch;

        CatalogEntryRow hit = Assert.Single(vm.Entries);
        Assert.Equal("m01a_ambi_sound", hit.Name);
        Assert.Equal("scripts.arc", hit.ArchiveText);
        // A real format, probed from the payload rather than inherited from the open archive.
        Assert.StartsWith("Script", hit.FormatText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchMatchesTheArchiveNameAndTheCategoryAsWellAsTheEntry()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);

        // By archive name: every entry of the named archive answers, which is the two fonts.arc holds.
        vm.SearchText = "fonts.arc";
        await vm.PendingSearch;
        Assert.Equal(2, vm.Entries.Count);
        Assert.All(vm.Entries, row => Assert.Equal("fonts.arc", row.ArchiveText));

        // By category: the catalog's own category for the archive, not the file stem.
        vm.SearchText = "Textures";
        await vm.PendingSearch;
        Assert.Equal(3, vm.Entries.Count);
    }

    [Fact]
    public async Task SearchIncludesLooseFilesThatAreInsideNoArchive()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);

        vm.SearchText = "aa2c667b";
        await vm.PendingSearch;

        CatalogEntryRow row = Assert.Single(vm.Entries);
        Assert.Equal("aa2c667b.geb", row.Name);
        // Carried as a path relative to the data directory, because there is no archive and a bare file
        // name would not say where it was found.
        Assert.Equal("Geb/aa2c667b.geb", row.ArchiveText);
        Assert.NotNull(row.LoosePath);
        Assert.Contains("1 loose file", vm.FilterSummary, StringComparison.Ordinal);

        // The top-level one answers too, so the walk is not only finding nested files.
        vm.SearchText = "index.ind";
        await vm.PendingSearch;
        Assert.Equal("index.ind", Assert.Single(vm.Entries).Name);
    }

    [Fact]
    public async Task ChoosingAnArchiveEndsAWholeInstallSearch()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        vm.SearchText = "ambi_sound";
        await vm.PendingSearch;
        Assert.Single(vm.Entries);

        // The user asked for this archive, so the global results are not what they get.
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        Assert.Equal(3, vm.Entries.Count);
        Assert.Equal("3 / 3 in this archive", vm.FilterSummary);
    }

    [Fact]
    public async Task AWholeInstallSearchDoesNotMatchProbedFormatText()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);

        // Pinned deliberately, and it is a limit rather than an accident: matching a format would mean
        // probing every entry of every archive on every keystroke. Inside one archive the format text
        // still filters, which is what the empty-search path does.
        vm.SearchText = "Dxt1";
        await vm.PendingSearch;
        Assert.Empty(vm.Entries);

        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        vm.SearchText = "";
        Assert.Contains(vm.Entries, row => row.FormatText.Contains("Dxt1", StringComparison.Ordinal));
    }

    [Fact]
    public void TheListedNameCarriesTheFormatsExtensionAndTheStoredNameDoesNot()
    {
        using var vm = new CatalogViewModel();
        var texture = new CatalogEntryRow(
            new AssetCatalogEntry("Textures", "textures.arc", "quickclaw_body", 0x6453, 43_726, 0x007EF2BA, 0),
            new AssetFormat(AssetKind.Texture, "TXFL texture", "256x256"));
        var script = new CatalogEntryRow(
            new AssetCatalogEntry("Scripts", "scripts.arc", "m01a_ambi_sound", 0x40, 24, 0, 0),
            new AssetFormat(AssetKind.Script, "Script or typed data", null));

        // The whole point of the change: a list of 1,703 bare names can be scanned for what it holds.
        Assert.Equal("quickclaw_body.txfl", texture.DisplayName);
        // And the name every write path uses is untouched by it.
        Assert.Equal("quickclaw_body", texture.Name);

        // A family with no extension of its own gets nothing invented for it. Scripts, shaders,
        // models and datasets are proprietary payloads loaded by table, not by suffix.
        Assert.Equal(string.Empty, script.Format.Extension);
        Assert.Equal("m01a_ambi_sound", script.DisplayName);
    }

    [Fact]
    public void AnEntryWhoseNameAlreadyHasAnExtensionIsNotGivenASecond()
    {
        var format = new AssetFormat(AssetKind.Texture, "TXFL texture", null);
        var brush = new CatalogEntryRow(
            new AssetCatalogEntry("Images", "brush.arc", "brush.arc", 0, 12_342, 0, 0), format);
        var dotShaped = new CatalogEntryRow(
            new AssetCatalogEntry("Textures", "textures.arc", "a_aj_trench_edge.no_alpha", 0, 8, 0, 0), format);

        // brush.arc is a bitmap wearing an archive name; `brush.arc.bmp` would be worse than useless.
        Assert.Equal("brush.arc", brush.DisplayName);
        // A texture whose name genuinely ends in something dot-shaped keeps it rather than doubling up.
        Assert.Equal("a_aj_trench_edge.no_alpha", dotShaped.DisplayName);
    }

    [Fact]
    public async Task SearchHidingSelectedAssetClearsInspectionAndExportSelection()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        await vm.SelectEntryAsync(vm.Entries[0]);
        Assert.True(vm.CanExportSelected);
        vm.SearchText = "third";
        await vm.PendingSearch;
        Assert.False(vm.CanExportSelected);
        Assert.Empty(vm.HexText);
        Assert.False(vm.Preview.HasSelection);
    }

    [Fact]
    public async Task UnsupportedAssetsStillHaveMetadataHashAndHex()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "scripts.arc"));
        await vm.SelectEntryAsync(Assert.Single(vm.Entries));
        Assert.Contains("m01a_ambi_sound", vm.MetadataText);
        Assert.Contains("SHA-256:", vm.MetadataText);
        Assert.Contains("04 00 00 00", vm.HexText);
        Assert.Contains("Pitfall event script · compiled data disassembly", vm.TextPreview);
        Assert.Contains("Partial decode stopped", vm.TextPreview);
        Assert.True(vm.CanExportSelected);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        Assert.False(vm.CanExportSelected);
        Assert.Empty(vm.HexText);
    }

    [Fact]
    public async Task DesktopSelectedExportUsesOriginalIdentityAndSafeBackend()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        await vm.SelectEntryAsync(vm.Entries[0]);
        string output = Path.Combine(_root, "desktop-export");
        await vm.ExportAsync(output, new Gizmo86.Core.Export.ExportOptions(true, false), "selected");
        Assert.True(File.Exists(Path.Combine(output, "Textures", "tex_ok")));
        Assert.True(File.Exists(Path.Combine(output, "Textures", "tex_ok.png")));
        Assert.False(File.Exists(Path.Combine(output, "Textures", "tex_cut")));
        Assert.False(vm.IsExporting);
    }

    [Fact]
    public async Task SelectingAnArchiveListsItsEntriesWithTheFormatsTheirOwnBytesProbedAs()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);

        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));

        Assert.Equal(new[] { "tex_ok", "tex_cut", "tex_third" }, vm.Entries.Select(row => row.Name).ToArray());
        Assert.All(vm.Entries, row => Assert.Equal(AssetKind.Texture, row.Format.Kind));
        // The format text is the detector's own two fields, so this cannot pass if the row were
        // inventing a label: Detail carries the texture's interior name.
        Assert.Contains("meet", Assert.Single(vm.Entries, r => r.Name == "tex_ok").FormatText, StringComparison.Ordinal);
        Assert.Contains("third", Assert.Single(vm.Entries, r => r.Name == "tex_third").FormatText, StringComparison.Ordinal);
        // And the script entry really is a script, which is what the routing facts below rely on.
        await vm.SelectNodeAsync(Leaf(vm, "scripts.arc"));
        Assert.Equal(AssetKind.Script, Assert.Single(vm.Entries).Format.Kind);
    }

    [Fact]
    public async Task AnEntryRowCarriesTheOffsetAndCrcTheArchiveStored()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));

        CatalogEntryRow row = Assert.Single(vm.Entries, r => r.Name == "tex_ok");
        AssetCatalogEntry own = GameDataCatalog.Discover(_data)
            .Single(d => d.Archive == "textures.arc").Entries.Single(e => e.EntryName == "tex_ok");

        Assert.Equal(own.PayloadOffset, row.Entry.PayloadOffset);
        Assert.Equal(own.PayloadSize, row.Entry.PayloadSize);
        Assert.Equal(own.StoredCrc, row.Entry.StoredCrc);
        Assert.Equal($"0x{own.PayloadOffset:X}", row.OffsetText);
        Assert.Equal($"0x{own.StoredCrc:X8}", row.CrcText);
        // The cache key is the triple the design names, and the offset in it is the entry's own.
        Assert.Equal(new ThumbnailKey("textures.arc", "tex_ok", own.PayloadOffset), row.Key);
    }

    // ---- a note rather than an empty list -----------------------------------------------------

    [Fact]
    public async Task ADiscoveryThatCarriesANoteShowsThatNoteAndNoEntryList()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        ArchiveDiscovery unreadable = GameDataCatalog.Discover(_data).Single(d => d.Archive == "garbage.arc");
        Assert.NotNull(unreadable.Note);
        Assert.Empty(unreadable.Entries);

        await vm.SelectNodeAsync(Leaf(vm, "garbage.arc"));

        Assert.Empty(vm.Entries);
        // Verbatim, read back from the catalog rather than restated: a pane that replaced it with
        // its own wording would fail, and a pane that showed an empty list instead would too.
        Assert.Equal(unreadable.Note, vm.NoteText);
        Assert.Equal(unreadable.Note, Leaf(vm, "garbage.arc").Note);
    }

    [Fact]
    public async Task AReadableArchiveWithNoEntriesShowsNoNoteAndNoErrorWording()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);

        await vm.SelectNodeAsync(Leaf(vm, "movies.arc"));

        Assert.Empty(vm.Entries);
        // The distinction that matters: an empty archive that parsed is not a failure, so it gets no
        // note, and the status line says what is true rather than saying something went wrong.
        Assert.Null(vm.NoteText);
        Assert.Contains("0 entries", vm.Status, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("error", vm.Status, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("failed", vm.Status, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AStandaloneImageNodeIsLabelledByWhatItsOwnBytesAreAndStillCarriesTheNote()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);

        CatalogTreeNode node = Leaf(vm, "brush.arc");

        // The summary a user reads first is the one that is true of the file: the catalog's note is
        // an archive-format complaint, and brush.arc is a bitmap wearing an .arc name.
        Assert.StartsWith("BMP image", node.Summary, StringComparison.Ordinal);
        Assert.Contains("8x8", node.Summary, StringComparison.Ordinal);
        // The note is still there, because the catalog produced it and hiding it would be a lie
        // about what the catalog said.
        Assert.NotNull(node.Note);
    }

    // ---- the four preview states ---------------------------------------------------------------

    [Theory]
    [InlineData(PreviewResultKind.Ready)]
    [InlineData(PreviewResultKind.Unsupported)]
    [InlineData(PreviewResultKind.Undecodable)]
    [InlineData(PreviewResultKind.Failed)]
    public async Task SelectingAnEntrySetsAPreviewStateAndCarriesItThroughUnchanged(PreviewResultKind kind)
    {
        // One stub result per kind, so all four branches of the pane are exercised without needing
        // four different kinds of broken file. The bytes in a Ready are the provider's own, carried
        // through untouched - the model never re-encodes what it was handed.
        byte[] png = PngWriter.Encode(2, 2, [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255]);
        var result = kind switch
        {
            PreviewResultKind.Ready => new PreviewResult(kind, png, 2, 2, null),
            PreviewResultKind.Unsupported => new PreviewResult(kind, null, null, null, null),
            _ => new PreviewResult(kind, null, null, null, "the message under test"),
        };
        var provider = new StubProvider(result);
        using var vm = new CatalogViewModel(providerFactory: _ => provider);
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));

        await vm.SelectEntryAsync(vm.Entries[0]);

        Assert.True(vm.Preview.HasSelection);
        Assert.Equal(kind, vm.Preview.Kind);
        if (kind == PreviewResultKind.Ready)
        {
            Assert.Same(png, vm.Preview.Png);
            Assert.Equal(2, vm.Preview.Width);
            Assert.Equal(2, vm.Preview.Height);
            Assert.Equal("2 × 2", vm.Preview.Title);
        }
        else
        {
            Assert.Null(vm.Preview.Png);
            Assert.Null(vm.Preview.Width);
            Assert.Null(vm.Preview.Height);
        }
        // The provider's own Detail is carried verbatim, and null is kept null: neither a success nor
        // an Unsupported outcome carries a message, and inventing one for either is what this forbids.
        Assert.Equal(kind is PreviewResultKind.Unsupported or PreviewResultKind.Ready ? null : "the message under test", vm.Preview.Detail);
        // Whatever the outcome, the pane says something about it.
        Assert.NotEmpty(vm.Preview.Message);
    }

    [Fact]
    public async Task AFormatNoProviderClaimsIsInspectedWithoutInvokingTheDecoder()
    {
        // Two things at once: the script entry really is Unsupported, and it got there without a
        // decode. Inspection streams the payload for metadata/hex, but the image decoder is not called.
        var provider = new RecordingProvider();
        using var vm = new CatalogViewModel(providerFactory: _ => provider);
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "scripts.arc"));

        await vm.SelectEntryAsync(vm.Entries[0]);

        Assert.True(vm.Preview.HasSelection);
        Assert.Equal(PreviewResultKind.Unsupported, vm.Preview.Kind);
        Assert.Null(vm.Preview.Png);
        Assert.Null(vm.Preview.Detail);
        Assert.Contains(AssetKind.Script, provider.CanPreviewKinds);
        Assert.Empty(provider.Loaded);
        // Nothing failed and nothing is wrong with the file, so the pane does not say so.
        Assert.DoesNotContain("error", vm.Preview.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("failed", vm.Preview.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("invalid", vm.Preview.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ARealTextureReachesTheTextureProviderAndComesBackReady()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));

        await vm.SelectEntryAsync(Assert.Single(vm.Entries, r => r.Name == "tex_ok"));

        Assert.True(vm.Preview.HasSelection);
        Assert.Equal(PreviewResultKind.Ready, vm.Preview.Kind);
        Assert.NotNull(vm.Preview.Png);
        Assert.Equal((8, 8), (vm.Preview.Width, vm.Preview.Height));
        var (width, height, pixels) = PreviewPng.Read(vm.Preview.Png!);
        Assert.Equal((8, 8), (width, height));
        // The preview's pixels are the decode's own, so this cannot pass by comparing a file to
        // itself.
        Assert.Equal(TxflCodec.Decode(Texture("meet")).Rgba32, pixels);
    }

    [Fact]
    public async Task ATextureTheDecoderRefusesIsReportedUndecodableCarryingTheDecodersOwnMessage()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        // The message comes from the decoder rather than from the pane, so a pane that rewrote it
        // would fail and the four states would not be four copies of one string.
        string expected = TxflMessage(Texture("meet")[..^8]);

        await vm.SelectEntryAsync(Assert.Single(vm.Entries, r => r.Name == "tex_cut"));

        Assert.True(vm.Preview.HasSelection);
        Assert.Equal(PreviewResultKind.Undecodable, vm.Preview.Kind);
        Assert.Equal(expected, vm.Preview.Detail);
        Assert.Equal(expected, vm.Preview.Message);
        Assert.Null(vm.Preview.Png);
    }

    [Fact]
    public async Task APngShapedEntryIsReportedUndecodableAndThePaneDoesNotCallTheFileUnreadable()
    {
        // The honesty defect this fact exists for, end to end through the model and the pane. The
        // detector calls a PNG AssetKind.Image, CanPreview claims that kind, and the two codecs read
        // a bitmap and an 8-bit greyscale Targa - so the entry is claimed and then refused. The
        // state has to be Undecodable (a claimed format the decoder refused) rather than Failed
        // (claimed work that went wrong), because Failed reaches the pane's default branch and is
        // titled "Could not be read": a verdict on the user's file about something that is a
        // statement about what this build ships.
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "sprites.arc"));
        CatalogEntryRow row = Assert.Single(vm.Entries);

        // The premise, read back from the row the model built out of the entry's own leading bytes
        // rather than restated, so this cannot pass on a fixture that stopped being a PNG.
        Assert.Equal("logo", row.Name);
        Assert.Equal(AssetKind.Image, row.Format.Kind);
        Assert.Equal("PNG image", row.Format.Name);

        await vm.SelectEntryAsync(row);

        Assert.Equal(PreviewResultKind.Undecodable, vm.Preview.Kind);
        Assert.Null(vm.Preview.Png);
        Assert.Null(vm.Preview.Width);
        Assert.Null(vm.Preview.Height);
        // The title names this build rather than the file, and it is a different string from the one
        // Failed gets - so a provider that reported the wrong state would fail here even with the
        // same Detail underneath.
        Assert.Equal("This build cannot read these bytes", vm.Preview.Title);
        Assert.NotEqual("Could not be read", vm.Preview.Title);
        // The provider's own words, verbatim: the pane carries a diagnosis rather than inventing one.
        Assert.NotNull(vm.Preview.Detail);
        Assert.Equal(vm.Preview.Detail, vm.Preview.Message);
        Assert.Contains("a bitmap and an 8-bit greyscale Targa", vm.Preview.Detail, StringComparison.Ordinal);
        // And the status line says the same thing the pane says, not a different version of it.
        Assert.Contains("this build cannot read these bytes", vm.Status, StringComparison.Ordinal);
        foreach (string shown in new[] { vm.Preview.Title, vm.Preview.Message, vm.Status })
        {
            Assert.DoesNotContain("error", shown, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("invalid", shown, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("corrupt", shown, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("damaged", shown, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TheFourOutcomesAreFourTitlesSoNoTwoStatesReadTheSame()
    {
        // The pane's own rule is that a state the tool is in is not an error the user caused, and it
        // is only checkable if the four states say four different things: a reader who saw the same
        // title for "nothing claims this format" and "this build cannot read these bytes" would have
        // no way to tell them apart. Asserted as distinct titles rather than as four literals so the
        // wording stays free to improve, and the fourth case is Failed - which is now only reachable
        // when claimed work actually went wrong, since the unrecognised-bytes case moved to
        // Undecodable.
        var pane = new PreviewPane();
        var format = new AssetFormat(AssetKind.Image, "PNG image", null);
        var titles = new List<string>();

        foreach (PreviewResultKind kind in Enum.GetValues<PreviewResultKind>())
        {
            var result = kind switch
            {
                PreviewResultKind.Ready => new PreviewResult(kind, PngWriter.Encode(1, 1, [1, 2, 3, 255]), 1, 1, null),
                PreviewResultKind.Unsupported => new PreviewResult(kind, null, null, null, null),
                _ => new PreviewResult(kind, null, null, null, "the reason under test"),
            };
            pane.Show(result, format);
            Assert.Equal(kind, pane.Kind);
            Assert.NotEmpty(pane.Title);
            Assert.NotEmpty(pane.Message);
            titles.Add(pane.Title);
        }

        Assert.Equal(titles.Count, titles.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task AnEntryWhoseArchiveCannotBeOpenedIsReportedFailedRatherThanThrowing()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        // Gone between listing and previewing, which is the shape any IO failure takes here: the
        // payload cannot be read, so the pane says so and the listing survives.
        File.Delete(Path.Combine(_data, "textures.arc"));

        await vm.SelectEntryAsync(Assert.Single(vm.Entries, r => r.Name == "tex_ok"));

        Assert.Equal(PreviewResultKind.Failed, vm.Preview.Kind);
        Assert.Null(vm.Preview.Png);
        Assert.NotNull(vm.Preview.Detail);
        Assert.Equal(vm.Preview.Detail, vm.Preview.Message);
        Assert.Contains("textures.arc", vm.Preview.Message!, StringComparison.OrdinalIgnoreCase);
        // The listing survives, so the user is not thrown back to an empty pane.
        Assert.Single(vm.Entries, r => r.Name == "tex_ok");
    }

    // ---- provider routing ----------------------------------------------------------------------

    [Fact]
    public async Task ProviderRoutingSendsATexturesOwnBytesAndNameAndNothingForAScript()
    {
        var provider = new RecordingProvider();
        using var vm = new CatalogViewModel(providerFactory: _ => provider);
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        await vm.SelectEntryAsync(Assert.Single(vm.Entries, r => r.Name == "tex_ok"));
        await vm.SelectNodeAsync(Leaf(vm, "scripts.arc"));
        await vm.SelectEntryAsync(Assert.Single(vm.Entries, r => r.Name == "m01a_ambi_sound"));

        var loaded = Assert.Single(provider.Loaded);
        Assert.Equal("tex_ok", loaded.Name);
        Assert.Equal(AssetKind.Texture, loaded.Format.Kind);
        // The bytes are the entry's own payload, not a probe of it: the whole texture is what the
        // provider needs, and a request carrying only the leading probe bytes would decode to
        // nothing. Asserting the whole buffer is what tells those two apart.
        Assert.Equal(Texture("meet"), loaded.Bytes);

        // And nothing reached the provider for the script: its kind was asked about, the answer was
        // no, and the request list still holds one entry rather than two.
        Assert.Contains(AssetKind.Script, provider.CanPreviewKinds);
        Assert.Single(provider.Loaded);
    }

    // ---- the stale-decode race -----------------------------------------------------------------

    [Fact]
    public async Task TheNewerSelectionStaysShownWhenTheOlderDecodeFinishesLast()
    {
        // A's decode is parked on a gate and released only after B has been shown, so the completion
        // order is the wrong way round on purpose. The provider ignores its token: the generation
        // counter is what has to hold here, and a cancel alone cannot stop work that never checks.
        // A and B differ in the size of the PNG they return, so "A's result won" is not the same
        // assertion as "B's result is missing".
        var provider = new GatedProvider("tex_ok");
        using var vm = new CatalogViewModel(providerFactory: _ => provider);
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));

        Task older = vm.SelectEntryAsync(Assert.Single(vm.Entries, r => r.Name == "tex_ok"));
        await provider.Parked;                                   // A is inside the provider, waiting
        await vm.SelectEntryAsync(Assert.Single(vm.Entries, r => r.Name == "tex_cut"));
        Assert.Equal(1, vm.Preview.Width);                        // B's 1x1 is shown

        provider.Release();                                      // A now finishes, last
        await older;

        // Without the generation guard this is 2, A's edge, and the assertion below fails on its own.
        Assert.Equal(PreviewResultKind.Ready, vm.Preview.Kind);
        Assert.Equal(1, vm.Preview.Width);
    }

    // ---- cancellation --------------------------------------------------------------------------

    [Fact]
    public async Task ACancelledLoadNeverRunsTheDiscoveryAndLeavesNoTree()
    {
        bool ran = false;
        using var vm = new CatalogViewModel(discover: _ => { ran = true; return GameDataCatalog.Discover(_data); });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await vm.LoadDataDirectoryAsync(_root, cancellation.Token);

        // Task.Run hands an already-cancelled token a work item the scheduler drops, so the
        // discovery is never entered. Asserting that it ran would be the weaker claim.
        Assert.False(ran);
        Assert.Empty(vm.Roots);
        Assert.Contains("Cancelled", vm.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALoadCancelledAfterTheDiscoveryFinishedStillLeavesNoHalfBuiltTree()
    {
        // The discovery ignores its token and returns a complete list of seven discoveries - the
        // hardest case, because a whole tree is in hand and publishing it would be one line.
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        using var vm = new CatalogViewModel(discover: _ =>
        {
            entered.SetResult();
            release.Task.GetAwaiter().GetResult();
            return GameDataCatalog.Discover(_data);
        });
        using var cancellation = new CancellationTokenSource();

        Task load = vm.LoadDataDirectoryAsync(_root, cancellation.Token);
        await entered.Task;
        cancellation.Cancel();
        release.SetResult();
        await load;

        Assert.Empty(vm.Roots);
        Assert.Empty(vm.Entries);
        Assert.Null(vm.SelectedNode);
        Assert.Contains("Cancelled", vm.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALoadSupersededByANewerOneLeavesTheNewerTreeAndNotTheOlder()
    {
        // Two loads on one view model: the first stalls, the second returns a single discovery. They
        // are told apart by what they publish rather than by when they finish, so an older load that
        // published after the newer one would show up as a seven-root tree instead of a one-root one.
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        int calls = 0;
        using var vm = new CatalogViewModel(discover: _ => Interlocked.Increment(ref calls) == 1
            ? Stall(entered, release)
            : GameDataCatalog.Discover(_data).Take(1).ToArray());

        Task stale = vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await entered.Task;
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);     // the newer load finishes first
        Assert.Single(vm.Roots);
        release.SetResult();
        await stale;

        Assert.Single(vm.Roots);
        Assert.False(vm.IsBusy);

        IReadOnlyList<ArchiveDiscovery> Stall(TaskCompletionSource enteredHere, TaskCompletionSource releaseHere)
        {
            enteredHere.SetResult();
            releaseHere.Task.GetAwaiter().GetResult();
            return GameDataCatalog.Discover(_data);
        }
    }

    // ---- the LRU thumbnail cache --------------------------------------------------------------

    [Fact]
    public async Task TheThumbnailCacheEvictsTheLeastRecentlyUsedEntryAndHasToRequestItAgain()
    {
        // Capacity two, so the third insert forces an eviction. The re-request in the middle is what
        // separates LRU from insertion order: with rows[0] re-used before the third arrives, an
        // evict-oldest cache would drop rows[0] rather than rows[1], and the residency assertion
        // below is what catches that - it fails on its own with the move-to-front removed.
        // Mutated and measured 2026-09-30.
        var provider = new RecordingProvider();
        using var vm = new CatalogViewModel(providerFactory: _ => provider, thumbnailCacheCapacity: 2);
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        CatalogEntryRow[] rows = vm.Entries.ToArray();
        Assert.Equal(3, rows.Length);

        await vm.EnsureThumbnailAsync(rows[0]);
        await vm.EnsureThumbnailAsync(rows[1]);
        Assert.Equal(1, provider.CallsFor(rows[0]));
        Assert.Equal(1, provider.CallsFor(rows[1]));
        Assert.Equal(2, vm.ThumbnailCacheCount);

        await vm.EnsureThumbnailAsync(rows[0]);   // a hit, and it makes rows[0] the most recent
        Assert.Equal(1, provider.CallsFor(rows[0]));
        await vm.EnsureThumbnailAsync(rows[0]);   // still cached, so still no second decode
        Assert.Equal(1, provider.CallsFor(rows[0]));

        await vm.EnsureThumbnailAsync(rows[2]);   // evicts rows[1], the less recently used

        Assert.Equal(2, vm.ThumbnailCacheCount);
        Assert.Equal(1, provider.CallsFor(rows[2]));
        // Residency read directly, so "evicted" is observed rather than inferred from a later count.
        // rows[0] is still held because it was the more recently used, which is the whole difference
        // between this cache and an evict-oldest one.
        Assert.False(vm.IsThumbnailCached(rows[1].Key));
        Assert.True(vm.IsThumbnailCached(rows[0].Key));

        await vm.EnsureThumbnailAsync(rows[1]);        // so it has to be decoded again
        Assert.Equal(2, provider.CallsFor(rows[1]));
        Assert.Equal(1, provider.CallsFor(rows[0]));   // and rows[0] was never dropped
    }

    [Fact]
    public async Task TheThumbnailCacheNeverHoldsMoreThanItsCapacityAndHandsBackTheProvidersOwnBytes()
    {
        var provider = new RecordingProvider();
        using var vm = new CatalogViewModel(providerFactory: _ => provider, thumbnailCacheCapacity: 1);
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        CatalogEntryRow first = vm.Entries[0];
        CatalogEntryRow second = vm.Entries[1];

        byte[]? got = await vm.EnsureThumbnailAsync(first);

        Assert.Equal(1, vm.ThumbnailCacheCount);
        // What the row carries is exactly what the provider returned: the model holds bytes and
        // never a decoded image, and it does not re-encode them either.
        Assert.Same(provider.PngFor(first), got);
        Assert.Same(provider.PngFor(first), first.Thumbnail);

        await vm.EnsureThumbnailAsync(second);
        Assert.Equal(1, vm.ThumbnailCacheCount);

        await vm.EnsureThumbnailAsync(first);       // evicted, so decoded a second time
        Assert.Equal(2, provider.CallsFor(first));
    }

    [Fact]
    public async Task ChangingTheBoundEmptiesTheCacheBecauseItsBytesWereEncodedAtTheOldOne()
    {
        // A cache keyed on (archive, entryName, offset) cannot tell a thumbnail from a full-size
        // encode, so raising the bound with the cache intact would keep serving the small PNGs.
        var provider = new RecordingProvider();
        using var vm = new CatalogViewModel(providerFactory: _ => provider);
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        CatalogEntryRow row = vm.Entries[0];
        await vm.EnsureThumbnailAsync(row);
        Assert.Equal(1, vm.ThumbnailCacheCount);
        Assert.Equal(TexturePreviewProvider.FullSizeEdge, vm.MaxEdge);

        vm.MaxEdge = TexturePreviewProvider.ThumbnailEdge;

        Assert.Equal(0, vm.ThumbnailCacheCount);
        Assert.Equal(TexturePreviewProvider.ThumbnailEdge, vm.MaxEdge);
        await vm.EnsureThumbnailAsync(row);
        Assert.Equal(2, provider.CallsFor(row));
        // The row's own thumbnail is the newly encoded one, not the one it was holding.
        Assert.Same(provider.PngFor(row), row.Thumbnail);
    }

    [Fact]
    public async Task AThumbnailStillDecodingWhenTheBoundChangesIsNeitherCachedNorServedAfterwards()
    {
        // The same fact as the case above, for the case above's version could not see: that one awaited
        // the first decode before changing the bound, so there was nothing in flight. A decode that is
        // still running was handed the provider built for the old bound, and its result is stale the
        // moment the cache is emptied - so the change has to move an epoch, empty the in-flight map so
        // the next caller starts a fresh decode rather than joining the stale one, and refuse the late
        // result on both the paths that would otherwise publish it.
        var provider = new GatedThumbnailsProvider("tex_ok");
        using var vm = new CatalogViewModel(providerFactory: _ => provider);
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        CatalogEntryRow[] rows = vm.Entries.ToArray();

        // A second entry's thumbnail is cached first, so the clear below has something to remove and
        // the count is evidence rather than a foregone zero.
        await vm.EnsureThumbnailAsync(rows[1]);
        Assert.Equal(1, vm.ThumbnailCacheCount);

        Task<byte[]?> inFlight = vm.EnsureThumbnailAsync(rows[0]);
        await provider.Parked;                                    // the stale-bound decode is inside the provider

        vm.MaxEdge = TexturePreviewProvider.ThumbnailEdge;
        Assert.Equal(0, vm.ThumbnailCacheCount);

        // Asked again without waiting for the parked decode. A cache that still had it in its
        // in-flight map would answer from it and this would never complete, so the wait is bounded -
        // and completing at all is part of what is being asserted.
        Task<byte[]?> current = vm.EnsureThumbnailAsync(rows[0]);
        await Task.WhenAny(current, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.True(current.IsCompleted, "The caller after the clear waited on the decode already in flight rather than starting its own.");

        byte[]? fresh = await current;
        provider.Release();                                       // the old-bound decode finishes, last
        byte[]? stale = await inFlight;

        // Three decodes: the warm-up above, the parked one, and this one. Two would mean the in-flight
        // map survived the clear and the caller after it was handed the parked decode's bytes.
        Assert.Equal(3, provider.Calls);
        Assert.NotNull(fresh);
        // The late result is refused by all three of the writers that would otherwise publish it: it
        // is not in the cache, it is not on the row, and it is not what the caller is handed back.
        // The method's return value is under the same epoch guard as the other two, so a public
        // method cannot serve bytes the model has already decided are stale.
        Assert.Null(stale);
        Assert.Equal(1, vm.ThumbnailCacheCount);
        Assert.Same(fresh, rows[0].Thumbnail);
        Assert.Same(fresh, await vm.EnsureThumbnailAsync(rows[0]));
    }

    // ---- the standalone .arc files -------------------------------------------------------------

    [Fact]
    public async Task AStandaloneImageIsPreviewedFromTheFileOnDiskBecauseItHasNoArchiveEntry()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);

        // Replaced after the catalog was read, with a different image. If the bytes came from a
        // discovery record or an open archive, the pane would still be showing 8x8.
        File.WriteAllBytes(Path.Combine(_data, "brush.arc"), Bitmap(4, 4));

        await vm.SelectNodeAsync(Leaf(vm, "brush.arc"));

        Assert.Empty(vm.Entries);          // there is no entry list to show
        Assert.Equal(PreviewResultKind.Ready, vm.Preview.Kind);
        Assert.Equal((4, 4), (vm.Preview.Width, vm.Preview.Height));
    }

    // ---- matching an entry to its position ------------------------------------------------------

    [Fact]
    public async Task EveryEntryResolvesToItsOwnBytesWhateverOrderTheArchiveHoldsThemIn()
    {
        // The index the cached table is looked up through has to answer exactly what the linear scan
        // it replaced answered, and the only way to see that is end to end with payloads that can be
        // told apart. The shared textures.arc fixture cannot do it: its three entries are all 8x8 and
        // differ only in the name inside the header, so the pixels are identical and a lookup that
        // answered with the wrong entry's bytes would go unnoticed. This writes its own archive of
        // three sizes instead. xUnit builds this class - and so rebuilds the folder - per fact, so
        // adding a file here cannot reach the facts that count the six other archives.
        WriteArchive("sizes.arc",
            ("tiny", TxflCodec.EncodeDxt1(Ramp(4, 4), 4, 4, "tiny")),
            ("mid", TxflCodec.EncodeDxt1(Ramp(8, 8), 8, 8, "mid")),
            ("large", TxflCodec.EncodeDxt1(Ramp(16, 16), 16, 16, "large")));
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "sizes.arc"));
        CatalogEntryRow[] rows = vm.Entries.ToArray();
        Assert.Equal(3, rows.Length);

        foreach (CatalogEntryRow row in rows)
        {
            byte[]? png = await vm.EnsureThumbnailAsync(row);

            Assert.NotNull(png);
            // Read back out of the PNG the provider produced, so the assertion is about the bytes
            // the row was served rather than about the model agreeing with itself. A lookup that
            // answered with another entry's ArcEntry would decode a different width, which is the
            // failure the name-only match this replaced used to make silently.
            var (width, height, _) = PreviewPng.Read(png!);
            Assert.Equal(EdgeFor(row.Name), width);
            Assert.Equal(EdgeFor(row.Name), height);
            Assert.Same(png, row.Thumbnail);
        }

        static int EdgeFor(string name) => name switch
        {
            "tiny" => 4,
            "mid" => 8,
            "large" => 16,
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Not an entry of sizes.arc."),
        };
    }

    [Fact]
    public async Task AStaleOffsetIsReportedRatherThanQuietlyServingAnotherEntrysBytes()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        CatalogEntryRow row = Assert.Single(vm.Entries, r => r.Name == "tex_ok");
        long staleOffset = row.Entry.PayloadOffset;

        // The same three names with different payloads, in a different order, so the entry called
        // tex_ok now sits at a different offset and holds a different texture. This is the shape of an
        // archive rewritten between the catalog's read and the browser's: the row carries the old
        // table, and the reader reads the new one.
        WriteArchive("textures.arc",
            ("tex_third", Texture("third")),
            ("tex_ok", Texture("other")),
            ("tex_cut", Texture("cut")));

        // Measured rather than assumed, because a writer that laid the two archives out identically
        // would make everything below pass without testing the match at all.
        using (FileStream stream = File.OpenRead(Path.Combine(_data, "textures.arc")))
        {
            ArcArchive onDisk = new ArcArchiveReader(stream).Read("textures.arc");
            Assert.NotEqual(staleOffset, Assert.Single(onDisk.Entries, e => e.Name == "tex_ok").Offset);
        }

        await vm.SelectEntryAsync(row);

        // Matched on the name alone this is a Ready showing another texture's pixels under tex_ok's
        // name - the failure is a wrong answer, not a missing one. Matched on the name and the offset
        // the row is Failed, says which offset it looked for, and the listing survives.
        Assert.Equal(PreviewResultKind.Failed, vm.Preview.Kind);
        Assert.Null(vm.Preview.Png);
        Assert.Equal($"textures.arc no longer holds an entry named 'tex_ok' at offset 0x{staleOffset:X}.", vm.Preview.Detail);
        Assert.Equal(3, vm.Entries.Count);
    }

    // ---- the thumbnail grid is banded ----------------------------------------------------------

    [Fact]
    public async Task TheThumbnailGridIsBandsOfCardsSoItsItemCountTracksTheScreenNotTheArchive()
    {
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        Assert.Equal(3, vm.Entries.Count);

        // One card per band until the window measures the grid, and then as many as fit across it.
        // What this pins is the shape the grid is given: items are bands, so a VirtualizingStackPanel
        // recycles them and the number of realised cards is a function of the viewport rather than
        // of the archive. A grid given one item per entry would satisfy nothing here.
        Assert.Equal(1, vm.CardsPerRow);
        Assert.Equal(3, vm.ThumbnailBands.Count);
        Assert.Equal(["tex_ok"], vm.ThumbnailBands[0].Cells.Select(cell => cell.Name).ToArray());

        vm.CardsPerRow = 2;

        // Two bands, in entry order, the last one short - and the cells are the very rows the details
        // list holds, so banding costs an array of references and not a second copy of any entry.
        Assert.Equal(2, vm.ThumbnailBands.Count);
        Assert.Equal(["tex_ok", "tex_cut"], vm.ThumbnailBands[0].Cells.Select(cell => cell.Name).ToArray());
        Assert.Equal(["tex_third"], vm.ThumbnailBands[1].Cells.Select(cell => cell.Name).ToArray());
        Assert.Same(vm.Entries[0], vm.ThumbnailBands[0].Cells[0]);

        // Wider than the entry list is one band, not a set of empty ones.
        vm.CardsPerRow = 10;
        Assert.Equal(vm.Entries.ToArray(), vm.ThumbnailBands[0].Cells.ToArray());

        // A width of zero cannot mean zero cards, or the grid would have nothing to show at all
        // before its first layout pass.
        vm.CardsPerRow = 0;
        Assert.Equal(1, vm.CardsPerRow);

        // And listing another archive cuts the new entries, not the ones just replaced.
        await vm.SelectNodeAsync(Leaf(vm, "fonts.arc"));
        Assert.Equal(2, vm.ThumbnailBands.Count);
        Assert.Equal(["systemfont"], vm.ThumbnailBands[0].Cells.Select(cell => cell.Name).ToArray());
        Assert.Equal(["pitfall_harry"], vm.ThumbnailBands[1].Cells.Select(cell => cell.Name).ToArray());
    }

    [Fact]
    public async Task TheRangeOfTheBandsTheGridHasBuiltIsExactlyTheEntriesOfThoseBands()
    {
        // The window asks for a range rather than for a band because a request covers whatever the
        // panel has built, and the answer has to be the cells of those bands and no others: a range
        // that started one band early would decode rows nobody can see, and one that stopped one
        // band short would leave a grey row. The bands here are the model's own, so the arithmetic in
        // ThumbnailBandLayout is checked against the banding it is paired with rather than against a
        // second implementation of it.
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        Assert.Equal(3, vm.Entries.Count);

        foreach (int cardsPerRow in new[] { 1, 2, 3, 4 })
        {
            vm.CardsPerRow = cardsPerRow;
            IReadOnlyList<ThumbnailBand> bands = vm.ThumbnailBands;

            for (int first = 0; first < bands.Count; first++)
                for (int last = first; last < bands.Count; last++)
                {
                    (int rangeFirst, int rangeCount) = ThumbnailBandLayout.RangeOfRealisedBands(first, last, cardsPerRow, vm.Entries.Count);

                    Assert.Equal(
                        bands.Skip(first).Take(last - first + 1).SelectMany(band => band.Cells).ToArray(),
                        vm.Entries.Skip(rangeFirst).Take(rangeCount).ToArray());
                    // Never past the end, whatever the pair of indices.
                    Assert.InRange(rangeFirst, 0, vm.Entries.Count - 1);
                    Assert.InRange(rangeCount, 1, vm.Entries.Count - rangeFirst);
                }
        }
    }

    // ---- the two things a grid cell's caption can be saying -------------------------------------

    [Fact]
    public async Task AGridCellSaysNoPreviewOnlyOnceTheModelHasEstablishedThereWillBeNone()
    {
        // "Degrade honestly" was bent here for convenience: the caption read "no preview" whenever
        // the bytes had not arrived, so a texture whose decode was in flight said the same thing as
        // an entry nothing will ever render. The two are separated without a new bound property -
        // ThumbnailPlaceholder is still the only name the XAML binds, and the model tells the row
        // which of the two it is when it declines.
        var provider = new GatedThumbnailsProvider("tex_ok");
        using var vm = new CatalogViewModel(providerFactory: _ => provider);
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);

        // Nothing has been asked of either row yet, so neither cell has been told anything and
        // neither makes a claim.
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));
        CatalogEntryRow pending = Assert.Single(vm.Entries, r => r.Name == "tex_ok");
        await vm.SelectNodeAsync(Leaf(vm, "scripts.arc"));
        CatalogEntryRow unclaimed = Assert.Single(vm.Entries);

        Assert.Equal("", pending.ThumbnailPlaceholder);
        Assert.Equal("", unclaimed.ThumbnailPlaceholder);

        // Asked about the unclaimable one: the model knows no provider claims a script payload, so
        // this cell now says so - and says something the pending cell does not. The notification is
        // asserted with it, because the XAML binds the caption to one name and a OneWay binding
        // re-reads only when that name is raised: a caption that changed silently would leave the
        // cell showing whatever it was first given.
        var captions = new List<string?>();
        unclaimed.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(CatalogEntryRow.ThumbnailPlaceholder))
                captions.Add(unclaimed.ThumbnailPlaceholder);
        };

        await vm.EnsureThumbnailAsync(unclaimed);

        Assert.Equal("no preview", unclaimed.ThumbnailPlaceholder);
        Assert.Equal(["no preview"], captions);
        // Asked a second time, because the grid asks for a row every time it scrolls back into view
        // and 14,619 of the 16,322 entries are declined on every one of those asks. Nothing changed,
        // so nothing is raised.
        await vm.EnsureThumbnailAsync(unclaimed);

        Assert.Equal(["no preview"], captions);
        Assert.Equal("", pending.ThumbnailPlaceholder);
        Assert.NotEqual(pending.ThumbnailPlaceholder, unclaimed.ThumbnailPlaceholder);

        // Asked about the texture, whose decode is parked inside the provider: the cell is being
        // worked on, so it still makes no claim about whether a thumbnail will arrive.
        Task<byte[]?> decode = vm.EnsureThumbnailAsync(pending);
        await provider.Parked;
        await Task.WhenAny(decode, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        Assert.Null(pending.Thumbnail);
        Assert.Equal("", pending.ThumbnailPlaceholder);

        provider.Release();
        Assert.NotNull(await decode);

        // And once the bytes land the caption is empty again, whichever way it got there.
        Assert.NotNull(pending.Thumbnail);
        Assert.Equal("", pending.ThumbnailPlaceholder);
    }

    // ---- the Avalonia-free boundary ------------------------------------------------------------


    [Fact]
    public void NoModelTypeDerivesFromAvaloniaOrExposesAnAvaloniaType()
    {
        Type[] model = [typeof(CatalogViewModel), typeof(CatalogTreeNode), typeof(CatalogEntryRow), typeof(PreviewPane), typeof(ThumbnailKey), typeof(ThumbnailBand)];

        foreach (Type type in model)
        {
            Assert.False(typeof(Avalonia.AvaloniaObject).IsAssignableFrom(type), $"{type.Name} derives from an Avalonia type.");
            // NonPublic included, because a private Bitmap field is the shape this constraint exists
            // to forbid and a public-only scan would not see it.
            foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                foreach (Type referenced in Referenced(member))
                    Assert.False(referenced.Namespace?.StartsWith("Avalonia", StringComparison.Ordinal) ?? false,
                        $"{type.Name}.{member.Name} exposes {referenced.FullName}, which is an Avalonia type.");
            }
        }

        static IEnumerable<Type> Referenced(MemberInfo member)
        {
            switch (member)
            {
                case PropertyInfo property:
                    return Flatten(property.PropertyType);
                case FieldInfo field:
                    return Flatten(field.FieldType);
                case MethodInfo method:
                    return method.ReturnType == typeof(void)
                        ? []
                        : Flatten(method.ReturnType).Concat(method.GetParameters().SelectMany(p => Flatten(p.ParameterType)));
                default:
                    return [];
            }

            static IEnumerable<Type> Flatten(Type type)
            {
                foreach (Type argument in type.IsGenericType ? type.GetGenericArguments() : [])
                    foreach (Type nested in Flatten(argument))
                        yield return nested;
                yield return type;
            }
        }
    }

    [Fact]
    public void TheDrawableImageIsHeldByPreviewImageAndByNothingElseInTheApp()
    {
        // The ownership half of the constraint, so that there is exactly one place a dispose call has
        // to be and it is not somewhere the model reaches. Without a platform,
        // Avalonia.Media.Imaging.Bitmap cannot be constructed - its constructor throws
        // InvalidOperationException("Unable to locate 'Avalonia.Platform.IPlatformRenderInterface'"),
        // and Avalonia.Headless is not a package this project may take - so what PreviewImage does on
        // every change is exercised through its decoder seam instead, by
        // PreviewImageReleasesTheImageItHeldOnEveryChangeItCanSee and its detach counterpart.
        //
        // The sweep follows IImage, the type PreviewImage.Drawable returns, rather than Bitmap: the
        // seam is a Func<byte[], IDisposable?> and the Bitmap is built inside the default decoder
        // rather than named by a field, so Bitmap alone would find nothing and the sweep would pass
        // vacuously. IImage is the wider net - it covers Bitmap, WriteableBitmap and anything else
        // drawable.
        //
        // There is no exemption, and the reason there does not need to be one is asserted below
        // rather than assumed: the net cannot reach PreviewImage, so excluding it would exclude
        // nothing. If that assertion ever starts failing, the fix is to add the type back to the
        // filter deliberately - the day PreviewImage names a drawable type of its own, that is the
        // day this sweep has a real exemption to make.
        //
        // That day has come. PreviewImage no longer derives from Image - Image.Render is sealed in
        // Avalonia 12, and a transparent picture needs its backdrop drawn in the same pass - and it
        // draws the IImage itself rather than handing one to a base class. So it now names a
        // drawable type, in a public read-only Drawable property the disposal tests assert against,
        // and the sweep finds it. That is the sweep working: one place in the application may hold a
        // decoded image, and it is named here rather than discovered later.
        Assembly app = typeof(CatalogViewModel).Assembly;
        Type[] holders = [.. app.GetTypes()
            .Where(type => !type.IsNested)
            .Where(type => type != typeof(PreviewImage))
            .Where(type => type != typeof(ModelSurfacePreview))
            .Where(DeclaresAnImage)];

        Assert.Empty(holders);

        // Non-vacuous: the predicate is the one the sweep runs, it recognises the types that hold
        // decoded pixels, and it does not recognise every member of every type.
        Assert.True(IsImageType(typeof(Bitmap)));
        Assert.True(IsImageType(typeof(IImage)));
        Assert.False(IsImageType(typeof(byte[])));

        // The one exemption, asserted rather than assumed: the control does name a drawable, and
        // everything else in the application still does not.
        Assert.True(DeclaresAnImage(typeof(PreviewImage)));
        Assert.False(DeclaresAnImage(typeof(CatalogViewModel)));
        Assert.False(DeclaresAnImage(typeof(CatalogEntryRow)));
        Assert.True(DeclaresAnImage(typeof(DrawableHolder)));
        Assert.False(DeclaresAnImage(typeof(SeamOnlyHolder)));

        // The real invariant in one line, and it cannot pass vacuously because the assertion above
        // has already established that the sweep does find PreviewImage: exactly one type in this
        // application names a drawable, and it is the control that draws one. Before the checkerboard
        // that was "nothing does, except a control that reached one only through its seam".
        Assert.Equal(
            new[] { typeof(ModelSurfacePreview), typeof(PreviewImage) }.OrderBy(t => t.Name).ToArray(),
            app.GetTypes().Where(type => !type.IsNested && DeclaresAnImage(type))
                .OrderBy(x => x.Name).ToArray());

        static bool IsImageType(Type type) =>
            type.IsAssignableTo(typeof(IImage))
            || (type.IsGenericType && type.GetGenericArguments().Any(IsImageType));

        static bool DeclaresAnImage(Type type)
        {
            foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                IEnumerable<Type> reachable = member switch
                {
                    PropertyInfo property => [property.PropertyType],
                    FieldInfo field => [field.FieldType],
                    MethodInfo method => method.ReturnType == typeof(void)
                        ? []
                        : [method.ReturnType, .. method.GetParameters().Select(p => p.ParameterType)],
                    _ => [],
                };
                if (reachable.Any(IsImageType))
                    return true;
            }
            return false;
        }
    }

    // ---- PreviewImage, and the release paths it exists for --------------------------------------

    [Fact]
    public void PreviewImageReleasesTheImageItHeldOnEveryChangeItCanSee()
    {
        // The decoder seam, exercised. IImage is a platform-free interface - a size and a Draw - so a
        // counting stand-in is enough to watch what the control does with what it is given, and
        // Bitmap is not: constructing one needs a render interface no headless run has.
        var made = new List<CountingImage>();
        var control = new PreviewImage(_ => Counting(made));
        byte[] first = [1, 2, 3];
        byte[] second = [4, 5, 6];

        control.Png = first;

        // Decoded once and shown, with nothing released: the state between two changes is not a place
        // anything has to be given up.
        Assert.Single(made);
        Assert.Same(made[0], control.Drawable);
        Assert.Equal(0, made[0].Disposals);

        // A new value releases the one it held, and Source has already moved off it by then.
        control.Png = second;
        Assert.Equal(2, made.Count);
        Assert.Equal(1, made[0].Disposals);
        Assert.Same(made[1], control.Drawable);

        // The same bytes again is the virtualized case: a recycled cell is handed what it is already
        // showing, and rebuilding there would churn an image per cell per scroll. So no third decode
        // and, because the image it is showing was never dropped, no disposal either.
        control.Png = second;
        Assert.Equal(2, made.Count);
        Assert.Equal(0, made[1].Disposals);

        // A null replacement is a release as well - the scroll-away case for a row whose thumbnail was
        // never set - and without it the previous image would stay on the control for good.
        control.Png = null;
        Assert.Equal(1, made[1].Disposals);
        Assert.Null(control.Drawable);

        static IDisposable? Counting(List<CountingImage> made)
        {
            var image = new CountingImage();
            made.Add(image);
            return image;
        }
    }

    [Fact]
    public void PreviewImageReleasesItsImageWhenItLeavesTheVisualTreeAndRebuildsItOnTheWayBack()
    {
        var made = new List<CountingImage>();
        var control = new PreviewImage(_ =>
        {
            var image = new CountingImage();
            made.Add(image);
            return image;
        });
        control.Png = [7, 8, 9];
        Assert.Single(made);

        // A virtualized list detaches a cell as it scrolls away, and a detached cell that kept its
        // image would hold decoded pixels for every entry the user had scrolled past. This is the one
        // release path that is not a property change, and it is driven the way the visual tree drives
        // it - OnDetachedFromVisualTree is protected and the control is sealed, so it is invoked
        // rather than reimplemented.
        Detach(control);
        Assert.Equal(1, made[0].Disposals);
        Assert.Null(control.Drawable);

        // The bytes are still this cell's and its row has not changed, so a cell that scrolls back
        // rebuilds from them rather than waiting for a new value to arrive.
        Attach(control);
        Assert.Equal(2, made.Count);
        Assert.Equal(0, made[1].Disposals);
        Assert.Same(made[1], control.Drawable);

        // And the rebuilt one is released in turn, so nothing is left holding pixels for a band that
        // has been realised twice.
        Detach(control);
        Assert.Equal(1, made[1].Disposals);
        Assert.Null(control.Drawable);
    }

    [Fact]
    public void APaneThatShowsAnImageRaisesHasImageSoTheImageControlIsNotLeftCollapsed()
    {
        byte[] png = PngWriter.Encode(2, 2, [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255]);
        var pane = new PreviewPane();
        var raised = new List<string?>();
        pane.PropertyChanged += (_, change) => raised.Add(change.PropertyName);

        Assert.False(pane.HasImage);

        pane.Show(new PreviewResult(PreviewResultKind.Ready, png, 2, 2, null), new AssetFormat(AssetKind.Texture, "TXFL texture", "test"));

        Assert.True(pane.HasImage);
        int afterShow = raised.Count(name => name == nameof(PreviewPane.HasImage));

        pane.Clear();

        Assert.False(pane.HasImage);
        int inTotal = raised.Count(name => name == nameof(PreviewPane.HasImage));

        // The window binds this name to the image control's IsVisible, and a OneWay binding reads its
        // source once at bind time - when nothing is selected, so the control collapses - and again
        // only when the source raises that name again. A pane that computed the property in its getter
        // and never raised it therefore never showed an image at all, which is what a version of this
        // that raised only the eight other names did.
        Assert.True(afterShow >= 1, $"Show raised HasImage {afterShow} time(s).");
        Assert.True(inTotal >= 2, $"Show and Clear between them raised HasImage {inTotal} time(s).");
    }

    // ---- live, read-only -----------------------------------------------------------------------

    [GameFact]
    public async Task TheInstalledDataFolderIsTwentyArchivesSixteenThousandEntriesAndFourNotes()
    {
        var fixture = GameFixture.Discover();
        using var vm = new CatalogViewModel();

        await vm.LoadDataDirectoryAsync(fixture.Root!);

        // Read back from the catalog rather than restated, and each figure asserted at the node
        // that owns it: one node per archive, and the counts on the leaves.
        IReadOnlyList<ArchiveDiscovery> discovered = GameDataCatalog.Discover(GameInstallScanner.ResolveDataDirectory(fixture.Root!));
        var leaves = vm.Roots.SelectMany(root => root.Children).ToArray();
        Assert.Equal(discovered.Count, leaves.Length);
        Assert.Equal(20, leaves.Length);
        Assert.Equal(16_322, vm.TotalEntryCount);
        // Sixteen categories on this install, plus Images for the four files that are not archives.
        // There is no Unreadable node: every null-category discovery here is one of the four.
        Assert.Equal(17, vm.Roots.Count);
        Assert.Equal(4, leaves.Count(l => l.Note is not null));
        Assert.Equal(
            new[] { "Splash.arc", "brush.arc", "damp.arc", "fade.arc" },
            leaves.Where(l => l.Note is not null).Select(l => l.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal("Images", Assert.Single(vm.Roots, r => r.Children.Any(c => c.Note is not null)).Name);
        Assert.Equal("0 entries", Assert.Single(leaves, l => l.Name == "movies.arc").Summary);
        Assert.Equal("1,703 entries", Assert.Single(leaves, l => l.Name == "textures.arc").Summary);
        Assert.Equal("3,584 entries", Assert.Single(leaves, l => l.Name == "scripts.arc").Summary);
    }

    [GameTheory]
    // brush.arc is 64x64 and the two Targa greyscales are 128x128, both inside the bound, so their
    // reported edge is the file's own. Splash.arc is a 512x512 bitmap and the pane is at the
    // thumbnail bound, so its 128 is the encoded PNG's edge - the one case where the two differ,
    // which is why it is written here rather than derived. The format names are the detector's own
    // and are what pins "all four of these preview as images": Targa greyscale is named for eight
    // bits a pixel with no colour map, so the name is the depth.
    [InlineData("brush.arc", 64, 64, "BMP image")]
    [InlineData("damp.arc", 128, 128, "Targa greyscale image")]
    [InlineData("fade.arc", 128, 128, "Targa greyscale image")]
    [InlineData("Splash.arc", 128, 128, "BMP image")]
    public async Task TheInstalledStandaloneImagePreviewsAtThePaneBoundThroughTheCatalog(string name, int width, int height, string formatName)
    {
        var fixture = GameFixture.Discover();
        using var vm = new CatalogViewModel();

        await vm.LoadDataDirectoryAsync(fixture.Root!);
        // The thumbnail bound, which is the mode the grid runs in and the one the cache was sized for.
        vm.Mode = CatalogPaneMode.Thumbnails;
        CatalogTreeNode node = Leaf(vm, name);
        await vm.SelectNodeAsync(node);

        Assert.True(vm.Preview.HasSelection);
        Assert.Equal(PreviewResultKind.Ready, vm.Preview.Kind);
        Assert.Equal((width, height), (vm.Preview.Width, vm.Preview.Height));
        Assert.Empty(vm.Entries);
        // The classification is read back from the node the model built out of the file's own leading
        // bytes, and the pane carries it through rather than inventing a label of its own.
        Assert.Equal(AssetKind.Image, node.Format?.Kind);
        Assert.Equal(formatName, node.Format?.Name);
        Assert.StartsWith(formatName, vm.Preview.Message, StringComparison.Ordinal);
        // The note is still the catalog's own, and the pane shows it as grey text rather than as an
        // error the user caused.
        Assert.NotNull(node.Note);
    }

    [GameFact]
    public async Task TheLargestInstalledArchiveIsBandedSoTheGridHoldsHundredsOfItemsNotThousands()
    {
        // The archive the banding exists for. The count of items the grid is given is what decides how
        // many cards a VirtualizingStackPanel can hold at once, so it is asserted at the size that made
        // the unbanded grid a problem rather than only on a three-entry fixture.
        var fixture = GameFixture.Discover();
        using var vm = new CatalogViewModel();

        await vm.LoadDataDirectoryAsync(fixture.Root!);
        await vm.SelectNodeAsync(Leaf(vm, "scripts.arc"));
        const int cardsPerRow = 6;

        vm.CardsPerRow = cardsPerRow;

        int entries = GameDataCatalog.Discover(GameInstallScanner.ResolveDataDirectory(fixture.Root!))
            .Single(d => d.Archive == "scripts.arc").Entries.Count;
        Assert.Equal(3_584, entries);
        Assert.Equal(entries, vm.Entries.Count);
        // Every entry is in exactly one band, in order, and the bands are the same row objects - so
        // the whole band list for this archive is 3,584 references and no second copy of anything.
        Assert.Equal((entries + cardsPerRow - 1) / cardsPerRow, vm.ThumbnailBands.Count);
        Assert.Equal(entries, vm.ThumbnailBands.Sum(band => band.Cells.Count));
        Assert.Equal(vm.Entries, vm.ThumbnailBands.SelectMany(band => band.Cells).ToArray());
        Assert.True(vm.ThumbnailBands.Count < entries, "Banding did not reduce the number of items.");
    }

    [GameFact]
    public async Task EveryInstalledTextureCategoryEntryThumbnailsInsideTheBound()
    {
        // The whole category at the thumbnail bound, which is the sweep the cache exists for. The
        // per-entry ceiling is the largest thumbnail measured over all 1,703 on 2026-09-30, and the
        // total is the measured total of the same sweep, so a change in the encoder's output shows
        // up here as a different sum rather than as a silent drift.
        //
        // The second constant is what says the bound is load-bearing, and it is the largest, not the
        // mean, that supports it. Measured 2026-09-30 by encoding all 1,703 again at
        // TexturePreviewProvider.FullSizeEdge over the installed game: 69,515,619 bytes in total, a
        // mean of 40,819.5 and a largest of 535,935 (s_tp_watertransition) - 2.4 times the total
        // above and nearly ten times the per-entry ceiling. The mean is what the earlier version of
        // this comment cited, and it is 40,820, which is right and useless here: it sits below the
        // 55,509 ceiling, so it cannot imply that any individual entry exceeds it. One entry nine
        // times over the ceiling is what the ceiling exists to catch, and a mean would have hidden
        // it.
        const int largestMeasuredThumbnailBytes = 55_509;
        const int measuredTotalThumbnailBytes = 28_966_748;
        var fixture = GameFixture.Discover();
        using var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(fixture.Root!);
        vm.Mode = CatalogPaneMode.Thumbnails;
        await vm.SelectNodeAsync(Leaf(vm, "textures.arc"));

        Assert.Equal(1_703, vm.Entries.Count);
        var bytes = new List<int>(vm.Entries.Count);
        foreach (CatalogEntryRow row in vm.Entries)
        {
            byte[]? png = await vm.EnsureThumbnailAsync(row);
            Assert.NotNull(png);
            bytes.Add(png.Length);
            Assert.True(png.Length <= largestMeasuredThumbnailBytes,
                $"{row.Name} thumbnailed to {png.Length:N0} bytes, above the measured ceiling of {largestMeasuredThumbnailBytes:N0}.");
        }

        Assert.Equal(1_703, bytes.Count);
        Assert.Equal(measuredTotalThumbnailBytes, bytes.Sum());
        // The default bound is the design's 2,048, which is why the whole category fits in it.
        Assert.Equal(2_048, vm.ThumbnailCacheCapacity);
    }

    // ---- helpers --------------------------------------------------------------------------------

    private static byte[] Texture(string name) => TxflCodec.EncodeDxt1(Ramp(8, 8), 8, 8, name);

    private static byte[] Bitmap(int width, int height) =>
        BmpWriter.Write24(BmpImage.Create(width, height, Ramp(width, height)));

    private static byte[] Ramp(int width, int height)
    {
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = ((y * width) + x) * 4;
                rgba[i + 0] = (byte)(x * 7 + y * 3);
                rgba[i + 1] = (byte)(x ^ (y * 5));
                rgba[i + 2] = (byte)(x + y);
                rgba[i + 3] = 255;
            }
        return rgba;
    }

    private static string TxflMessage(byte[] file)
    {
        try
        {
            TxflCodec.Decode(file);
        }
        catch (TxflException error)
        {
            return error.Message;
        }
        throw new InvalidOperationException("The fixture decodes, so there is no message to compare against.");
    }

    private void WriteArchive(string name, params (string Name, byte[] Payload)[] items)
    {
        var entries = items.Select(x => new ArcWriteEntry(x.Name, x.Payload.Length, 0, 0)).ToArray();
        using var destination = File.Create(Path.Combine(_data, name));
        ArcArchiveWriter.Write(destination, entries, blockSize: 1,
            entryName => new MemoryStream(items.Single(x => x.Name == entryName).Payload, writable: false));
    }

    private static CatalogTreeNode Leaf(CatalogViewModel vm, string name) =>
        vm.Roots.SelectMany(root => root.Children).Single(leaf => leaf.Name == name);

    // Records what it was asked about and what it was asked to decode, and answers every decode with
    // a 1x1 PNG. Routing is asserted on the request rather than on the pane's wording.
    private sealed class RecordingProvider : IPreviewProvider
    {
        private readonly Dictionary<string, int> _calls = [];
        private readonly Dictionary<string, byte[]> _pngs = [];

        public List<AssetKind> CanPreviewKinds { get; } = [];

        public List<(string Name, AssetFormat Format, byte[] Bytes)> Loaded { get; } = [];

        public bool CanPreview(AssetFormat format)
        {
            CanPreviewKinds.Add(format.Kind);
            return format.Kind is AssetKind.Texture or AssetKind.Image;
        }

        public Task<PreviewResult> LoadAsync(PreviewRequest request, CancellationToken cancellationToken)
        {
            Loaded.Add((request.Name, request.Format, request.Bytes.ToArray()));
            _calls[request.Name] = _calls.GetValueOrDefault(request.Name) + 1;
            byte[] png = PngWriter.Encode(1, 1, [1, 2, 3, 255]);
            _pngs[request.Name] = png;
            return Task.FromResult(new PreviewResult(PreviewResultKind.Ready, png, 1, 1, null));
        }

        public int CallsFor(CatalogEntryRow row) => _calls.GetValueOrDefault(row.Key.EntryName);

        public byte[] PngFor(CatalogEntryRow row) => _pngs[row.Key.EntryName];
    }

    private sealed class StubProvider(PreviewResult result) : IPreviewProvider
    {
        public bool CanPreview(AssetFormat format) => true;

        public Task<PreviewResult> LoadAsync(PreviewRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(result);
    }

    // Parks the one named request and releases it only when told to, so a test can finish two
    // previews in the opposite order to the one it asked for. The two outcomes differ in size, so
    // the result on show identifies which decode produced it.
    private sealed class GatedProvider(string parkedName) : IPreviewProvider
    {
        private readonly TaskCompletionSource _parked = new();
        private readonly TaskCompletionSource _gate = new();

        public Task Parked => _parked.Task;

        public bool CanPreview(AssetFormat format) => true;

        public Task<PreviewResult> LoadAsync(PreviewRequest request, CancellationToken cancellationToken)
        {
            bool parked = string.Equals(request.Name, parkedName, StringComparison.Ordinal);
            if (!parked)
                return Task.FromResult(new PreviewResult(PreviewResultKind.Ready, PngWriter.Encode(1, 1, [1, 2, 3, 255]), 1, 1, null));

            _parked.SetResult();
            // The token is deliberately never consulted, so only the generation counter can stop a
            // stale result from being published.
            return _gate.Task.ContinueWith(
                _ => new PreviewResult(PreviewResultKind.Ready,
                    PngWriter.Encode(2, 2, [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255]), 2, 2, null),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        public void Release() => _gate.SetResult();
    }

    // Parks the first decode of one named entry and releases it only when told to, so a test can
    // finish a thumbnail after the work it belongs to has been superseded. Every other decode, and
    // every later decode of that same name, answers at once with a PNG one pixel wider than the last,
    // so the two decodes' bytes are told apart by the arrays themselves rather than by a counter. The
    // token is never consulted, so the only thing that can stop the parked decode's bytes reaching the
    // cache is the model refusing them.
    private sealed class GatedThumbnailsProvider(string parkedName) : IPreviewProvider
    {
        private static readonly byte[] Ramp = [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255];
        private readonly TaskCompletionSource _parked = new();
        private readonly TaskCompletionSource _gate = new();
        private int _calls;
        private int _parkedOnce;

        public Task Parked => _parked.Task;

        public int Calls => Volatile.Read(ref _calls);

        public bool CanPreview(AssetFormat format) => format.Kind is AssetKind.Texture or AssetKind.Image;

        public Task<PreviewResult> LoadAsync(PreviewRequest request, CancellationToken cancellationToken)
        {
            int call = Interlocked.Increment(ref _calls);
            if (!string.Equals(request.Name, parkedName, StringComparison.Ordinal) || Interlocked.Exchange(ref _parkedOnce, 1) != 0)
                return Task.FromResult(Ready(call));

            _parked.SetResult();
            return _gate.Task.ContinueWith(
                _ => Ready(call),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        public void Release() => _gate.SetResult();

        private static PreviewResult Ready(int call) => new(PreviewResultKind.Ready, PngWriter.Encode(call, 1, Ramp.AsSpan(0, call * 4)), call, 1, null);
    }

    // A drawable image that counts its own disposal. IImage is a size and a Draw, so this needs no
    // render interface and no platform - which is the whole reason PreviewImage takes its decoder as
    // an argument.
    private sealed class CountingImage : IImage, IDisposable
    {
        public int Disposals { get; private set; }

        public Size Size => new(8, 8);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect) =>
            throw new NotSupportedException("Nothing is drawn in a test.");

        public void Dispose() => Disposals++;
    }

    // The two shapes the ownership sweep has to tell apart, so that it can be shown to do so rather
    // than asserted to: one holds a drawable by naming its type, the other can only ever produce one
    // through a delegate, which is the shape PreviewImage's decoder seam gives it.
    private sealed class DrawableHolder
    {
        public CountingImage? Held { get; set; }
    }

    private sealed class SeamOnlyHolder
    {
        public Func<byte[], IDisposable?> Decode { get; } = _ => new CountingImage();

        public byte[]? Held { get; set; }
    }

    // A VisualTreeAttachmentEventArgs cannot be built the ordinary way here: its constructor needs an
    // IPresentationSource, and that interface carries a member Avalonia marks as not implementable by
    // user code. So the object is made without running its constructor and the one property the base
    // implementation reads is set on it. If a future Avalonia changes either, this fails loudly rather
    // than passing on a detach that never happened.
    private static void Detach(PreviewImage control) => InvokeLifecycle(control, "OnDetachedFromVisualTree");

    private static void Attach(PreviewImage control) => InvokeLifecycle(control, "OnAttachedToVisualTree");

    private static void InvokeLifecycle(PreviewImage control, string method)
    {
        var treeArgs = (VisualTreeAttachmentEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(VisualTreeAttachmentEventArgs));
        typeof(VisualTreeAttachmentEventArgs)
            .GetProperty("RootVisual", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .SetValue(treeArgs, new Border());
        typeof(PreviewImage)
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(control, [treeArgs]);
    }
}
