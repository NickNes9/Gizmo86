using System.Globalization;
using System.Text;

namespace Gizmo86.Desktop.ViewModels;

public sealed record SpeedrunReferenceSplit(string LevelName, uint? LevelCrc, long ElapsedTicks, long? TotalFrames);

/// <summary>Reads Gizmo split exports and common segment-based speedrun CSV files.</summary>
public static class SpeedrunComparisonCsvImporter
{
    public static IReadOnlyList<SpeedrunReferenceSplit> Parse(string csv)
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
        long previousCumulativeTicks = 0;
        if (TypeColumn >= 0 && NameColumn >= 0)
        {
            foreach (string[] row in rows.Skip(1))
            {
                if (Cell(row, TypeColumn).Equals("summary", StringComparison.OrdinalIgnoreCase))
                {
                    string name = Cell(row, NameColumn);
                    if (name.Length == 0) continue;
                    long? ticks = ParseMilliseconds(Cell(row, BestMsColumn)) ?? ParseMilliseconds(Cell(row, LatestMsColumn));
                    if (ticks is null)
                    {
                        int bestText = Column("personal_best");
                        int latestText = Column("latest");
                        ticks = ParseDuration(Cell(row, bestText)) ?? ParseDuration(Cell(row, latestText));
                    }
                    if (ticks is long value)
                        parsed.Add(new(name, ParseCrc(Cell(row, CrcColumn)), value,
                            ParseLong(Cell(row, FramesColumn))));
                }
            }
            if (parsed.Count == 0)
            {
                foreach (string[] row in rows.Skip(1))
                {
                    if (!Cell(row, TypeColumn).Equals("visit", StringComparison.OrdinalIgnoreCase)) continue;
                    AddGenericRow(row, parsed, Cell, NameColumn, CrcColumn, TimeColumn, ReferenceMsColumn,
                        FramesColumn, cumulativeTime, ref previousCumulativeTicks);
                }
            }
        }
        else if (NameColumn >= 0 && TimeColumn >= 0)
        {
            foreach (string[] row in rows.Skip(1))
                AddGenericRow(row, parsed, Cell, NameColumn, CrcColumn, TimeColumn, ReferenceMsColumn,
                    FramesColumn, cumulativeTime, ref previousCumulativeTicks);
        }

        IReadOnlyList<SpeedrunReferenceSplit> result = parsed
            .Where(item => !string.IsNullOrWhiteSpace(item.LevelName) && item.ElapsedTicks >= 0)
            .GroupBy(item => item.LevelCrc is uint crc ? $"crc:{crc:X8}" : $"name:{NormalizeName(item.LevelName)}",
                StringComparer.Ordinal)
            .Select(group => group.OrderBy(item => item.ElapsedTicks).First())
            .OrderBy(item => item.LevelName, StringComparer.OrdinalIgnoreCase)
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
                long segment = Math.Max(0, cumulative - previousCumulative);
                previousCumulative = cumulative;
                ticks = segment;
            }
        }
        if (ticks is long elapsed)
            output.Add(new(name, ParseCrc(cell(row, crcColumn)), elapsed,
                ParseLong(cell(row, framesColumn))));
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
