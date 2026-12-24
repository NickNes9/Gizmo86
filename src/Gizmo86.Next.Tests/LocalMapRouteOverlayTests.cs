using System.Drawing;
using System.Numerics;
using Gizmo86.Core.Gameplay;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class LocalMapRouteOverlayTests
{
    [Fact]
    public void LiveVisitsRestartForNewProcessAndSameLevelReentry()
    {
        LocalMapRouteTrack[] tracks = [Track(10, 1), Track(20, 2), Track(10, 3)];
        var session = new LocalMapRouteSession();
        Assert.Same(tracks[0], session.Observe(5, 10, 1, tracks));
        Assert.Same(tracks[0], session.Observe(5, 10, 1, tracks));
        Assert.Null(session.Observe(5, 0, 1, tracks));
        Assert.Same(tracks[2], session.Observe(5, 10, 1, tracks));
        Assert.Null(session.Observe(5, 20, 2, tracks));
        Assert.Same(tracks[0], session.Observe(6, 10, 1, tracks));
    }

    [Fact]
    public void OfflinePreviewDoesNotConsumeRepeatedLiveVisits()
    {
        LocalMapRouteTrack[] tracks = [Track(10, 1), Track(20, 2), Track(10, 3)];
        var session = new LocalMapRouteSession();
        Assert.Same(tracks[0], session.Observe(5, 10, 1, tracks));
        Assert.Equal(new[] { tracks[0], tracks[2] }, LocalMapRouteSession.Browse(10, tracks));
        Assert.Equal(new[] { tracks[1] }, LocalMapRouteSession.Browse(20, tracks));
        Assert.Same(tracks[1], session.Observe(5, 20, 2, tracks));
        Assert.Same(tracks[2], session.Observe(5, 10, 3, tracks));
    }

    [Fact]
    public void ManualBrowseCanSelectARepeatedVisitWithoutChangingTheLiveMatch()
    {
        LocalMapRouteTrack[] tracks = [Track(10, 1), Track(20, 2), Track(10, 3)];
        var session = new LocalMapRouteSession();
        var live = session.Observe(5, 10, 1, tracks);
        var browse = LocalMapRouteSession.Browse(10, tracks);
        Assert.Same(tracks[2], LocalMapRouteSession.SelectForDisplay(true, live, browse, 0, 10, 3));
        Assert.Same(tracks[0], LocalMapRouteSession.SelectForDisplay(false, live, browse, 0, 10, 3));
        Assert.Same(tracks[0], LocalMapRouteSession.SelectForDisplay(true, live, browse, 0, 10, 2));
        Assert.Null(LocalMapRouteSession.SelectForDisplay(false, live, browse, 0, 20, 3));
        Assert.Same(tracks[1], session.Observe(5, 20, 2, tracks));
        Assert.Equal(5_000_000L, LocalMapRouteProjection.ToMapTicks(500, 1000));
        Assert.Equal(-1L, LocalMapRouteProjection.ToMapTicks(-1, 1000));
    }

    [Fact]
    public void TeleportBreaksBothPathAndCursor()
    {
        var route = new LocalMapRouteTrack(10, 1,
            [new(0, new(0, 1)), new(100, new(2, 1)), new(200, new(90, 1)), new(300, new(92, 1))]);
        Assert.Contains(route.Path, point => !float.IsFinite(point.X));
        Assert.Equal(new Vector2(1, 1), route.Sample(50));
        Assert.Null(route.Sample(150));
        Assert.Equal(new Vector2(90, 1), route.Sample(200));
        Assert.Equal(new Vector2(92, 1), route.Sample(900));
    }

    [Fact]
    public void LongPathGeometryIsBoundedWithoutBreakingSlowContinuousMotion()
    {
        LocalMapRoutePoint[] points = Enumerable.Range(0, 250_000)
            .Select(i => new LocalMapRoutePoint(i, new Vector2(i, 0))).ToArray();
        var route = new LocalMapRouteTrack(10, 1, points);
        Assert.InRange(route.Path.Count, 2, 4098);
        Assert.All(route.Path, point => Assert.True(float.IsFinite(point.X)));
        Assert.Equal(points[0].Position, route.Path[0]);
        Assert.Equal(points[^1].Position, route.Path[^1]);
    }

    [Fact]
    public void ProjectUsesPositiveXRightAndPositiveYUpWithPanAndZoom()
    {
        Assert.Equal(new PointF(130, 185), LocalMapRouteProjection.Project(
            new Vector2(16, 13), new Vector2(10, 10), new PointF(100, 200), 5));
        Assert.Equal(new PointF(172, 155), LocalMapRouteProjection.Project(
            new Vector2(16, 13), new Vector2(10, 10), new PointF(112, 185), 10));
    }

    [Fact]
    public void AnimatedFileUsesOrderedWorldRootDataNotPaletteTranslation()
    {
        var rig = new AnimatedGhostRig(1, 2, 3, 1);
        AnimatedGhostFrame Frame(float x, float y) =>
            new(0, rig, Matrix4x4.CreateTranslation(x, y, 400),
                [Matrix4x4.CreateTranslation(-99, -88, -77)]);
        var original = new AnimatedGhostRun(new string('a', 64), false,
            [new(10, 1, 0, 100, [Frame(8, 9)]),
             new(20, 2, 100, 100, [Frame(5, 6)]),
             new(10, 3, 200, 100, [Frame(30, 40)])]);
        using var wire = new MemoryStream();
        AnimatedGhostCodec.Write(wire, original);
        wire.Position = 0;
        LocalMapRouteTrack[] tracks = LocalMapRouteTrack.FromAnimated(AnimatedGhostCodec.Read(wire));
        Assert.Equal(new[] { 1, 2, 3 }, tracks.Select(track => track.VisitNumber));
        Assert.Equal(new Vector2(8, 9), Assert.Single(tracks[0].Path));
        Assert.Equal(new Vector2(30, 40), tracks[2].Sample(0));
    }

    private static LocalMapRouteTrack Track(uint level, int visit) =>
        new(level, visit, [new(0, Vector2.Zero)]);
}
