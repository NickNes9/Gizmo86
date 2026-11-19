using Gizmo86.Core.Archives;

sealed class AssetThumbnailGrid : ListView
{
    const int ThumbnailEdge = 84;
    const int CacheCapacity = 384;
    readonly ImageList images;
    readonly Func<string, string, ArcEntry, CancellationToken, Bitmap?> loadThumbnail;
    readonly Dictionary<string, int> cache = new(StringComparer.Ordinal);
    readonly Dictionary<string, int> visibleIndices = new(StringComparer.Ordinal);
    readonly HashSet<string> pending = new(StringComparer.Ordinal);
    readonly string?[] slotKeys = new string?[CacheCapacity];
    readonly SemaphoreSlim workers = new(2, 2);
    IReadOnlyList<ArcEntry> entries = [];
    string category = "";
    string archivePath = "";
    CancellationTokenSource generationSource = new();
    int generation;
    int nextSlot = 1;

    public AssetThumbnailGrid(Func<string, string, ArcEntry, CancellationToken, Bitmap?> loadThumbnail)
    {
        this.loadThumbnail = loadThumbnail;
        View = View.LargeIcon;
        VirtualMode = true;
        VirtualListSize = 0;
        MultiSelect = false;
        HideSelection = false;
        FullRowSelect = true;
        BorderStyle = BorderStyle.None;
        BackColor = Color.FromArgb(33, 37, 36);
        ForeColor = Color.FromArgb(239, 240, 234);
        AccessibleName = "Asset thumbnails";

        images = new ImageList { ColorDepth = ColorDepth.Depth32Bit, ImageSize = new Size(ThumbnailEdge, ThumbnailEdge),
            TransparentColor = Color.Magenta };
        using var placeholder = CreatePlaceholder();
        images.Images.Add("placeholder", placeholder);
        for (int slot = 1; slot < CacheCapacity; slot++) images.Images.Add($"slot-{slot}", placeholder);
        LargeImageList = images;
        SmallImageList = images;

        RetrieveVirtualItem += (_, e) =>
        {
            if ((uint)e.ItemIndex >= (uint)entries.Count)
            {
                e.Item = new ListViewItem();
                return;
            }
            ArcEntry entry = entries[e.ItemIndex];
            string key = Key(archivePath, entry);
            int imageIndex = cache.TryGetValue(key, out int cached) ? cached : 0;
            e.Item = new ListViewItem(entry.Name) { ImageIndex = imageIndex, Name = key };
            if (imageIndex == 0) QueueThumbnail(entry, key);
        };
        CacheVirtualItems += (_, e) =>
        {
            int first = Math.Max(0, e.StartIndex);
            int last = Math.Min(entries.Count - 1, e.EndIndex);
            for (int i = first; i <= last; i++)
            {
                ArcEntry entry = entries[i];
                QueueThumbnail(entry, Key(archivePath, entry));
            }
        };
        SelectedIndexChanged += (_, _) =>
        {
            if (SelectedIndices.Count == 0 || (uint)SelectedIndices[0] >= (uint)entries.Count) return;
            SelectedEntryChanged?.Invoke(entries[SelectedIndices[0]]);
        };
    }

    public event Action<ArcEntry>? SelectedEntryChanged;

    public void SetEntries(string categoryName, string path, IReadOnlyList<ArcEntry> visibleEntries)
    {
        if (!string.Equals(archivePath, path, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(category, categoryName, StringComparison.Ordinal))
        {
            generationSource.Cancel();
            generationSource.Dispose();
            generationSource = new CancellationTokenSource();
            generation++;
            category = categoryName;
            archivePath = path;
            pending.Clear();
            cache.Clear();
            Array.Clear(slotKeys);
            nextSlot = 1;
            for (int slot = 1; slot < CacheCapacity; slot++) images.Images[slot] = images.Images[0];
        }

        entries = visibleEntries;
        visibleIndices.Clear();
        for (int index = 0; index < entries.Count; index++)
            visibleIndices[Key(archivePath, entries[index])] = index;
        VirtualListSize = entries.Count;
        SelectedIndices.Clear();
        if (entries.Count > 0) SelectedIndices.Add(0);
        Invalidate();
    }

    void QueueThumbnail(ArcEntry entry, string key)
    {
        if (cache.ContainsKey(key) || !pending.Add(key) || IsDisposed || !IsHandleCreated) return;
        int requestGeneration = generation;
        string requestArchive = archivePath;
        string requestCategory = category;
        CancellationToken token = generationSource.Token;
        _ = Task.Run(async () =>
        {
            Bitmap? bitmap = null;
            try
            {
                await workers.WaitAsync(token).ConfigureAwait(false);
                try { bitmap = await Task.Run(() => loadThumbnail(requestCategory, requestArchive, entry, token), token).ConfigureAwait(false); }
                finally { workers.Release(); }
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                ArgumentException or InvalidOperationException or OverflowException or OutOfMemoryException) { }

            if (bitmap is null)
            {
                PostToUi(() => pending.Remove(key), requestGeneration);
                return;
            }

            PostToUi(() =>
            {
                pending.Remove(key);
                if (cache.ContainsKey(key)) return;
                int slot = nextSlot++;
                if (nextSlot >= CacheCapacity) nextSlot = 1;
                if (slotKeys[slot] is { } displaced) cache.Remove(displaced);
                slotKeys[slot] = key;
                cache[key] = slot;
                images.Images[slot] = bitmap;
                if (visibleIndices.TryGetValue(key, out int itemIndex) && itemIndex < VirtualListSize)
                    RedrawItems(itemIndex, itemIndex, invalidateOnly: false);
            }, requestGeneration, bitmap);
        });
    }

    void PostToUi(Action action, int requestGeneration, Bitmap? image = null)
    {
        if (IsDisposed || !IsHandleCreated || requestGeneration != generation)
        {
            image?.Dispose();
            return;
        }
        try
        {
            BeginInvoke(() =>
            {
                if (IsDisposed || requestGeneration != generation) { image?.Dispose(); return; }
                try { action(); }
                finally { image?.Dispose(); }
            });
        }
        catch (InvalidOperationException) { image?.Dispose(); }
    }

    static string Key(string archive, ArcEntry entry) => $"{archive}|{entry.StoredCrc:X8}|{entry.Name}";

    static Bitmap CreatePlaceholder()
    {
        var bitmap = new Bitmap(ThumbnailEdge, ThumbnailEdge);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.FromArgb(48, 53, 51));
        using var pen = new Pen(Color.FromArgb(105, 115, 109), 2);
        graphics.DrawRectangle(pen, 14, 14, ThumbnailEdge - 29, ThumbnailEdge - 29);
        graphics.DrawLine(pen, 14, 58, 37, 37);
        graphics.DrawLine(pen, 37, 37, 53, 51);
        graphics.DrawLine(pen, 53, 51, 69, 34);
        return bitmap;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            generationSource.Cancel();
            generationSource.Dispose();
            images.Dispose();
        }
        base.Dispose(disposing);
    }
}
