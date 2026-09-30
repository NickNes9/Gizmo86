using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

namespace Gizmo86.Desktop.Controls;

// The one place an Avalonia image type appears in this app.
//
// CatalogViewModel holds PNG bytes and two dimensions and never a Bitmap, which is what lets the
// whole catalog browser be tested with no application running. Something has to turn those bytes
// into something drawable, and this is it - and the reason it exists rather than the window setting
// an <Image Source> directly is disposal. A Bitmap owns decoded pixels, so replacing one without
// releasing the last grows the process without bound as a grid scrolls, and every path that drops a
// bitmap here releases the one it held: a new value, a null value, and the control leaving the
// visual tree.
//
// The decoder is a seam rather than a hard-coded new Bitmap because those three release paths are
// the entire purpose of this control and none of them can be exercised with a real one: constructing
// a Bitmap needs Avalonia.Platform.IPlatformRenderInterface, which a headless test run has no way
// to supply, and Avalonia.Headless is a package this project may not take. The seam is typed as
// IDisposable because that is what says who releases the decoded pixels - IImage, the type Source
// takes, is not disposable - and what the default builds is a Bitmap, which is both.
public sealed class PreviewImage : Image
{
    public static readonly StyledProperty<byte[]?> PngProperty =
        AvaloniaProperty.Register<PreviewImage, byte[]?>(nameof(Png));

    private readonly Func<byte[], IDisposable?> _decode;

    private IDisposable? _owned;

    // The bytes _owned was built from. Kept across a detach so a cell that scrolls back into view
    // rebuilds from the same bytes rather than needing its row to change.
    private byte[]? _ownedBytes;

    public PreviewImage()
        : this(static png => new Bitmap(new MemoryStream(png, writable: false)))
    {
    }

    public PreviewImage(Func<byte[], IDisposable?> decode)
    {
        ArgumentNullException.ThrowIfNull(decode);
        _decode = decode;
    }

    public byte[]? Png
    {
        get => GetValue(PngProperty);
        set => SetValue(PngProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != PngProperty)
            return;

        byte[]? next = change.GetNewValue<byte[]?>();
        // Reference equality, not contents: Avalonia reuses a cell's data context as a virtualized
        // list scrolls, so the same bytes arrive on a control already showing them. Rebuilding there
        // would churn a bitmap per cell per scroll for no visual change.
        if (_owned is not null && ReferenceEquals(_ownedBytes, next))
            return;
        Adopt(next);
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
        Source = drawable;
        // Assigned before released, so Source never points at a disposed bitmap - not even for the
        // length of one statement.
        previous?.Dispose();
    }

    private void Release()
    {
        IDisposable? previous = _owned;
        _owned = null;
        Source = null;
        previous?.Dispose();
    }
}
