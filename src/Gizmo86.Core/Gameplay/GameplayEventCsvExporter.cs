using System.Globalization;
using System.Text;

namespace Gizmo86.Core.Gameplay;

/// <summary>Builds flat CSV exports of saved gameplay-event observations.</summary>
public static class GameplayEventCsvExporter
{
    private const string Header = "run_id,run_started_utc,run_saved_utc,observation_id,event_kind,observed_at_utc,level_archive_id,level_visit,game_frame,subject_id,quantity,details";

    public static string Build(GameplayEventRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(run.Ledger);
        return Build([run]);
    }

    public static string Build(IEnumerable<GameplayEventRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        GameplayEventRun[] runList = runs.ToArray();
        foreach (GameplayEventRun run in runList)
        {
            ArgumentNullException.ThrowIfNull(run);
            ArgumentNullException.ThrowIfNull(run.Ledger);
        }

        var csv = new StringBuilder(Header).Append("\r\n");
        foreach (GameplayEventRun run in runList.OrderBy(item => item.StartedAtUtc)
                     .ThenBy(item => item.RunId))
        {
            foreach (GameplayEventObservation observation in run.Ledger.SnapshotObservations()
                         .OrderBy(item => item.ObservedAtUtc)
                         .ThenBy(item => item.ObservationId, StringComparer.Ordinal))
            {
                AppendRow(csv,
                    run.RunId.ToString("D"),
                    FormatTimestamp(run.StartedAtUtc),
                    FormatTimestamp(run.SavedAtUtc),
                    observation.ObservationId,
                    observation.Kind.ToString(),
                    FormatTimestamp(observation.ObservedAtUtc),
                    observation.LevelArchiveId,
                    observation.LevelVisit?.ToString(CultureInfo.InvariantCulture),
                    observation.GameFrame?.ToString(CultureInfo.InvariantCulture),
                    observation.SubjectId,
                    observation.Quantity?.ToString(CultureInfo.InvariantCulture),
                    observation.Details);
            }
        }

        return csv.ToString();
    }

    private static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static void AppendRow(StringBuilder csv, params string?[] values)
    {
        for (int index = 0; index < values.Length; index++)
        {
            if (index > 0) csv.Append(',');
            string value = values[index] ?? string.Empty;
            bool quote = value.IndexOfAny([',', '"', '\r', '\n']) >= 0;
            if (quote) csv.Append('"');
            csv.Append(value.Replace("\"", "\"\"", StringComparison.Ordinal));
            if (quote) csv.Append('"');
        }
        csv.Append("\r\n");
    }
}
