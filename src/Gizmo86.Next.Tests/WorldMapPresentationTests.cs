using Xunit;

public sealed class WorldMapPresentationTests
{
    [Theory]
    [InlineData(68)]
    [InlineData(42)]
    [InlineData(0)]
    public void TeleportButtonSizingAlwaysStaysSquare(int requestedSize)
    {
        Size size = WorldMapPresentation.SquareButtonSize(requestedSize);
        Assert.Equal(size.Width, size.Height);
        Assert.True(size.Width >= 1);
    }

    [Theory]
    [InlineData("gizmo-manual-level-teleport", "Teleport")]
    [InlineData("pc-survey-teleport", "Teleport")]
    [InlineData("installed-pc-map-pairs", "Normal")]
    [InlineData("pc-survey-observed", "Normal")]
    [InlineData("pc-survey-inferred", "Normal")]
    [InlineData("user-reported-route-assertions", "Shortcut")]
    [InlineData("archived-community-transition-candidates", "Shortcut")]
    public void RouteSourcesMapToFilterLayers(string source, string expected) =>
        Assert.Equal(expected, WorldMapPresentation.RouteLayer(source).ToString());

    [Fact]
    public void EachRouteFilterCanHideOnlyItsOwnLayer()
    {
        Assert.False(WorldMapPresentation.IsVisible("gizmo-manual-level-teleport", false, true, true));
        Assert.True(WorldMapPresentation.IsVisible("installed-pc-map-pairs", false, true, false));
        Assert.False(WorldMapPresentation.IsVisible("user-reported-route-assertions", true, true, false));
    }

    [Fact]
    public void UnknownRouteSourcesAreNotMislabelledAsNormalRoutes()
    {
        Assert.Equal(WorldMapRouteLayer.Unknown, WorldMapPresentation.RouteLayer("future-unclassified-source"));
        Assert.False(WorldMapPresentation.IsVisible("future-unclassified-source",
            showTeleport: true, showNormal: true, showShortcut: true));
    }

    [Fact]
    public void DirectedLineStopsOnBothNodeBoundaries()
    {
        WorldMapLineSegment line = WorldMapPresentation.TrimLine(new(0, 0), new(100, 0), 12, 18);
        Assert.Equal(new PointF(12, 0), line.Start);
        Assert.Equal(new PointF(82, 0), line.End);
    }

    [Fact]
    public void DirectedRouteArrowheadIsWideAndEndsAtTheTrimmedNodeBoundary()
    {
        WorldMapLineSegment line = WorldMapPresentation.TrimLine(new(0, 0), new(100, 0), 12, 18);
        WorldMapArrowHead head = Assert.IsType<WorldMapArrowHead>(WorldMapPresentation.ArrowHead(
            line.Start, line.End, WorldMapPresentation.RouteArrowWidth, WorldMapPresentation.RouteArrowLength));

        Assert.Equal(line.End, head.Tip);
        Assert.Equal(12f, Math.Abs(head.BaseLeft.Y - head.BaseRight.Y));
        Assert.True(WorldMapPresentation.RouteArrowWidth > 8f);
    }

    [Fact]
    public void DirectedRouteArrowheadRejectsDegenerateOrInvalidSegments()
    {
        Assert.Null(WorldMapPresentation.ArrowHead(new(1, 1), new(1, 1), 12, 10));
        Assert.Null(WorldMapPresentation.ArrowHead(new(0, 0), new(10, 0), float.NaN, 10));
        Assert.Null(WorldMapPresentation.ArrowHead(new(0, 0), new(10, 0), 12, -1));
    }

    [Fact]
    public void AreaOrderGroupsTheFourWorldMapRegions()
    {
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, new[] { "a02", "b01", "c03", "s11", "o01" }
            .Select(WorldMapPresentation.AreaOrder));
    }

    [Theory]
    [InlineData(0.1f, 10f)]
    [InlineData(1f, 15f)]
    [InlineData(2f, 18f)]
    public void LevelLabelsUseTheLargerReadableMapScale(float scale, float expected) =>
        Assert.Equal(expected, WorldMapPresentation.LevelLabelFontSize(scale));

    [Theory]
    [InlineData(0, 4, 0, 20, 0)]
    [InlineData(2, 4, 10, 20, 50)]
    [InlineData(4, 4, 99, 20, 100)]
    public void AreaProgressUsesVisitsAndObservedIdolValue(int visited, int levels,
        long collected, long idolTotal, int expected)
    {
        Assert.Equal(expected, WorldMapPresentation.ProgressPercent(visited, levels, collected, idolTotal, true));
    }

    [Fact]
    public void AreaProgressStaysUnknownUntilAllPlacementTotalsAreReadable() =>
        Assert.Null(WorldMapPresentation.ProgressPercent(2, 4, 10, 20, false));
}
