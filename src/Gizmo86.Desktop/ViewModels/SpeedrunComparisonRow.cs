using Avalonia.Media;

namespace Gizmo86.Desktop.ViewModels;

public sealed record SpeedrunComparisonRow(string LevelName, long? PersonalBestTicks, long? LatestTicks,
    long? ReferenceTicks, long? ReferenceTotalFrames)
{
    public string PersonalBestText => PersonalBestTicks is long ticks
        ? SpeedrunLevelSplit.Format(ticks)
        : "—";
    public string LatestText => LatestTicks is long ticks
        ? SpeedrunLevelSplit.Format(ticks)
        : "—";
    public string ReferenceText => ReferenceTicks is long ticks
        ? SpeedrunLevelSplit.Format(ticks)
        : "—";
    public string ReferenceFramesText => ReferenceTotalFrames is long frames
        ? $"{frames:N0} frames"
        : "—";
    public string PersonalBestDeltaText => PersonalBestTicks is long personalBest && ReferenceTicks is long reference
        ? FormatDelta(personalBest - reference)
        : "—";
    public IBrush PersonalBestDeltaForeground => PersonalBestTicks is not long personalBest || ReferenceTicks is not long reference
        ? Brushes.Gray
        : personalBest < reference ? Brushes.LimeGreen
        : personalBest > reference ? Brushes.IndianRed
        : Brushes.Gray;

    private static string FormatDelta(long ticks) => ticks == 0
        ? "—"
        : $"{(ticks < 0 ? "−" : "+")}{SpeedrunLevelSplit.Format(Math.Abs(ticks))}";
}
