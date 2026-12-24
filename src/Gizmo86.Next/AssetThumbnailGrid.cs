using Gizmo86.Core.Archives;

sealed class AssetThumbnailGrid : ScrollableControl
{
    const int ThumbnailEdge = 84;
    const int CacheCapacity = 384;
    const int PendingLimit = 32;
    const int PaddingSize = 2;
    int edge = ThumbnailEdge;
    // Keep the image at the selected size with a four-pixel gap between cards. The
    // column-fit calculation uses this exact painted width so the pane can show an
    // additional column without shrinking the user's selected thumbnail size.
    int CellWidth => edge + 4;
    int CellHeight => edge + 27;

    public void SetThumbnailSize(int size)
    {
        edge = Math.Clamp(size, 48, 144);
        UpdateExtent();
        Invalidate();
    }
    readonly Bitmap placeholder;
    readonly Bitmap?[] slotBitmaps = new Bitmap?[CacheCapacity];
    readonly Func<string, string, ArcEntry, CancellationToken, Bitmap?> loadThumbnail;
    readonly Dictionary<string, int> cache = new(StringComparer.Ordinal);
    readonly HashSet<string> pending = new(StringComparer.Ordinal);
    readonly HashSet<string> unavailable = new(StringComparer.Ordinal);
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
        AutoScroll = true;
        TabStop = true;
        BackColor = V3UiTheme.Panel;
        ForeColor = V3UiTheme.Text;
        AccessibleName = "Asset thumbnails. Use arrow keys to move between assets.";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        placeholder = CreatePlaceholder();
    }

    int selectedIndex = -1;
    int Columns => ColumnCountForClientWidth(ClientSize.Width);

    public int VisibleColumnCount => Columns;

    public int ColumnCountForClientWidth(int width) =>
        Math.Max(1, (width - PaddingSize) / CellWidth);

    public int ClientWidthForColumns(int columns) =>
        checked(Math.Max(1, columns) * CellWidth + PaddingSize);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int columns = Columns, top = -AutoScrollPosition.Y;
        int firstRow = Math.Max(0, (top - PaddingSize) / CellHeight);
        int lastRow = (top + ClientSize.Height) / CellHeight;
        using var highlight = new SolidBrush(V3UiTheme.Hover);

        for (int row = firstRow; row <= lastRow; row++)
        for (int column = 0; column < columns; column++)
        {
            int index = row * columns + column;
            if (index >= entries.Count) return;
            var cell = new Rectangle(PaddingSize + column * CellWidth, PaddingSize + row * CellHeight - top,
                CellWidth, CellHeight);
            if (index == selectedIndex)
                e.Graphics.FillRectangle(highlight, cell);
            ArcEntry entry = entries[index];
            string key = Key(archivePath, entry);
            Bitmap image = placeholder;
            if (cache.TryGetValue(key, out int slot) && slotBitmaps[slot] is { } thumbnail)
                image = thumbnail;
            else
                QueueThumbnail(entry, key);
            e.Graphics.DrawImage(image, cell.Left + (CellWidth - edge) / 2, cell.Top + 2, edge, edge);
            TextRenderer.DrawText(e.Graphics, entry.Name, Font, new Rectangle(cell.X + 2, cell.Top + edge + 4,
                cell.Width - 4, CellHeight - edge - 4), ForeColor, TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateExtent();
    }

    protected override void OnScroll(ScrollEventArgs se)
    {
        base.OnScroll(se);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || e.X < PaddingSize) return;
        int y = e.Y - AutoScrollPosition.Y - PaddingSize;
        int column = (e.X - PaddingSize) / CellWidth;
        if (y < 0 || column >= Columns) return;
        Focus();
        SelectIndex((y / CellHeight) * Columns + column, scroll: false);
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown ||
        base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (entries.Count == 0) return;
        int page = Math.Max(1, ClientSize.Height / CellHeight) * Columns;
        int next = e.KeyCode switch
        {
            Keys.Left => selectedIndex - 1,
            Keys.Right => selectedIndex + 1,
            Keys.Up => selectedIndex - Columns,
            Keys.Down => selectedIndex + Columns,
            Keys.Home => 0,
            Keys.End => entries.Count - 1,
            Keys.PageUp => selectedIndex - page,
            Keys.PageDown => selectedIndex + page,
            _ => int.MinValue
        };
        if (next == int.MinValue) return;
        SelectIndex(Math.Clamp(next, 0, entries.Count - 1), scroll: true);
        e.Handled = true;
    }

    void SelectIndex(int next, bool scroll)
    {
        if ((uint)next >= (uint)entries.Count || next == selectedIndex) return;
        selectedIndex = next;
        if (scroll)
        {
            int top = PaddingSize + (next / Columns) * CellHeight;
            int visibleTop = -AutoScrollPosition.Y;
            if (top < visibleTop) AutoScrollPosition = new Point(0, top);
            else if (top + CellHeight > visibleTop + ClientSize.Height)
                AutoScrollPosition = new Point(0, top + CellHeight - ClientSize.Height);
        }
        Invalidate();
        SelectedEntryChanged?.Invoke(entries[next]);
    }

    void UpdateExtent()
    {
        int columns = Columns;
        int rows = (entries.Count + columns - 1) / columns;
        AutoScrollMinSize = new Size(0, PaddingSize * 2 + rows * CellHeight);
    }


    public event Action<ArcEntry>? SelectedEntryChanged;

    public void SetEntries(string categoryName, string path, IReadOnlyList<ArcEntry> visibleEntries)
    {
        generationSource.Cancel();
        generationSource.Dispose();
        generationSource = new CancellationTokenSource();
        generation++;
        pending.Clear();
        if (!string.Equals(archivePath, path, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(category, categoryName, StringComparison.Ordinal))
        {
            category = categoryName;
            archivePath = path;
            unavailable.Clear();
            cache.Clear();
            Array.Clear(slotKeys);
            nextSlot = 1;
            for (int slot = 1; slot < CacheCapacity; slot++)
            {
                if (slotBitmaps[slot] is not { } oldThumbnail) continue;
                oldThumbnail.Dispose();
                slotBitmaps[slot] = null;
            }
        }

        entries = visibleEntries;
        selectedIndex = -1;
        AutoScrollPosition = Point.Empty;
        UpdateExtent();
        Invalidate();
    }

    void QueueThumbnail(ArcEntry entry, string key)
    {
        if (IsDisposed || !IsHandleCreated || pending.Count >= PendingLimit ||
            cache.ContainsKey(key) || unavailable.Contains(key) || !pending.Add(key)) return;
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
                try { bitmap = loadThumbnail(requestCategory, requestArchive, entry, token); }
                finally { workers.Release(); }
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                ArgumentException or InvalidOperationException or OverflowException or OutOfMemoryException) { }

            if (bitmap is null)
            {
                PostToUi(() =>
                {
                    pending.Remove(key);
                    unavailable.Add(key);
                    Invalidate();
                }, requestGeneration);
                return;
            }

            PostToUi(() =>
            {
                pending.Remove(key);
                if (cache.ContainsKey(key)) return;
                int slot = nextSlot++;
                if (nextSlot >= CacheCapacity) nextSlot = 1;
                string? displaced = slotKeys[slot];
                if (displaced is not null) cache.Remove(displaced);
                slotKeys[slot] = key;
                cache[key] = slot;
                slotBitmaps[slot]?.Dispose();
                slotBitmaps[slot] = (Bitmap)bitmap.Clone();
                Invalidate();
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
        graphics.Clear(V3UiTheme.Panel);
        using var pen = new Pen(V3UiTheme.BorderStrong, 2);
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
            placeholder.Dispose();
            foreach (Bitmap? bitmap in slotBitmaps) bitmap?.Dispose();
        }
        base.Dispose(disposing);
    }
}
