using System.Globalization;

namespace Gizmo86.Desktop.ViewModels;

public static class SpeedrunCsvExporter
{
    private const string Header = "record_type,visit,level_name,level_crc,elapsed,elapsed_ms,frames,personal_best,personal_best_ms,personal_best_frames,latest,latest_ms,latest_frames,state,total_frames";

    public static string Build(long globalElapsedTicks,
        IEnumerable<SpeedrunLevelSplit> visits,
        IEnumerable<SpeedrunLevelSummary> levelSummaries,
        long? globalFramesInSecond = null, long? globalTotalFrames = null)
    {
        ArgumentNullException.ThrowIfNull(visits);
        ArgumentNullException.ThrowIfNull(levelSummaries);

        var rows = new List<string> { Header };
        long globalTicks = Math.Max(0, globalElapsedTicks);
        rows.Add(Row(
            "run", "", "", "", SpeedrunLevelSplit.Format(globalTicks),
            Milliseconds(globalTicks), Frames(globalFramesInSecond), "", "", "", "", "", "", "Global", Frames(globalTotalFrames)));

        foreach (SpeedrunLevelSplit visit in visits.OrderBy(item => item.VisitNumber))
        {
            long elapsedTicks = Math.Max(0, visit.ElapsedTicks);
            rows.Add(Row(
                "visit", visit.VisitNumber.ToString("000", CultureInfo.InvariantCulture),
                visit.LevelName, visit.CrcLabel, SpeedrunLevelSplit.Format(elapsedTicks),
                Milliseconds(elapsedTicks), Frames(visit.FramesInSecond), "", "", "", "", "", "", visit.StateText,
                Frames(visit.TotalFrames)));
        }

        foreach (SpeedrunLevelSummary summary in levelSummaries
                     .OrderBy(item => item.LevelName, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(item => item.LevelCrc))
        {
            string best = summary.PersonalBestTicks is long bestTicks
                ? SpeedrunLevelSplit.Format(bestTicks)
                : "";
            string bestMilliseconds = summary.PersonalBestTicks is long ticks
                ? Milliseconds(ticks)
                : "";
            rows.Add(Row(
                "summary", "", summary.LevelName, $"0x{summary.LevelCrc:X8}", "", "", "",
                best, bestMilliseconds, Frames(summary.PersonalBestFramesInSecond),
                summary.LatestText, Milliseconds(summary.LatestTicks), Frames(summary.LatestFramesInSecond), summary.StateText,
                Frames(summary.PersonalBestTotalFrames)));
        }

        return string.Join("\r\n", rows) + "\r\n";
    }

    private static string Milliseconds(long ticks) =>
        (Math.Max(0, ticks) / TimeSpan.TicksPerMillisecond).ToString(CultureInfo.InvariantCulture);

    private static string Frames(long? frames) => frames is long count
        ? Math.Max(0, count).ToString(CultureInfo.InvariantCulture)
        : "";

    private static string Row(params string[] fields) => string.Join(',', fields.Select(Escape));

    private static string Escape(string value)
    {
        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0) return value;
        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
