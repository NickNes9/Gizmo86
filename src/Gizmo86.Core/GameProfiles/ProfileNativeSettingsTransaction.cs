using System.Text.Json;
using Microsoft.Win32;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.GameProfiles;

/// <summary>
/// A narrow launch-time transaction for the native values shared by Pitfall under the
/// current Windows user. Its journal is written and flushed before the first registry write.
/// </summary>
public static class ProfileNativeSettingsTransaction
{
    private const int JournalSchema = 1;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Cross-instance launch gate, including profiles with no native overrides.</summary>
    public static FileStream? TryAcquireLaunchGate(string lockPath, out string message)
    {
        message = "Launch gate acquired.";
        try
        {
            if (!Path.IsPathFullyQualified(lockPath))
            {
                message = "The launch gate path must be absolute.";
                return null;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(lockPath))!);
            return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            message = "Another Gizmo launch is already preparing Pitfall.";
            return null;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or ArgumentException)
        {
            message = $"Could not open the Pitfall launch gate: {error.Message}";
            return null;
        }
    }

    public static ProfileNativeSettingsResult BeginForProfile(IGameSettingsWriter writer,
        IProfileSettingsBackend profileSettings, string profileId, string gameExecutable,
        string journalPath, GameSettingsDraft draft)
    {
        ArgumentNullException.ThrowIfNull(profileSettings);
        ProfileNativeLaunchOverrides overrides;
        try { overrides = ProfileNativeLaunchOverrides.Read(profileSettings, profileId); }
        catch (Exception error) when (error is System.Text.Json.JsonException or InvalidOperationException or ArgumentException)
        {
            return ProfileNativeSettingsResult.Failed($"The profile's launch settings marker is invalid: {error.Message}");
        }
        if (!overrides.DisplaySettings && !overrides.Controls)
            return new(true, "No explicit native profile overrides; the current Pitfall settings were left alone.");
        return BeginAndApply(writer, profileId, gameExecutable, journalPath, draft,
            overrides.DisplaySettings, overrides.Controls);
    }

    public static ProfileNativeSettingsResult BeginAndApply(IGameSettingsWriter writer, string profileId,
        string gameExecutable, string journalPath, GameSettingsDraft draft,
        bool applyDisplaySettings, bool applyControls)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (string.IsNullOrWhiteSpace(profileId))
            return ProfileNativeSettingsResult.Failed("A selected profile is required before applying native settings.");
        if (string.IsNullOrWhiteSpace(gameExecutable))
            return ProfileNativeSettingsResult.Failed("The selected Pitfall executable is missing.");
        if (!Path.IsPathFullyQualified(gameExecutable) || !Path.IsPathFullyQualified(journalPath))
            return ProfileNativeSettingsResult.Failed("The launch and recovery paths must be absolute paths.");

        GameSettingsWriteResult? validation = GameSettingsApplication.ValidateDraft(draft);
        if (validation is not null) return ProfileNativeSettingsResult.Failed(validation.Message);
        string[] names = RegistryNames(draft, applyDisplaySettings, applyControls);
        if (names.Length == 0)
            return ProfileNativeSettingsResult.Failed("No native profile settings were selected for launch.");

        string fullJournalPath = Path.GetFullPath(journalPath);
        string lockPath = fullJournalPath + ".lock";
        FileStream gate;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fullJournalPath)!);
            gate = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return ProfileNativeSettingsResult.Failed("Another Pitfall settings launch is already preparing.");
        }
        catch (Exception error) when (error is UnauthorizedAccessException or ArgumentException)
        {
            return ProfileNativeSettingsResult.Failed($"Could not open the settings launch lock: {error.Message}");
        }

        using (gate)
        {
            if (File.Exists(fullJournalPath))
                return ProfileNativeSettingsResult.Failed("A previous profile settings transaction is still pending recovery.");

            GameRegistryCapture before;
            GameRegistryCapture expected;
            try
            {
                before = writer.Capture(names);
                if (names.Any(name => !before.Values.ContainsKey(name)))
                    return ProfileNativeSettingsResult.Failed("The settings writer did not capture every selected value, including missing values.");
                expected = BuildExpected(before, draft, applyDisplaySettings, applyControls);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                InvalidOperationException or ArgumentException or InvalidDataException)
            {
                return ProfileNativeSettingsResult.Failed($"Could not snapshot the selected native settings: {error.Message}");
            }

            var journal = new Journal(JournalSchema, Guid.NewGuid().ToString("N"), profileId,
                Path.GetFullPath(gameExecutable), DateTimeOffset.UtcNow, null,
                Encode(before), Encode(expected));
            try { WriteDurably(fullJournalPath, journal); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or JsonException)
            {
                return ProfileNativeSettingsResult.Failed($"Could not save settings recovery data before applying: {error.Message}");
            }

            GameSettingsWriteResult applied = GameSettingsApplication.ApplyNativeSettings(
                writer, draft, applyDisplaySettings, applyControls);
            if (!applied.Success)
            {
                ProfileNativeSettingsResult restored = RestoreAndClear(writer, fullJournalPath, journal);
                string suffix = restored.Success ? restored.Message : $"Recovery remains pending. {restored.Message}";
                return ProfileNativeSettingsResult.Failed($"{applied.Message} {suffix}");
            }

            journal = journal with { Phase = "applied" };
            try { WriteDurably(fullJournalPath, journal); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                System.Security.SecurityException or JsonException)
            {
                ProfileNativeSettingsResult restored = RestoreAndClear(writer, fullJournalPath, journal);
                string suffix = restored.Success ? restored.Message : $"Recovery remains pending. {restored.Message}";
                return ProfileNativeSettingsResult.Failed($"Could not update settings recovery data after apply: {error.Message} {suffix}");
            }

            return new(true, applied.Message, journal.TransactionId);
        }
    }

    public static ProfileNativeSettingsResult MarkProcessStarted(string journalPath, string transactionId, int processId)
    {
        if (processId <= 0) return ProfileNativeSettingsResult.Failed("The Pitfall process ID is invalid.");
        return UpdateJournal(journalPath, transactionId, journal => journal with { ProcessId = processId, Phase = "running" });
    }

    public static ProfileNativeSettingsResult CompleteAfterLaunchFailure(IGameSettingsWriter writer,
        string journalPath, string transactionId) => Complete(writer, journalPath, transactionId);

    public static ProfileNativeSettingsResult CompleteAfterConfirmedExit(IGameSettingsWriter writer,
        string journalPath, string gameExecutable, int processId)
    {
        Journal? journal = ReadJournalSafe(journalPath, out string? error);
        if (error is not null) return ProfileNativeSettingsResult.Failed(error);
        if (journal is null) return new(true, "No profile settings recovery was pending.");
        if (!string.Equals(Path.GetFullPath(gameExecutable), journal.GameExecutable, StringComparison.OrdinalIgnoreCase) ||
            (journal.ProcessId is int ownerPid && ownerPid != processId))
            return ProfileNativeSettingsResult.Failed("The confirmed exit does not match the pending profile settings launch.");
        return Complete(writer, journalPath, journal.TransactionId);
    }

    /// <summary>Recovers an interrupted transaction only when its game is confirmed absent.</summary>
    public static ProfileNativeSettingsResult Recover(IGameSettingsWriter writer, string journalPath,
        Func<string, int?, bool> isMatchingGameRunning)
    {
        ArgumentNullException.ThrowIfNull(isMatchingGameRunning);
        Journal? journal = ReadJournalSafe(journalPath, out string? error);
        if (error is not null) return ProfileNativeSettingsResult.Failed(error);
        if (journal is null) return new(true, "No profile settings recovery was pending.");
        if (isMatchingGameRunning(journal.GameExecutable, journal.ProcessId))
            return ProfileNativeSettingsResult.Failed("Pitfall is still running; profile settings will be restored after its confirmed exit.");
        return Complete(writer, journalPath, journal.TransactionId);
    }

    /// <summary>
    /// Startup-safe entry point: do not touch the native settings backend at all unless a durable
    /// transaction journal already exists. This keeps a clean/default app startup read/write-free
    /// with respect to Pitfall's shared native settings.
    /// </summary>
    public static bool TryRecoverPending(IGameSettingsWriter writer, string journalPath,
        Func<string, int?, bool> isMatchingGameRunning, out ProfileNativeSettingsResult result)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(isMatchingGameRunning);
        if (!Path.IsPathFullyQualified(journalPath))
        {
            result = ProfileNativeSettingsResult.Failed("The settings recovery path must be absolute.");
            return false;
        }
        if (!File.Exists(journalPath))
        {
            result = new(true, "No profile settings recovery was pending.");
            return false;
        }

        result = Recover(writer, journalPath, isMatchingGameRunning);
        return true;
    }

    private static ProfileNativeSettingsResult Complete(IGameSettingsWriter writer, string journalPath, string transactionId)
    {
        string fullPath = Path.GetFullPath(journalPath);
        string lockPath = fullPath + ".lock";
        try
        {
            using var gate = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            Journal? journal = ReadJournalSafe(fullPath, out string? error);
            if (error is not null) return ProfileNativeSettingsResult.Failed(error);
            if (journal is null) return new(true, "No profile settings recovery was pending.");
            if (!string.Equals(journal.TransactionId, transactionId, StringComparison.Ordinal))
                return ProfileNativeSettingsResult.Failed("The pending settings transaction changed before it could be restored.");
            return RestoreAndClear(writer, fullPath, journal);
        }
        catch (IOException error)
        {
            return ProfileNativeSettingsResult.Failed($"Could not lock settings recovery: {error.Message}");
        }
        catch (Exception error) when (error is UnauthorizedAccessException or ArgumentException)
        {
            return ProfileNativeSettingsResult.Failed($"Could not restore profile settings: {error.Message}");
        }
    }

    private static ProfileNativeSettingsResult UpdateJournal(string journalPath, string transactionId,
        Func<Journal, Journal> update)
    {
        string fullPath = Path.GetFullPath(journalPath);
        try
        {
            using var gate = new FileStream(fullPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            Journal? journal = ReadJournalSafe(fullPath, out string? error);
            if (error is not null) return ProfileNativeSettingsResult.Failed(error);
            if (journal is null || !string.Equals(journal.TransactionId, transactionId, StringComparison.Ordinal))
                return ProfileNativeSettingsResult.Failed("The pending settings transaction was not found.");
            WriteDurably(fullPath, update(journal));
            return new(true, "The Pitfall process is attached to its profile settings transaction.", transactionId);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            return ProfileNativeSettingsResult.Failed($"Could not update settings recovery data: {error.Message}");
        }
    }

    private static ProfileNativeSettingsResult RestoreAndClear(IGameSettingsWriter writer, string journalPath, Journal journal)
    {
        GameSettingsWriteResult restored;
        try
        {
            restored = writer.RestoreCapturedIfUnchanged(Decode(journal.Before), Decode(journal.Expected));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or InvalidOperationException or ArgumentException)
        {
            return ProfileNativeSettingsResult.Failed($"Settings restoration failed: {error.Message}");
        }
        if (!restored.Success) return ProfileNativeSettingsResult.Failed(restored.Message);
        try
        {
            File.Delete(journalPath);
            return new(true, restored.Message, journal.TransactionId);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return ProfileNativeSettingsResult.Failed($"Settings were restored, but the recovery record remains: {error.Message}");
        }
    }

    private static string[] RegistryNames(GameSettingsDraft draft, bool display, bool controls)
    {
        var names = new List<string>();
        if (display)
        {
            names.Add("options");
            names.Add("distance");
            if (ResolutionIndex(draft) is not null) names.Add("resolution");
        }
        if (controls)
        {
            if (draft.KeyboardBindings is not null)
                names.AddRange(Enumerable.Range(0, GameSettingsVocabulary.BindingSlotCount).Select(i => $"k0_{i}"));
            if (draft.GamepadBindings is not null)
                names.AddRange(Enumerable.Range(0, GameSettingsVocabulary.BindingSlotCount).Select(i => $"gp0_{i}"));
            if (draft.GamepadDevice is not null) names.Add("pad0");
        }
        return names.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static GameRegistryCapture BuildExpected(GameRegistryCapture before, GameSettingsDraft draft,
        bool display, bool controls)
    {
        var expected = new Dictionary<string, GameRegistryValue>(before.Values, StringComparer.Ordinal);
        if (display)
        {
            int rawOptions = ReadInt(before.Values["options"]);
            int mask = GameSettingsVocabulary.GraphicsOptions.Aggregate(0, (current, option) => current | (option.Bit ?? 0));
            int nextOptions = rawOptions & ~mask;
            foreach ((GameGraphicsOption option, bool enabled) in draft.Graphics.AsVocabulary())
                if (enabled && option.Bit is int bit) nextOptions |= bit;
            PutDwordUnlessUnchanged("options", rawOptions, nextOptions);
            PutDwordUnlessUnchanged("distance", ReadInt(before.Values["distance"]), draft.Distance);
            if (ResolutionIndex(draft) is int resolutionIndex)
                PutDwordUnlessUnchanged("resolution", ReadInt(before.Values["resolution"]), resolutionIndex);
        }
        if (controls)
        {
            if (draft.KeyboardBindings is { } keyboard)
                for (int i = 0; i < keyboard.Count; i++) PutDwordUnlessUnchanged($"k0_{i}", ReadInt(before.Values[$"k0_{i}"]), keyboard[i]);
            if (draft.GamepadBindings is { } gamepad)
                for (int i = 0; i < gamepad.Count; i++) PutDwordUnlessUnchanged($"gp0_{i}", ReadInt(before.Values[$"gp0_{i}"]), gamepad[i]);
            if (draft.GamepadDevice is { } device)
            {
                string current = before.Values["pad0"].Value as string ?? string.Empty;
                if (!string.Equals(current, device, StringComparison.Ordinal))
                    expected["pad0"] = new GameRegistryValue(device, RegistryValueKind.String);
            }
        }
        return new GameRegistryCapture(expected);

        void PutDwordUnlessUnchanged(string name, int current, int wanted)
        {
            if (current != wanted) expected[name] = new GameRegistryValue(wanted, RegistryValueKind.DWord);
        }
    }

    private static int? ResolutionIndex(GameSettingsDraft draft)
    {
        if (draft.Resolution.IsNative) return null;
        int index = Enumerable.Range(0, GameSettingsVocabulary.KnownResolutionCount)
            .FirstOrDefault(i => GameSettingsVocabulary.Resolutions[i].Width == draft.Resolution.Width &&
                GameSettingsVocabulary.Resolutions[i].Height == draft.Resolution.Height, -1);
        return index < 0 ? null : index;
    }

    private static int ReadInt(GameRegistryValue value) => value.Value switch
    {
        int number => number,
        long number => unchecked((int)number),
        _ => 0
    };

    private static Journal? ReadJournalSafe(string path, out string? error)
    {
        error = null;
        if (!File.Exists(path)) return null;
        try
        {
            using FileStream stream = File.OpenRead(path);
            Journal? journal = JsonSerializer.Deserialize<Journal>(stream, JsonOptions);
            if (journal is null || journal.Schema != JournalSchema || string.IsNullOrWhiteSpace(journal.TransactionId) ||
                string.IsNullOrWhiteSpace(journal.GameExecutable) || journal.Before is null || journal.Expected is null)
                throw new InvalidDataException("Settings recovery data is incomplete or unsupported.");
            return journal;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            error = $"Settings recovery data could not be read safely: {ex.Message}";
            return null;
        }
    }

    private static void WriteDurably(string path, Journal journal)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       4096, FileOptions.WriteThrough))
            {
                JsonSerializer.Serialize(stream, journal, JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static Dictionary<string, StoredValue> Encode(GameRegistryCapture capture) =>
        capture.Values.ToDictionary(pair => pair.Key, pair => StoredValue.Encode(pair.Value), StringComparer.Ordinal);

    private static GameRegistryCapture Decode(Dictionary<string, StoredValue> values) =>
        new(values.ToDictionary(pair => pair.Key, pair => pair.Value.Decode(), StringComparer.Ordinal));

    private sealed record Journal(int Schema, string TransactionId, string ProfileId, string GameExecutable,
        DateTimeOffset CreatedUtc, int? ProcessId, Dictionary<string, StoredValue> Before,
        Dictionary<string, StoredValue> Expected, string Phase = "prepared");

    private sealed record StoredValue(RegistryValueKind? Kind, string? Type, string? Data)
    {
        public static StoredValue Encode(GameRegistryValue value)
        {
            if (value.Value is null) return new(value.Kind, null, null);
            string type = value.Value switch
            {
                int => "int",
                long => "long",
                string => "string",
                byte[] => "bytes",
                string[] => "strings",
                _ => throw new InvalidDataException($"Unsupported native settings value type {value.Value.GetType().Name}.")
            };
            return new(value.Kind, type, JsonSerializer.Serialize(value.Value));
        }

        public GameRegistryValue Decode()
        {
            object? value = Type switch
            {
                null => null,
                "int" => JsonSerializer.Deserialize<int>(Data!),
                "long" => JsonSerializer.Deserialize<long>(Data!),
                "string" => JsonSerializer.Deserialize<string>(Data!),
                "bytes" => JsonSerializer.Deserialize<byte[]>(Data!),
                "strings" => JsonSerializer.Deserialize<string[]>(Data!),
                _ => throw new InvalidDataException("The settings recovery record contains an unknown value type.")
            };
            return new GameRegistryValue(value, value is null ? null : Kind);
        }
    }
}

public sealed record ProfileNativeSettingsResult(bool Success, string Message, string? TransactionId = null)
{
    public static ProfileNativeSettingsResult Failed(string message) => new(false, message);
}
