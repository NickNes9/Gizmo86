using System.Reflection;
using Avalonia.Media.Imaging;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Images;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Tests.Previews;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;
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

        WriteArchive("fonts.arc", ("systemfont", [9, 8, 7, 6]), ("pitfall_harry", [1, 1, 1]));

        // A zero-length file parses as an archive with no entries, which is the shape movies.arc
        // has on the installed game: readable, empty, and carrying no note.
        File.WriteAllBytes(Path.Combine(_data, "movies.arc"), []);

        // An .arc file that is not an archive and is not one of the game's four standalone images,
        // so the catalog gives it a note and no category.
        File.WriteAllBytes(Path.Combine(_data, "garbage.arc"), [1, 2, 3, 4, 5, 6, 7, 8]);

        // brush.arc is one of the four files the game ships behind an .arc name without being one.
        File.WriteAllBytes(Path.Combine(_data, "brush.arc"), Bitmap(8, 8));
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    // ---- one node per archive, with the right counts ------------------------------------------

    [Fact]
    public async Task LoadingADataFolderProducesOneNodePerArchiveUnderACategoryNode()
    {
        using var vm = new CatalogViewModel();

        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);

        // Six .arc files were written, so six leaves whatever happened to any of them.
        var leaves = vm.Roots.SelectMany(root => root.Children).ToArray();
        Assert.Equal(6, leaves.Length);
        Assert.Equal(
            new[] { "brush.arc", "fonts.arc", "garbage.arc", "movies.arc", "scripts.arc", "textures.arc" },
            leaves.Select(leaf => leaf.Name).Order(StringComparer.Ordinal).ToArray());
        // One node per distinct category, plus one for the four-file group and one for the file that
        // is neither. The names are the ones the assertions below read, so a tree that lost its
        // grouping fails rather than quietly matching.
        Assert.Equal(
            new[] { "Fonts", "Images", "Movies", "Scripts", "Textures", "Unreadable" },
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
    public async Task AFormatNoProviderClaimsIsReportedWithoutTheEntryBeingReadAtAll()
    {
        // Two things at once: the script entry really is Unsupported, and it got there without a
        // decode - the model asks CanPreview first, so a payload it cannot render is never read.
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
        // The discovery ignores its token and returns a complete list of six discoveries - the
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
        // published after the newer one would show up as a six-root tree instead of a one-root one.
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

    [Fact]
    public void TheStandaloneFileCacheKeyCannotCollideWithAnArchiveEntrys()
    {
        // The collision the sentinel exists to prevent: a real entry at offset 0 in an archive that
        // carries the same name as one of the four files. Both keys are built here rather than looked
        // up, so this fails if either factory stops using the offset.
        var entry = new AssetCatalogEntry("Images", "brush.arc", "brush.arc", 0, 12, 0, 0);

        ThumbnailKey fromEntry = ThumbnailKey.ForEntry(entry);
        ThumbnailKey fromFile = ThumbnailKey.ForStandaloneFile("brush.arc");

        Assert.NotEqual(fromEntry, fromFile);
        Assert.Equal(0, fromEntry.Offset);
        Assert.Equal(-1, fromFile.Offset);
        // It is the offset alone that separates them: same archive, same name, one field apart.
        Assert.Equal(fromEntry with { Offset = fromFile.Offset }, fromFile);
    }

    // ---- the Avalonia-free boundary ------------------------------------------------------------

    [Fact]
    public void NoModelTypeDerivesFromAvaloniaOrExposesAnAvaloniaType()
    {
        Type[] model = [typeof(CatalogViewModel), typeof(CatalogTreeNode), typeof(CatalogEntryRow), typeof(PreviewPane), typeof(ThumbnailKey)];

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
    public void TheAvaloniaBitmapIsHeldByPreviewImageAndByNothingElseInTheApp()
    {
        // The disposal half of the constraint. Without a platform, Avalonia.Media.Imaging.Bitmap
        // cannot be constructed - its constructor throws InvalidOperationException("Unable to locate
        // 'Avalonia.Platform.IPlatformRenderInterface'"), and Avalonia.Headless is not a package this
        // project may take - so what PreviewImage does on every change cannot be exercised here. What
        // can be is the ownership: exactly one type in the application may hold one, so there is
        // exactly one place a dispose call has to be, and it is not somewhere the model reaches.
        Assembly app = typeof(CatalogViewModel).Assembly;
        Type[] holders = [.. app.GetTypes()
            .Where(type => type != typeof(PreviewImage) && !type.IsNested)
            .Where(DeclaresABitmap)];

        Assert.Empty(holders);
        // Not vacuous: the control the scan exempts does declare one, or the sweep would pass on an
        // assembly that had no image in it at all.
        Assert.True(DeclaresABitmap(typeof(PreviewImage)));
        Assert.False(DeclaresABitmap(typeof(CatalogViewModel)));

        static bool DeclaresABitmap(Type type)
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
                if (reachable.Any(ContainsABitmap))
                    return true;
            }
            return false;

            static bool ContainsABitmap(Type type) =>
                type == typeof(Avalonia.Media.Imaging.Bitmap) ||
                (type.IsGenericType && type.GetGenericArguments().Any(ContainsABitmap));
        }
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
    // which is why it is written here rather than derived.
    [InlineData("brush.arc", 64, 64)]
    [InlineData("damp.arc", 128, 128)]
    [InlineData("fade.arc", 128, 128)]
    [InlineData("Splash.arc", 128, 128)]
    public async Task TheInstalledStandaloneImagePreviewsAtThePaneBoundThroughTheCatalog(string name, int width, int height)
    {
        var fixture = GameFixture.Discover();
        using var vm = new CatalogViewModel();

        await vm.LoadDataDirectoryAsync(fixture.Root!);
        // The thumbnail bound, which is the mode the grid runs in and the one the cache was sized for.
        vm.Mode = CatalogPaneMode.Thumbnails;
        await vm.SelectNodeAsync(Leaf(vm, name));

        Assert.True(vm.Preview.HasSelection);
        Assert.Equal(PreviewResultKind.Ready, vm.Preview.Kind);
        Assert.Equal((width, height), (vm.Preview.Width, vm.Preview.Height));
        Assert.Empty(vm.Entries);
        // The note is still the catalog's own, and the pane shows it as grey text rather than as an
        // error the user caused.
        Assert.NotNull(Leaf(vm, name).Note);
    }

    [GameFact]
    public async Task EveryInstalledTextureCategoryEntryThumbnailsInsideTheBound()
    {
        // The whole category at the thumbnail bound, which is the sweep the cache exists for. The
        // per-entry ceiling is the largest thumbnail measured over all 1,703 on 2026-09-30, so an
        // encode that stopped applying the bound - and started writing full-size PNGs, whose mean is
        // 40,820 bytes - would exceed it. The total is the measured total, so a change in the
        // encoder's output shows up here as a different sum rather than as a silent drift.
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
}
