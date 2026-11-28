using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

namespace Gizmo86.Desktop.Controls;

// The one place an Avalonia image type appears in this app.
//
// PreviewPane holds encoded image bytes and two dimensions and never a Bitmap, which is what lets the
// whole catalog browser be tested with no application running. Something has to turn those bytes
// into something drawable, and this is it - and the reason it exists rather than the window setting
// an <Image Source> directly is disposal. A Bitmap owns decoded pixels, so replacing one without
// releasing the last grows the process without bound as a grid scrolls, and every path that drops a
// bitmap here releases the one it held: a new value, a null value, and the control leaving the
// visual tree.
//
// It derives from Control rather than from Image for one reason: Image.Render is sealed in Avalonia
// 12, and a transparent picture needs a backdrop drawn under it in the same pass. The alternative -
// two tiled brushes on a Border in the markup - would have to be kept aligned with where the image
// actually lands by hand, and the image is scaled to fit, so that alignment is exactly the thing
// that would drift. Drawing the backdrop here puts it in the same rectangle as the picture by
// construction, for the preview pane and for a thumbnail card alike.
//
// The decoder is a seam rather than a hard-coded new Bitmap because those three release paths are
// the entire purpose of this control and none of them can be exercised with a real one: constructing
// a Bitmap needs Avalonia.Platform.IPlatformRenderInterface, which a headless test run has no way
// to supply, and Avalonia.Headless is a package this project may not take. The seam is typed as
// IDisposable because that is what says who releases the decoded pixels - IImage, the type that is
// drawn, is not disposable - and what the default builds is a Bitmap, which is both.
public sealed class PreviewImage : Control
{
    public static readonly StyledProperty<byte[]?> ImageBytesProperty =
        AvaloniaProperty.Register<PreviewImage, byte[]?>(nameof(ImageBytes));
    public static readonly StyledProperty<bool> FlipVerticalProperty =
        AvaloniaProperty.Register<PreviewImage, bool>(nameof(FlipVertical));

    private readonly Func<byte[], IDisposable?> _decode;

    private IDisposable? _owned;
    private IImage? _drawable;

    // The bytes _owned was built from. Kept across a detach so a cell that scrolls back into view
    // rebuilds from the same bytes rather than needing its row to change.
    private byte[]? _ownedBytes;

    public PreviewImage()
        : this(static bytes => new Bitmap(new MemoryStream(bytes, writable: false)))
    {
    }

    public PreviewImage(Func<byte[], IDisposable?> decode)
    {
        ArgumentNullException.ThrowIfNull(decode);
        _decode = decode;
    }

    public byte[]? ImageBytes
    {
        get => GetValue(ImageBytesProperty);
        set => SetValue(ImageBytesProperty, value);
    }

    public bool FlipVertical
    {
        get => GetValue(FlipVerticalProperty);
        set => SetValue(FlipVerticalProperty, value);
    }

    // What would be drawn right now, or null when there is nothing. This control used to derive from
    // Image and expose that as Source, and the disposal tests assert against it: they cannot render,
    // so the only way to ask "is this control still holding the bitmap it was given" is to look.
    // Kept public and read-only for the same reason - a test needs to see the field the release paths
    // clear, and reflection into a private one would be a worse way to ask the same question.
    public IImage? Drawable => _drawable;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ImageBytesProperty)
        {
            byte[]? next = change.GetNewValue<byte[]?>();
            // Reference equality, not contents: Avalonia reuses a cell's data context as a virtualized
            // list scrolls, so the same bytes arrive on a control already showing them. Rebuilding there
            // would churn a bitmap per cell per scroll for no visual change.
            if (_owned is not null && ReferenceEquals(_ownedBytes, next))
                return;
            Adopt(next);
        }
        else if (change.Property == FlipVerticalProperty)
        {
            InvalidateVisual();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // The bytes are still this cell's and its row has not changed, so the bitmap released on the
        // way out is rebuilt here rather than waiting for a new value. That is one decode per cell per
        // re-attach, and it is the deliberate price of releasing on the way out: the pixels are what
        // the release gives back, and a cell that kept them would hold a decoded image for every band
        // the user has ever scrolled past.
        if (_owned is null && _ownedBytes is not null)
            Adopt(_ownedBytes);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // Released on the way out as well as on the way in. A virtualized grid detaches cells as they
        // scroll away, and a detached cell that kept its bitmap would hold decoded pixels for every
        // entry the user had scrolled past.
        Release();
        base.OnDetachedFromVisualTree(e);
    }

    private void Adopt(byte[]? png)
    {
        IDisposable? previous = _owned;
        IDisposable? next = null;
        IImage? drawable = null;

        if (png is { Length: > 0 })
        {
            try
            {
                next = _decode(png);
                drawable = next as IImage;
            }
            catch (Exception)
            {
                // The decoder behind Bitmap is the platform's, so its failure types are not this
                // assembly's to enumerate and a broad catch is the honest filter here. A cell that
                // cannot be decoded shows nothing and the row still lists; letting it escape would
                // take the list down over one image.
                next = null;
                drawable = null;
            }
        }

        _owned = next;
        // Only remembered once something drawable exists, so a payload that failed to decode is not
        // retried on every attach.
        _ownedBytes = drawable is null ? null : png;
        _drawable = drawable;
        InvalidateMeasure();
        // Assigned before released, so the field never points at a disposed bitmap - not even for the
        // length of one statement.
        previous?.Dispose();
    }

    private void Release()
    {
        IDisposable? previous = _owned;
        _owned = null;
        _drawable = null;
        InvalidateMeasure();
        previous?.Dispose();
    }

    // A checkerboard behind the picture, drawn across exactly the rectangle the picture occupies and
    // not the whole control, so it reads as the image's own backdrop rather than as a panel.
    //
    // Without it a transparent texture looks like a broken control: the pane's own background shows
    // through, which is the same grey an undecodable or empty pane shows, and the two are told apart
    // only by reading the caption. Measured 2026-09-30, 21 of the 1,703 game textures carry alpha 0
    // in every pixel, so this is not a corner case - and for those, a checkerboard alone shows nothing
    // but squares, which is why PreviewRequest also carries an IgnoreAlpha flag.
    // Two greys close together, so the backdrop stays legible behind a dark texture without
    // competing with a light one. They are plain brushes rather than a tiled DrawingBrush because
    // Avalonia's TileBrush has no absolute-viewport API - SourceRect and DestinationRect are
    // relative - and a checkerboard wants a fixed cell size in device pixels.
    private static readonly IBrush CheckerDark = new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x4A));
    private static readonly IBrush CheckerLight = new SolidColorBrush(Color.FromRgb(0x36, 0x36, 0x36));

    // The cell edge, in device-independent pixels. 12 rather than 8: at 8 the pattern is busy enough
    // to read as noise behind a 64x64 texture, and at 16 a small texture is mostly one flat square.
    private const double CellSize = 12;

    // Only drawn when there is something to draw, so a cell with no image yet shows the pane rather
    // than a field of squares.
    public override void Render(DrawingContext context)
    {
        IImage? source = _drawable;
        if (source is null || source.Size.Width <= 0 || source.Size.Height <= 0)
            return;

        Rect destination = UniformFit(Bounds.Size, source.Size);
        DrawChecker(context, destination);
        if (!FlipVertical)
        {
            context.DrawImage(source, destination);
            return;
        }

        using (context.PushTransform(new Matrix(1, 0, 0, -1, 0, Bounds.Height)))
            context.DrawImage(source, destination);
    }

    // One flat fill and then every other cell, rather than a cell-by-cell loop with a colour test:
    // the count is bounded by the destination, so a full-size 512x512 preview at the cell size above
    // is about 1,400 squares and a 150x140 thumbnail card about 150.
    private static void DrawChecker(DrawingContext context, Rect area)
    {
        context.FillRectangle(CheckerDark, area);

        int across = (int)Math.Ceiling(area.Width / CellSize);
        int down = (int)Math.Ceiling(area.Height / CellSize);
        for (int row = 0; row < down; row++)
        {
            // The first row's offset alternates, so the pattern does not restart every band and read
            // as stripes rather than as a checker.
            int first = (row & 1) == 0 ? 1 : 0;
            for (int col = first; col < across; col += 2)
            {
                context.FillRectangle(
                    CheckerLight,
                    new Rect(area.X + col * CellSize, area.Y + row * CellSize, CellSize, CellSize));
            }
        }
    }

    // Where a scaled-to-fit picture lands: both edges, aspect ratio preserved, centred in what is
    // left. Recomputed here rather than read off a control, because Avalonia keeps that rectangle to
    // itself - Image computes it inside a sealed Render.
    private static Rect UniformFit(Size available, Size source)
    {
        if (available.Width <= 0 || available.Height <= 0)
            return default;
        double scale = Math.Min(available.Width / source.Width, available.Height / source.Height);
        double width = source.Width * scale;
        double height = source.Height * scale;
        return new Rect((available.Width - width) / 2, (available.Height - height) / 2, width, height);
    }
}
