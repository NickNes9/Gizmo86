using System.Drawing.Drawing2D;
using System.ComponentModel;

/// <summary>Asset image surface with explicit fit/one-to-one scaling and texture filtering.</summary>
sealed class AssetImagePreview : PictureBox
{
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public InterpolationMode PreviewInterpolation { get; set; } = InterpolationMode.HighQualityBilinear;

    bool checkerboard;
    bool backdropAvailable;
    bool checkerboardEnabled;
    Button? backdropButton;
    Control? textureModeControl;

    internal Button CreateBackdropButton(Button button, Control textureMode)
    {
        backdropButton = button;
        textureModeControl = textureMode;
        void Sync() => SyncBackdrop();
        textureMode.VisibleChanged += (_, _) => Sync();
        button.Click += (_, _) =>
        {
            checkerboardEnabled = !checkerboardEnabled;
            button.BackColor = checkerboard ? V3UiTheme.Panel : V3UiTheme.Accent;
            button.ForeColor = checkerboard ? V3UiTheme.Text : V3UiTheme.AccentText;
            Sync();
        };
        Sync();
        return button;
    }

    internal void SetBackdropAvailable(bool available)
    {
        backdropAvailable = available;
        SyncBackdrop();
    }

    void SyncBackdrop()
    {
        if (backdropButton is { } button)
        {
            button.Visible = textureModeControl?.Visible == true || backdropAvailable;
            checkerboard = button.Visible && checkerboardEnabled;
            button.BackColor = checkerboard ? V3UiTheme.Accent : V3UiTheme.Panel;
            button.ForeColor = checkerboard ? V3UiTheme.AccentText : V3UiTheme.Text;
        }
        Invalidate();
    }

    public AssetImagePreview()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (Image is not { Width: > 0, Height: > 0 } source) return;

        Rectangle destination;
        if (SizeMode == PictureBoxSizeMode.Zoom && ClientSize.Width > 0 && ClientSize.Height > 0)
        {
            float scale = Math.Min((float)ClientSize.Width / source.Width, (float)ClientSize.Height / source.Height);
            int width = Math.Max(1, (int)MathF.Round(source.Width * scale));
            int height = Math.Max(1, (int)MathF.Round(source.Height * scale));
            destination = new((ClientSize.Width - width) / 2, (ClientSize.Height - height) / 2, width, height);
        }
        else
        {
            destination = new(Point.Empty, source.Size);
        }

        if (checkerboard)
        {
            using var tiles = new HatchBrush(HatchStyle.LargeCheckerBoard, Color.FromArgb(95, 95, 95), Color.FromArgb(145, 145, 145));
            e.Graphics.FillRectangle(tiles, destination);
        }
        e.Graphics.InterpolationMode = PreviewInterpolation;
        e.Graphics.PixelOffsetMode = PreviewInterpolation == InterpolationMode.NearestNeighbor
            ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;
        e.Graphics.DrawImage(source, destination);
    }
}
