sealed class ContrastButton : Button
{
    bool pointerInside;
    bool pointerDown;

    public ContrastButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        pointerInside = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        pointerInside = false;
        pointerDown = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) pointerDown = true;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        pointerDown = false;
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

        Color hoverColor = FlatAppearance.MouseOverBackColor.IsEmpty ? V3UiTheme.Hover : FlatAppearance.MouseOverBackColor;
        Color downColor = FlatAppearance.MouseDownBackColor.IsEmpty ? ControlPaint.Dark(hoverColor) : FlatAppearance.MouseDownBackColor;
        Color background = !Enabled ? BackColor
            : pointerDown ? downColor
            : pointerInside ? hoverColor : BackColor;
        Color foreground = Enabled || Tag is "number-step" ? ForeColor : V3UiTheme.Muted;
        Color border = !Enabled ? V3UiTheme.Border : Focused ? V3UiTheme.Accent : FlatAppearance.BorderColor;
        int borderSize = Math.Max(0, FlatAppearance.BorderSize);
        using (var fill = new SolidBrush(background)) e.Graphics.FillRectangle(fill, ClientRectangle);
        if (borderSize > 0 && ClientSize.Width > 1 && ClientSize.Height > 1)
        {
            using var outline = new Pen(border, Math.Max(1f, DeviceDpi / 96f * borderSize));
            e.Graphics.DrawRectangle(outline, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        // This control paints its own surface after Button.OnPaint, so the native
        // button image would otherwise be covered by the background. Keep icon-only
        // toolbar actions (for example Find Harry and Fit map) visible in the shared
        // v3 button style.
        if (Image is { Width: > 0, Height: > 0 } image)
        {
            int imageWidth = Math.Min(image.Width, Math.Max(1, ClientSize.Width - Padding.Horizontal));
            int imageHeight = Math.Min(image.Height, Math.Max(1, ClientSize.Height - Padding.Vertical));
            var imageBounds = new Rectangle(
                Math.Max(0, (ClientSize.Width - imageWidth) / 2),
                Math.Max(0, (ClientSize.Height - imageHeight) / 2),
                imageWidth, imageHeight);
            if (Enabled)
            {
                e.Graphics.DrawImage(image, imageBounds);
            }
            else
            {
                using var attributes = new System.Drawing.Imaging.ImageAttributes();
                var matrix = new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.55f };
                attributes.SetColorMatrix(matrix, System.Drawing.Imaging.ColorMatrixFlag.Default,
                    System.Drawing.Imaging.ColorAdjustType.Bitmap);
                e.Graphics.DrawImage(image, imageBounds, 0, 0, image.Width, image.Height,
                    GraphicsUnit.Pixel, attributes);
            }
        }

        var textBounds = Rectangle.FromLTRB(
            Math.Min(Padding.Left, ClientSize.Width),
            Math.Min(Padding.Top, ClientSize.Height),
            Math.Max(Math.Min(Padding.Left, ClientSize.Width), ClientSize.Width - Padding.Right),
            Math.Max(Math.Min(Padding.Top, ClientSize.Height), ClientSize.Height - Padding.Bottom));
        TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        flags |= TextAlign switch
        {
            ContentAlignment.TopLeft or ContentAlignment.MiddleLeft or ContentAlignment.BottomLeft => TextFormatFlags.Left,
            ContentAlignment.TopRight or ContentAlignment.MiddleRight or ContentAlignment.BottomRight => TextFormatFlags.Right,
            _ => TextFormatFlags.HorizontalCenter
        };
        flags |= TextAlign switch
        {
            ContentAlignment.TopLeft or ContentAlignment.TopCenter or ContentAlignment.TopRight => TextFormatFlags.Top,
            ContentAlignment.BottomLeft or ContentAlignment.BottomCenter or ContentAlignment.BottomRight => TextFormatFlags.Bottom,
            _ => TextFormatFlags.VerticalCenter
        };
        V3UiTheme.DrawText(e.Graphics, Text, Font, textBounds, foreground, flags);
        if (Focused && ShowFocusCues && textBounds.Width > 8 && textBounds.Height > 8)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(textBounds, -3, -3), foreground, background);
    }
}
