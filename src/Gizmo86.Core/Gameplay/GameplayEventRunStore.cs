using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gizmo86.Core.Gameplay;

public sealed record GameplayEventRun(Guid RunId, DateTimeOffset StartedAtUtc,
    DateTimeOffset SavedAtUtc, GameplayEventLedger Ledger);

/// <summary>Versioned on-disk representation. Counter summaries are derived from observations.</summary>
public sealed record GameplayEventRunFile(int SchemaVersion, Guid RunId,
    DateTimeOffset StartedAtUtc, DateTimeOffset SavedAtUtc,
    GameplayEventObservation[] Observations);

/// <summary>
/// Reads and writes one run's verified event observations. Callers choose the storage path and
/// must still provide committed events from a reliable game signal.
/// </summary>
public static class GameplayEventRunStore
{
    public const int CurrentSchemaVersion = 4;

    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    public static void Save(string path, Guid runId, DateTimeOffset startedAtUtc,
        GameplayEventLedger ledger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(ledger);
        if (runId == Guid.Empty)
            throw new ArgumentException("A run needs a non-empty ID.", nameof(runId));
        if (startedAtUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Run start time must be UTC.", nameof(startedAtUtc));

        DateTimeOffset savedAtUtc = DateTimeOffset.UtcNow;
        if (startedAtUtc > savedAtUtc)
            throw new ArgumentOutOfRangeException(nameof(startedAtUtc), "Run start time cannot be in the future.");

        string output = Path.GetFullPath(path);
        string? directory = Path.GetDirectoryName(output);
        if (string.IsNullOrEmpty(directory))
            throw new ArgumentException("The run file path must include a directory.", nameof(path));

        Directory.CreateDirectory(directory);
        var document = new GameplayEventRunFile(CurrentSchemaVersion, runId, startedAtUtc,
            savedAtUtc, ledger.SnapshotObservations().ToArray());
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
        string temporary = Path.Combine(directory, $".{Path.GetFileName(output)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
                       FileShare.None, bufferSize: 64 * 1024, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, output, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static GameplayEventRun Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string input = Path.GetFullPath(path);
        GameplayEventRunFile document = JsonSerializer.Deserialize<GameplayEventRunFile>(
            File.ReadAllBytes(input), JsonOptions)
            ?? throw new InvalidDataException("The run statistics file is empty.");

        if (document.SchemaVersion is < 1 or > CurrentSchemaVersion)
            throw new InvalidDataException($"Run statistics schema {document.SchemaVersion} is not supported; supported versions are 1 through {CurrentSchemaVersion}.");
        if (document.RunId == Guid.Empty)
            throw new InvalidDataException("The run statistics file has an empty run ID.");
        if (document.Observations is null)
            throw new InvalidDataException("The run statistics file has no observations array.");
        if (document.StartedAtUtc == default || document.SavedAtUtc == default ||
            document.StartedAtUtc.Offset != TimeSpan.Zero || document.SavedAtUtc.Offset != TimeSpan.Zero ||
            document.SavedAtUtc < document.StartedAtUtc)
            throw new InvalidDataException("Run timestamps must be UTC and saved no earlier than the run start.");

        var ledger = new GameplayEventLedger();
        foreach (GameplayEventObservation observation in document.Observations)
        {
            if (observation is null)
                throw new InvalidDataException("The run file contains a null event observation.");
            try
            {
                if (!ledger.TryRecord(observation))
                    throw new InvalidDataException($"The run file repeats observation ID '{observation.ObservationId}'.");
            }
            catch (ArgumentException error)
            {
                throw new InvalidDataException($"Invalid event observation '{observation.ObservationId}': {error.Message}", error);
            }
        }

        return new GameplayEventRun(document.RunId, document.StartedAtUtc,
            document.SavedAtUtc, ledger);
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }
}
