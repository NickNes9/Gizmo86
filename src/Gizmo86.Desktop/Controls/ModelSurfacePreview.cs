using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

namespace Gizmo86.Desktop.Controls;

public sealed class ModelSurfacePreview : Control
{
    public static readonly StyledProperty<ModelSurface?> SurfaceProperty =
        AvaloniaProperty.Register<ModelSurfacePreview, ModelSurface?>(nameof(Surface));
    public ModelSurface? Surface { get => GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }
    public static readonly StyledProperty<bool> IsAnimationPlayingProperty =
        AvaloniaProperty.Register<ModelSurfacePreview, bool>(nameof(IsAnimationPlaying));
    public bool IsAnimationPlaying { get => GetValue(IsAnimationPlayingProperty); set => SetValue(IsAnimationPlayingProperty, value); }
    private WriteableBitmap? _bitmap;
    private float _yaw, _pitch;
    private float _offsetX, _offsetY;
    private float _zoom = 1.0f;
    private float _baseScale;
    private Point _last;
    private bool _dragging, _panning, _busy;
    private int _version;
    private CancellationTokenSource _cancellation = new();
    private const int Edge = 512;
    private const int AnimationEdge = 320;



    private void ResetCamera()
    {
        CancelPendingFrame();
        _yaw = Surface?.PreferredPreviewYaw ?? -.25f;
        _pitch = Surface?.PreferredPreviewPitch ?? .12f;
        _offsetX = 0; _offsetY = 0;
        _zoom = 1.0f;
        _baseScale = 0;
        if (Surface is { } model &&
            ModelSurfacePreviewVisibility.TryGetFramingSphere(model, posedPositions: null,
                ShowHelpers, HelpersOnly, out _, out float radius))
            _baseScale = (Edge - 8) / (2 * radius);
    }

    private void CancelPendingFrame()
    {
        _version++;
        _cancellation.Cancel();
        _cancellation.Dispose();
        _cancellation = new();
    }

    public void FitCamera()
    {
        ResetCamera();
        _ = UpdateFrameAsync();
        InvalidateVisual();
    }

    public static readonly StyledProperty<PreviewRenderMode> RenderModeProperty =
        AvaloniaProperty.Register<ModelSurfacePreview, PreviewRenderMode>(nameof(RenderMode), PreviewRenderMode.Textured);

    public PreviewRenderMode RenderMode { get => GetValue(RenderModeProperty); set => SetValue(RenderModeProperty, value); }

    public static readonly StyledProperty<bool> TexturedLightingEnabledProperty =
        AvaloniaProperty.Register<ModelSurfacePreview, bool>(nameof(TexturedLightingEnabled), true);
    public bool TexturedLightingEnabled { get => GetValue(TexturedLightingEnabledProperty); set => SetValue(TexturedLightingEnabledProperty, value); }

    public static readonly StyledProperty<bool> ShowHelpersProperty =
        AvaloniaProperty.Register<ModelSurfacePreview, bool>(nameof(ShowHelpers), false);
    public bool ShowHelpers { get => GetValue(ShowHelpersProperty); set => SetValue(ShowHelpersProperty, value); }

    public static readonly StyledProperty<bool> HelpersOnlyProperty =
        AvaloniaProperty.Register<ModelSurfacePreview, bool>(nameof(HelpersOnly), false);
    public bool HelpersOnly { get => GetValue(HelpersOnlyProperty); set => SetValue(HelpersOnlyProperty, value); }

    public static readonly StyledProperty<bool> ShowPartBoundsProperty =
        AvaloniaProperty.Register<ModelSurfacePreview, bool>(nameof(ShowPartBounds), false);
    public bool ShowPartBounds { get => GetValue(ShowPartBoundsProperty); set => SetValue(ShowPartBoundsProperty, value); }

    public static readonly StyledProperty<bool> ShowSkeletonProperty =
        AvaloniaProperty.Register<ModelSurfacePreview, bool>(nameof(ShowSkeleton), false);
    public bool ShowSkeleton { get => GetValue(ShowSkeletonProperty); set => SetValue(ShowSkeletonProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SurfaceProperty)
        {
            bool sameGeometry = change.OldValue is ModelSurface previous && Surface is { } current &&
                ReferenceEquals(previous.Parts, current.Parts);
            if (sameGeometry) _version++;
            else ResetCamera();
            _ = UpdateFrameAsync();
            InvalidateVisual();
            return;
        }
        if (change.Property == IsAnimationPlayingProperty)
        {
            _version++;
            _ = UpdateFrameAsync();
            return;
        }
        if (change.Property == RenderModeProperty || change.Property == ShowHelpersProperty ||
            change.Property == HelpersOnlyProperty || change.Property == ShowSkeletonProperty ||
            change.Property == TexturedLightingEnabledProperty || change.Property == ShowPartBoundsProperty)
        {
            if (change.Property == ShowHelpersProperty || change.Property == HelpersOnlyProperty)
                ResetCamera();
            else
                _version++;
            _ = UpdateFrameAsync();
            InvalidateVisual();
        }
    }

    private async Task UpdateFrameAsync()
    {
        if (_busy || Surface is not { } model) return;
        _busy = true;
        int version = _version;
        float yaw = _yaw, pitch = _pitch;
        float offsetX = _offsetX, offsetY = _offsetY;
        float zoom = _zoom;
        PreviewRenderMode mode = RenderMode;
        bool showHelpers = ShowHelpers;
        bool helpersOnly = HelpersOnly;
        bool showSkeleton = ShowSkeleton;
        bool texturedLightingEnabled = TexturedLightingEnabled;
        bool showPartBounds = ShowPartBounds;
        int edge = IsAnimationPlaying ? AnimationEdge : Edge;
        CancellationToken token = _cancellation.Token;
        try
        {
            byte[] pixels = await Task.Run(() => ModelSurfaceRasterizer.Render(model, edge, yaw, pitch,
                offsetX, offsetY, zoom, mode, showHelpers, helpersOnly, showSkeleton, texturedLightingEnabled,
                token, showPartBounds: showPartBounds), token);
            if (token.IsCancellationRequested || !ReferenceEquals(model.Parts, Surface?.Parts)) return;
            var bitmap = new WriteableBitmap(new PixelSize(edge, edge), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
            using (ILockedFramebuffer buffer = bitmap.Lock())
                for (int row = 0; row < edge; row++) Marshal.Copy(pixels, row * edge * 4, buffer.Address + row * buffer.RowBytes, edge * 4);
            _bitmap?.Dispose(); _bitmap = bitmap;
            InvalidateVisual();
        }
        catch (OperationCanceledException) { }
        finally
        {
            _busy = false;
            if (version != _version && Surface is not null) _ = UpdateFrameAsync();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Surface is null) return;
        var point = e.GetCurrentPoint(this);
        if (e.ClickCount == 2)
        {
            ResetCamera();
            _ = UpdateFrameAsync();
            e.Handled = true;
            return;
        }
        _last = e.GetPosition(this);
        if (point.Properties.IsLeftButtonPressed)
        {
            _dragging = true;
            _panning = false;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
        else if (point.Properties.IsRightButtonPressed || point.Properties.IsMiddleButtonPressed)
        {
            _panning = true;
            _dragging = false;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging && !_panning) return;
        Point point = e.GetPosition(this);
        float dx = (float)(point.X - _last.X);
        float dy = (float)(point.Y - _last.Y);
        if (_dragging)
        {
            _yaw += dx * .01f;
            _pitch = Math.Clamp(_pitch + dy * .01f, -MathF.PI / 2, MathF.PI / 2);
        }
        else if (_panning)
        {
            float displayedScale = _baseScale * _zoom * (float)Math.Min(Bounds.Width, Bounds.Height) / Edge;
            if (displayedScale > 0)
            {
                _offsetX += dx / displayedScale;
                _offsetY -= dy / displayedScale;
            }
        }
        _last = point; _version++; _ = UpdateFrameAsync(); e.Handled = true;
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e); _dragging = false; _panning = false; e.Pointer.Capture(null);
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e); _dragging = false; _panning = false;
    }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Surface is null) return;
        float delta = (float)e.Delta.Y;
        _zoom = Math.Clamp(_zoom * (1.0f + delta * 0.1f), 0.1f, 10.0f);
        _version++; _ = UpdateFrameAsync(); e.Handled = true;
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _version++; _cancellation.Cancel(); _bitmap?.Dispose(); _bitmap = null;
        base.OnDetachedFromVisualTree(e);
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_cancellation.IsCancellationRequested) { _cancellation.Dispose(); _cancellation = new(); }
        if (_bitmap is null) _ = UpdateFrameAsync();
    }
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double side = Math.Min(Bounds.Width, Bounds.Height);
        if (_bitmap is { } bitmap && side > 0)
            context.DrawImage(bitmap, new Rect((Bounds.Width - side) / 2, (Bounds.Height - side) / 2, side, side));
    }
}
