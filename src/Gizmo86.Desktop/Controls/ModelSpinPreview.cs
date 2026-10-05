using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Gizmo86.Core.Previews;

namespace Gizmo86.Desktop.Controls;

// A model preview you can turn with the mouse.
//
// The vertices come from ModelRotation, which the pane built when the entry was selected; this
// control owns nothing but the pointer and the drawing. That split is the reason the interesting
// half of this feature is testable at all - ModelRotationTests drives every angle, every limit and
// every word of the caption with no window open, because none of that lives here.
//
// It draws rather than decodes. A rendered PNG cannot be turned at all, and re-encoding one on
// every mouse move would mean a PNG round trip per frame; this asks ModelRotation for a projection
// and fills one rectangle per point, which is the same picture ModelPointPreviewProvider.Render
// writes into a PNG - same page, same ink, same row order - so a turned model and its thumbnail
// agree. The reader caps the points at ModelRotation.PointBudget, which is what keeps a frame
// affordable: 16,384 FillRectangle calls rather than the 177,705 the largest model in models.arc
// would otherwise contribute.
//
// Nothing here invents geometry. Every rectangle is a vertex the reader read out of the file, and
// the caveat that says so is not drawn over this control - it is a TextBlock under it, in the
// window, outside the control's own rectangle, so that it cannot be covered by the picture and
// cannot be swapped out while a drag is in progress.
public sealed class ModelSpinPreview : Control
{
    public static readonly StyledProperty<ModelRotation?> RotationProperty =
        AvaloniaProperty.Register<ModelSpinPreview, ModelRotation?>(nameof(Rotation));

    private ModelRotation? _rotation;
    private Point _last;

    // What would be drawn right now. Kept so a caller, or a test that could render, can ask what the
    // control last projected rather than inferring it from the angles.
    private ModelProjection? _projection;

    private bool _dragging;

    public ModelSpinPreview()
    {
        // A move cursor over anything that can be turned. Without it the pane reads as a still image and
        // the drag has no affordance at all - which is what most of the pane's other controls are,
        // and why the hint line has to exist at all. SizeAll rather than Hand: a hand reads as
        // "clickable", and clicking this does not select anything.
        Cursor = new Cursor(StandardCursorType.SizeAll);
        ClipToBounds = true;
    }

    public ModelRotation? Rotation
    {
        get => _rotation;
        set => SetValue(RotationProperty, value);
    }

    /// <summary>Whether a pointer is down and the model is following it.</summary>
    public bool IsDragging => _dragging;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != RotationProperty)
        {
            return;
        }

        // Reference equality: the pane replaces this whole object when the selection changes, so a
        // new value is always a new entry, and a repeat of the same one changes nothing to draw.
        _rotation = change.GetNewValue<ModelRotation?>();
        _projection = null;
        _dragging = false;
        InvalidateVisual();
    }

    // ---- the pointer ---------------------------------------------------------------------------

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (_rotation is null)
        {
            return;
        }

        // Captured, so a drag that leaves the control keeps turning the model instead of stopping dead
        // at the edge. Without the capture, pulling the pointer past the pane's border - which is
        // easy, since the pane is a narrow column - silently froze the turn half way.
        e.Pointer.Capture(this);
        _last = e.GetPosition(this);
        _dragging = true;
        e.Handled = true;

        // A double-click is the only reset there is, and there has to be one: a turntable that keeps
        // its angle has no other way home, and a button beside the picture would be a control that
        // exists only for a feature most entries will never use. The hint line says this is here.
        //
        // ClickCount, which is on the press and not on the release in this version of Avalonia - and
        // is the platform's own answer rather than a pair of remembered taps. A remembered tap stays
        // armed indefinitely: click once, walk away, click again tomorrow, and the model resets.
        if (e.ClickCount == 2)
        {
            _rotation.Reset();
            _projection = null;
            InvalidateVisual();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (!_dragging || _rotation is null)
        {
            return;
        }

        Point now = e.GetPosition(this);
        _rotation.Drag(now.X - _last.X, now.Y - _last.Y);
        _last = now;
        // The cached projection belongs to the angles before that drag, so it goes. This is the one
        // place the angles change, which is why the cache is dropped here rather than compared
        // against the current angles on every render.
        _projection = null;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (!_dragging)
        {
            return;
        }

        // Released whatever happened. A pointer released outside the window arrives as a capture
        // lost rather than as a release, and leaving _dragging set there would mean the next press
        // started a drag from a stale position and the model jumped.
        _dragging = false;
        e.Pointer.Capture(null);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);

        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        InvalidateVisual();
    }

    // ---- the drawing ----------------------------------------------------------------------------

    // The page and the ink, the same two colours ModelPointPreviewProvider.Render writes into its
    // PNG. White page, near-black points: a point cloud has no alpha story worth telling, and this
    // pane's own background is the same grey an empty pane shows, which is exactly the confusion
    // PreviewImage's checkerboard exists to prevent for a transparent texture.
    private static readonly IBrush Page = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));

    private static readonly IBrush Ink = new SolidColorBrush(Color.FromRgb(0x20, 0x24, 0x30));

    public override void Render(DrawingContext context)
    {
        ModelRotation? rotation = _rotation;
        if (rotation is null)
        {
            return;
        }

        ModelProjection? projection = _projection;
        // Reprojected only when the angles moved. A pane can be invalidated for a dozen reasons that
        // have nothing to do with the turn - a resize, the window above it closing - and paying for
        // the projection again on each of those would make an idle pane burn a core.
        if (projection is null)
        {
            projection = rotation.Project(ModelRotation.ProjectedEdge);
            if (projection is null)
            {
                return;
            }
            _projection = projection;
        }

        Rect destination = UniformFit(Bounds.Size);
        if (destination.Width <= 0 || destination.Height <= 0)
        {
            return;
        }

        context.FillRectangle(Page, destination);

        // One pixel of the projection, at least one of the window. A point cloud drawn below a
        // device pixel vanishes on a high-DPI display, which would turn a dense model into a sparse
        // one on exactly the machines where the difference is most visible.
        double dot = Math.Max(1.0, destination.Width / ModelRotation.ProjectedEdge);
        double step = destination.Width / ModelRotation.ProjectedEdge;

        foreach (ProjectedPoint point in projection.Points)
        {
            // Rows run downward and ModelPointProjector measures Y upward, so the row is flipped - the
            // same flip ModelPointPreviewProvider.Render applies when it writes its PNG. Getting this
            // wrong would show a turned model upside down, which is the sort of thing that is obvious
            // to everyone except whoever is looking at the code.
            context.FillRectangle(
                Ink,
                new Rect(
                    destination.X + (point.X * step),
                    destination.Y + ((ModelRotation.ProjectedEdge - 1 - point.Y) * step),
                    dot,
                    dot));
        }
    }

    // Where a scaled-to-fit square lands, centred in what is left. The same arithmetic PreviewImage
    // uses, and duplicated rather than shared because PreviewImage fits an image of whatever size it
    // decoded and this one always fits a known square - they are two lines, and a shared helper
    // between a control that owns a Bitmap and one that owns a ModelRotation would couple two things
    // that have nothing else in common.
    private static Rect UniformFit(Size available)
    {
        if (available.Width <= 0 || available.Height <= 0)
        {
            return default;
        }
        double side = Math.Min(available.Width, available.Height);
        return new Rect((available.Width - side) / 2, (available.Height - side) / 2, side, side);
    }
}