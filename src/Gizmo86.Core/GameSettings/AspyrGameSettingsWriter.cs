using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Gizmo86.Core.GameSettings;

/// <summary>
/// Writes the game's graphics settings back to its own registry key.
/// </summary>
/// <remarks>
/// This exists because the user asked to be able to change the three toggles and the
/// resolution, and both were deliberately absent until now. They are absent no longer:
/// every member here has a caller, which is the bar DependencyHygieneTests sets.
///
/// Two rules, both learned from this repository's own mistakes:
///
/// <list type="bullet">
/// <item><b>Never rebuild a value from its parts.</b> <c>options</c> is a bit field with
/// bits this design has not decoded. Writing back three booleans would silently clear
/// them, so every write reads the current word, flips only the bits it owns, and writes
/// the rest back unchanged.</item>
/// <item><b>Snapshot before the first write</b>, and restore from it on request. The
/// registry key is the user's, not ours.</item>
/// </list>
///
/// Every write is followed by a read-back that is compared against what was intended. A
/// write that reports success without being verified is how a setting gets silently lost.
/// </remarks>
/// <summary>
/// Writes the game's graphics settings back to its own registry key. An interface so the
/// page can be driven by a fake in tests without a real key anywhere near it.
/// </summary>
public interface IGameSettingsWriter
{
    bool SupportsCapturedRestore => false;
    GameRegistryCapture Capture() => throw new NotSupportedException("This settings writer cannot capture rollback state.");
    GameRegistryCapture Capture(IReadOnlyCollection<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var all = Capture();
        return new GameRegistryCapture(names.Distinct(StringComparer.Ordinal)
            .ToDictionary(name => name, name => all.Values.GetValueOrDefault(name,
                new GameRegistryValue(null, null)), StringComparer.Ordinal));
    }
    GameSettingsWriteResult RestoreCaptured(GameRegistryCapture capture) =>
        GameSettingsWriteResult.Failed("This settings writer cannot restore captured values.");
    GameSettingsWriteResult RestoreCapturedIfUnchanged(GameRegistryCapture before, GameRegistryCapture expected) =>
        GameSettingsWriteResult.Failed("This settings writer cannot safely compare captured values before rollback.");
    GameSettingsWriteResult SetGraphicsOptions(GameGraphicsOptions wanted);
    GameSettingsWriteResult SetResolution(int index);

    /// <summary>
    /// Sets the far clip distance. This is a separate registry value on a 1-100 scale, not a bit
    /// in <c>options</c> - it is the game's own Near/Far slider, measured 2026-10-02.
    /// </summary>
    GameSettingsWriteResult SetDistance(int value);

    /// <summary>Applies the complete twenty-slot keyboard table, preserving unchanged values.</summary>
    GameSettingsWriteResult SetKeyboardBindings(IReadOnlyList<int> bindings) =>
        GameSettingsWriteResult.Failed("This settings writer does not support keyboard binding changes.");

    /// <summary>Applies the complete twenty-slot gamepad table.</summary>
    GameSettingsWriteResult SetGamepadBindings(IReadOnlyList<int> bindings) =>
        GameSettingsWriteResult.Failed("This settings writer does not support gamepad binding changes.");

    /// <summary>Sets the DirectInput device selected by the game's own gamepad selector.</summary>
    GameSettingsWriteResult SetGamepadDevice(string deviceName) =>
        GameSettingsWriteResult.Failed("This settings writer does not support gamepad device selection.");

    GameSettingsWriteResult Restore();
}

/// <summary>
/// Writes the game's graphics settings back to its own registry key.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class AspyrGameSettingsWriter : IGameSettingsWriter
{
    private readonly AspyrGameSettingsStore _store;
    private static readonly string[] BindingRegistryNames = Enumerable.Range(0, GameSettingsVocabulary.BindingSlotCount)
        .SelectMany(i => new[] { $"k0_{i}", $"gp0_{i}" }).ToArray();
    private static readonly string[] CapturedRegistryNames = new[] { "options", "resolution", "distance" }
        .Concat(BindingRegistryNames).Append("pad0").ToArray();
    private static readonly HashSet<string> SupportedCapturedNames = CapturedRegistryNames.ToHashSet(StringComparer.Ordinal);

    public bool SupportsCapturedRestore => true;

    public GameRegistryCapture Capture()
        => Capture(CapturedRegistryNames);

    public GameRegistryCapture Capture(IReadOnlyCollection<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        string[] selected = names.Distinct(StringComparer.Ordinal).ToArray();
        if (selected.Any(name => !SupportedCapturedNames.Contains(name)))
            throw new ArgumentException("The capture contains an unsupported registry value name.", nameof(names));
        using RegistryKey? key = TryOpenForWrite(out GameSettingsWriteResult? failure);
        if (key is null) throw new IOException(failure!.Message);
        var values = new Dictionary<string, GameRegistryValue>();
        foreach (string name in selected)
        {
            object? value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            values.Add(name, new GameRegistryValue(value, value is null ? null : key.GetValueKind(name)));
        }
        return new GameRegistryCapture(values);
    }

    public GameSettingsWriteResult RestoreCaptured(GameRegistryCapture capture)
    {
        try
        {
            using RegistryKey? key = TryOpenForWrite(out GameSettingsWriteResult? failure);
            if (key is null) return failure!;
            foreach ((string name, GameRegistryValue saved) in capture.Values)
            {
                if (!SupportedCapturedNames.Contains(name))
                    return GameSettingsWriteResult.Failed("Rollback contains an unsupported registry value.");
                if (saved.Value is null) key.DeleteValue(name, throwOnMissingValue: false);
                else key.SetValue(name, saved.Value, saved.Kind!.Value);
            }
            foreach ((string name, GameRegistryValue saved) in capture.Values)
            {
                object? actual = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                bool sameValue = (actual, saved.Value) switch
                {
                    (byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b),
                    (string[] a, string[] b) => a.SequenceEqual(b),
                    _ => Equals(actual, saved.Value)
                };
                if (!sameValue ||
                    (actual is not null && key.GetValueKind(name) != saved.Kind))
                    return GameSettingsWriteResult.Failed($"Could not confirm rollback of {name}.");
            }
            return GameSettingsWriteResult.Ok("Previous registry values restored.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return GameSettingsWriteResult.Failed($"Registry rollback failed: {ex.Message}");
        }
    }

    public GameSettingsWriteResult RestoreCapturedIfUnchanged(GameRegistryCapture before, GameRegistryCapture expected)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(expected);
        if (!before.Values.Keys.Order(StringComparer.Ordinal).SequenceEqual(
                expected.Values.Keys.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            return GameSettingsWriteResult.Failed("Rollback snapshot and expected values do not cover the same settings.");
        try
        {
            using RegistryKey? key = TryOpenForWrite(out GameSettingsWriteResult? failure);
            if (key is null) return failure!;
            int preserved = 0;
            var restore = new List<KeyValuePair<string, GameRegistryValue>>();
            foreach ((string name, GameRegistryValue original) in before.Values)
            {
                if (!SupportedCapturedNames.Contains(name))
                    return GameSettingsWriteResult.Failed("Rollback contains an unsupported registry value.");
                object? currentValue = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                var current = new GameRegistryValue(currentValue, currentValue is null ? null : key.GetValueKind(name));
                GameRegistryValue applied = expected.Values[name];
                if (SameRegistryValue(current, original)) continue;
                if (SameRegistryValue(current, applied)) restore.Add(new(name, original));
                else preserved++;
            }

            foreach ((string name, GameRegistryValue saved) in restore)
            {
                if (saved.Value is null) key.DeleteValue(name, throwOnMissingValue: false);
                else key.SetValue(name, saved.Value, saved.Kind!.Value);
            }
            foreach ((string name, GameRegistryValue saved) in restore)
            {
                object? actualValue = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                var actual = new GameRegistryValue(actualValue, actualValue is null ? null : key.GetValueKind(name));
                if (!SameRegistryValue(actual, saved))
                    return GameSettingsWriteResult.Failed($"Could not confirm rollback of {name}.");
            }
            string message = preserved == 0
                ? "Previous profile settings restored."
                : $"Previous profile settings restored; {preserved} value(s) changed later and were preserved.";
            return GameSettingsWriteResult.Ok(message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return GameSettingsWriteResult.Failed($"Registry rollback failed: {ex.Message}");
        }
    }

    private static bool SameRegistryValue(GameRegistryValue left, GameRegistryValue right)
    {
        bool sameValue = (left.Value, right.Value) switch
        {
            (byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b),
            (string[] a, string[] b) => a.SequenceEqual(b),
            _ => Equals(left.Value, right.Value)
        };
        return sameValue && (left.Value is null || left.Kind == right.Kind);
    }

    /// <summary>Writes the game's own key by default; the path is a parameter for tests.</summary>
    public AspyrGameSettingsWriter(string? settingsKeyPath = null, string? installKeyPath = null)
        : this(new AspyrGameSettingsStore(settingsKeyPath, installKeyPath))
    {
    }

    public AspyrGameSettingsWriter(AspyrGameSettingsStore store)
    {
        _store = store;
    }

    /// <summary>The value <c>options</c> had before this session wrote to it.</summary>
    public int? OptionsBackup { get; private set; }

    /// <summary>The value <c>resolution</c> had before this session wrote to it.</summary>
    public int? ResolutionBackup { get; private set; }

    /// <summary>The value <c>distance</c> had before this session wrote to it.</summary>
    public int? DistanceBackup { get; private set; }

    /// <summary>
    /// Sets the three decoded toggles, leaving every other bit of <c>options</c> exactly
    /// as it was.
    /// </summary>
    public GameSettingsWriteResult SetGraphicsOptions(GameGraphicsOptions wanted)
    {
        using RegistryKey? key = TryOpenForWrite(out GameSettingsWriteResult? failure);
        if (key is null) return failure!;
        {
            int current = ReadInt(key, "options");
            OptionsBackup ??= current;

// Flip only the seven bits we have measured; anything outside them survives untouched.
            //
            // This started as three hand-written ORs and is deliberately generalised rather than
            // kept as seven: every identified bit is in GraphicsOptions, so a future eighth
            // measurement becomes a vocabulary entry and nothing else. Building the mask from the
            // table also means a bit cannot be listed there and forgotten here.
            int mask = 0;
            foreach (GameGraphicsOption option in GameSettingsVocabulary.GraphicsOptions)
                mask |= option.Bit ?? 0;

            int next = current & ~mask;
            foreach ((GameGraphicsOption option, bool isOn) in wanted.AsVocabulary())
                if (isOn && option.Bit is int bit) next |= bit;

if (next == current)
            {
                int on = wanted.AsVocabulary().Count(v => v.IsOn);
                return GameSettingsWriteResult.Unchanged(
                    $"Already {on} of {GameSettingsVocabulary.GraphicsOptions.Count} options on — nothing written.");
            }

            key.SetValue("options", next, RegistryValueKind.DWord);
            return Verify("options", next);
        }
    }

    /// <summary>
    /// Sets the game's own resolution. Only the five the game knows are accepted: an
    /// index outside that range is refused rather than written, because the game would
    /// read a value it cannot display and the Configuration Utility would offer nothing
    /// sensible. Custom sizes are the shim's job, not this value's.
    /// </summary>
    public GameSettingsWriteResult SetResolution(int index)
    {
        if (index < 0 || index >= GameSettingsVocabulary.KnownResolutionCount)
        {
            return GameSettingsWriteResult.Failed(
                $"{index} is not one of the game's {GameSettingsVocabulary.KnownResolutionCount} resolutions. " +
                "Windowed mode and other sizes are set under Modern graphics.");
        }

        using RegistryKey? key = TryOpenForWrite(out GameSettingsWriteResult? failure);
        if (key is null) return failure!;
        {
            int current = ReadInt(key, "resolution");
            ResolutionBackup ??= current;
            if (current == index) return GameSettingsWriteResult.Unchanged("Already set.");

            key.SetValue("resolution", index, RegistryValueKind.DWord);
            return Verify("resolution", index);
        }
    }

    /// <summary>
    /// Sets the far clip distance, the game's own Near/Far slider. The scale is 1..100 because that
    /// is the slider's own range, measured on 2026-10-02 by driving <c>Start.exe</c> and watching
    /// the registry - the shipped install holds 50.
    ///
    /// A value outside that range is refused rather than clamped. Clamping would silently turn a
    /// typo into a setting the user did not choose, and this value is a distance where 0 and 500
    /// mean very different things.
    /// </summary>
    public GameSettingsWriteResult SetDistance(int value)
    {
        if (value < GameSettingsVocabulary.DistanceMinimum || value > GameSettingsVocabulary.DistanceMaximum)
        {
            return GameSettingsWriteResult.Failed(
                $"{value} is outside the game's {GameSettingsVocabulary.DistanceMinimum}-" +
                $"{GameSettingsVocabulary.DistanceMaximum} distance range.");
        }

        using RegistryKey? key = TryOpenForWrite(out GameSettingsWriteResult? failure);
        if (key is null) return failure!;
        {
            int current = ReadInt(key, "distance");
            DistanceBackup ??= current;
            if (current == value) return GameSettingsWriteResult.Unchanged("Already set.");

            key.SetValue("distance", value, RegistryValueKind.DWord);
            return Verify("distance", value);
        }
    }

    /// <summary>
    /// Writes the twenty keyboard slots. Existing unknown values are allowed when unchanged;
    /// new values must be a known DirectInput scan code, unbound, or not assigned.
    /// </summary>
    public GameSettingsWriteResult SetKeyboardBindings(IReadOnlyList<int> bindings)
    {
        if (bindings.Count != GameSettingsVocabulary.BindingSlotCount)
            return GameSettingsWriteResult.Failed("The keyboard binding list must contain twenty slots.");

        using RegistryKey? key = TryOpenForWrite(out GameSettingsWriteResult? failure);
        if (key is null) return failure!;

        var currentValues = new int[bindings.Count];
        for (int i = 0; i < bindings.Count; i++)
        {
            string name = $"k0_{i}";
            int current = ReadInt(key, name);
            int wanted = bindings[i];
            currentValues[i] = current;
            if (current == wanted) continue;
            if (!GameInputBindings.IsSupportedKeyboardValue(wanted))
                return GameSettingsWriteResult.Failed($"{GameInputBindings.KeyboardKeyName(wanted)} is not a supported keyboard key.");
        }

        bool changed = false;
        for (int i = 0; i < bindings.Count; i++)
        {
            if (currentValues[i] == bindings[i]) continue;
            string name = $"k0_{i}";
            key.SetValue(name, bindings[i], RegistryValueKind.DWord);
            changed = true;
        }

        for (int i = 0; i < bindings.Count; i++)
        {
            string name = $"k0_{i}";
            if (ReadInt(key, name) != bindings[i])
                return GameSettingsWriteResult.Failed($"Wrote {name} = {bindings[i]} but it did not read back correctly.");
        }

        return changed
            ? GameSettingsWriteResult.Ok("Keyboard bindings were written and verified.")
            : GameSettingsWriteResult.Unchanged("Keyboard bindings already match.");
    }

    /// <summary>
    /// Writes the twenty gamepad slots. Existing unknown values are allowed when unchanged;
    /// changed values must be a known game axis, button, none, or unbound code.
    /// </summary>
    public GameSettingsWriteResult SetGamepadBindings(IReadOnlyList<int> bindings)
    {
        if (bindings.Count != GameSettingsVocabulary.BindingSlotCount)
            return GameSettingsWriteResult.Failed("The gamepad binding list must contain twenty slots.");

        using RegistryKey? key = TryOpenForWrite(out GameSettingsWriteResult? failure);
        if (key is null) return failure!;

        var currentValues = new int[bindings.Count];
        for (int i = 0; i < bindings.Count; i++)
        {
            string name = $"gp0_{i}";
            int current = ReadInt(key, name);
            int wanted = bindings[i];
            currentValues[i] = current;
            if (current == wanted) continue;
            if (!GameInputBindings.IsSupportedGamepadValue(wanted))
                return GameSettingsWriteResult.Failed($"{GameInputBindings.GamepadInputName(wanted)} is not a supported gamepad input.");
        }

        bool changed = false;
        for (int i = 0; i < bindings.Count; i++)
        {
            if (currentValues[i] == bindings[i]) continue;
            string name = $"gp0_{i}";
            key.SetValue(name, bindings[i], RegistryValueKind.DWord);
            changed = true;
        }

        for (int i = 0; i < bindings.Count; i++)
        {
            string name = $"gp0_{i}";
            if (ReadInt(key, name) != bindings[i])
                return GameSettingsWriteResult.Failed($"Wrote {name} = {bindings[i]} but it did not read back correctly.");
        }

        return changed
            ? GameSettingsWriteResult.Ok("Gamepad bindings were written and verified.")
            : GameSettingsWriteResult.Unchanged("Gamepad bindings already match.");
    }

    /// <summary>
    /// Writes the selected DirectInput instance GUID string used by the launcher's <c>pad0</c> setting.
    /// An empty name deliberately disables gamepad selection.
    /// </summary>
    public GameSettingsWriteResult SetGamepadDevice(string deviceName)
    {
        if (deviceName.Length > 259)
            return GameSettingsWriteResult.Failed("The gamepad device name must be 259 characters or fewer.");

        using RegistryKey? key = TryOpenForWrite(out GameSettingsWriteResult? failure);
        if (key is null) return failure!;

        string current = key.GetValue("pad0", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames) as string
            ?? string.Empty;
        if (string.Equals(current, deviceName, StringComparison.Ordinal))
            return GameSettingsWriteResult.Unchanged("The selected gamepad device already matches.");

        key.SetValue("pad0", deviceName, RegistryValueKind.String);
        string actual = key.GetValue("pad0", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames) as string
            ?? string.Empty;
        return string.Equals(actual, deviceName, StringComparison.Ordinal)
            ? GameSettingsWriteResult.Ok("The selected gamepad device was written and verified.")
            : GameSettingsWriteResult.Failed("The selected gamepad device did not read back correctly.");
    }

    /// <summary>Puts every value back exactly as they were before this session wrote.</summary>
    public GameSettingsWriteResult Restore()
    {
        if (OptionsBackup is null && ResolutionBackup is null && DistanceBackup is null)
            return GameSettingsWriteResult.Unchanged("Nothing has been changed by this session.");

        using RegistryKey? key = TryOpenForWrite(out GameSettingsWriteResult? failure);
        if (key is null) return failure!;
        {
            if (OptionsBackup is int options) key.SetValue("options", options, RegistryValueKind.DWord);
            if (ResolutionBackup is int resolution) key.SetValue("resolution", resolution, RegistryValueKind.DWord);
            if (DistanceBackup is int distance) key.SetValue("distance", distance, RegistryValueKind.DWord);

            // Each restored value is read back and checked, and the first that fails is returned.
            // Reporting "Restored." from the write alone would be the unverified-success bug this
            // class exists to avoid.
            if (OptionsBackup is int o2 && Verify("options", o2) is { Changed: false } oFail)
            {
                OptionsBackup = ResolutionBackup = DistanceBackup = null;
                return oFail;
            }
            if (ResolutionBackup is int r2 && Verify("resolution", r2) is { Changed: false } rFail)
            {
                OptionsBackup = ResolutionBackup = DistanceBackup = null;
                return rFail;
            }
            if (DistanceBackup is int d2 && Verify("distance", d2) is { Changed: false } dFail)
            {
                OptionsBackup = ResolutionBackup = DistanceBackup = null;
                return dFail;
            }

            OptionsBackup = null;
            ResolutionBackup = null;
            DistanceBackup = null;
            return GameSettingsWriteResult.Ok("Restored.");
        }
    }

    private GameSettingsWriteResult Verify(string name, int expected)
    {
        // A read-back through the same store the page renders from, so what the page shows
        // afterwards is the thing that was actually verified.
        GameSettingsRead read = _store.Read();
        if (read.Snapshot is null)
            return GameSettingsWriteResult.Failed("The settings could not be read back to confirm the change.");

        int actual = name switch
        {
            "options" => read.Snapshot.Options,
            "distance" => read.Snapshot.Distance,
            "resolution" => read.Snapshot.ResolutionIndex,
            _ => throw new ArgumentException("Unsupported settings field.", nameof(name))
        };

        return actual == expected
            ? GameSettingsWriteResult.Ok($"{name} is now {actual}.")
            : GameSettingsWriteResult.Failed($"Wrote {name} = {expected} but it reads back as {actual}.");
    }

    private RegistryKey? TryOpenForWrite(out GameSettingsWriteResult? failure)
    {
        if (!OperatingSystem.IsWindows())
        {
            failure = GameSettingsWriteResult.Failed("Changing the game's settings needs Windows.");
            return null;
        }

        try
        {
            RegistryKey? opened = Registry.CurrentUser.OpenSubKey(_store.SettingsPath, writable: true);
            if (opened is null)
            {
                failure = GameSettingsWriteResult.Failed(
                    "The game's settings were not found. Start the game once, then try again.");
                return null;
            }
            failure = null;
            return opened;
        }
        catch (System.Security.SecurityException)
        {
            failure = GameSettingsWriteResult.Failed("Windows refused access to the game's settings.");
            return null;
        }
    }

    private static int ReadInt(RegistryKey key, string name) =>
        key.GetValue(name) switch { int i => i, long l => unchecked((int)l), _ => 0 };
}

public sealed record GameRegistryValue(object? Value, RegistryValueKind? Kind);
public sealed record GameRegistryCapture(IReadOnlyDictionary<string, GameRegistryValue> Values);

public sealed record GameSettingsWriteResult(bool Success, string Message, bool Changed = true)
{
    public static GameSettingsWriteResult Ok(string message) => new(true, message);
    public static GameSettingsWriteResult Unchanged(string message) => new(true, message, Changed: false);
    public static GameSettingsWriteResult Failed(string message) => new(false, message, Changed: false);
}
