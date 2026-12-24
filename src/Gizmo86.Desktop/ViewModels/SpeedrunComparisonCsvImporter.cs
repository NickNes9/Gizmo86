using System.Globalization;
using System.Text;

namespace Gizmo86.Desktop.ViewModels;

public sealed record SpeedrunReferenceSplit(string LevelName, uint? LevelCrc, long ElapsedTicks, long? TotalFrames,
    int SourceOrder = 0);

/// <summary>Reads Gizmo split exports and common segment-based speedrun CSV files.</summary>
public static class SpeedrunComparisonCsvImporter
{
    public static IReadOnlyList<SpeedrunReferenceSplit> Parse(string csv) => Parse(csv, false);

    public static IReadOnlyList<SpeedrunReferenceSplit> ParseRoute(string csv) => Parse(csv, true);

    public static int MatchingPrefix(IReadOnlyList<SpeedrunReferenceSplit> route,
        IEnumerable<(uint Crc, string Name)> visits)
    {
        int index = 0;
        foreach (var visit in visits)
        {
            if (index == route.Count) break;
            var target = route[index];
            if (target.LevelCrc is uint crc ? crc != visit.Crc :
                NormalizeName(target.LevelName) != NormalizeName(visit.Name)) break;
            index++;
        }
        return index;
    }

    private static IReadOnlyList<SpeedrunReferenceSplit> Parse(string csv, bool routeOnly)
    {
        ArgumentNullException.ThrowIfNull(csv);
        List<string[]> rows = ReadRows(csv, DetectDelimiter(csv));
        if (rows.Count < 2) throw new InvalidDataException("The CSV has no split rows.");
        string[] header = rows[0].Select(NormalizeHeader).ToArray();
        int Column(params string[] names)
        {
            foreach (string name in names)
            {
                int index = Array.IndexOf(header, NormalizeHeader(name));
                if (index >= 0) return index;
            }
            return -1;
        }
        string Cell(string[] row, int index) => index >= 0 && index < row.Length ? row[index].Trim() : "";
        int TypeColumn = Column("record_type");
        int NameColumn = Column("level_name", "level", "segment_name", "split_name", "segment", "name");
        int CrcColumn = Column("level_crc", "crc");
        int BestMsColumn = Column("personal_best_ms", "best_time_ms", "best_segment_ms", "segment_time_ms", "pb_ms", "best_ms");
        int LatestMsColumn = Column("latest_ms", "elapsed_ms", "duration_ms", "real_time_ms", "current_ms");
        int ReferenceMsColumn = BestMsColumn >= 0 ? BestMsColumn : LatestMsColumn;
        int BestColumn = Column("best_segment", "best_segment_time", "segment_time", "best_time", "personal_best", "pb", "best");
        int TimeColumn = BestColumn >= 0 ? BestColumn : Column("elapsed", "duration", "time", "split_time", "split", "real_time", "game_time", "latest", "current");
        int FramesColumn = Column("total_frames", "frames_total", "frame_count", "frames");
        bool cumulativeTime = BestColumn < 0 &&
            (Column("split_time", "split") == TimeColumn);

        var parsed = new List<SpeedrunReferenceSplit>();
        int visitColumn = Column("visit");
        if (routeOnly || (TypeColumn >= 0 && visitColumn >= 0))
        {
            if (TypeColumn < 0 || visitColumn < 0) return [];
            int state = Column("state"), ms = Column("elapsed_ms"), elapsed = Column("elapsed");
            bool active = false;
            foreach (string[] row in rows.Skip(1))
            {
                if (!Cell(row, TypeColumn).Equals("visit", StringComparison.OrdinalIgnoreCase)) continue;
                string name = Cell(row, NameColumn), rawCrc = Cell(row, CrcColumn);
                uint? crc = ParseCrc(rawCrc);
                if (active || ParseLong(Cell(row, visitColumn)) != parsed.Count + 1 ||
                    name.Length == 0 || (rawCrc.Length != 0 && crc is null))
                    throw new InvalidDataException($"Invalid route at visit {parsed.Count + 1}.");
                active = Cell(row, state).Equals("Current visit", StringComparison.OrdinalIgnoreCase);
                if (active) continue;
                long? ticks = ParseMilliseconds(Cell(row, ms)) ?? ParseDuration(Cell(row, elapsed));
                if (ticks is null or < 0 or long.MaxValue)
                    throw new InvalidDataException($"Invalid time for visit {parsed.Count + 1}.");
                parsed.Add(new(name, crc, ticks.Value, ParseLong(Cell(row, FramesColumn)), parsed.Count));
            }
            if (routeOnly) return parsed;
            if (rows.Skip(1).Any(row => Cell(row, TypeColumn).Equals("summary", StringComparison.OrdinalIgnoreCase)))
                parsed.Clear();
            else if (parsed.Count == 0) throw new InvalidDataException("No saved visits in this recording.");
        }
        long previousCumulativeTicks = 0;
        if (TypeColumn >= 0 && NameColumn >= 0)
        {
            foreach (string[] row in rows.Skip(1))
            {
                if (Cell(row, TypeColumn).Equals("summary", StringComparison.OrdinalIgnoreCase))
                {
                    string name = Cell(row, NameColumn);
                    if (name.Length == 0) continue;
                    // The exporter puts a running clock in latest for the current level.
                    long? ticks = ParseMilliseconds(Cell(row, BestMsColumn)) ??
                        ParseDuration(Cell(row, Column("personal_best")));
                    if (!Cell(row, Column("state")).Equals("Current", StringComparison.OrdinalIgnoreCase))
                        ticks ??= ParseMilliseconds(Cell(row, LatestMsColumn)) ?? ParseDuration(Cell(row, Column("latest")));
                    if (ticks is long value)
                        parsed.Add(new(name, ParseCrc(Cell(row, CrcColumn)), value,
                            ParseLong(Cell(row, FramesColumn)), parsed.Count));
                }
            }
            if (parsed.Count == 0 && visitColumn < 0)
            {
                foreach (string[] row in rows.Skip(1))
                {
                    if (!Cell(row, TypeColumn).Equals("visit", StringComparison.OrdinalIgnoreCase)) continue;
                    AddGenericRow(row, parsed, Cell, NameColumn, CrcColumn, TimeColumn, ReferenceMsColumn,
                        FramesColumn, cumulativeTime, ref previousCumulativeTicks);
                }
            }
        }
        else if (NameColumn >= 0 && (TimeColumn >= 0 || ReferenceMsColumn >= 0))
        {
            foreach (string[] row in rows.Skip(1))
                AddGenericRow(row, parsed, Cell, NameColumn, CrcColumn, TimeColumn, ReferenceMsColumn,
                    FramesColumn, cumulativeTime, ref previousCumulativeTicks);
        }

        IReadOnlyList<SpeedrunReferenceSplit> result = parsed
            .Where(item => !string.IsNullOrWhiteSpace(item.LevelName) && item.ElapsedTicks >= 0)
            .GroupBy(item => item.LevelCrc is uint crc ? $"crc:{crc:X8}" : $"name:{NormalizeName(item.LevelName)}",
                StringComparer.Ordinal)
            .Select(group =>
            {
                int sourceOrder = group.Min(item => item.SourceOrder);
                SpeedrunReferenceSplit best = group.OrderBy(item => item.ElapsedTicks)
                    .ThenBy(item => item.SourceOrder).First();
                return best with { SourceOrder = sourceOrder };
            })
            .OrderBy(item => item.SourceOrder)
            .ToArray();
        if (result.Count == 0)
            throw new InvalidDataException("No recognizable level times were found. Use Gizmo's speedrun CSV or a segment CSV with level names and times.");
        return result;
    }

    private static void AddGenericRow(string[] row, List<SpeedrunReferenceSplit> output,
        Func<string[], int, string> cell, int nameColumn, int crcColumn, int timeColumn,
        int millisecondsColumn, int framesColumn, bool cumulativeTime, ref long previousCumulative)
    {
        string name = cell(row, nameColumn);
        if (name.Length == 0) return;
        long? ticks = ParseMilliseconds(cell(row, millisecondsColumn));
        if (ticks is null)
        {
            ticks = ParseDuration(cell(row, timeColumn));
            if (ticks is long cumulative && cumulativeTime)
            {
                if (cumulative < previousCumulative)
                    throw new InvalidDataException($"Cumulative split time decreases at {name}. Use segment_time for individual durations.");
                long segment = cumulative - previousCumulative;
                previousCumulative = cumulative;
                ticks = segment;
            }
        }
        if (ticks is long elapsed)
            output.Add(new(name, ParseCrc(cell(row, crcColumn)), elapsed,
                ParseLong(cell(row, framesColumn)), output.Count));
    }

    private static long? ParseMilliseconds(string value) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long milliseconds) && milliseconds >= 0
            ? milliseconds > long.MaxValue / TimeSpan.TicksPerMillisecond
                ? long.MaxValue : milliseconds * TimeSpan.TicksPerMillisecond
            : null;

    private static long? ParseDuration(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        // Some European speedrun exports use semicolons between fields and a
        // comma as the fractional-second mark. Normalize only inside a parsed
        // field; quoted comma-delimited CSV values reach this path as well.
        string normalized = value.Trim().Replace(',', '.');
        // Segment exports use m:ss. TimeSpan.TryParse treats that as hours:minutes.
        int colon = normalized.IndexOf(':');
        if (colon >= 0 && colon == normalized.LastIndexOf(':'))
        {
            if (!long.TryParse(normalized[..colon], NumberStyles.None, CultureInfo.InvariantCulture, out long minutes) ||
                minutes > long.MaxValue / TimeSpan.TicksPerMinute ||
                !decimal.TryParse(normalized[(colon + 1)..], NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out decimal remainder) || remainder >= 60) return null;
            decimal ticks = minutes * (decimal)TimeSpan.TicksPerMinute + remainder * TimeSpan.TicksPerSecond;
            return ticks <= long.MaxValue ? (long)ticks : null;
        }
        if (!normalized.Contains(':') &&
            double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double plainSeconds) &&
            double.IsFinite(plainSeconds) && plainSeconds >= 0 && plainSeconds <= TimeSpan.MaxValue.TotalSeconds)
            return (long)(plainSeconds * TimeSpan.TicksPerSecond);
        if (TimeSpan.TryParse(normalized, CultureInfo.InvariantCulture, out TimeSpan duration) && duration >= TimeSpan.Zero)
            return duration.Ticks;
        if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) &&
            double.IsFinite(seconds) && seconds >= 0 && seconds <= TimeSpan.MaxValue.TotalSeconds)
            return (long)(seconds * TimeSpan.TicksPerSecond);
        return null;
    }

    private static long? ParseLong(string value) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed) && parsed >= 0 ? parsed : null;

    private static uint? ParseCrc(string value)
    {
        value = value.Trim();
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return uint.TryParse(value.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint prefixed)
                ? prefixed : null;
        bool hasHexLetter = value.Any(character => character is >= 'a' and <= 'f' or >= 'A' and <= 'F');
        if (hasHexLetter || value.Length == 8)
            return uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hexadecimal)
                ? hexadecimal : null;
        if (uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint decimalValue))
            return decimalValue;
        return uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint fallbackHex)
            ? fallbackHex : null;
    }

    private static string NormalizeHeader(string value) =>
        new(value.Trim().TrimStart('\uFEFF').Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static string NormalizeName(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static char DetectDelimiter(string csv)
    {
        ReadOnlySpan<char> firstRow = default;
        int start = 0;
        while (start < csv.Length)
        {
            int end = start;
            while (end < csv.Length && csv[end] is not ('\r' or '\n')) end++;
            firstRow = csv.AsSpan(start, end - start);
            if (!firstRow.Trim().IsEmpty) break;
            if (end == csv.Length) return ',';
            start = end + 1;
            if (csv[end] == '\r' && start < csv.Length && csv[start] == '\n') start++;
        }

        int commas = 0, semicolons = 0, tabs = 0;
        bool quoted = false;
        for (int index = 0; index < firstRow.Length; index++)
        {
            char ch = firstRow[index];
            if (quoted && ch == '"' && index + 1 < firstRow.Length && firstRow[index + 1] == '"')
            { index++; continue; }
            if (ch == '"') { quoted = !quoted; continue; }
            if (quoted) continue;
            if (ch == ',') commas++;
            else if (ch == ';') semicolons++;
            else if (ch == '\t') tabs++;
        }
        if (semicolons > commas && semicolons >= tabs) return ';';
        if (tabs > commas && tabs > semicolons) return '\t';
        return ',';
    }

    private static List<string[]> ReadRows(string csv, char delimiter)
    {
        var rows = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        for (int index = 0; index < csv.Length; index++)
        {
            char ch = csv[index];
            if (quoted)
            {
                if (ch == '"' && index + 1 < csv.Length && csv[index + 1] == '"')
                { field.Append('"'); index++; }
                else if (ch == '"') quoted = false;
                else field.Append(ch);
            }
            else if (ch == '"' && field.Length == 0) quoted = true;
            else if (ch == delimiter) { fields.Add(field.ToString()); field.Clear(); }
            else if (ch is '\r' or '\n')
            {
                fields.Add(field.ToString()); field.Clear();
                if (fields.Any(value => value.Length > 0)) rows.Add(fields.ToArray());
                fields.Clear();
                if (ch == '\r' && index + 1 < csv.Length && csv[index + 1] == '\n') index++;
            }
            else field.Append(ch);
        }
        if (quoted) throw new InvalidDataException("The CSV contains an unterminated quoted field.");
        fields.Add(field.ToString());
        if (fields.Any(value => value.Length > 0)) rows.Add(fields.ToArray());
        return rows;
    }
}
