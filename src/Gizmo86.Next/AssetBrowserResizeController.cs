/// <summary>
/// Owns the asset browser's width and thumbnail-column snapping. Kept separate from the
/// workspace event wiring so the same production resize path can be exercised by a small
/// Windows Forms test host without opening Pitfall or using the installed asset directory.
/// </summary>
internal sealed class AssetBrowserResizeController(
    TableLayoutPanel body,
    Panel browserPane,
    AssetThumbnailGrid thumbnails,
    int initialWidth,
    int minimumListWidth,
    int minimumListDragWidth,
    int minimumPreviewWidth,
    int initialPreferredColumnCount = 1)
{
    int browserWidth = initialWidth;
    int preferredColumnCount = Math.Max(1, initialPreferredColumnCount);
    int minimumThumbnailColumns = 1;
    int dragChrome;
    int dragOffset;
    bool isDragging;

    public int BrowserWidth => browserWidth;
    public int PreferredColumnCount => preferredColumnCount;
    public event Action<int, int>? LayoutPreferenceChanged;

    public void SetMinimumThumbnailColumns(int columns)
    {
        minimumThumbnailColumns = Math.Max(1, columns);
    }

    public void BindToBodyResize(Func<bool> browserIsVisible, Func<bool> thumbnailMode)
    {
        body.SizeChanged += (_, _) =>
        {
            if (browserIsVisible())
                ConstrainToAvailableWidth(thumbnailMode());
        };
    }

    public void BindDivider(Control divider, Func<bool> thumbnailMode, Func<int> pointerXInBody)
    {
        divider.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            BeginDrag(pointerXInBody());
            isDragging = true;
            divider.Capture = true;
        };
        divider.MouseMove += (_, _) =>
        {
            if (isDragging)
                MoveDrag(pointerXInBody(), thumbnailMode());
        };
        divider.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || !isDragging) return;
            EndDrag(thumbnailMode());
            isDragging = false;
            divider.Capture = false;
        };
        divider.MouseCaptureChanged += (_, _) =>
        {
            if (divider.Capture || !isDragging) return;
            isDragging = false;
            EndDrag(thumbnailMode());
        };
    }

    public void SetVisible(bool visible)
    {
        body.ColumnStyles[0].Width = visible ? browserWidth : 0;
        body.PerformLayout();
    }

    public int SnapToColumns(int desiredColumns)
    {
        preferredColumnCount = Math.Max(1, desiredColumns);
        int currentPaneWidth = browserPane.Width;
        int currentClientWidth = thumbnails.ClientSize.Width;
        int chrome = Math.Max(0, currentPaneWidth - currentClientWidth);
        int minWidth = chrome + thumbnails.ClientWidthForColumns(1);
        int maxWidth = Math.Max(minWidth, body.ClientSize.Width - minimumPreviewWidth);
        int maximumColumns = thumbnails.ColumnCountForClientWidth(maxWidth - chrome);
        int minimumColumns = Math.Min(minimumThumbnailColumns, maximumColumns);
        int columns = Math.Clamp(preferredColumnCount, minimumColumns, maximumColumns);
        int targetClientWidth = thumbnails.ClientWidthForColumns(columns);

        ApplyWidth(Math.Clamp(currentPaneWidth + targetClientWidth - currentClientWidth, minWidth, maxWidth));

        // Reconcile in pixels after the scrollbar and layout have settled. Adding a full card
        // here leaves an almost empty column when the viewport was only a few pixels too narrow.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            int delta = targetClientWidth - thumbnails.ClientSize.Width;
            if (delta == 0) break;
            int corrected = Math.Clamp(browserWidth + delta, minWidth, maxWidth);
            if (corrected == browserWidth) break;
            ApplyWidth(corrected);
        }

        LayoutPreferenceChanged?.Invoke(browserWidth, preferredColumnCount);
        return browserWidth;
    }

    public void BeginDrag(int pointerXInBody)
    {
        dragChrome = Math.Max(0, browserPane.Width - thumbnails.ClientSize.Width);
        dragOffset = browserPane.Width - pointerXInBody;
    }

    public int MoveDrag(int pointerXInBody, bool thumbnailMode)
    {
        int mouseX = pointerXInBody + dragOffset;
        int maxWidth = Math.Max(minimumListDragWidth, body.ClientSize.Width - minimumPreviewWidth);
        if (thumbnailMode)
        {
            // Keep tracking the pointer while dragging; snap only on release to avoid vibration
            // around each column threshold.
            int minWidth = dragChrome + thumbnails.ClientWidthForColumns(minimumThumbnailColumns);
            maxWidth = Math.Max(minWidth, maxWidth);
        }
        else
        {
            maxWidth = Math.Max(minimumListWidth, maxWidth);
        }

        return ApplyWidth(Math.Clamp(mouseX,
            thumbnailMode ? dragChrome + thumbnails.ClientWidthForColumns(minimumThumbnailColumns) : minimumListWidth,
            maxWidth));
    }

    public int EndDrag(bool thumbnailMode)
    {
        if (!thumbnailMode) return browserWidth;
        preferredColumnCount = Math.Max(1, thumbnails.VisibleColumnCount);
        return SnapToColumns(preferredColumnCount);
    }

    public int ConstrainToAvailableWidth(bool thumbnailMode)
    {
        if (thumbnailMode)
            return SnapToColumns(preferredColumnCount);

        int maxWidth = Math.Max(minimumListWidth, body.ClientSize.Width - minimumPreviewWidth);
        return ApplyWidth(Math.Clamp(browserWidth, minimumListWidth, maxWidth));
    }

    int ApplyWidth(int width)
    {
        browserWidth = width;
        body.ColumnStyles[0].Width = browserWidth;
        body.PerformLayout();
        LayoutPreferenceChanged?.Invoke(browserWidth, preferredColumnCount);
        return browserWidth;
    }
}
