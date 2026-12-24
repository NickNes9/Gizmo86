using System.Numerics;

internal enum WorldMapRouteLayer
{
    Teleport,
    Normal,
    Shortcut,
    Unknown
}

internal readonly record struct WorldMapLineSegment(PointF Start, PointF End);
internal readonly record struct WorldMapArrowHead(PointF Tip, PointF BaseLeft, PointF BaseRight);

internal static class WorldMapPresentation
{
    internal const float RouteArrowWidth = 12f;
    internal const float RouteArrowLength = 10f;
    internal static float LevelLabelFontSize(float mapScale) => Math.Clamp(mapScale * 15f, 10f, 18f);

    internal static WorldMapArrowHead? ArrowHead(PointF start, PointF end, float width, float length)
    {
        float dx = end.X - start.X;
        float dy = end.Y - start.Y;
        float segmentLength = MathF.Sqrt(dx * dx + dy * dy);
        if (!float.IsFinite(segmentLength) || segmentLength <= 0.001f ||
            !float.IsFinite(width) || !float.IsFinite(length) || width <= 0 || length <= 0)
            return null;

        float headLength = Math.Min(length, segmentLength);
        float halfWidth = Math.Min(width / 2f, segmentLength / 2f);
        float ux = dx / segmentLength;
        float uy = dy / segmentLength;
        var baseCenter = new PointF(end.X - ux * headLength, end.Y - uy * headLength);
        float perpendicularX = -uy * halfWidth;
        float perpendicularY = ux * halfWidth;
        return new(end,
            new(baseCenter.X + perpendicularX, baseCenter.Y + perpendicularY),
            new(baseCenter.X - perpendicularX, baseCenter.Y - perpendicularY));
    }

    internal static Size SquareButtonSize(int size)
    {
        int side = Math.Max(1, size);
        return new Size(side, side);
    }

    internal static WorldMapRouteLayer RouteLayer(string source) => source switch
    {
        "gizmo-manual-level-teleport" or "pc-survey-teleport" => WorldMapRouteLayer.Teleport,
        "installed-pc-map-pairs" or "pc-survey-observed" or "pc-survey-inferred" => WorldMapRouteLayer.Normal,
        "user-reported-route-assertions" or "archived-community-transition-candidates" => WorldMapRouteLayer.Shortcut,
        _ => WorldMapRouteLayer.Unknown
    };

    internal static bool IsVisible(string source, bool showTeleport, bool showNormal, bool showShortcut) =>
        RouteLayer(source) switch
        {
            WorldMapRouteLayer.Teleport => showTeleport,
            WorldMapRouteLayer.Normal => showNormal,
            WorldMapRouteLayer.Shortcut => showShortcut,
            // An unclassified source must not be presented as an ordinary route.
            _ => false
        };

    internal static WorldMapLineSegment TrimLine(PointF start, PointF end, float startRadius,
        float endRadius, float inset = 0)
    {
        float dx = end.X - start.X;
        float dy = end.Y - start.Y;
        float length = MathF.Sqrt(dx * dx + dy * dy);
        if (!float.IsFinite(length) || length <= 0.001f)
            return new(start, end);
        float startOffset = Math.Clamp(startRadius, 0, length / 2);
        float endOffset = Math.Clamp(endRadius + inset, 0, length - startOffset);
        float ux = dx / length;
        float uy = dy / length;
        return new(new(start.X + ux * startOffset, start.Y + uy * startOffset),
            new(end.X - ux * endOffset, end.Y - uy * endOffset));
    }

    internal static int AreaOrder(string levelId) => levelId.Length == 0 ? 4 : char.ToLowerInvariant(levelId[0]) switch
    {
        'a' => 0,
        'b' => 1,
        'c' => 2,
        's' => 3,
        _ => 4
    };

    internal static int? ProgressPercent(int visitedLevels, int totalLevels, long collectedIdolValue,
        long totalIdolValue, bool objectiveCountsComplete)
    {
        if (!objectiveCountsComplete || totalLevels < 0 || totalIdolValue < 0 ||
            visitedLevels < 0 || visitedLevels > totalLevels)
            return null;
        long denominator = totalLevels + totalIdolValue;
        if (denominator <= 0) return null;
        long collected = Math.Clamp(collectedIdolValue, 0, totalIdolValue);
        long numerator = visitedLevels + collected;
        return (int)Math.Clamp(numerator * 100 / denominator, 0, 100);
    }
}
