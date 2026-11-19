using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Gizmo86.Core.Gameplay;

namespace Gizmo86.Desktop.Controls;

/// <summary>Draws a saved position trace from above, with the current replay pose marked.</summary>
public sealed class RouteGhostPreviewControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<PlayerRouteGhostPose>> TrackProperty =
        AvaloniaProperty.Register<RouteGhostPreviewControl, IReadOnlyList<PlayerRouteGhostPose>>(
            nameof(Track), Array.Empty<PlayerRouteGhostPose>());

    public static readonly StyledProperty<PlayerRouteGhostPose?> CurrentPoseProperty =
        AvaloniaProperty.Register<RouteGhostPreviewControl, PlayerRouteGhostPose?>(nameof(CurrentPose));

    private static readonly IBrush BackgroundBrush = new SolidColorBrush(Color.Parse("#151917"));
    private static readonly IBrush BorderBrush = new SolidColorBrush(Color.Parse("#39413C"));
    private static readonly IBrush TrackBrush = new SolidColorBrush(Color.Parse("#D8B764"));
    private static readonly IBrush CurrentBrush = new SolidColorBrush(Color.Parse("#E6F1DF"));
    private static readonly IBrush StartBrush = new SolidColorBrush(Color.Parse("#74D49A"));
    private static readonly IBrush EndBrush = new SolidColorBrush(Color.Parse("#EA826F"));

    static RouteGhostPreviewControl()
    {
        AffectsRender<RouteGhostPreviewControl>(TrackProperty, CurrentPoseProperty);
    }

    public IReadOnlyList<PlayerRouteGhostPose> Track
    {
        get => GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public PlayerRouteGhostPose? CurrentPose
    {
        get => GetValue(CurrentPoseProperty);
        set => SetValue(CurrentPoseProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        Rect bounds = new(Bounds.Size);
        context.DrawRectangle(BackgroundBrush, new Pen(BorderBrush, 1), bounds, 4);

        IReadOnlyList<PlayerRouteGhostPose> track = Track;
        if (track.Count == 0 || bounds.Width < 24 || bounds.Height < 24)
            return;

        Rect plot = new(bounds.X + 10, bounds.Y + 10,
            Math.Max(1, bounds.Width - 20), Math.Max(1, bounds.Height - 20));
        float minX = track.Min(point => point.X);
        float maxX = track.Max(point => point.X);
        float minZ = track.Min(point => point.Z);
        float maxZ = track.Max(point => point.Z);
        double xSpan = Math.Max(0.001, (double)maxX - minX);
        double zSpan = Math.Max(0.001, (double)maxZ - minZ);
        double paddingX = xSpan * 0.04;
        double paddingZ = zSpan * 0.04;
        xSpan += paddingX * 2;
        zSpan += paddingZ * 2;

        Point ToPoint(float x, float z) => new(
            plot.X + (x - minX + paddingX) / xSpan * plot.Width,
            plot.Bottom - (z - minZ + paddingZ) / zSpan * plot.Height);

        // This is a coordinate trace, not level geometry or a minimap.
        var gridPen = new Pen(new SolidColorBrush(Color.Parse("#242C27")), 1);
        for (int index = 1; index < 4; index++)
        {
            double x = plot.X + plot.Width * index / 4d;
            double y = plot.Y + plot.Height * index / 4d;
            context.DrawLine(gridPen, new Point(x, plot.Y), new Point(x, plot.Bottom));
            context.DrawLine(gridPen, new Point(plot.X, y), new Point(plot.Right, y));
        }

        var geometry = new StreamGeometry();
        using (StreamGeometryContext route = geometry.Open())
        {
            route.BeginFigure(ToPoint(track[0].X, track[0].Z), isFilled: false);
            for (int index = 1; index < track.Count; index++)
                route.LineTo(ToPoint(track[index].X, track[index].Z));
        }
        context.DrawGeometry(null, new Pen(TrackBrush, 2), geometry);
        context.DrawEllipse(StartBrush, null, ToPoint(track[0].X, track[0].Z), 4, 4);
        context.DrawEllipse(EndBrush, null, ToPoint(track[^1].X, track[^1].Z), 4, 4);

        if (CurrentPose is PlayerRouteGhostPose current)
            context.DrawEllipse(CurrentBrush, new Pen(TrackBrush, 2), ToPoint(current.X, current.Z), 6, 6);
    }
}
