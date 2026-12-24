using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Gizmo86.Desktop.Audio;
using Gizmo86.Core;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Models;
using Gizmo86.Core.Audio;
using Gizmo86.Core.Export;
using Gizmo86.Core.Media;
using Gizmo86.Core.Scripts;
using Gizmo86.Core.Shaders;
using Gizmo86.Core.Particles;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Desktop.ViewModels;

// Which of the two middle panes is showing. Details carries the numbers the archive's table holds -
// offset and CRC - and no images; Thumbnails is a grid of cards, and it is the only mode that asks
// for thumbnails at all, so it is also the only mode whose cache fills.
public enum CatalogPaneMode
{
    Details,
    Thumbnails,
}

// The game-data catalog: choose a folder, read the archives in it, browse category -> archive, list
// an archive's entries, and preview one.
//
// Free of Avalonia types, which is the whole reason the browser's logic can be tested with no
// application running. What crosses into the view is encoded image bytes and two dimensions, and PreviewImage
// in the window is what turns those into a drawable - which is also what gives that control one job
// and one owner for disposing what it makes. Nothing here ever holds an image.
//
// Four seams exist only so the behaviour above can be tested without the game installed or a window
// open, and each is stated at its use rather than assumed:
//
//   discover      - GameDataCatalog.Discover, which opens every .arc file in the data directory and
//                   parses its entry table before returning - twenty files on the installed game, of
//                   which sixteen parse and four do not. Measured there on 2026-09-30 it took 36.8 ms
//                   on the first call and 13.1 ms and 14.3 ms on the two that followed. That is too
//                   fast for a cancel race to be observable, so cancellation is driven through a
//                   token and a generation counter and proven against a discovery that stalls.
//   providerFactory - the one TexturePreviewProvider, built at MaxEdge. A factory rather than an
//                   instance so MaxEdge can change without this type knowing what a provider is.
//   thumbnailCacheCapacity - so eviction can be observed with two entries instead of two thousand.
//   MaxEdge        - the bound every preview is encoded at. It is a property rather than a constant
//                   because the pane's Details and Thumbnails modes want different bounds and the
//                   single provider holds one.
public sealed class CatalogViewModel : INotifyPropertyChanged, IDisposable
{
    // The filesystem tree is the sole navigation tree in the desktop workspace. This reference is
    // deliberately UI-model-only; catalog parsing and archive logic remain independent of Avalonia.
    public Gizmo86.Desktop.MainWindowViewModel Browser { get; set; } = new();
    // The design's bound. Sized against what was measured rather than what was guessed: over all
    // 1,703 entries of textures.arc at this bound, the encoded PNGs came to 28,966,748 bytes with a
    // median of 15,391 and a mean of 17,009 (2026-09-30), so 2,048 entries at the median is about
    // 31.5 MB - tens of megabytes, not the "a few MB" the plan estimated, and the largest single
    // thumbnail measured was 55,509 bytes. The bound is a count of entries rather than a byte
    // ceiling because entries are what the grid asks for; 2,048 covers the whole texture category,
    // and a texture is the only kind of the 16,322 catalog entries the provider claims, so it also
    // covers every entry that can produce a thumbnail at all.
    public const int DefaultThumbnailCacheCapacity = 2_048;

    // The node the four files behind .arc names sit under, named after AssetCategory.ImagesCategory
    // because that is the name the exporter files the same four under, so the tree and an export say
    // one thing about them rather than two.
    private const string StandaloneGroupName = AssetCategory.ImagesCategory;

    // The node for a discovery the catalog could not read and could not recognise as one of the four.
    // It has to exist: GameDataCatalog gives a skipped archive Category: null, the same value it
    // gives the four images, so the two are only distinguishable by AssetCategory's own table of
    // which file names the game ships as standalone images. One name for both cases would file a
    // corrupt archive under "Images", which is a claim about the file that is not true.
    private const string UnreadableGroupName = "Unreadable";

    // How many thumbnail decodes may be in flight at once. A scroll burst asks for every row the grid
    // has just realised, and without a ceiling a burst holds one payload and one decoded buffer per
    // row at the same time. This is a display choice rather than a measurement of anything.
    private const int MaxConcurrentThumbnailDecodes = 4;

    // The band width before the window has measured the grid, and the floor a width of zero gives.
    // One card per band is not a good-looking grid; it is a bounded one, because a vertical
    // VirtualizingStackPanel realises only the bands on screen whatever their contents.
    private const int DefaultCardsPerRow = 1;

    private readonly Func<int, IPreviewProvider> _providerFactory;
    private readonly Func<string, IReadOnlyList<ArchiveDiscovery>> _discover;
    private readonly int _cacheCapacity;
    private readonly SemaphoreSlim _thumbnailWork = new(MaxConcurrentThumbnailDecodes);

    // The cache and the in-flight map share one gate because the difference between a hit and a miss
    // is decided in the same breath, and a decode started outside it could come back and find a slot
    // it never reserved.
    private readonly object _cacheGate = new();
    private readonly Dictionary<ThumbnailKey, LinkedListNode<CacheSlot>> _cache = [];
    private readonly LinkedList<CacheSlot> _recent = [];
    private readonly Dictionary<ThumbnailKey, Task<PreviewResult>> _inFlight = [];

    // Moved by every cache clear, and the reason a decode that is in flight when it moves stores
    // nothing: its bytes were encoded at the previous bound, and a key of (archive, entry name,
    // offset) cannot tell a 128px PNG from a full-size one. Both writers check the epoch they
    // started under, and clearing the in-flight map is the other half - a caller arriving after the
    // clear has to start a new decode rather than join the one that is finishing and be handed its
    // bytes.
    private int _cacheEpoch;

    // Archive entry tables, keyed by file name and invalidated by the file's length and write time.
    // What is worth keeping is the index built over the table, not the table itself and not the
    // handle. Measured 2026-09-30 on the installed game, nine runs each: ArcArchiveReader.Read took
    // a median of 2.20 ms for textures.arc (1,703 entries), 4.04 ms for scripts.arc (3,584) and
    // 2.16 ms for sounds.arc (1,813), against a file open of 0.020 ms to 0.035 ms - so opening the
    // file is cheap and parsing its table is not, and the shipped path parses it once per unchanged
    // archive behind this cache rather than once per payload read. That matters on the texture
    // category, where every one of the 1,703 payloads is preceded by a read: without the cache a
    // sweep would add 1,703 x 2.20 ms, about 3.7 s of table parsing, to a sweep the design spec
    // measures at 4.3-6.4 s. Holding the file open instead of re-opening it would cost a handle
    // and make the file undeletable for as long as the browser was open.
    private readonly object _tableGate = new();
    private readonly Dictionary<string, CachedTable> _tables = [];
    private readonly object _scriptResourceKeyIndexGate = new();
    private string? _scriptResourceKeyIndexDirectory;
    private ScriptResourceKeyIndex? _scriptResourceKeyIndex;

    private IPreviewProvider _provider;
    private int _maxEdge;
    private string _dataDirectory = "";
    private CancellationTokenSource _previewCts = new();
    private BinkVideoFrames? _binkVideoFrames;
    private int _binkVideoFrameIndex = -1;
    private readonly object _animationLoadGate = new();
    private readonly Dictionary<string, (Guid RequestId, int SelectionGeneration)> _animationLoads =
        new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource _listingCts = new();
    private CancellationTokenSource _thumbnailCts = new();

    // The two counters MainWindowViewModel already uses, and for the same reason: a user can pick
    // again while work is in flight, and the last choice must win no matter which finishes first. A
    // token stops the work that checks it; the generation decides what happens to the work that does
    // not, which is why both are here.
    private int _selectionGeneration;
    private int _loadGeneration;
    private readonly object _characterRigCacheGate = new();
    private string? _characterRigCachePath;
    private long _characterRigCacheLength = -1;
    private DateTime _characterRigCacheLastWriteUtc;
    private IReadOnlyList<CharacterRig>? _characterRigCache;
    private readonly object _animationSummaryCacheGate = new();
    private string? _animationSummaryCachePath;
    private long _animationSummaryCacheLength = -1;
    private DateTime _animationSummaryCacheLastWriteUtc;
    private IReadOnlyList<AnimationClipSummary>? _animationSummaryCache;

    private CatalogEntryRow[] _entries = [];
    private CatalogEntryRow[] _allEntries = [];
    private string _searchText = "";
    private CatalogEntryRow? _selectedEntry;
    private bool _showPcJbspPartitions;
    private PreviewRenderMode _renderModeBeforeJbsp = PreviewRenderMode.Textured;
    private string _selectedEntryMetadataText = "";
    private CancellationTokenSource? _exportCts;
    private bool _isExporting;
    private string _metadataText = "Choose an asset to inspect it.";
    private string _hexText = "";
    private string _textPreview = "";

    // ---- the whole-install search ----------------------------------------------------------------
    //
    // The filter below narrows ONE archive's entries. That is the wrong shape for the search box: a
    // user typing "quickclaw" means "where is that, anywhere in this install", not "inside whichever
    // archive happens to be open", and on the installed game the two answers differ - Quickclaw's
    // textures are in textures.arc while its models and animations are not there at all.
    //
    // So the search box searches the whole install and the per-archive filter stays as the fallback
    // for when no search text is typed. These fields are that wider scope, and they are built once at
    // load from data the catalog has already parsed rather than by re-reading anything:
    // _allArchiveEntries flattens the entry tables Discover returned (16,322 entries on the installed
    // game, read once), and _looseFiles is the recursive file listing of the data directory minus the
    // .arc files, which are already covered as archives. Together that is every entry inside every
    // archive plus every loose file, which is what "including inside arc files" asks for.

    private IReadOnlyList<ArchiveDiscovery> _catalog = [];
    private AssetCatalogEntry[] _allArchiveEntries = [];
    private LooseFile[] _looseFiles = [];
    private CatalogEntryRow[] _searchRows = [];
    private bool _searchActive;
    private int _searchGeneration;
    private CancellationTokenSource _searchCts = new();
    private Task _searchTask = Task.CompletedTask;

    // How long the box stays quiet before the install is swept. The sweep is cheap for a narrow
    // query and not for a broad one - a single letter matches most of 16,322 entries and every match
    // costs a probe - so the work is debounced rather than run per keystroke, and the last query
    // still wins because each one cancels the one before it.
    private const int SearchDebounceMilliseconds = 200;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value) return;
            _searchText = value;
            OnPropertyChanged();
            string query = value.Trim();
            if (query.Length == 0)
            {
                EndSearch();
                return;
            }
            _searchTask = RunGlobalSearchAsync(query, Browser.SelectedNode);
        }
    }

    // The sweep the setter started, so a caller that needs the answer rather than the keystroke can
    // await it. Nothing in the window does: the pane updates when the sweep publishes. The tests do,
    // because a test that asserted immediately after the assignment would be asserting the previous
    // query's rows.
    public Task PendingSearch => _searchTask;

    // What the search box matched, in one line. The per-archive form is kept verbatim for when no
    // search is running, because that is when the number means "of this archive's entries"; the
    // global form says how many archives answered, because a bare count across sixteen archives
    // would otherwise read as a count within one.
    public string FilterSummary => _searchActive
        ? $"{_searchRows.Length:N0} {(_searchRows.Length == 1 ? "match" : "matches")} in " +
          $"{_searchArchiveCount:N0} {(_searchArchiveCount == 1 ? "archive" : "archives")}" +
          (_searchLooseCount > 0
              ? $" and {_searchLooseCount:N0} loose {(_searchLooseCount == 1 ? "file" : "files")}"
              : string.Empty)
        : $"{_entries.Length:N0} / {_allEntries.Length:N0} in this archive";

    private int _searchArchiveCount;
    private int _searchLooseCount;

    public string MetadataText { get => _metadataText; private set { _metadataText = value; OnPropertyChanged(); } }
    public string HexText { get => _hexText; private set { _hexText = value; OnPropertyChanged(); } }
    public string TextPreview { get => _textPreview; private set { _textPreview = value; OnPropertyChanged(); } }
    public bool IsExporting { get => _isExporting; private set { _isExporting = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanChooseFolder)); RefreshExportAvailability(); } }
    public bool CanChooseFolder => !IsExporting;
    public bool CanExportAll => !IsExporting && ResolvedDataDirectory.Length > 0;
    public bool CanExportArchive => CanExportAll && SelectedNode?.Kind == CatalogNodeKind.Archive && SelectedNode.Discovery?.Category is not null;
    public bool CanExportSelected => CanExportAll && (_selectedEntry is not null || SelectedNode?.Kind == CatalogNodeKind.StandaloneImage);
    public bool CanExportCinematics => !IsExporting && ResolvedDataDirectory.Length > 0;

    private void RefreshExportAvailability()
    {
        OnPropertyChanged(nameof(CanExportAll));
        OnPropertyChanged(nameof(CanExportArchive));
        OnPropertyChanged(nameof(CanExportSelected));
        OnPropertyChanged(nameof(CanExportCinematics));
    }

    // The narrow filter, which still runs whenever the search box is empty: it is what keeps the
    // selected archive's listing honest, and it is the only path that can match a probed format text.
    // A global search deliberately does not go through here - see SearchText.
    private void ApplyFilter()
    {
        _entries = _allEntries;
        RebandThumbnails();
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(FilterSummary));
    }

    // ---- the whole-install search ---------------------------------------------------------------

    public void RefreshSearchForCurrentScope()
    {
        string query = SearchText.Trim();
        if (query.Length > 0)
            _searchTask = RunGlobalSearchAsync(query, Browser.SelectedNode);
    }

    private async Task RunGlobalSearchAsync(string query, DirectoryNode? scopeNode)
    {
        string? scopePath = scopeNode?.FullPath;
        bool scopeIsFolder = scopeNode?.IsFolder == true;
        int generation = ++_searchGeneration;
        _searchCts.Cancel();
        _searchCts = new CancellationTokenSource();
        CancellationToken token = _searchCts.Token;
        try
        {
            await Task.Delay(SearchDebounceMilliseconds, token);
            if (generation != _searchGeneration) return;
            await ExecuteGlobalSearchAsync(query, generation, token, scopePath, scopeIsFolder);
        }
        catch (OperationCanceledException)
        {
            // A query this one replaced, or the box being cleared. Nothing was published.
        }
        catch (Exception error) when (IsPayloadFailure(error))
        {
            if (generation == _searchGeneration) Status = $"Search failed: {error.Message}";
        }
    }

    private async Task ExecuteGlobalSearchAsync(string query, int generation, CancellationToken token, string? scopePath, bool scopeIsFolder)
    {
        // The match itself is over data already in memory, so it is cheap enough to do here; the
        // probes that follow are the expensive part and go to the thread pool.
        AssetCatalogEntry[] entryMatches = _allArchiveEntries
            .Where(entry => IsInSearchScope(Path.GetFullPath(Path.Combine(_dataDirectory, entry.Archive)), scopePath, scopeIsFolder))
            .Where(entry => Matches(entry, query))
            .ToArray();
        LooseFile[] looseMatches = _looseFiles
            .Where(file => IsInSearchScope(file.FullPath, scopePath, scopeIsFolder))
            .Where(file => file.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                           file.RelativePath.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                           PcAudioResources.DisplayAlias(file.FullPath)?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)
            .OrderBy(file => file.RelativePath, StringComparer.Ordinal)
            .ToArray();
        token.ThrowIfCancellationRequested();

        CatalogEntryRow[] rows = await Task.Run(() => BuildSearchRows(entryMatches, looseMatches, token), token);
        if (generation != _searchGeneration) return;

        _searchRows = rows;
        _searchArchiveCount = entryMatches.Select(entry => entry.Archive).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        _searchLooseCount = looseMatches.Length;
        _searchActive = true;
        // A selection that the new results filtered away must not stay selected, or the inspector
        // would keep describing an entry the pane no longer lists.
        if (_selectedEntry is not null && !rows.Contains(_selectedEntry))
        {
            _selectionGeneration++;
            Renew(ref _previewCts);
            ClearInspection();
            Preview.Clear();
        }
        RebandThumbnails();
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(FilterSummary));
    }

    // A folder scopes search to its descendants. A selected file scopes it to that exact path,
    // including archive entries only when that path is the archive itself. With no selected item,
    // every archive entry and loose file under the loaded root remains in scope.
    private static bool IsInSearchScope(string candidatePath, string? scopePath, bool scopeIsFolder)
    {
        if (scopePath is null) return true;
        string candidate = Path.GetFullPath(candidatePath);
        string scope = Path.GetFullPath(scopePath);
        if (!scopeIsFolder)
            return string.Equals(candidate, scope, StringComparison.OrdinalIgnoreCase);
        if (string.Equals(candidate, scope, StringComparison.OrdinalIgnoreCase)) return true;
        string relative = Path.GetRelativePath(scope, candidate);
        return !Path.IsPathRooted(relative) && relative != ".." &&
               !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
               !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal);
    }

    // What a global search matches, and what it deliberately does not. It matches the entry's stored
    // name, the archive it lives in, and that archive's category - all three are already in memory.
    //
    // It does NOT match the probed format text, even though the per-archive filter does. Matching that
    // would mean probing every entry of every archive on every keystroke - 16,322 payload reads on
    // this install - to answer a question about the handful of rows about to be shown. So a global
    // search is a name-and-location search, and a format-only term such as "Dxt3" finds nothing across
    // the install while still filtering correctly inside one archive. That limit is pinned by a test
    // so it cannot be quietly forgotten.
    private static bool Matches(AssetCatalogEntry entry, string query) =>
        entry.EntryName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        entry.Archive.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        (entry.Category is not null && entry.Category.Contains(query, StringComparison.OrdinalIgnoreCase));

    // Probes each match so its row carries a real format rather than a placeholder. Grouped by archive
    // so the table cache is hit once per archive rather than once per entry, and a match that cannot
    // be read becomes a row that says so rather than a row that is missing - the pane showing fewer
    // results than the summary promised would be the worse failure.
    private CatalogEntryRow[] BuildSearchRows(
        IReadOnlyList<AssetCatalogEntry> entryMatches,
        IReadOnlyList<LooseFile> looseMatches,
        CancellationToken token)
    {
        var rows = new List<CatalogEntryRow>(entryMatches.Count + looseMatches.Count);

        foreach (IGrouping<string, AssetCatalogEntry> group in entryMatches.GroupBy(e => e.Archive, StringComparer.OrdinalIgnoreCase))
        {
            OpenArchive archive = OpenArchiveFile(group.Key);
            using FileStream stream = archive.Stream;
            foreach (AssetCatalogEntry entry in group)
            {
                token.ThrowIfCancellationRequested();
                rows.Add(new CatalogEntryRow(entry, ProbeMatchedEntry(archive, entry)) { ArchiveText = entry.Archive, IsGlobalResult = true });
            }
        }

        foreach (LooseFile file in looseMatches)
        {
            token.ThrowIfCancellationRequested();
            rows.Add(BuildLooseRow(file));
        }

        return rows.ToArray();
    }

    private AssetFormat ProbeMatchedEntry(OpenArchive archive, AssetCatalogEntry entry)
    {
        try
        {
            ArcEntry arc = MatchEntry(archive.Cached, entry);
            var probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, arc.Size)];
            using Stream payload = archive.Reader.OpenEntry(arc);
            payload.ReadExactly(probe);
            return AssetFormatDetector.Detect(probe, entry.EntryName);
        }
        catch (Exception error) when (IsPayloadFailure(error))
        {
            return new AssetFormat(AssetKind.Unknown, "could not be read", error.Message);
        }
    }

    // A loose file becomes a row through the same type as an archived entry, so the pane, the bands
    // and the selection path need no second shape. Its Archive field carries the path it was found at
    // rather than an archive name: there is no archive, and a relative path is both honest and unique,
    // which matters because it is the third field of the thumbnail key.
    private CatalogEntryRow BuildLooseRow(LooseFile file)
    {
        var entry = new AssetCatalogEntry(
            Category: "Loose file",
            Archive: file.RelativePath,
            EntryName: file.Name,
            PayloadOffset: 0,
            PayloadSize: file.Size,
            StoredCrc: 0,
            StoredTimestamp: 0);
        try
        {
            return new CatalogEntryRow(entry, AssetFormatDetector.Detect(ReadLeadingBytes(file.FullPath), file.Name))
            {
                ArchiveText = file.RelativePath,
                IsGlobalResult = true,
                LoosePath = file.FullPath,
                AudioAlias = PcAudioResources.DisplayAlias(file.FullPath),
            };
        }
        catch (Exception error) when (IsPayloadFailure(error))
        {
            return new CatalogEntryRow(entry, new AssetFormat(AssetKind.Unknown, "could not be read", error.Message))
            {
                ArchiveText = file.RelativePath,
                IsGlobalResult = true,
                LoosePath = file.FullPath,
            };
        }
    }

    // Puts the pane back on the selected archive's own listing. Called when the box is emptied, and
    // when an archive is chosen - a click on an archive while a search is running means "show me this
    // archive", and leaving the global results on screen would answer neither that nor the search.
    private void EndSearch()
    {
        _searchGeneration++;
        _searchCts.Cancel();
        _searchActive = false;
        _searchRows = [];
        _searchArchiveCount = 0;
        _searchLooseCount = 0;
        ApplyFilter();
    }

    // Every file under the data directory that is not one of the .arc files, recursively. The .arc
    // files are excluded because the catalog has already parsed them into _allArchiveEntries, or
    // recorded why it could not - listing them again as loose files would show the same asset twice.
    private static LooseFile[] EnumerateLooseFiles(string dataDirectory)
    {
        var files = new List<LooseFile>();
        var directories = new Stack<string>();
        directories.Push(dataDirectory);
        while (directories.Count > 0)
        {
            string directory = directories.Pop();
            string[] children;
            string[] subdirectories;
            try
            {
                children = Directory.GetFiles(directory);
                subdirectories = Directory.GetDirectories(directory);
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException)
            {
                // A directory that cannot be listed costs its own subtree and nothing else.
                continue;
            }
            foreach (string path in children)
            {
                if (string.Equals(Path.GetExtension(path), ".arc", StringComparison.OrdinalIgnoreCase))
                    continue;
                long size;
                try { size = new FileInfo(path).Length; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
                files.Add(new LooseFile(Path.GetFileName(path), Path.GetRelativePath(dataDirectory, path).Replace('\\', '/'), path, size));
            }
            foreach (string sub in subdirectories)
                directories.Push(sub);
        }
        return files.OrderBy(file => file.RelativePath, StringComparer.Ordinal).ToArray();
    }

    private void ClearInspection()
    {
        ClearAudioPreview();
        _selectedEntry = null;
        MetadataText = "Choose an asset to inspect it.";
        HexText = "";
        TextPreview = "";
        RefreshExportAvailability();
    }

    public async Task ExportAsync(string outputDirectory, ExportOptions options, string scope)
    {
        if (IsExporting) return;
        string? category = scope == "all" ? null : _selectedEntry?.Entry.Category ??
            (SelectedNode?.Kind == CatalogNodeKind.StandaloneImage ? "Images" : SelectedNode?.Discovery?.Category);
        string? entryName = scope == "selected" ? _selectedEntry?.Name ?? SelectedNode?.Name : null;
        if (!CanExportAll || scope != "all" && category is null || scope == "selected" && !CanExportSelected)
            return;
        string source = ResolvedDataDirectory;
        using var cancellation = new CancellationTokenSource();
        _exportCts = cancellation;
        IsExporting = true;
        Status = scope == "all" ? "Exporting assets…" : "Exporting selected asset…";
        int skipped = 0;
        try
        {
            var artifacts = await Task.Run(() => AssetExporter.Export(source, outputDirectory, options, category, entryName,
                note: _ => skipped++, cancellationToken: cancellation.Token,
                allowExistingDestination: true,
                decodeAudio: (bytes, token) => BinkAudioDecoder.DecodeAsync(bytes, token).GetAwaiter().GetResult()));
            Status = $"Exported {artifacts.Count:N0} files to {outputDirectory}. " +
                (skipped == 0 ? "" : $"{skipped:N0} decoded conversions unavailable; original bytes preserved.");
        }
        catch (OperationCanceledException) { Status = "Export cancelled. No partial export was published."; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or ArcFormatException)
        { Status = $"Export failed: {error.Message}"; }
        finally { _exportCts = null; IsExporting = false; }
    }

    public void CancelExport() => _exportCts?.Cancel();

    public async Task ExportSmoVideosAsync(string outputDirectory)
    {
        if (!CanExportCinematics || IsExporting) return;
        string source = ResolvedDataDirectory;
        using var cancellation = new CancellationTokenSource();
        _exportCts = cancellation;
        IsExporting = true;
        Status = "Extracting Bink cinematics…";
        try
        {
            BinkVideoExportResult result = await Task.Run(() =>
                BinkVideoExporter.ExportSmoVideosAsync(source, outputDirectory, cancellation.Token), cancellation.Token);
            Status = $"Extracted {result.Files.Count:N0} Bink cinematics to {result.OutputDirectory}.";
        }
        catch (OperationCanceledException) { Status = "Video export cancelled. No partial export was published."; }
        catch (Exception error) { Status = $"Video export failed: {error.Message}"; }
        finally { _exportCts = null; IsExporting = false; }
    }

    private IReadOnlyList<ThumbnailBand> _thumbnailBands = [];
    private int _cardsPerRow = DefaultCardsPerRow;
    private CatalogTreeNode? _selectedNode;
    private string? _noteText;
    private string _status = "Choose the game folder. Nothing will be changed.";
    private string _resolvedDataDirectory = "";
    private int _totalEntryCount;
    private bool _isBusy;
    private CatalogPaneMode _mode;
    private string _selectedViewOption = "List view";

    public CatalogViewModel(
        Func<int, IPreviewProvider>? providerFactory = null,
        Func<string, IReadOnlyList<ArchiveDiscovery>>? discover = null,
        int thumbnailCacheCapacity = DefaultThumbnailCacheCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(thumbnailCacheCapacity);
        _cacheCapacity = thumbnailCacheCapacity;
        _providerFactory = providerFactory ?? (maxEdge => PreviewProviderRouter.Select(new AssetFormat(AssetKind.Texture, "TXFL texture", null), maxEdge));
        _discover = discover ?? GameDataCatalog.Discover;
        // The initial bound is set through the field rather than through the Mode setter, because the
        // rule in Mode's comment couples the two and Details opens at the pass-through bound. The
        // default pane is the details list, which is the pane that carries the offset and CRC the
        // archive's table holds.
        _mode = CatalogPaneMode.Details;
        _maxEdge = TexturePreviewProvider.FullSizeEdge;
        _provider = _providerFactory(_maxEdge);
        Preview.AnimationSelectionRequested += LoadSelectedAnimationAsync;
        Audio.PropertyChanged += AudioPreviewPropertyChanged;
    }

    // One node per category, then Images, then Unreadable. Built in one pass rather than lazily:
    // the whole graph is one node per category plus one per archive, so there is nothing to defer, and
    // the placeholder-and-expand pattern DirectoryNode needs is only worth its cost when the children
    // are expensive. Here the expensive part is the per-entry probe, and that is deferred instead -
    // it happens when an archive is selected, not when the tree is drawn.
    public ObservableCollection<CatalogTreeNode> Roots { get; } = [];

    // The selected archive's entries, replaced whole rather than mutated, or the whole install's search
    // results while a search is running. Replacing the collection is one property change instead of one
    // per row, and the largest archive here holds 3,584 of them.
    public IReadOnlyList<CatalogEntryRow> Entries => _searchActive ? _searchRows : _entries;

    internal void SetArchiveRows(IReadOnlyList<CatalogEntryRow> rows)
    {
        _allEntries = rows as CatalogEntryRow[] ?? rows.ToArray();
        ApplyFilter();
    }

    // The thumbnail grid's items: bands of CardsPerRow cards, in entry order, the last one short.
    // Rebuilt from Entries and from CardsPerRow and nowhere else, and read by the window's grid, which
    // is a ListBox over a VirtualizingStackPanel - so the count of items is a function of the
    // viewport rather than of the archive, and a cell is only realised while it is on screen.
    public IReadOnlyList<ThumbnailBand> ThumbnailBands
    {
        get => _thumbnailBands;
        private set { _thumbnailBands = value; OnPropertyChanged(); }
    }

    // How many cards fit across the grid, which is the window to measure and the model to own: the
    // model is what has to cut the entries into bands, and it cannot do that without the width.
    public int CardsPerRow
    {
        get => _cardsPerRow;
        set
        {
            int wanted = Math.Max(1, value);
            if (_cardsPerRow == wanted) return;
            _cardsPerRow = wanted;
            RebandThumbnails();
        }
    }

    public CatalogTreeNode? SelectedNode
    {
        get => _selectedNode;
        private set { if (!ReferenceEquals(_selectedNode, value)) { _selectedNode = value; OnPropertyChanged(); } }
    }

    public bool CanTogglePcJbspPartitions => _selectedEntry is not null && IsLevelEntry(_selectedEntry);
    public string PcJbspPreviewToggleLabel => _showPcJbspPartitions ? "Show level model" : "Show JBSP partitions";

    private void RefreshPcJbspPreviewProperties()
    {
        OnPropertyChanged(nameof(CanTogglePcJbspPartitions));
        OnPropertyChanged(nameof(PcJbspPreviewToggleLabel));
    }

    public PreviewPane Preview { get; } = new();
    public AudioPreviewViewModel Audio { get; } = new();
    public ObservableCollection<PcAudioResource> AudioClips { get; } = [];
    public bool HasAudioClips => AudioClips.Count > 0;
    private PcAudioResource? _selectedAudioClip;
    public PcAudioResource? SelectedAudioClip
    {
        get => _selectedAudioClip;
        set
        {
            if (ReferenceEquals(_selectedAudioClip, value)) return;
            _selectedAudioClip = value;
            OnPropertyChanged();
            if (value is not null) _ = SelectAudioClipAsync(value, _selectionGeneration);
        }
    }

    private void ClearAudioPreview()
    {
        _binkVideoFrames = null;
        _binkVideoFrameIndex = -1;
        Audio.Clear();
        AudioClips.Clear();
        _selectedAudioClip = null;
        OnPropertyChanged(nameof(SelectedAudioClip));
        OnPropertyChanged(nameof(HasAudioClips));
    }

    private void AudioPreviewPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AudioPreviewViewModel.PositionSeconds))
            ShowBinkVideoFrameAt(Audio.PositionSeconds);
    }

    private void ShowBinkVideoFrameAt(double positionSeconds)
    {
        BinkVideoFrames? video = _binkVideoFrames;
        if (video is null || video.Frames.Count == 0)
            return;

        double safePosition = double.IsFinite(positionSeconds) ? Math.Max(0, positionSeconds) : 0;
        int frameIndex = Math.Clamp((int)Math.Floor(safePosition * video.FramesPerSecond), 0, video.Frames.Count - 1);
        if (frameIndex == _binkVideoFrameIndex)
            return;

        _binkVideoFrameIndex = frameIndex;
        Preview.SetVideoFrame(video.Frames[frameIndex]);
    }

    private async Task<bool> TryShowBinkVideoPreviewAsync(
        byte[] bytes,
        string name,
        int generation,
        CancellationToken token)
    {
        BinkHeader? header = BinkReader.Read(bytes);
        // The game's .dee Bink streams use a 4x4 marker for audio. They have no meaningful picture
        // to display, so leave them on the established audio-only transport path.
        if (header is not { Width: > 4, Height: > 4 })
            return false;

        try
        {
            BinkVideoFrames video = await Task.Run(() => BinkVideoPreviewDecoder.DecodeAsync(bytes, token), token);
            if (generation != _selectionGeneration)
                return true;

            _binkVideoFrames = video;
            _binkVideoFrameIndex = -1;
            Preview.ShowBinkVideo(name, video.Width, video.Height, video.FramesPerSecond, Audio.HasAudio, video.ReachedFrameLimit);
            ShowBinkVideoFrameAt(Audio.PositionSeconds);
            Status = Audio.HasAudio
                ? Audio.Status
                : $"Bink video preview ready for {name}; no audio track was decoded.";
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error) when (
            error is IOException or UnauthorizedAccessException or InvalidDataException or TimeoutException or
                InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            if (generation != _selectionGeneration)
                return true;
            _binkVideoFrames = null;
            _binkVideoFrameIndex = -1;
            Preview.ShowAudio(name, "Audio transport preview · video preview unavailable");
            Status = $"Bink video preview unavailable: {error.Message}";
        }

        return true;
    }

    private async Task SelectAudioClipAsync(PcAudioResource clip, int generation)
    {
        Audio.Clear();
        CancellationToken token = _previewCts.Token;
        try
        {
            string directory = _dataDirectory;
            bool archiveFallback = !File.Exists(clip.Path) && clip.Archive == "samples.arc";
            byte[] bytes = await Task.Run(() =>
            {
                var index = PcAudioResources.Find(directory) ?? throw new InvalidDataException("No PC audio resource tables found.");
                return index.ReadAudio(clip, token);
            }, token);
            if (generation != _selectionGeneration || !ReferenceEquals(clip, SelectedAudioClip)) return;
            await Audio.LoadAsync(bytes, archiveFallback ? $"{clip.Name} · archive ADPCM" : clip.Name, token);
            if (generation != _selectionGeneration || !ReferenceEquals(clip, SelectedAudioClip)) return;
            Status = Audio.Status;
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (IsPayloadFailure(error))
        {
            if (generation == _selectionGeneration && ReferenceEquals(clip, SelectedAudioClip)) Status = error.Message;
        }
    }

    // The selected node's note, verbatim from the catalog, shown in place of an entry list. Null for
    // an archive that parsed - including one that parsed to nothing, which is not a note and not an
    // error.
    public string? NoteText
    {
        get => _noteText;
        private set { if (_noteText != value) { _noteText = value; OnPropertyChanged(); } }
    }

    // Publicly settable because the window's folder picker needs somewhere to report a pick that went
    // wrong, and the picker is the one place a failure arrives that did not come through one of the
    // methods below. MainWindowViewModel's Status is public for the same reason.
    public string Status
    {
        get => _status;
        set { if (_status != value) { _status = value; OnPropertyChanged(); } }
    }

    // Resolved through GameInstallScanner, so the window shows the data directory rather than the
    // folder that was picked, and the pick is never ambiguous.
    public string ResolvedDataDirectory
    {
        get => _resolvedDataDirectory;
        private set { if (_resolvedDataDirectory != value) { _resolvedDataDirectory = value; OnPropertyChanged(); } }
    }

    public int TotalEntryCount
    {
        get => _totalEntryCount;
        private set { if (_totalEntryCount != value) { _totalEntryCount = value; OnPropertyChanged(); } }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set { if (_isBusy != value) { _isBusy = value; OnPropertyChanged(); } }
    }

    public int ThumbnailCacheCapacity => _cacheCapacity;

    public int ThumbnailCacheCount
    {
        get { lock (_cacheGate) return _cache.Count; }
    }

    // Whether the cache is holding this entry's bytes. Exposed so eviction can be observed as a state
    // rather than inferred from how many times the provider was asked afterwards.
    public bool IsThumbnailCached(ThumbnailKey key)
    {
        lock (_cacheGate) return _cache.ContainsKey(key);
    }

    // The pane toggle. It changes the middle pane's presentation, and with it the bound every preview
    // is encoded at - one provider instance holds one bound, so a grid of 128px cards and a full-size
    // preview pane cannot both come from it. Details therefore raises MaxEdge to pass-through so the
    // pane shows the entry at its decoded size, and Thumbnails lowers it to the thumbnail bound so the
    // cards stay small and the cache stays at the size it was sized for.
    public CatalogPaneMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            string viewOption = value == CatalogPaneMode.Details ? "List view" :
                _selectedViewOption == "List view" ? "Medium thumbnails" : _selectedViewOption;
            if (_selectedViewOption != viewOption)
            {
                _selectedViewOption = viewOption;
                OnPropertyChanged(nameof(SelectedViewOption));
                OnPropertyChanged(nameof(ThumbnailCardWidth));
                OnPropertyChanged(nameof(ThumbnailCardHeight));
                OnPropertyChanged(nameof(ThumbnailContentWidth));
                OnPropertyChanged(nameof(ThumbnailImageHeight));
            }
            MaxEdge = value == CatalogPaneMode.Thumbnails
                ? ThumbnailDecodeEdge
                : TexturePreviewProvider.FullSizeEdge;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsThumbnailsMode));
            OnPropertyChanged(nameof(ShowsDetails));
            OnPropertyChanged(nameof(ShowsThumbnails));
        }
    }

    public IReadOnlyList<string> ViewOptions { get; } =
        ["List view", "Small thumbnails", "Medium thumbnails", "Large thumbnails"];

    // One view selector covers the list and all thumbnail sizes so Files does not need a separate
    // toggle plus another size control. Thumbnail dimensions live in the window's resource dictionary
    // because the virtualized grid and its banding logic consume the same declared sizes.
    public string SelectedViewOption
    {
        get => _selectedViewOption;
        set
        {
            if (!ViewOptions.Contains(value, StringComparer.Ordinal) || _selectedViewOption == value) return;
            _selectedViewOption = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThumbnailCardWidth));
            OnPropertyChanged(nameof(ThumbnailCardHeight));
            OnPropertyChanged(nameof(ThumbnailContentWidth));
            OnPropertyChanged(nameof(ThumbnailImageHeight));

            CatalogPaneMode wanted = value == "List view" ? CatalogPaneMode.Details : CatalogPaneMode.Thumbnails;
            if (_mode != wanted) Mode = wanted;
            else if (wanted == CatalogPaneMode.Thumbnails) MaxEdge = ThumbnailDecodeEdge;
        }
    }

    public double ThumbnailCardWidth => _selectedViewOption switch
    {
        "Small thumbnails" => 112,
        "Large thumbnails" => 222,
        _ => 150,
    };

    public double ThumbnailCardHeight => _selectedViewOption switch
    {
        "Small thumbnails" => 108,
        "Large thumbnails" => 198,
        _ => 140,
    };

    public double ThumbnailContentWidth => ThumbnailCardWidth - 10;

    public double ThumbnailImageHeight => _selectedViewOption switch
    {
        "Small thumbnails" => 76,
        "Large thumbnails" => 166,
        _ => 108,
    };

    private int ThumbnailDecodeEdge => _selectedViewOption switch
    {
        "Small thumbnails" => 96,
        "Large thumbnails" => 256,
        _ => TexturePreviewProvider.ThumbnailEdge,
    };

    // Retained as a computed compatibility property for existing view refresh logic.
    public bool IsThumbnailsMode
    {
        get => _mode == CatalogPaneMode.Thumbnails;
        set
        {
            CatalogPaneMode wanted = value ? CatalogPaneMode.Thumbnails : CatalogPaneMode.Details;
            if (_mode != wanted)
                Mode = wanted;
        }
    }

    // The two middle panes are both present in the visual tree and one is shown, rather than one being
    // swapped, because Avalonia has no DataTrigger to choose between two item templates on one list
    // and swapping the whole control would throw away the scroll position of whichever was showing.
    public bool ShowsDetails => _mode == CatalogPaneMode.Details;

    public bool ShowsThumbnails => _mode == CatalogPaneMode.Thumbnails;

    // The bound passed to the encoder behind the provider. Raising or lowering it rebuilds the provider
    // and empties the cache, because the bytes in the cache were encoded at the old bound and a key of
    // (archive, entry name, offset) cannot tell a 128px PNG from a full-size one.
    public int MaxEdge
    {
        get => _maxEdge;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            if (_maxEdge == value) return;
            _maxEdge = value;
            _provider = _providerFactory(value);
            ClearThumbnailCache();
            OnPropertyChanged();
        }
    }

    // ---- loading ------------------------------------------------------------------------------

    // Reads a chosen folder into a tree. The tree is emptied here and written once at the end, so a
    // discovery that fails or is cancelled leaves the empty state, and a load that a newer one has
    // superseded returns without publishing anything at all - which leaves whatever the newer load
    // has already published, which is the point.
    public async Task LoadDataDirectoryAsync(string selectedPath, CancellationToken cancellationToken = default)
    {
        string fullSelectedPath = Path.GetFullPath(selectedPath);
        string resolvedGameData = GameInstallScanner.ResolveDataDirectory(fullSelectedPath);
        string dataDirectory = Directory.Exists(resolvedGameData) ? resolvedGameData : fullSelectedPath;
        if (!Directory.Exists(dataDirectory))
            throw new DirectoryNotFoundException($"Folder not found: {dataDirectory}");
        int generation = ++_loadGeneration;

        _listingCts.Cancel();
        _previewCts.Cancel();
        _thumbnailCts.Cancel();
        Renew(ref _listingCts);
        Renew(ref _previewCts);
        Renew(ref _thumbnailCts);
        _selectionGeneration++;

        lock (_tableGate) _tables.Clear();
        ClearThumbnailCache();
        SelectedNode = null;
        ClearInspection();
        SetArchiveRows([]);
        NoteText = null;
        Preview.Clear();
        Roots.Clear();
        TotalEntryCount = 0;
        _dataDirectory = dataDirectory;
        ResolvedDataDirectory = dataDirectory;
        RefreshExportAvailability();
        IsBusy = true;
        Status = $"Reading {dataDirectory}…";

        IReadOnlyList<ArchiveDiscovery> discovered;
        try
        {
            discovered = await Task.Run(() => _discover(dataDirectory), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // A cancel the user asked for is not a failure to report, and nothing has been published.
            if (generation == _loadGeneration)
            {
                Status = "Cancelled.";
                IsBusy = false;
            }
            return;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DirectoryNotFoundException or ArgumentException)
        {
            if (generation == _loadGeneration)
            {
                Status = $"{dataDirectory}: {error.Message}";
                IsBusy = false;
            }
            return;
        }

        // A newer load has already published; this one is history however good it turned out.
        if (generation != _loadGeneration)
            return;

        // Asked a second time, because GameDataCatalog.Discover has no token to honour: a cancel can
        // arrive while it is reading twenty entry tables and it will still hand back the whole list.
        // Building a tree from a list nobody wants is exactly the half-built catalog this guards.
        if (cancellationToken.IsCancellationRequested)
        {
            Status = "Cancelled.";
            IsBusy = false;
            return;
        }

        int total = 0;
        var categories = new SortedDictionary<string, List<ArchiveDiscovery>>(StringComparer.Ordinal);
        var standalone = new List<ArchiveDiscovery>();
        var unreadable = new List<ArchiveDiscovery>();

        foreach (ArchiveDiscovery discovery in discovered)
        {
            total += discovery.Entries.Count;
            if (discovery.IsStandaloneImage)
                standalone.Add(discovery);
            else if (discovery.Category is not null)
            {
                if (!categories.TryGetValue(discovery.Category, out List<ArchiveDiscovery>? group))
                    categories[discovery.Category] = group = [];
                group.Add(discovery);
            }
            else if (AssetCategory.ForStandaloneImageFileName(discovery.Archive) == AssetCategory.ImagesCategory)
                standalone.Add(discovery);
            else
                unreadable.Add(discovery);
        }

        // Every node is built before Roots is touched at all.
        var roots = new List<CatalogTreeNode>();
        foreach ((string name, List<ArchiveDiscovery> group) in categories)
            roots.Add(BuildCategory(name, group, "archive"));

        if (standalone.Count > 0)
            roots.Add(BuildStandaloneGroup(StandaloneGroupName, standalone));

        if (unreadable.Count > 0)
            roots.Add(BuildUnreadableGroup(unreadable));

        foreach (CatalogTreeNode node in roots)
            Roots.Add(node);

        // The whole-install search index, built from what was just parsed rather than by reading the
        // archives again: the entry tables are already in hand, so flattening them costs one pass over
        // 16,322 records, and the loose files are one recursive listing of a directory this app already
        // knows how to walk. Neither touches a payload.
        _catalog = discovered;
        _allArchiveEntries = discovered
            .Where(discovery => discovery.Category is not null && !discovery.IsStandaloneImage)
            .SelectMany(discovery => discovery.Entries)
            .ToArray();
        _looseFiles = await Task.Run(() => EnumerateLooseFiles(dataDirectory), cancellationToken);

        TotalEntryCount = total;
        IsBusy = false;
        Status = $"{discovered.Count} .arc file(s) · {total:N0} entries · {standalone.Count} standalone images · {unreadable.Count} unreadable files. Source files are read-only.";
    }

    private CatalogTreeNode BuildCategory(string name, List<ArchiveDiscovery> group, string unit)
    {
        var node = new CatalogTreeNode(name, $"{group.Count} {(group.Count == 1 ? unit : unit + "s")}", CatalogNodeKind.Category, null, null, null);
        foreach (ArchiveDiscovery discovery in group)
            node.Children.Add(BuildArchive(discovery));
        return node;
    }

    private CatalogTreeNode BuildStandaloneGroup(string name, List<ArchiveDiscovery> files)
    {
        var node = new CatalogTreeNode(name, $"{files.Count} {(files.Count == 1 ? "file" : "files")}", CatalogNodeKind.Category, null, null, null);
        foreach (ArchiveDiscovery discovery in files)
        {
            (AssetFormat? format, string summary) = DescribeStandalone(discovery);
            // The name is handed to the detector as well: one family of payloads leads with its own
            // name and that is the only thing identifying them, and for a file in the data directory
            // the name is the file name.
            node.Children.Add(new CatalogTreeNode(discovery.Archive, summary, CatalogNodeKind.StandaloneImage, discovery, discovery.Note, format));
        }
        return node;
    }

    private CatalogTreeNode BuildUnreadableGroup(List<ArchiveDiscovery> files)
    {
        var node = new CatalogTreeNode(UnreadableGroupName, $"{files.Count} {(files.Count == 1 ? "file" : "files")}", CatalogNodeKind.Category, null, null, null);
        foreach (ArchiveDiscovery discovery in files)
            node.Children.Add(new CatalogTreeNode(discovery.Archive, "could not be read", CatalogNodeKind.StandaloneImage, discovery, discovery.Note, null));
        return node;
    }

    private static CatalogTreeNode BuildArchive(ArchiveDiscovery discovery)
    {
        int count = discovery.Entries.Count;
        string summary = discovery.Note is not null
            ? "could not be read"
            : count == 1 ? "1 entry" : $"{count:N0} entries";
        return new CatalogTreeNode(discovery.Archive, summary, CatalogNodeKind.Archive, discovery, discovery.Note, null);
    }

    // What one of the four files actually is, read from its own leading bytes. The catalog's note
    // says what the archive reader made of it, and for a bitmap behind an .arc name that is an
    // archive-format complaint about a file that is perfectly readable as an image - so the label a
    // user reads first is the one derived from the bytes.
    private (AssetFormat? Format, string Summary) DescribeStandalone(ArchiveDiscovery discovery)
    {
        try
        {
            byte[] probe = ReadLeadingBytes(Path.Combine(_dataDirectory, discovery.Archive));
            AssetFormat format = AssetFormatDetector.Detect(probe, discovery.Archive);
            string text = format.Detail is null ? format.Name : $"{format.Name} — {format.Detail}";
            bool image = format.Kind is AssetKind.Texture or AssetKind.Image;
            return (format, image ? text : $"{text} — not an image");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (null, "could not be read");
        }
    }

    // ---- selection ----------------------------------------------------------------------------

    public async Task SelectArchivePathAsync(string archivePath)
    {
        string fullPath = Path.GetFullPath(archivePath);
        string archiveName = Path.GetFileName(fullPath);
        string directory = Path.GetDirectoryName(fullPath)!;
        if (!string.Equals(_dataDirectory, directory, StringComparison.OrdinalIgnoreCase))
        {
            lock (_tableGate) _tables.Clear();
        }
        _dataDirectory = directory;
        ResolvedDataDirectory = directory;
        ArchiveDiscovery discovery;
        try
        {
            discovery = await Task.Run(() =>
            {
                using var stream = File.OpenRead(fullPath);
                ArcArchive archive = new ArcArchiveReader(stream).Read(archiveName);
                string category = AssetCategory.ForArchiveFileName(archiveName) ?? Path.GetFileNameWithoutExtension(archiveName);
                AssetCatalogEntry[] entries = archive.Entries.Select(entry => new AssetCatalogEntry(
                    category, archiveName, entry.Name, entry.Offset, entry.Size, entry.StoredCrc, entry.StoredTimestamp)).ToArray();
                return new ArchiveDiscovery(archiveName, category, entries, null);
            });
        }
        catch (Exception error) when (error is ArcFormatException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            SelectedNode = null;
            SetArchiveRows([]);
            ClearInspection();
            Preview.Clear();
            Status = $"{archiveName}: {error.Message}";
            return;
        }

        await SelectNodeAsync(BuildArchive(discovery));
    }

    public async Task SelectLooseFileAsync(string filePath)
    {
        string fullPath = Path.GetFullPath(filePath);
        string directory = Path.GetDirectoryName(fullPath)!;
        if (!string.Equals(_dataDirectory, directory, StringComparison.OrdinalIgnoreCase))
        {
            lock (_tableGate) _tables.Clear();
        }
        _dataDirectory = directory;
        ResolvedDataDirectory = directory;
        try
        {
            byte[] leading = await Task.Run(() => ReadLeadingBytes(fullPath));
            AssetFormat format = AssetFormatDetector.Detect(leading, Path.GetFileName(fullPath));
            var node = new CatalogTreeNode(Path.GetFileName(fullPath), format.Name,
                CatalogNodeKind.LooseFile, null, null, format);
            await SelectNodeAsync(node);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            SelectedNode = null;
            SetArchiveRows([]);
            ClearInspection();
            Preview.Clear();
            Status = $"Could not inspect {Path.GetFileName(fullPath)}: {error.Message}";
        }
    }

    public async Task SelectNodeAsync(CatalogTreeNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        // Choosing an archive ends a whole-install search. The user asked for this archive, and the
        // global results are not it; leaving them on screen would answer neither request.
        if (_searchActive) EndSearch();

        // Invalidated up front, before anything is read, so a decode still in flight from the previous
        // selection cannot land in this one. The same reasoning as MainWindowViewModel's.
        int generation = ++_selectionGeneration;
        Renew(ref _previewCts);
        SelectedNode = node;
        if (_showPcJbspPartitions) Preview.RenderMode = _renderModeBeforeJbsp;
        _selectedEntry = null;
        _showPcJbspPartitions = false;
        _selectedEntryMetadataText = "";
        RefreshPcJbspPreviewProperties();
        ClearInspection();
        SetArchiveRows([]);
        NoteText = node.Note;
        Preview.Clear();

        if (node.Kind == CatalogNodeKind.Category)
        {
            Status = $"{node.Name}: choose an archive.";
            return;
        }

        if (node.Kind is CatalogNodeKind.StandaloneImage or CatalogNodeKind.LooseFile)
        {
            await PreviewStandaloneAsync(node, generation);
            return;
        }

        ArchiveDiscovery discovery = node.Discovery
            ?? throw new ArgumentException("An archive node carries the discovery it was built from.", nameof(node));

        if (discovery.Entries.Count == 0)
        {
            // Two different things, and only one of them is a note: an archive that parses and ships
            // nothing, and a file that could not be read at all.
            Status = discovery.Note
                ?? $"{node.Name} holds 0 entries. The archive parses and ships none, so there is nothing to list.";
            return;
        }

        Renew(ref _listingCts);
        CancellationToken token = _listingCts.Token;
        Status = $"Reading {node.Name}…";

        CatalogEntryRow[] rows;
        try
        {
            rows = await Task.Run(() => BuildRows(discovery, token), token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception error) when (IsPayloadFailure(error))
        {
            if (generation == _selectionGeneration)
                Status = $"{node.Name}: {error.Message}";
            return;
        }

        if (generation != _selectionGeneration || token.IsCancellationRequested)
            return;

        SetArchiveRows(rows);
        Status = $"{node.Name}: {rows.Length:N0} entries. Select one to preview it.";
    }

    public async Task SelectEntryAsync(CatalogEntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        int generation = ++_selectionGeneration;
        Renew(ref _previewCts);
        CancellationToken token = _previewCts.Token;
        AssetFormat format = row.Format;
        // Routed per request rather than reused from a field: the view model holds one provider
        // for its lifetime, and audio has to be readable whatever was selected last.
        IPreviewProvider provider = ProviderFor(format);
        Preview.Clear();
        ClearAudioPreview();
        if (_showPcJbspPartitions) Preview.RenderMode = _renderModeBeforeJbsp;
        _selectedEntry = row;
        _showPcJbspPartitions = false;
        _selectedEntryMetadataText = "";
        RefreshPcJbspPreviewProperties();
        RefreshExportAvailability();
        MetadataText = $"Name: {row.Name}\nCategory: {row.Entry.Category}\nArchive: {row.Entry.Archive}\nFormat: {row.FormatText}\nSize: {row.SizeText}\nOffset: {row.OffsetText}\nStored CRC: {row.CrcText}";
        HexText = "Reading…";
        TextPreview = "Reading…";
        try
        {
            string dataDirectory = _dataDirectory;
            AssetInspection inspection = await Task.Run(() => InspectEither(row, dataDirectory, token), token);
            if (generation != _selectionGeneration) return;
            MetadataText += $"\nSHA-256: {inspection.Sha256}";
            HexText = inspection.Hex;
            TextPreview = inspection.Text;

            // Bundle textures, when the entry is one. Deliberately only when the list comes back
            // non-empty: BundleTextureReader returning nothing means "not a texture section" at
            // least as often as "no textures", so printing "no textures" would be a claim this
            // format cannot support.
            IReadOnlyList<BundleTexture> bundle = await Task.Run(() => BundleTexturesFor(row.Entry), token);
            if (generation != _selectionGeneration) return;
            if (bundle.Count > 0)
                MetadataText += "\n\nTextures in this bundle:\n" + DescribeBundleTextures(bundle);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception error) when (IsPayloadFailure(error))
        {
            if (generation != _selectionGeneration) return;
            HexText = TextPreview = $"Inspection unavailable: {error.Message}";
        }

        _selectedEntryMetadataText = MetadataText;

        string audioArchive = row.LoosePath is null ? Path.GetFileName(row.Entry.Archive).ToLowerInvariant() : "";
        if (audioArchive is "sounds.arc" or "audiostr.arc" or "samples.arc")
        {
            try
            {
                var index = await Task.Run(() => PcAudioResources.Find(_dataDirectory), token)
                    ?? throw new InvalidDataException("No PC audio resource tables found beside this archive.");
                IReadOnlyList<PcAudioResource> clips;
                if (audioArchive == "sounds.arc")
                {
                    byte[] cueBytes = await Task.Run(() => ReadEitherPayload(row), token);
                    clips = index.CueClips(cueBytes);
                }
                else
                {
                    var resource = audioArchive == "audiostr.arc" ? index.Stream(row.Entry.StoredCrc) : index.Sample(row.Entry.StoredCrc);
                    clips = resource is null ? [] : [resource];
                }
                if (generation != _selectionGeneration) return;
                if (clips.Count == 0) throw new InvalidDataException("No unambiguous linked PC audio resource found.");
                Preview.ShowAudio(row.Name, audioArchive == "audiostr.arc"
                    ? "Stream reference → Bink audio in Dee"
                    : $"{clips.Count} linked sample clip(s) → PCM in Geb, or archive ADPCM fallback");
                foreach (var clip in clips) AudioClips.Add(clip);
                OnPropertyChanged(nameof(HasAudioClips));
                MetadataText += "\n\nLinked audio (asset identities):\n" + string.Join("\n", clips.Select(clip => $"{clip.Name} · {clip.Identity:x8} · {clip.Path}"));
                _selectedAudioClip = clips[0];
                OnPropertyChanged(nameof(SelectedAudioClip));
                await SelectAudioClipAsync(clips[0], generation);
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (IsPayloadFailure(error))
            {
                if (generation == _selectionGeneration) Status = $"Audio reference unavailable: {error.Message}";
            }
            return;
        }

        if (format.Kind == AssetKind.Audio || format.Name == "Bink media")
        {
            try
            {
                byte[] bytes = await Task.Run(() => ReadEitherPayload(row), token);
                if (generation != _selectionGeneration) return;
                await Audio.LoadAsync(bytes, row.AudioAlias ?? row.Name, token);
                if (generation != _selectionGeneration) return;
                if (format.Name == "Bink media" && await TryShowBinkVideoPreviewAsync(bytes, row.AudioAlias ?? row.Name, generation, token))
                    return;
                PreviewResult audioResult = provider.CanPreview(format)
                    ? await provider.LoadAsync(new PreviewRequest(bytes, row.Name, format), token)
                    : new PreviewResult(PreviewResultKind.Ready, null, null, null, "Audio preview uses the transport controls.");
                if (generation != _selectionGeneration) return;
                Preview.Show(audioResult, format);
                Preview.ShowAudio(row.AudioAlias ?? row.Name, format.Name == "Bink media" ? "Bink audio stream" : "Audio transport preview");
                Status = Audio.Status;
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (IsPayloadFailure(error))
            {
                if (generation == _selectionGeneration) Status = $"Audio unavailable: {error.Message}";
            }
            return;
        }

        // Inspection streams every selected payload. Only a claimed preview format needs
        // a full byte buffer and a decoder invocation.
        if (IsLevelEntry(row))
        {
            string directory = _dataDirectory;
            try
            {
                ModelSurface surface = await Task.Run(() => LoadLevelMesh(row.Name, directory, token), token);
                if (generation != _selectionGeneration) return;
                Preview.ShowSurface(surface, previewDescription:
                    "Matching models.arc static level mesh. Placed object instances are not assembled.");
                MetadataText = _selectedEntryMetadataText + "\n\nPreview source: matching models.arc static mesh; level instances are not assembled.";
                Status = $"{row.Name}: textured level mesh • placed objects not yet included.";
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (IsPayloadFailure(error))
            {
                if (generation != _selectionGeneration) return;
                Preview.Show(new PreviewResult(PreviewResultKind.Failed, null, null, null, error.Message), format);
                Status = $"{row.Name}: {error.Message}";
            }
            return;
        }

        if (row.Entry.Archive.Equals("fonts.arc", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (await TryShowPcFontAtlasPreviewAsync(row, generation, token)) return;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception error) when (IsPayloadFailure(error))
            {
                if (generation != _selectionGeneration) return;
                Preview.Show(new PreviewResult(PreviewResultKind.Failed, null, null, null, error.Message), format);
                Status = $"{row.Name}: font atlas preview unavailable. {error.Message}";
                return;
            }
        }

        if (!provider.CanPreview(format))
        {
            Preview.Show(new PreviewResult(PreviewResultKind.Unsupported, null, null, null, null), format);
            Status = $"{row.Name}: nothing in this build renders a {format.Name}.";
            return;
        }

        Status = $"Reading {row.Name}…";
        PreviewResult result;
        byte[]? modelBytes = null;
        try
        {
            byte[] bytes = await Task.Run(() => ReadEitherPayload(row), token);
            if (generation != _selectionGeneration) return;
            // A model is the one kind the pane can turn, and turning needs the vertices rather than
            // the PNG: a drag redraws from the same points at every mouse move, so the payload is
            // handed on as well. The same array the provider was given, not a second read of it.
            if (format.Kind is AssetKind.Model)
            {
                modelBytes = bytes;
                string sourceDirectory = _dataDirectory;
                try
                {
                    if (format.Name == Ps2IconReader.FormatName)
                    {
                        Ps2IconAsset icon = await Task.Run(() => Ps2IconReader.Read(bytes, token), token);
                        if (generation != _selectionGeneration) return;
                        Preview.ShowSurface(icon.Surface);
                        Status = $"{row.Name}: PS2 save icon · {icon.Surface.TriangleCount:N0} triangles · static shape 0 preview.";
                        return;
                    }

                    ModelSurface surface = await Task.Run(() => ModelSurfaceReader.Load(bytes, sourceDirectory, token), token);
                    if (generation != _selectionGeneration) return;
                    if (surface.TriangleCount > 0)
                    {
                        IReadOnlyList<CharacterRig> rigs = [];
                        IReadOnlyList<AnimationClipSummary> animations = [];
                        string? skeletonLoadError = null;
                        string? animationLoadError = null;
                        try
                        {
                            rigs = await Task.Run(() => ReadCharacterRigs(sourceDirectory, token), token);
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or ArgumentException)
                        {
                            skeletonLoadError = error.Message;
                            MetadataText += $"\nSkeleton reader: {error.Message}";
                        }
                        try
                        {
                            animations = await Task.Run(() => ReadAnimationSummaries(sourceDirectory, token), token);
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or ArgumentException)
                        {
                            animationLoadError = error.Message;
                        }
                        if (generation != _selectionGeneration) return;
                        bool verifiedOriginalSkinPalette = false;
                        byte[]? originalModelBytes = RetargetedSkinRigResolver.ResolveOriginalModelPayload(
                            sourceDirectory, row.Name, bytes);
                        if (originalModelBytes is not null)
                        {
                            try
                            {
                                ModelSurface originalSurface = ModelSurfaceReader.Read(originalModelBytes, token);
                                surface = surface.WithSkinBindingsFrom(originalSurface);
                                verifiedOriginalSkinPalette = true;
                            }
                            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or
                                                          IOException or ArgumentException)
                            {
                                MetadataText += $"\nOriginal skin palette was not applied: {error.Message}";
                            }
                        }
                        Preview.ShowSurface(surface, rigs, row.Name, skeletonLoadError, animations,
                            animationLoadError, verifiedOriginalSkinPalette);
                        Status = $"{row.Name}: {surface.TriangleCount:N0} triangles, {surface.Textures.Count:N0} linked base textures.";
                        return;
                    }
                }
                catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or ArgumentException)
                {
                    // Preserve the vertex fallback when a model format is not supported yet.
                    if (generation != _selectionGeneration) return;
                    MetadataText += $"\nSurface reader: {error.Message}";
                }
            }
            result = await provider.LoadAsync(new PreviewRequest(bytes, row.Entry.EntryName, format), token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception error) when (IsPayloadFailure(error))
        {
            result = new PreviewResult(PreviewResultKind.Failed, null, null, null, error.Message);
        }

        if (generation != _selectionGeneration)
            return;

        Preview.Show(result, format, modelBytes);
        Status = Describe(row, result);
    }

    private async Task<bool> TryShowPcFontAtlasPreviewAsync(CatalogEntryRow row, int generation, CancellationToken token)
    {
        byte[] fontBytes = await Task.Run(() => ReadEitherPayload(row), token);
        if (!Gizmo86.Core.Fonts.PcGameFontMetadataReader.TryRead(fontBytes, out var font, out _) || font is null)
            return false;
        var atlas = await Task.Run(() => Gizmo86.Core.Fonts.PcGameFontAtlasReader.Read(_dataDirectory, font, token), token);
        var format = new AssetFormat(AssetKind.Texture, "TXFL texture",
            $"{atlas.Texture.Header.Width}x{atlas.Texture.Header.Height} font atlas · stored ID {atlas.StoredCrc:X8}");
        IPreviewProvider atlasProvider = ProviderFor(format);
        PreviewResult result = await atlasProvider.LoadAsync(
            new PreviewRequest(atlas.RawTextureBytes, atlas.TextureEntryName, format), token);
        if (generation != _selectionGeneration) return true;
        Preview.Show(result, format);
        MetadataText += $"\nFont atlas: textures.arc/{atlas.TextureEntryName} · stored ID {atlas.StoredCrc:X8} · {atlas.Texture.Header.Width} × {atlas.Texture.Header.Height}";
        Status = $"{row.Name}: font atlas {atlas.Texture.Header.Width} × {atlas.Texture.Header.Height}.";
        return true;
    }

    // The four files behind .arc names are read from the data directory, not from an archive: the
    // catalog returned them with an empty entry list and a note, so there is no entry to open and no
    // archive whose table it is in. It is the only read path in this type that does not go through
    // ArcArchiveReader, and it is separate so that stays visible.
    private async Task PreviewStandaloneAsync(CatalogTreeNode node, int generation)
    {
        CancellationToken token = _previewCts.Token;
        AssetFormat format = node.Format ?? new AssetFormat(AssetKind.Unknown, "data", node.Note);
        IPreviewProvider provider = ProviderFor(format);
        MetadataText = $"Name: {node.Name}\nCategory: {(node.Kind == CatalogNodeKind.StandaloneImage ? "Images" : "Loose file")}\nFormat: {format.Name}";
        try
        {
            AssetInspection inspection = await Task.Run(() =>
            {
                using var file = File.OpenRead(Path.Combine(_dataDirectory, node.Name));
                return AssetInspection.Read(file, token);
            }, token);
            if (generation != _selectionGeneration) return;
            MetadataText += $"\nSHA-256: {inspection.Sha256}";
            HexText = inspection.Hex;
            TextPreview = inspection.Text;
        }
        catch (OperationCanceledException) { return; }
        catch (Exception error) when (IsPayloadFailure(error))
        { if (generation != _selectionGeneration) return; HexText = TextPreview = error.Message; }

        PreviewResult result;
        if (!provider.CanPreview(format) && format.Kind != AssetKind.Audio && format.Name != "Bink media")
        {
            result = new PreviewResult(PreviewResultKind.Unsupported, null, null, null, null);
        }
        else
        {
            Status = $"Reading {node.Name}…";
            try
            {
                string path = Path.Combine(_dataDirectory, node.Name);
                byte[] bytes = await Task.Run(() => File.ReadAllBytes(path), token);
                if (generation != _selectionGeneration) return;
                if (format.Kind == AssetKind.Audio || format.Name == "Bink media")
                {
                    await Audio.LoadAsync(bytes, PcAudioResources.DisplayAlias(path) ?? node.Name, token);
                    if (generation != _selectionGeneration) return;
                }
                if (format.Name == "Bink media" && await TryShowBinkVideoPreviewAsync(bytes, node.Name, generation, token))
                    return;
                if (format.Kind == AssetKind.Model)
                {
                    string sourceDirectory = _dataDirectory;
                    ModelSurface surface = await Task.Run(() => ModelSurfaceReader.Load(bytes, sourceDirectory, token), token);
                    if (generation != _selectionGeneration) return;
                    if (surface.TriangleCount > 0) { Preview.ShowSurface(surface); Status = $"{node.Name}: {surface.TriangleCount:N0} triangles."; return; }
                }
                result = provider.CanPreview(format)
                    ? await provider.LoadAsync(new PreviewRequest(bytes, node.Name, format), token)
                    : new PreviewResult(PreviewResultKind.Ready, null, null, null, "Audio preview uses the transport controls.");
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                result = new PreviewResult(PreviewResultKind.Failed, null, null, null, error.Message);
            }
        }

        if (generation != _selectionGeneration)
            return;

        Preview.Show(result, format);
        if (Audio.HasAudio) Preview.ShowAudio(PcAudioResources.DisplayAlias(Path.Combine(_dataDirectory, node.Name)) ?? node.Name,
            format.Name == "Bink media" ? "Bink audio stream" : "Audio transport preview");
        Status = $"{node.Name}: {Describe(format, result)}";
    }

    // ---- thumbnails ---------------------------------------------------------------------------

    // Cuts the current entries into bands of CardsPerRow, in entry order. Rebuilt rather than
    // adjusted in place because a width change renumbers every band after the first, and one
    // property change is cheaper than telling a grid which of its items moved.
    private void RebandThumbnails()
    {
        CatalogEntryRow[] entries = _searchActive ? _searchRows : _entries;
        if (entries.Length == 0)
        {
            ThumbnailBands = [];
            return;
        }

        int perRow = _cardsPerRow;
        var bands = new ThumbnailBand[(entries.Length + perRow - 1) / perRow];
        for (int start = 0, band = 0; start < entries.Length; start += perRow, band++)
        {
            int length = Math.Min(perRow, entries.Length - start);
            var cells = new CatalogEntryRow[length];
            Array.Copy(entries, start, cells, 0, length);
            bands[band] = new ThumbnailBand(cells);
        }
        ThumbnailBands = bands;
    }

    // Produces one entry's thumbnail if it is not already held, and returns the bytes it published
    // for the row - or null when it published none, which is also the answer for a decode that
    // finished under a cache epoch that has since moved: the cache store and the row assignment both
    // refuse those bytes, and so does this, so a public method cannot hand back what the two writers
    // beside it have already refused. Concurrent callers asking for the same entry share one decode
    // rather than starting two, which matters because the grid asks for a row again every time it
    // scrolls back into view.
    public async Task<byte[]?> EnsureThumbnailAsync(CatalogEntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        IPreviewProvider provider = ProviderFor(row.Format);
        if (!provider.CanPreview(row.Format) && !IsLevelEntry(row))
        {
            // Told to the row rather than left to the caption's default, so a cell whose decode has
            // not arrived and a cell nothing will ever render stop saying the same thing. The
            // model's own claim is the only thing that can answer it, which is why this is here and
            // not in the row.
            row.MarkNoPreview();
            return null;
        }

        ThumbnailKey key = row.Key;
        int epoch;
        Task<PreviewResult> work;
        bool startedHere;
        lock (_cacheGate)
        {
            epoch = _cacheEpoch;
            if (_cache.TryGetValue(key, out LinkedListNode<CacheSlot>? slot))
            {
                // A hit also makes this entry the most recent. Without that move the cache is an
                // evict-oldest one, and an entry the user keeps coming back to is the first to go.
                _recent.Remove(slot);
                _recent.AddFirst(slot);
                return slot.Value.Png;
            }

            if (!_inFlight.TryGetValue(key, out work!))
            {
                work = ProduceThumbnailAsync(row, provider, _thumbnailCts.Token, epoch);
                _inFlight[key] = work;
                startedHere = true;
            }
            else
            {
                startedHere = false;
            }
        }

        PreviewResult result;
        try
        {
            result = await work;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            if (startedHere)
            {
                lock (_cacheGate)
                {
                    // Removed by identity, not by key: a clear between the registration and here
                    // empties the map, and a second caller may have registered a fresh decode under
                    // the same key. Removing that one would leave two decodes running for one entry
                    // and a cache neither of them could find.
                    if (_inFlight.TryGetValue(key, out Task<PreviewResult>? current) && ReferenceEquals(current, work))
                        _inFlight.Remove(key);
                }
            }
        }

        if (result.Kind == PreviewResultKind.Ready && result.Png is not null && CacheEpochIs(epoch))
        {
            // Under the same epoch as the decode. The cache was emptied and refilled at another bound
            // while this was running, so the row is left holding what it had rather than the bytes
            // that are now stale - and this returns nothing rather than handing back bytes that were
            // not published, which is the same guard the other two writers of these bytes obey.
            row.Thumbnail = result.Png;
            return result.Png;
        }

        return null;
    }

    private bool CacheEpochIs(int epoch)
    {
        lock (_cacheGate) return _cacheEpoch == epoch;
    }

    // What the grid asks for, one row at a time as cells are realised. Sequential by design: each call
    // is awaited before the next row's is asked for, which is what keeps a scroll from queueing a
    // decode per row it passed through.
    public async Task EnsureThumbnailsAsync(IEnumerable<CatalogEntryRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        foreach (CatalogEntryRow row in rows)
            await EnsureThumbnailAsync(row);
    }

    // Empties the cache and moves the epoch, and the in-flight map with it. Every one of those three
    // is load-bearing: the map holds a task whose result is the previous bound's bytes, and a caller
    // who asked after the clear must not be answered from it.
    public void ClearThumbnailCache()
    {
        lock (_cacheGate)
        {
            _cache.Clear();
            _recent.Clear();
            _inFlight.Clear();
            _cacheEpoch++;
        }
    }

    public async Task TogglePcJbspPartitionPreviewAsync()
    {
        CatalogEntryRow? row = _selectedEntry;
        if (row is null || !IsLevelEntry(row)) return;

        bool previousMode = _showPcJbspPartitions;
        if (!previousMode) _renderModeBeforeJbsp = Preview.RenderMode;
        _showPcJbspPartitions = !previousMode;
        RefreshPcJbspPreviewProperties();
        int generation = ++_selectionGeneration;
        Renew(ref _previewCts);
        CancellationToken token = _previewCts.Token;
        string directory = _dataDirectory;

        try
        {
            if (_showPcJbspPartitions)
            {
                PcJbspPartitionPreview partitionPreview = await Task.Run(() =>
                {
                    byte[] payload = ReadEitherPayload(row);
                    return PcJbspLevelReader.ReadPartitionSurface(payload, token);
                }, token);
                if (generation != _selectionGeneration) return;
                Preview.ShowSurface(partitionPreview.Surface, previewDescription:
                    "JBSP partition structure reconstructed from measured PC level records. These polygons are not the visible level geometry or Havok collision shapes.");
                Preview.RenderMode = PreviewRenderMode.Wireframe;
                MetadataText = _selectedEntryMetadataText +
                    "\n\nPreview source: JBSP partition polygons (empirically reconstructed). " +
                    "Not the rendered level surface or Havok collision geometry.";
                Status = $"{row.Name}: {partitionPreview.PolygonCount:N0} JBSP partition polygons · " +
                    $"{partitionPreview.Surface.TriangleCount:N0} preview triangles. Spatial partition only; not terrain or exact collision.";
            }
            else
            {
                ModelSurface surface = await Task.Run(() => LoadLevelMesh(row.Name, directory, token), token);
                if (generation != _selectionGeneration) return;
                Preview.ShowSurface(surface, previewDescription:
                    "Matching models.arc static level mesh. Placed object instances are not assembled.");
                Preview.RenderMode = _renderModeBeforeJbsp;
                MetadataText = _selectedEntryMetadataText +
                    "\n\nPreview source: matching models.arc static mesh; level instances are not assembled.";
                Status = $"{row.Name}: textured level mesh · placed objects not included.";
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (IsPayloadFailure(error))
        {
            if (generation != _selectionGeneration) return;
            _showPcJbspPartitions = previousMode;
            RefreshPcJbspPreviewProperties();
            Status = $"{row.Name}: preview switch failed; the current preview is still shown. {error.Message}";
        }
    }

    private async Task<PreviewResult> ProduceThumbnailAsync(CatalogEntryRow row, IPreviewProvider provider, CancellationToken token, int epoch)
    {
        await _thumbnailWork.WaitAsync(token).ConfigureAwait(false);
        try
        {
            string directory = _dataDirectory;
            if (row.Format.Kind == AssetKind.Model || IsLevelEntry(row))
            {
                try
                {
                    PreviewResult meshResult = await Task.Run(() =>
                    {
                        ModelSurface surface;
                        if (IsLevelEntry(row))
                        {
                            surface = LoadLevelMesh(row.Name, directory, token);
                        }
                        else
                        {
                            byte[] payload = ReadEitherPayload(row);
                            surface = row.Format.Name == Ps2IconReader.FormatName
                                ? Ps2IconReader.Read(payload, token).Surface
                                : ModelSurfaceReader.Load(payload, directory, token);
                        }
                        if (surface.TriangleCount == 0) throw new InvalidDataException("No mesh triangles available.");
                        int edge = TexturePreviewProvider.ThumbnailEdge;
                        byte[] rgba = ModelSurfaceRasterizer.Render(surface, edge, surface.PreferredPreviewYaw ?? -.25f, surface.PreferredPreviewPitch ?? .12f, token);
                        using var png = new MemoryStream();
                        PngWriter.WritePng(png, edge, edge, rgba);
                        return new PreviewResult(PreviewResultKind.Ready, png.ToArray(), edge, edge, null);
                    }, token).ConfigureAwait(false);
                    Store(row.Key, meshResult.Png!, epoch);
                    return meshResult;
                }
                catch (Exception error) when (IsPayloadFailure(error) && !IsLevelEntry(row))
                {
                    // Unsupported mesh formats retain the existing point thumbnail fallback.
                }
            }
            byte[] bytes = await Task.Run(() => ReadEitherPayload(row), token).ConfigureAwait(false);
            PreviewResult result = await provider.LoadAsync(
                new PreviewRequest(bytes, row.Entry.EntryName, row.Format), token).ConfigureAwait(false);

            if (result.Kind == PreviewResultKind.Ready && result.Png is not null)
                Store(row.Key, result.Png, epoch);
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error) when (IsPayloadFailure(error))
        {
            // Not cached: a failed read is worth retrying, and an entry nobody can read has no reason
            // to occupy one of the cache's slots.
            return new PreviewResult(PreviewResultKind.Failed, null, null, null, error.Message);
        }
        finally
        {
            _thumbnailWork.Release();
        }
    }

    // Insertion at the front and eviction from the back, which is all an LRU is. The bound is on the
    // number of entries rather than on their size, because nothing here knows an entry's size before
    // it has been encoded.
    private void Store(ThumbnailKey key, byte[] png, int epoch)
    {
        lock (_cacheGate)
        {
            // The epoch this decode started under is not the current one, so the cache it was going
            // to land in has been emptied since and something else may already own this key. These
            // bytes were encoded at the previous bound and are dropped rather than kept.
            if (_cacheEpoch != epoch)
                return;

            if (_cache.TryGetValue(key, out LinkedListNode<CacheSlot>? existing))
            {
                _recent.Remove(existing);
                existing.Value = existing.Value with { Png = png };
                _recent.AddFirst(existing);
                return;
            }

            LinkedListNode<CacheSlot> node = _recent.AddFirst(new CacheSlot(key, png));
            _cache[key] = node;
            while (_recent.Count > _cacheCapacity)
            {
                LinkedListNode<CacheSlot> oldest = _recent.Last!;
                _recent.RemoveLast();
                _cache.Remove(oldest.Value.Key);
            }
        }
    }

    // What a read of an entry's payload can fail with, named once because three call sites catch it.
    // ArcFormatException and InvalidDataException both derive from Exception rather than from
    // IOException - InvalidDataException lives in the System.IO namespace and is not an IOException -
    // so a filter reading "IOException" alone lets a stale offset out as an unhandled exception. That
    // is not a hypothetical: MatchEntry's own refusal was thrown out of SelectEntryAsync and out of a
    // SelectionChanged handler that discards its task.
    private static bool IsPayloadFailure(Exception error) =>
        error is ArcFormatException or InvalidDataException or IOException or UnauthorizedAccessException;

    // ---- reading ------------------------------------------------------------------------------

    // Probes every entry's leading bytes once, when its archive is selected, so the format column is
    // filled from the entry's own bytes rather than from its name. Over the whole installed catalog
    // that is 16,322 reads of at most 256 bytes each - AssetFormatDetector.ProbeLength - and
    // selecting all sixteen readable archives in turn measured 301 ms, with the 3,584-entry
    // scripts.arc taking 80.8 ms of it and the two next largest, shaders.arc and samples.arc, 44.1 ms
    // and 42.9 ms (2026-09-30) - which is why it is deferred to the selection rather than done for all
    // sixteen archives at load.
    private CatalogEntryRow[] BuildRows(ArchiveDiscovery discovery, CancellationToken token)
    {
        OpenArchive archive = OpenArchiveFile(discovery.Archive);
        using FileStream stream = archive.Stream;

        var rows = new CatalogEntryRow[discovery.Entries.Count];
        for (int i = 0; i < rows.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            AssetCatalogEntry entry = discovery.Entries[i];
            ArcEntry arc = MatchEntry(archive.Cached, entry);
            var probe = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, arc.Size)];
            using Stream payload = archive.Reader.OpenEntry(arc);
            payload.ReadExactly(probe);
            // The entry's own name travels with the probe because some payload families lead with it.
            AssetFormat format = entry.Archive.ToLowerInvariant() switch
            {
                "levels.arc" => new AssetFormat(AssetKind.Data, "Pitfall PC level",
                    "Level resource package. Select Text for the bounded JBSP block map; full display geometry, Havok data and entity records remain undecoded."),
                "scripts.arc" => new AssetFormat(AssetKind.Script, "Pitfall event script",
                    "Compiled ERScript data. Select Text for a readable partial disassembly; original bytes remain in Hex and raw export."),
                "shaders.arc" => new AssetFormat(AssetKind.Data, "Pitfall shader definition",
                    "Structured layer data. Select Text for decoded fields; unknown meanings and trailer bytes remain explicit."),
                "particle.arc" => new AssetFormat(AssetKind.Data, "Pitfall particle definition",
                    "Structured numeric record. Select Text for the measured word layout; field meanings are not yet confirmed."),
                "characte.arc" => new AssetFormat(AssetKind.Data, "Pitfall character rig",
                    "Skeleton and reference-pose data. Select Text for bones, hierarchy and known transforms."),
                "animatio.arc" => new AssetFormat(AssetKind.Data, "Pitfall animation clip",
                    "Compressed character animation. Select Text for decoded channel references, tracks and events."),
                "sounds.arc" => new AssetFormat(AssetKind.Audio, "Pitfall sound cue",
                    "Cue parameters and sample references. Select Text for linked sample names; cue playback effects remain unsimulated."),
                "audiostr.arc" => new AssetFormat(AssetKind.Audio, "Pitfall audio-stream reference",
                    "Four-byte stream metadata linked by StoredCrc to a Dee resource; this payload is not audio."),
                "quickdat.arc" => new AssetFormat(AssetKind.Data, "Pitfall quick-data record",
                    "Typed binary data with an identified leading tag; the remaining record schema is unresolved."),
                _ => AssetFormatDetector.Detect(probe, entry.EntryName),
            };
            rows[i] = new CatalogEntryRow(entry, format);
        }
        return rows;
    }

    private AssetInspection InspectEntry(AssetCatalogEntry entry, string dataDirectory, CancellationToken token)
    {
        ScriptResourceKeyIndex? scriptResourceKeyIndex =
            string.Equals(entry.Archive, "scripts.arc", StringComparison.OrdinalIgnoreCase)
                ? GetScriptResourceKeyIndex(dataDirectory, token)
                : null;
        OpenArchive archive = OpenArchiveFile(entry.Archive);
        using FileStream stream = archive.Stream;
        ArcEntry arcEntry = MatchEntry(archive.Cached, entry);
        using Stream payload = archive.Reader.OpenEntry(arcEntry);
        if (scriptResourceKeyIndex is not null)
            return GameScriptDisassembler.Inspect(payload, entry.EntryName, token, scriptResourceKeyIndex);
        if (string.Equals(entry.Archive, "fonts.arc", StringComparison.OrdinalIgnoreCase) && arcEntry.Size is 8563 or 10000)
        {
            token.ThrowIfCancellationRequested();
            using var copy = new MemoryStream();
            payload.CopyTo(copy);
            byte[] bytes = copy.ToArray();
            copy.Position = 0;
            AssetInspection inspection = AssetInspection.Read(copy, token);
            if (Gizmo86.Core.Fonts.PcGameFontMetadataReader.TryRead(bytes, out var font, out _))
                return inspection with { Text = System.Text.Json.JsonSerializer.Serialize(font,
                    new System.Text.Json.JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }) };
            return inspection;
        }
        if (string.Equals(entry.Archive, "datasets.arc", StringComparison.OrdinalIgnoreCase) && arcEntry.Size > 0 && arcEntry.Size <= 64 * 1024 * 1024)
        {
            token.ThrowIfCancellationRequested();
            using var copy = new MemoryStream();
            payload.CopyTo(copy);
            byte[] bytes = copy.ToArray();
            copy.Position = 0;
            AssetInspection inspection = AssetInspection.Read(copy, token);
            var sections = PcDatasetFirstSectionReader.ReadSupportedSections(bytes);
            if (sections.Count == 0) return inspection;
            uint declared = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(9));
            var report = new { status = sections.Count == declared ? "All declared section headers parsed; payloads remain raw." : "Partial: parsing stopped at an unsupported or invalid section.",
                declaredSections = declared, parsedSections = sections.Count, sections };
            return inspection with { Text = System.Text.Json.JsonSerializer.Serialize(report,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }) };
        }
        if (string.Equals(entry.Archive, "quickdat.arc", StringComparison.OrdinalIgnoreCase) && arcEntry.Size > 0 && arcEntry.Size <= 64 * 1024 * 1024)
        {
            token.ThrowIfCancellationRequested();
            using var copy = new MemoryStream();
            payload.CopyTo(copy);
            byte[] bytes = copy.ToArray();
            copy.Position = 0;
            AssetInspection inspection = AssetInspection.Read(copy, token);
            if (!PcQuickDataStructureMapReader.TryRead(bytes, out var map) || map is null) return inspection;
            return inspection with { Text = PcQuickDataStructureMapReader.DescribePreview(map) + "\n" + inspection.Text };
        }
        if (string.Equals(entry.Archive, "levels.arc", StringComparison.OrdinalIgnoreCase) &&
            arcEntry.Size > 0 && arcEntry.Size <= PcJbspLevelReader.MaximumPayloadBytes)
        {
            token.ThrowIfCancellationRequested();
            using var copy = new MemoryStream();
            payload.CopyTo(copy);
            byte[] bytes = copy.ToArray();
            copy.Position = 0;
            AssetInspection inspection = AssetInspection.Read(copy, token);
            if (!PcJbspLevelReader.TryRead(bytes, out PcJbspLevelMap? map, out _, token) || map is null)
                return inspection;
            return inspection with { Text = PcJbspLevelReader.DescribePreview(bytes, map) };
        }
        if (string.Equals(entry.Archive, "shaders.arc", StringComparison.OrdinalIgnoreCase))
            return ShaderDefinitionReader.Inspect(payload, entry.EntryName, token);
        if (string.Equals(entry.Archive, "particle.arc", StringComparison.OrdinalIgnoreCase))
            return ParticleDefinitionReader.Inspect(payload, entry.EntryName, token);
        if (string.Equals(entry.Archive, "characte.arc", StringComparison.OrdinalIgnoreCase))
            return CharacterRigTextReader.Inspect(payload, entry.EntryName, token);
        if (string.Equals(entry.Archive, "animatio.arc", StringComparison.OrdinalIgnoreCase))
            return AnimationClipTextReader.Inspect(payload, entry.EntryName, token);
        if (string.Equals(entry.Archive, "sounds.arc", StringComparison.OrdinalIgnoreCase))
            return PcAudioDefinitionTextReader.InspectCue(payload, entry.EntryName, dataDirectory, token);
        if (string.Equals(entry.Archive, "audiostr.arc", StringComparison.OrdinalIgnoreCase))
            return PcAudioDefinitionTextReader.InspectStream(payload, entry.EntryName, arcEntry.StoredCrc, dataDirectory, token);
        return AssetInspection.Read(payload, token);
    }

    private ScriptResourceKeyIndex GetScriptResourceKeyIndex(string dataDirectory, CancellationToken token)
    {
        string fullDirectory = Path.GetFullPath(dataDirectory);
        lock (_scriptResourceKeyIndexGate)
        {
            if (string.Equals(_scriptResourceKeyIndexDirectory, fullDirectory, StringComparison.OrdinalIgnoreCase) &&
                _scriptResourceKeyIndex is not null)
                return _scriptResourceKeyIndex;
        }

        ScriptResourceKeyIndex index = ScriptResourceKeyIndex.ReadFromDirectory(fullDirectory, token);
        lock (_scriptResourceKeyIndexGate)
        {
            _scriptResourceKeyIndexDirectory = fullDirectory;
            _scriptResourceKeyIndex = index;
        }
        return index;
    }

    // A loose search result is read from the file itself. It has no archive and no entry table, which
    // is exactly why it carries a path rather than an entry.
    private static AssetInspection InspectLooseFile(string path, CancellationToken token)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return AssetInspection.Read(file, token);
    }

    // A long list is truncated rather than dumped: some bundles hold 50-odd textures and a metadata
    // pane is not a table. The count is reported in full so nothing looks complete when it is not.
    private const int MaxBundleTexturesShown = 24;

    private static string DescribeBundleTextures(IReadOnlyList<BundleTexture> textures)
    {
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < Math.Min(textures.Count, MaxBundleTexturesShown); i++)
            text.Append(textures[i].Name).Append('\n');
        if (textures.Count > MaxBundleTexturesShown)
            text.Append($"... and {textures.Count - MaxBundleTexturesShown} more");
        return text.ToString();
    }

    // Returns the textures packed inside a bundle entry, or nothing for anything that is not one.
    // Every non-bundle entry pays for a read that finds no bundle header and returns an empty list;
    // that is the cost of not being able to claim an archive entry is textureless.
    private IReadOnlyList<BundleTexture> BundleTexturesFor(AssetCatalogEntry entry)
    {
        if (entry.Archive is null)
        {
            return [];
        }
        OpenArchive archive = OpenArchiveFile(entry.Archive);
        using FileStream stream = archive.Stream;
        ArcEntry arc = MatchEntry(archive.Cached, entry);
        return BundleTextureReader.Read(stream, arc);
    }

    private AssetInspection InspectEither(CatalogEntryRow row, string dataDirectory, CancellationToken token) =>
        row.LoosePath is null ? InspectEntry(row.Entry, dataDirectory, token) : InspectLooseFile(row.LoosePath, token);

    private byte[] ReadEitherPayload(CatalogEntryRow row) =>
        row.LoosePath is null ? ReadEntryPayload(row.Entry) : ReadLoosePayload(row.LoosePath);

    private IReadOnlyList<CharacterRig> ReadCharacterRigs(string dataDirectory, CancellationToken token)
    {
        string path = Path.Combine(dataDirectory, "characte.arc");
        if (!File.Exists(path)) return [];
        var file = new FileInfo(path);
        lock (_characterRigCacheGate)
        {
            if (_characterRigCache is not null &&
                string.Equals(_characterRigCachePath, path, StringComparison.OrdinalIgnoreCase) &&
                _characterRigCacheLength == file.Length &&
                _characterRigCacheLastWriteUtc == file.LastWriteTimeUtc)
                return _characterRigCache;

            token.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(path);
            var reader = new ArcArchiveReader(stream);
            ArcArchive archive = reader.Read("characte.arc");
            var rigs = new List<CharacterRig>(archive.Entries.Count);
            foreach (ArcEntry entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                using Stream payload = reader.OpenEntry(entry);
                byte[] bytes = new byte[checked((int)entry.Size)];
                payload.ReadExactly(bytes);
                rigs.Add(CharacterRigReader.Read(bytes));
            }

            _characterRigCachePath = path;
            _characterRigCacheLength = file.Length;
            _characterRigCacheLastWriteUtc = file.LastWriteTimeUtc;
            _characterRigCache = rigs.OrderBy(rig => rig.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            return _characterRigCache;
        }
    }

    private IReadOnlyList<AnimationClipSummary> ReadAnimationSummaries(string dataDirectory, CancellationToken token)
    {
        string path = Path.Combine(dataDirectory, "animatio.arc");
        if (!File.Exists(path)) return [];
        var file = new FileInfo(path);
        lock (_animationSummaryCacheGate)
        {
            if (_animationSummaryCache is not null &&
                string.Equals(_animationSummaryCachePath, path, StringComparison.OrdinalIgnoreCase) &&
                _animationSummaryCacheLength == file.Length &&
                _animationSummaryCacheLastWriteUtc == file.LastWriteTimeUtc)
                return _animationSummaryCache;

            token.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(path);
            var archiveReader = new ArcArchiveReader(stream);
            ArcArchive archive = archiveReader.Read("animatio.arc");
            var summaries = new List<AnimationClipSummary>();
            foreach (ArcEntry entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                using Stream payload = archiveReader.OpenEntry(entry);
                byte[] bytes = new byte[checked((int)entry.Size)];
                payload.ReadExactly(bytes);
                summaries.Add(AnimationClipReader.ReadSummary(bytes));
            }

            _animationSummaryCachePath = path;
            _animationSummaryCacheLength = file.Length;
            _animationSummaryCacheLastWriteUtc = file.LastWriteTimeUtc;
            _animationSummaryCache = summaries.OrderBy(summary => summary.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            return _animationSummaryCache;
        }
    }

    private async void LoadSelectedAnimationAsync(object? sender, string? clipName)
    {
        if (string.IsNullOrWhiteSpace(clipName)) return;
        int selectionGeneration = _selectionGeneration;
        Guid requestId = Guid.NewGuid();
        lock (_animationLoadGate)
        {
            if (_animationLoads.TryGetValue(clipName, out var active) &&
                active.SelectionGeneration == selectionGeneration)
                return;
            _animationLoads[clipName] = (requestId, selectionGeneration);
        }

        CancellationToken token = _previewCts.Token;
        string directory = _dataDirectory;
        try
        {
            (AnimationClip Clip, AnimationClipChannelData Channels) loaded = await Task.Run(
                () => ReadAnimationClip(directory, clipName, token), token);
            if (selectionGeneration != _selectionGeneration || token.IsCancellationRequested)
                return;
            Preview.SetDecodedAnimation(clipName, loaded.Clip, loaded.Channels);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or ArgumentException or OverflowException)
        {
            if (!token.IsCancellationRequested && selectionGeneration == _selectionGeneration)
                Preview.SetAnimationLoadError(clipName, error.Message);
        }
        finally
        {
            lock (_animationLoadGate)
            {
                if (_animationLoads.TryGetValue(clipName, out var current) && current.RequestId == requestId)
                    _animationLoads.Remove(clipName);
            }
        }
    }

    private static (AnimationClip Clip, AnimationClipChannelData Channels) ReadAnimationClip(
        string dataDirectory, string clipName, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string path = Path.Combine(dataDirectory, "animatio.arc");
        using var stream = File.OpenRead(path);
        var archiveReader = new ArcArchiveReader(stream);
        ArcArchive archive = archiveReader.Read("animatio.arc");
        ArcEntry[] matches = archive.Entries.Where(entry =>
            string.Equals(entry.Name, clipName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1)
            throw new InvalidDataException($"Expected one '{clipName}' entry in animatio.arc, found {matches.Length}.");
        ArcEntry entry = matches[0];
        if (entry.Size < 0 || entry.Size > int.MaxValue)
            throw new InvalidDataException($"Animation '{clipName}' is too large to decode.");
        using Stream payload = archiveReader.OpenEntry(entry);
        byte[] bytes = new byte[(int)entry.Size];
        payload.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();
        AnimationClip clip = AnimationClipReader.Read(bytes);
        AnimationClipChannelData channels = AnimationClipChannelDecoder.Decode(clip);
        return (clip, channels);
    }

    private static bool IsLevelEntry(CatalogEntryRow row) => row.LoosePath is null &&
        string.Equals(Path.GetFileName(row.Entry.Archive), "levels.arc", StringComparison.OrdinalIgnoreCase);

    // A level's same-named model is its static mesh, not a reconstruction of the level instance graph.
    private static ModelSurface LoadLevelMesh(string name, string directory, CancellationToken token)
    {
        string path = Path.Combine(directory, "models.arc");
        using var file = File.OpenRead(path);
        var reader = new ArcArchiveReader(file);
        ArcEntry[] matches = reader.Read().Entries.Where(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("No unique matching level mesh in models.arc.");
        ArcEntry entry = matches[0];
        token.ThrowIfCancellationRequested();
        using Stream payload = reader.OpenEntry(entry);
        byte[] bytes = new byte[checked((int)entry.Size)];
        payload.ReadExactly(bytes);
        return ModelSurfaceReader.Load(bytes, directory, token);
    }

    private static byte[] ReadLoosePayload(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var buffer = new byte[checked((int)file.Length)];
        file.ReadExactly(buffer);
        return buffer;
    }

    private byte[] ReadEntryPayload(AssetCatalogEntry entry)
    {
        OpenArchive archive = OpenArchiveFile(entry.Archive);
        using FileStream stream = archive.Stream;
        ArcEntry arc = MatchEntry(archive.Cached, entry);
        // checked because an entry whose size does not fit an int cannot be read into one; the reader
        // has already refused any entry declaring one, so this is a guard on a caller rather than on
        // the archive.
        var buffer = new byte[checked((int)arc.Size)];
        using Stream payload = archive.Reader.OpenEntry(arc);
        payload.ReadExactly(buffer);
        return buffer;
    }

    // An entry is matched on its name and its offset together rather than on either, and the offset
    // is the part that carries the weight. The reader refuses an archive that repeats a name, so the
    // name alone would match - which is exactly the problem: the catalog's table and the archive's
    // own table were read at different times, and an archive rewritten in between puts the same name
    // at a different position. Matching on the name would then read that other entry's bytes and
    // report it as this one; matching on both leaves the row Failed and the listing intact.
    //
    // Through the index the cached table carries, not through a scan of its entries. The scan was
    // O(entries) per payload read and it runs per thumbnail: measured 2026-09-30 over all 1,703
    // entries of textures.arc, the scan costs 12.3 ms in total and 0.007 ms per entry - 1.45M
    // string comparisons - where the same lookups through a dictionary cost 0.1 ms. That is a small
    // share of a 4.3-6.4 s sweep, and it is taken anyway because the index is built once beside the
    // parse that has to happen regardless and cannot drift from the table it was built from.
    private static ArcEntry MatchEntry(CachedTable table, AssetCatalogEntry entry)
    {
        if (table.ByNameAndOffset.TryGetValue((entry.EntryName, entry.PayloadOffset), out ArcEntry? match))
            return match;
        throw new InvalidDataException(
            $"{entry.Archive} no longer holds an entry named '{entry.EntryName}' at offset 0x{entry.PayloadOffset:X}.");
    }

    // First entry wins for a repeated key, which is what the scan this replaces did. The reader
    // refuses an archive that repeats a name, so a repeat cannot reach here from a real archive; the
    // TryAdd is there so that a change to that rule degrades to the scan's answer rather than
    // throwing out of a table parse.
    private static Dictionary<(string Name, long Offset), ArcEntry> IndexByNameAndOffset(ArcArchive archive)
    {
        var index = new Dictionary<(string Name, long Offset), ArcEntry>(archive.Entries.Count);
        foreach (ArcEntry entry in archive.Entries)
            index.TryAdd((entry.Name, entry.Offset), entry);
        return index;
    }

    // One open archive at a time, per call. The index built over the entry table is kept and reused;
    // neither the table nor the handle is, so the file stays as available as it was before the
    // browser was open.
    private OpenArchive OpenArchiveFile(string archiveFileName)
    {
        string path = Path.Combine(_dataDirectory, archiveFileName);
        var info = new FileInfo(path);
        long length = info.Length;
        DateTime writeTime = info.LastWriteTimeUtc;

        // Read-only and sharing reads only. Nothing here opens the game's files for writing, and a
        // handle opened for anything wider would let something else change them underneath a preview.
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, FileOptions.RandomAccess);
        try
        {
            var reader = new ArcArchiveReader(stream);
            CachedTable table;
            lock (_tableGate)
            {
                // Length and write time, not the name alone: an archive that changed since it was
                // parsed is re-read rather than served from a stale table.
                if (_tables.TryGetValue(archiveFileName, out CachedTable? cached)
                    && cached.Length == length
                    && cached.WriteTimeUtc == writeTime)
                {
                    table = cached;
                }
                else
                {
                    ArcArchive parsed = reader.Read(archiveFileName);
                    table = new CachedTable(length, writeTime, IndexByNameAndOffset(parsed));
                    _tables[archiveFileName] = table;
                }
            }
            return new OpenArchive(stream, reader, table);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static byte[] ReadLeadingBytes(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var buffer = new byte[(int)Math.Min(AssetFormatDetector.ProbeLength, file.Length)];
        file.ReadExactly(buffer);
        return buffer;
    }

    // The provider to use for one request. The injected factory still decides the image
    // codecs, so a test that supplies its own provider keeps supplying it; audio is routed
    // because no injected factory could be expected to know about a codec added later.
    //
    // The edge handed over is not the one this view model holds for every kind, because MaxEdge
    // means two different things and the two are not compatible. To a texture it is a ceiling: the
    // image has its own size and ThumbnailEncoder passes it through untouched at int.MaxValue. To a
    // model it is the only size there is - a point cloud has no intrinsic dimensions, so the provider
    // invents a square and calls it edge. int.MaxValue therefore arrived as a square 2.1 billion
    // pixels on a side, Width * Height * 4 wrapped to 4, and the first point written landed past a
    // four-byte array.
    //
    // That is the whole of why a model thumbnail rendered and the preview pane did not: the pane
    // runs at MaxEdge and the grid runs at TexturePreviewProvider.ThumbnailEdge, and 128 is a real
    // edge while int.MaxValue is not one. Nothing covered it because ModelPointPreviewTests renders
    // at edge 64 and no test drives a model through this method. The thrown IndexOutOfRangeException
    // is also not one of IsPayloadFailure's four types, so it escaped a discarded task and the pane
    // stayed cleared with its status line still reading "Reading…".
    //
    // The clamp belongs in ModelPointPreviewProvider, which is where the meaning of the number is
    // known and where it can be refused rather than quietly reinterpreted; it is here instead because
    // Gizmo86.Core was being edited by other work at the time. ModelPreviewEdge is the value to move.
    private const int ModelPreviewEdge = 512;

    private IPreviewProvider ProviderFor(AssetFormat format)
    {
        IPreviewProvider candidate = _providerFactory(_maxEdge);
        if (candidate.CanPreview(format))
            return candidate;
        return PreviewProviderRouter.Select(format, EdgeFor(format));
    }

    // The bound one format can be given. A model is capped because its provider treats the number as
    // an image edge; every other kind is passed the number this view model holds, unchanged.
    private int EdgeFor(AssetFormat format) =>
        format.Kind is AssetKind.Model ? Math.Min(_maxEdge, ModelPreviewEdge) : _maxEdge;
    // ---- wording ------------------------------------------------------------------------------

    // One line per outcome, and the rule is that a state this tool is in is never reported as
    // something the user did. Unsupported names the format and stops there. Undecodable is worded
    // as this build's limit rather than as a fault in the file, because it is also what a whole
    // image family the codecs do not read arrives as - the provider claims AssetKind.Image and the
    // detector calls a PNG one - and Failed, which is left for work that actually went wrong, says
    // what the caught message says.
    private static string Describe(CatalogEntryRow row, PreviewResult result) =>
        result.Kind switch
        {
            PreviewResultKind.Ready => $"{row.Name}: {row.FormatText}, {result.Width} × {result.Height}.",
            PreviewResultKind.Unsupported => $"{row.Name}: no preview provider in this build claims {row.Format.Name}.",
            PreviewResultKind.Undecodable => $"{row.Name}: this build cannot read these bytes. {result.Detail}",
            _ => $"{row.Name}: the preview could not be produced. {result.Detail}",
        };

    private static string Describe(AssetFormat format, PreviewResult result) =>
        result.Kind switch
        {
            PreviewResultKind.Ready => $"{format.Name} — {format.Detail}, {result.Width} × {result.Height}.",
            PreviewResultKind.Unsupported => $"no preview provider in this build claims {format.Name}.",
            PreviewResultKind.Undecodable => $"this build cannot read these bytes. {result.Detail}",
            _ => $"the preview could not be produced. {result.Detail}",
        };

    public void Dispose()
    {
        Audio.PropertyChanged -= AudioPreviewPropertyChanged;
        Audio.Dispose();
        Preview.Dispose();
        CancelExport();
        _previewCts.Cancel();
        _listingCts.Cancel();
        _thumbnailCts.Cancel();
        // The decode semaphore is deliberately not disposed. Thumbnail requests arrive from scroll
        // handlers as fire-and-forget tasks, so a WaitAsync can be pending right now, and disposing
        // the semaphore under a pending wait turns that wait's cancellation into an
        // ObjectDisposedException - which is in no catch filter on those paths and reaches the
        // unhandled-exception handler at close. Cancelling the token makes every pending and every
        // later wait throw OperationCanceledException instead, which is caught. The semaphore holds
        // no unmanaged resource of its own; letting it go with the view model is that.
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    // Cancels whatever the field was and installs a fresh one, returning nothing because every caller
    // reads the field again straight after. Cancelling without replacing would leave the field holding
    // a permanently cancelled token, and the next operation would find itself cancelled before it
    // started - which is exactly what the first version of the preview path did.
    private static void Renew(ref CancellationTokenSource field)
    {
        field.Cancel();
        field = new CancellationTokenSource();
    }


    // A file under the data directory that is not inside an archive. The path relative to the data
    // directory is carried as well as the full one: it is what the pane shows, so a result says where
    // it was found rather than only what it is called, and it is unique where a bare file name is not.
    private sealed record LooseFile(string Name, string RelativePath, string FullPath, long Size);
    private readonly record struct CacheSlot(ThumbnailKey Key, byte[] Png);

    // The length and write time the index below was built under, and the index itself. The parsed
    // ArcArchive is not carried: nothing reads it, the index is every lookup goes through, and a
    // second copy of the table would only be a second thing to go stale.
    private sealed record CachedTable(
        long Length,
        DateTime WriteTimeUtc,
        Dictionary<(string Name, long Offset), ArcEntry> ByNameAndOffset);

    // Carries the cached index rather than the reader alone, because the index is what every payload
    // read goes through and reparsing to get at it would defeat the cache.
    private sealed record OpenArchive(FileStream Stream, ArcArchiveReader Reader, CachedTable Cached);
}
