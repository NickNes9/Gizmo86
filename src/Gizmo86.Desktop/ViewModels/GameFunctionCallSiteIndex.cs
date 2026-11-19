using System.Globalization;
using System.Reflection;
using System.Text;

namespace Gizmo86.Desktop.ViewModels;

/// <summary>A grouped static reference from one compiled script entry to one VM function.</summary>
public sealed record GameFunctionCallSiteReference(
    string Category,
    int Table,
    int FunctionIndex,
    string FunctionName,
    string CallSignature,
    string StaticInputs,
    string ScriptName,
    string StoredCrc,
    int CallCount,
    string InstructionOffsets)
{
    public string FunctionIdText => $"Table/function {Table}/{FunctionIndex}";
    public string CallCountText => CallCount == 1 ? "1 call" : $"{CallCount:N0} calls";
    public string ScriptIdentityText => $"{ScriptName} · CRC {StoredCrc}";
    public bool HasStaticInputs => !string.IsNullOrWhiteSpace(StaticInputs);
    public string StaticInputsText => HasStaticInputs ? $"Provisional CSV input label — verify in script text: {StaticInputs}" : string.Empty;
    public string? StaticLevelTargetText
    {
        get
        {
            if (!string.Equals(FunctionName, "LoadLevel", StringComparison.Ordinal) || !HasStaticInputs)
                return null;

            const string marker = "arg1 (resource) = ";
            int start = StaticInputs.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (start < 0) return null;
            start += marker.Length;
            if (start + 10 > StaticInputs.Length ||
                !StaticInputs.AsSpan(start).StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                !uint.TryParse(StaticInputs.AsSpan(start + 2, 8), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out uint crc))
                return null;

            string name = PcLevelNames.Resolve(crc);
            return name.StartsWith("Unknown level (", StringComparison.Ordinal)
                ? $"Candidate LoadLevel target from provisional input label: CRC 0x{crc:X8} · name not in current-level catalog"
                : $"Candidate LoadLevel target from provisional input label: {name} · CRC 0x{crc:X8}";
        }
    }
    public bool HasStaticLevelTarget => StaticLevelTargetText is not null;
    public string SearchText => string.Join(' ', Category, FunctionName, CallSignature, StaticInputs,
        StaticLevelTargetText, ScriptName, StoredCrc,
        Table.ToString(CultureInfo.InvariantCulture), FunctionIndex.ToString(CultureInfo.InvariantCulture),
        InstructionOffsets);
}

/// <summary>
/// Loads a pinned, read-only index of selected gameplay function callers.
/// It contains script references, never runtime events or callable game addresses.
/// </summary>
public static class GameFunctionCallSiteIndex
{
    private const string ResourceName = "Gizmo86.Desktop.Data.pc-gameplay-function-callers.csv";
    public const string AllCategory = "All topics";
    public static IReadOnlyList<string> Categories { get; } = Array.AsReadOnly(new[]
    {
        AllCategory,
        "Player actions",
        "Inventory and abilities",
        "Level and map",
        "Combat and survival",
        "Objects and camera"
    });
    private static readonly Lazy<IndexLoadResult> LoadResult = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    public static IReadOnlyList<GameFunctionCallSiteReference> Entries => LoadResult.Value.Entries;
    public static string StatusText => LoadResult.Value.StatusText;

    public static IReadOnlyList<GameFunctionCallSiteReference> Search(string? query, string? category = null)
    {
        IEnumerable<GameFunctionCallSiteReference> matches = Entries;
        if (!string.IsNullOrWhiteSpace(category) && category != AllCategory)
            matches = matches.Where(entry => entry.Category == category);
        if (string.IsNullOrWhiteSpace(query))
            return matches.ToArray();

        string[] terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return matches.Where(entry => terms.All(term => entry.SearchText.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    private static IndexLoadResult Load()
    {
        try
        {
            using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
                ?? throw new InvalidDataException($"Embedded call-site index '{ResourceName}' is missing.");
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            string? header = reader.ReadLine();
            string[] expectedHeader = ["Category", "Table", "FunctionIndex", "FunctionName", "CallSignature", "StaticInputs", "ScriptName", "StoredCrc", "CallCount", "InstructionOffsets"];
            if (header is null || !ParseCsvRow(header).SequenceEqual(expectedHeader, StringComparer.Ordinal))
                throw new InvalidDataException("The embedded call-site index has an unexpected CSV header.");

            var entries = new List<GameFunctionCallSiteReference>();
            string? line;
            int lineNumber = 1;
            while ((line = reader.ReadLine()) is not null)
            {
                lineNumber++;
                if (line.Length == 0) continue;
                string[] fields = ParseCsvRow(line);
                if (fields.Length != expectedHeader.Length)
                    throw new InvalidDataException($"Call-site CSV row {lineNumber} has {fields.Length} fields; expected {expectedHeader.Length}.");

                entries.Add(new GameFunctionCallSiteReference(
                    fields[0],
                    ParseInt(fields[1], lineNumber),
                    ParseInt(fields[2], lineNumber),
                    fields[3],
                    fields[4],
                    fields[5],
                    fields[6],
                    fields[7],
                    ParseInt(fields[8], lineNumber),
                    fields[9]));
            }

            int callCount = entries.Sum(entry => entry.CallCount);
            int callsInAnnotatedRows = entries.Where(entry => entry.HasStaticInputs).Sum(entry => entry.CallCount);
            int functionCount = entries.Select(entry => (entry.Table, entry.FunctionIndex)).Distinct().Count();
            int categoryCount = entries.Select(entry => entry.Category).Distinct(StringComparer.Ordinal).Count();
            if (entries.Count != 1431 || callCount != 3172 || callsInAnnotatedRows != 853 ||
                functionCount != 31 || categoryCount != 5 ||
                entries.Any(entry => !Categories.Contains(entry.Category) || entry.CallCount < 1 ||
                    string.IsNullOrWhiteSpace(entry.CallSignature) || string.IsNullOrWhiteSpace(entry.ScriptName)))
                throw new InvalidDataException($"Gameplay call-site index differs from the pinned snapshot (references {entries.Count}, calls {callCount}, calls in input-annotated rows {callsInAnnotatedRows}, functions {functionCount}, categories {categoryCount}).");

            IReadOnlyList<GameFunctionCallSiteReference> frozen = Array.AsReadOnly(entries
                .OrderBy(entry => entry.FunctionName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.ScriptName, StringComparer.OrdinalIgnoreCase)
                .ToArray());
            return new IndexLoadResult(frozen,
                $"Loaded {entries.Count:N0} script/function references · {callCount:N0} exact call sites · {callsInAnnotatedRows:N0} calls in rows with provisional input labels · {functionCount:N0} VM functions across {categoryCount} topics. Static PC script data only.");
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or FormatException or OverflowException)
        {
            return new IndexLoadResult(Array.Empty<GameFunctionCallSiteReference>(),
                $"Call-site index unavailable: {exception.Message}");
        }
    }

    private static int ParseInt(string value, int lineNumber)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) || parsed < 0)
            throw new InvalidDataException($"Call-site CSV row {lineNumber} has an invalid nonnegative integer.");
        return parsed;
    }

    private static string[] ParseCsvRow(string row)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        for (int index = 0; index < row.Length; index++)
        {
            char character = row[index];
            if (quoted)
            {
                if (character == '"' && index + 1 < row.Length && row[index + 1] == '"')
                {
                    field.Append('"');
                    index++;
                }
                else if (character == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(character);
                }
            }
            else if (character == '"' && field.Length == 0)
            {
                quoted = true;
            }
            else if (character == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else
            {
                field.Append(character);
            }
        }

        if (quoted)
            throw new InvalidDataException("The embedded call-site CSV contains an unterminated quoted field.");
        fields.Add(field.ToString());
        return fields.ToArray();
    }

    private sealed record IndexLoadResult(
        IReadOnlyList<GameFunctionCallSiteReference> Entries,
        string StatusText);
}
