using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

namespace Gizmo86.Desktop.Controls;

// The one place an Avalonia image type appears in this app.
//
// CatalogViewModel holds PNG bytes and two dimensions and never a Bitmap, which is what lets the
// whole catalog browser be tested with no application running. Something has to turn those bytes
// into something drawable, and this is it - and the reason it exists rather than the window setting
// an <Image Source> directly is disposal. A Bitmap owns decoded pixels, so replacing one without
// releasing the last grows the process without bound as a grid scrolls; every path that drops a
// bitmap here releases the one it held, including a null replacement, a repeated value, and the
// control leaving the visual tree.
//
// Repeated values are the case that matters most for a virtualized grid: Avalonia reuses a cell's
// data context as it scrolls, so the same bytes arrive on a control that is already showing them.
// Rebuilding there would churn a bitmap per row per scroll for no visual change, so the bytes are
// compared by reference first and the existing bitmap is left alone.
public sealed class PreviewImage : Image
{
    public static readonly StyledProperty<byte[]?> PngProperty =
        AvaloniaProperty.Register<PreviewImage, byte[]?>(nameof(Png));

    private Bitmap? _owned;

    // The bytes _owned was built from. Kept across a detach so a cell that scrolls back into view
    // rebuilds from the same bytes rather than needing its row to change.
    private byte[]? _ownedBytes;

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
        if (_owned is not null && ReferenceEquals(_ownedBytes, next))
            return;
        Adopt(next);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // The bytes are still this cell's and its row has not changed, so the bitmap released on the
        // way out is rebuilt here rather than waiting for a new value.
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
        Bitmap? previous = _owned;
        Bitmap? next = null;

        if (png is { Length: > 0 })
        {
            try
            {
                next = new Bitmap(new MemoryStream(png, writable: false));
            }
            catch (Exception)
            {
                // The decoder behind Bitmap is the platform's, so its failure types are not this
                // assembly's to enumerate and a broad catch is the honest filter here. A cell that
                // cannot be decoded shows nothing and the row still lists; letting it escape would
                // take the list down over one image.
                next = null;
            }
        }

        _owned = next;
        // Only remembered once a bitmap actually exists, so a payload that failed to decode is not
        // retried on every attach.
        _ownedBytes = next is null ? null : png;
        Source = next;
        // Assigned before released, so Source never points at a disposed bitmap - not even for the
        // length of one statement.
        previous?.Dispose();
    }

    private void Release()
    {
        Bitmap? previous = _owned;
        _owned = null;
        Source = null;
        previous?.Dispose();
    }
}
