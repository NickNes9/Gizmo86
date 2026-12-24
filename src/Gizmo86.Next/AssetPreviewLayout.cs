namespace Gizmo86.Next;

/// <summary>
/// Keeps the preview surface, status line, and media controls in distinct layout rows so a
/// fill-docked text/image control cannot cover the player in WinForms.
/// </summary>
internal sealed class AssetPreviewLayout : TableLayoutPanel
{
    readonly RowStyle mediaRow;
    readonly int mediaHeight;

    public AssetPreviewLayout(Control preview, Control status, Control media, Color background,
        int statusHeight, int mediaHeight)
    {
        this.mediaHeight = Math.Max(1, mediaHeight);
        Dock = DockStyle.Fill;
        BackColor = background;
        ColumnCount = 1;
        RowCount = 3;
        Margin = Padding.Empty;
        Padding = Padding.Empty;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        RowStyles.Add(new RowStyle(SizeType.Absolute, Math.Max(1, statusHeight)));
        mediaRow = new RowStyle(SizeType.Absolute, media.Visible ? this.mediaHeight : 0);
        RowStyles.Add(mediaRow);
        Controls.Add(preview, 0, 0);
        Controls.Add(status, 0, 1);
        Controls.Add(media, 0, 2);
        media.VisibleChanged += (_, _) =>
        {
            mediaRow.Height = media.Visible ? this.mediaHeight : 0;
            PerformLayout();
        };
    }
}
