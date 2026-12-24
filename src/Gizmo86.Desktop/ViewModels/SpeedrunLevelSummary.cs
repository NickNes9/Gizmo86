#if !GIZMO_NEXT
using Avalonia.Media;
#endif

namespace Gizmo86.Desktop.ViewModels;

public sealed record SpeedrunLevelSummary(uint LevelCrc, string LevelName,
    long? PersonalBestTicks, long LatestTicks, string StateText,
    long? PersonalBestFramesInSecond = null, long? LatestFramesInSecond = null,
    long? PersonalBestTotalFrames = null, long? LatestTotalFrames = null)
{
    public string PersonalBestText => PersonalBestTicks is long ticks
        ? SpeedrunLevelSplit.Format(ticks)
        : "—";

    public string PersonalBestFramesText => SpeedrunLevelSplit.FormatFrames(PersonalBestFramesInSecond);
    public string PersonalBestWithFramesText => $"{PersonalBestText} {PersonalBestFramesText}";
    public string LatestText => SpeedrunLevelSplit.Format(LatestTicks);
    public string LatestFramesText => SpeedrunLevelSplit.FormatFrames(LatestFramesInSecond);
    public string LatestWithFramesText => $"{LatestText} {LatestFramesText}";
#if !GIZMO_NEXT
    public IBrush LatestForeground => PersonalBestTicks is not long best
        ? Brushes.Gray
        : LatestTicks < best ? Brushes.LimeGreen
        : LatestTicks > best ? Brushes.IndianRed
        : Brushes.Gray;
#endif
}
