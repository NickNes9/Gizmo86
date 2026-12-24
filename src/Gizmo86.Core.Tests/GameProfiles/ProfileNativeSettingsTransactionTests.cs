using System.Text.Json;
using Microsoft.Win32;
using Gizmo86.Core.GameProfiles;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.Tests.GameProfiles;

public sealed class ProfileNativeSettingsTransactionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gizmo86-native-profile-" + Guid.NewGuid().ToString("N"));
    private string JournalPath => Path.Combine(_root, "profile-store", "native-settings-launch.json");
    private const string GamePath = "C:\\fixture\\Pitfall.exe";

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void TwoProfilesApplyOnlyAtLaunchAndRestoreOnConfirmedExit()
    {
        var writer = new FakeSettingsWriter();
        writer.Values["options"] = new(0x200, RegistryValueKind.DWord);
        writer.Values["distance"] = new(70, RegistryValueKind.DWord);
        var before = writer.CopyValues();
        var lifecycle = new FakePitfallLifecycle(writer, JournalPath);

        ProfileNativeSettingsResult first = lifecycle.Start("profile-a", Draft(shadows: true, distance: 40));
        Assert.True(first.Success, first.Message);
        Assert.Equal(40, writer.Int("distance"));
        Assert.True((writer.Int("options") & GameSettingsVocabulary.OptionDetailedShadows) != 0);
        using (JsonDocument journal = JsonDocument.Parse(File.ReadAllText(JournalPath)))
            Assert.Equal("profile-a", journal.RootElement.GetProperty("ProfileId").GetString());
        Assert.True(lifecycle.Exit());
        Assert.Equal(before, writer.CopyValues());

        ProfileNativeSettingsResult second = lifecycle.Start("profile-b", Draft(shadows: false, distance: 22));
        Assert.True(second.Success, second.Message);
        Assert.Equal(22, writer.Int("distance"));
        Assert.True(lifecycle.Exit());
        Assert.Equal(before, writer.CopyValues());
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void LaunchUsesOnlyTheSelectedProfilesExplicitNativeOverrides()
    {
        var writer = new FakeSettingsWriter();
        writer.Values["options"] = new(0x200, RegistryValueKind.DWord);
        writer.Values["distance"] = new(70, RegistryValueKind.DWord);
        var before = writer.CopyValues();
        var backend = new MemoryProfileSettingsBackend();
        var profiles = new ProfileSettingsSession(backend);
        profiles.Save("profile-a", "nativeLaunchOverrides", new ProfileNativeLaunchOverrides(true, false));
        profiles.Save("profile-b", "nativeLaunchOverrides", new ProfileNativeLaunchOverrides(false, true));

        ProfileNativeSettingsResult display = ProfileNativeSettingsTransaction.BeginForProfile(writer,
            backend, "profile-a", GamePath, JournalPath, Draft(shadows: true, distance: 38));

        Assert.True(display.Success, display.Message);
        Assert.Equal(38, writer.Int("distance"));
        Assert.True((writer.Int("options") & GameSettingsVocabulary.OptionDetailedShadows) != 0);
        using (JsonDocument journal = JsonDocument.Parse(File.ReadAllText(JournalPath)))
            Assert.Equal("profile-a", journal.RootElement.GetProperty("ProfileId").GetString());
        Assert.True(ProfileNativeSettingsTransaction.MarkProcessStarted(JournalPath,
            display.TransactionId!, 6008).Success);
        Assert.True(ProfileNativeSettingsTransaction.CompleteAfterConfirmedExit(writer, JournalPath,
            GamePath, 6008).Success);
        Assert.Equal(before, writer.CopyValues());

        int[] bindings = GameInputBindings.KeyboardDefaults.ToArray();
        bindings[0] = GameInputBindings.Unbound;
        GameSettingsDraft controlsDraft = Draft(shadows: false, distance: 12) with { KeyboardBindings = bindings };
        ProfileNativeSettingsResult controls = ProfileNativeSettingsTransaction.BeginForProfile(writer,
            backend, "profile-b", GamePath, JournalPath, controlsDraft);

        Assert.True(controls.Success, controls.Message);
        Assert.Equal(GameInputBindings.Unbound, writer.Int("k0_0"));
        Assert.Equal(70, writer.Int("distance"));
        Assert.Equal(0x200, writer.Int("options"));
        Assert.True(ProfileNativeSettingsTransaction.CompleteAfterLaunchFailure(writer, JournalPath,
            controls.TransactionId!).Success);
        Assert.Equal(before, writer.CopyValues());
    }

    [Fact]
    public void BeforeImageIsDurableBeforeWritesAndIncludesMissingValues()
    {
        var writer = new FakeSettingsWriter();
        writer.OnFirstWrite = () =>
        {
            Assert.True(File.Exists(JournalPath));
            using JsonDocument journal = JsonDocument.Parse(File.ReadAllText(JournalPath));
            Assert.Equal(JsonValueKind.Null,
                journal.RootElement.GetProperty("Before").GetProperty("options").GetProperty("Type").ValueKind);
        };

        ProfileNativeSettingsResult applied = ProfileNativeSettingsTransaction.BeginAndApply(writer,
            "profile", GamePath, JournalPath, Draft(shadows: true, distance: 41), true, false);

        Assert.True(applied.Success, applied.Message);
        Assert.True(ProfileNativeSettingsTransaction.CompleteAfterLaunchFailure(writer, JournalPath,
            applied.TransactionId!).Success);
        Assert.False(writer.Values.ContainsKey("options"));
        Assert.False(writer.Values.ContainsKey("distance"));
    }

    [Fact]
    public void PartialApplyFailureRestoresOnlyValuesThatWereChanged()
    {
        var writer = new FakeSettingsWriter { FailDistance = true };
        writer.Values["options"] = new(0x200, RegistryValueKind.DWord);
        var before = writer.CopyValues();

        ProfileNativeSettingsResult result = ProfileNativeSettingsTransaction.BeginAndApply(writer,
            "profile", GamePath, JournalPath, Draft(shadows: true, distance: 41), true, false);

        Assert.False(result.Success);
        Assert.Equal(before, writer.CopyValues());
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void InterruptedPartialApplyIsRecoveredFromThePreparedJournal()
    {
        var writer = new FakeSettingsWriter { ThrowAfterGraphics = true };
        writer.Values["options"] = new(0, RegistryValueKind.DWord);
        writer.Values["distance"] = new(60, RegistryValueKind.DWord);
        var before = writer.CopyValues();

        Assert.Throws<OperationCanceledException>(() => ProfileNativeSettingsTransaction.BeginAndApply(
            writer, "profile", GamePath, JournalPath, Draft(shadows: true, distance: 25), true, false));

        Assert.True(File.Exists(JournalPath));
        Assert.NotEqual(0, writer.Int("options"));
        Assert.Equal(60, writer.Int("distance"));
        using (JsonDocument journal = JsonDocument.Parse(File.ReadAllText(JournalPath)))
            Assert.Equal("prepared", journal.RootElement.GetProperty("Phase").GetString());

        ProfileNativeSettingsResult recovered = ProfileNativeSettingsTransaction.Recover(writer, JournalPath,
            (_, _) => false);

        Assert.True(recovered.Success, recovered.Message);
        Assert.Equal(before, writer.CopyValues());
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void FailedProcessStartRestoresProfileSettings()
    {
        var writer = new FakeSettingsWriter();
        writer.Values["options"] = new(0x200, RegistryValueKind.DWord);
        writer.Values["distance"] = new(80, RegistryValueKind.DWord);
        var before = writer.CopyValues();
        var lifecycle = new FakePitfallLifecycle(writer, JournalPath) { FailStart = true };

        ProfileNativeSettingsResult result = lifecycle.Start("profile", Draft(shadows: true, distance: 15));

        Assert.False(result.Success);
        Assert.Equal(before, writer.CopyValues());
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void ConcurrentProfileLaunchCannotReplaceAnActiveTransaction()
    {
        var writer = new FakeSettingsWriter();
        writer.Values["distance"] = new(80, RegistryValueKind.DWord);
        var lifecycle = new FakePitfallLifecycle(writer, JournalPath);
        ProfileNativeSettingsResult first = lifecycle.Start("profile-a", Draft(shadows: true, distance: 20));
        Assert.True(first.Success, first.Message);
        int distanceWhileAIsRunning = writer.Int("distance");

        ProfileNativeSettingsResult second = ProfileNativeSettingsTransaction.BeginAndApply(writer,
            "profile-b", GamePath, JournalPath, Draft(shadows: false, distance: 10), true, false);

        Assert.False(second.Success);
        Assert.Contains("pending", second.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(distanceWhileAIsRunning, writer.Int("distance"));
        Assert.True(lifecycle.Exit());
        Assert.Equal(80, writer.Int("distance"));
    }

    [Fact]
    public void InterruptedLaunchRecoversAfterProcessIsConfirmedAbsent()
    {
        var writer = new FakeSettingsWriter();
        writer.Values["options"] = new(0x200, RegistryValueKind.DWord);
        writer.Values["distance"] = new(60, RegistryValueKind.DWord);
        var before = writer.CopyValues();
        ProfileNativeSettingsResult applied = ProfileNativeSettingsTransaction.BeginAndApply(writer,
            "profile", GamePath, JournalPath, Draft(shadows: true, distance: 25), true, false);
        Assert.True(applied.Success, applied.Message);
        Assert.True(ProfileNativeSettingsTransaction.MarkProcessStarted(JournalPath, applied.TransactionId!, 6060).Success);

        ProfileNativeSettingsResult whileRunning = ProfileNativeSettingsTransaction.Recover(writer, JournalPath,
            (_, _) => true);
        Assert.False(whileRunning.Success);
        Assert.True(File.Exists(JournalPath));
        ProfileNativeSettingsResult afterExit = ProfileNativeSettingsTransaction.Recover(writer, JournalPath,
            (_, pid) => pid == 6060 && false);

        Assert.True(afterExit.Success, afterExit.Message);
        Assert.Equal(before, writer.CopyValues());
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void LaterSettingsEditsArePreservedWhileUntouchedValuesAreRestored()
    {
        var writer = new FakeSettingsWriter();
        writer.Values["options"] = new(0x200, RegistryValueKind.DWord);
        writer.Values["distance"] = new(65, RegistryValueKind.DWord);
        ProfileNativeSettingsResult applied = ProfileNativeSettingsTransaction.BeginAndApply(writer,
            "profile", GamePath, JournalPath, Draft(shadows: true, distance: 20), true, false);
        Assert.True(applied.Success, applied.Message);
        writer.Values["options"] = new(0x400, RegistryValueKind.DWord); // later external edit

        ProfileNativeSettingsResult restored = ProfileNativeSettingsTransaction.CompleteAfterLaunchFailure(writer,
            JournalPath, applied.TransactionId!);

        Assert.True(restored.Success, restored.Message);
        Assert.Contains("preserved", restored.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0x400, writer.Int("options"));
        Assert.Equal(65, writer.Int("distance"));
    }

    [Fact]
    public void ControlOnlyProfileWritesOnlyTheControlValues()
    {
        var writer = new FakeSettingsWriter();
        writer.Values["options"] = new(0x200, RegistryValueKind.DWord);
        writer.Values["distance"] = new(65, RegistryValueKind.DWord);
        int[] keys = GameInputBindings.KeyboardDefaults.ToArray();
        keys[0] = GameInputBindings.Unbound;
        var draft = Draft(shadows: true, distance: 20) with { KeyboardBindings = keys };
        var before = writer.CopyValues();

        ProfileNativeSettingsResult applied = ProfileNativeSettingsTransaction.BeginAndApply(writer,
            "profile", GamePath, JournalPath, draft, false, true);

        Assert.True(applied.Success, applied.Message);
        Assert.Equal(GameInputBindings.Unbound, writer.Int("k0_0"));
        Assert.Equal(0x200, writer.Int("options"));
        Assert.Equal(65, writer.Int("distance"));
        Assert.True(ProfileNativeSettingsTransaction.CompleteAfterLaunchFailure(writer,
            JournalPath, applied.TransactionId!).Success);
        Assert.Equal(before, writer.CopyValues());
    }

    [Fact]
    public void LaunchGateSerializesEvenProfilesWithoutNativeOverrides()
    {
        string lockPath = Path.Combine(_root, "profile-store", "launch-gate.lock");
        using FileStream? first = ProfileNativeSettingsTransaction.TryAcquireLaunchGate(lockPath, out string firstMessage);
        Assert.NotNull(first);
        Assert.Contains("acquired", firstMessage, StringComparison.OrdinalIgnoreCase);

        using FileStream? concurrent = ProfileNativeSettingsTransaction.TryAcquireLaunchGate(lockPath, out string blockedMessage);
        Assert.Null(concurrent);
        Assert.Contains("already preparing", blockedMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DefaultAndLegacyDraftsLeaveSharedNativeSettingsUntouched()
    {
        var writer = new FakeSettingsWriter();
        writer.Values["options"] = new(0x200, RegistryValueKind.DWord);
        writer.Values["distance"] = new(70, RegistryValueKind.DWord);
        var before = writer.CopyValues();
        var backend = new MemoryProfileSettingsBackend();
        backend.SetSettingJson("legacy", "displayDraft", "{\"distance\":40}");
        backend.SetSettingJson("legacy", "gameRegistry", "{\"Values\":{\"distance\":1}}");

        ProfileNativeSettingsResult result = ProfileNativeSettingsTransaction.BeginForProfile(writer,
            backend, "legacy", GamePath, JournalPath, Draft(shadows: true, distance: 40));

        Assert.True(result.Success, result.Message);
        Assert.Contains("left alone", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(result.TransactionId);
        Assert.Equal(0, writer.CaptureCalls);
        Assert.Equal(before, writer.CopyValues());
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void CleanStartupDoesNotCallNativeSettingsWriterOrProcessProbe()
    {
        var writer = new FakeSettingsWriter();
        bool processProbeCalled = false;

        bool recovered = ProfileNativeSettingsTransaction.TryRecoverPending(writer, JournalPath,
            (_, _) => { processProbeCalled = true; return false; }, out ProfileNativeSettingsResult result);

        Assert.False(recovered);
        Assert.True(result.Success, result.Message);
        Assert.Equal(0, writer.CaptureCalls);
        Assert.False(processProbeCalled);
        Assert.False(File.Exists(JournalPath));
    }

    private sealed class MemoryProfileSettingsBackend : IProfileSettingsBackend
    {
        private readonly Dictionary<(string Profile, string Key), string> _settings = [];
        public string? GetSettingJson(string profileId, string key) =>
            _settings.GetValueOrDefault((profileId, key));
        public void SetSettingJson(string profileId, string key, string json) =>
            _settings[(profileId, key)] = json;
    }

    private static GameSettingsDraft Draft(bool shadows, int distance) => new(
        new GameGraphicsOptions(false, shadows, false), distance,
        new DisplayModeChoice("Native", 0, 0, "auto", true), VideoScalingMode.Fit);

    private sealed class FakePitfallLifecycle(FakeSettingsWriter writer, string journalPath)
    {
        private int _pid = 6001;
        public bool FailStart { get; init; }
        public string? TransactionId { get; private set; }

        public ProfileNativeSettingsResult Start(string profileId, GameSettingsDraft draft)
        {
            ProfileNativeSettingsResult applied = ProfileNativeSettingsTransaction.BeginAndApply(writer,
                profileId, GamePath, journalPath, draft, true, false);
            if (!applied.Success) return applied;
            TransactionId = applied.TransactionId;
            if (FailStart)
            {
                ProfileNativeSettingsTransaction.CompleteAfterLaunchFailure(writer, journalPath, TransactionId!);
                TransactionId = null;
                return ProfileNativeSettingsResult.Failed("Fake process start failed.");
            }
            return ProfileNativeSettingsTransaction.MarkProcessStarted(journalPath, TransactionId!, _pid++);
        }

        public bool Exit() => TransactionId is not null &&
            ProfileNativeSettingsTransaction.CompleteAfterConfirmedExit(writer, journalPath, GamePath, _pid - 1).Success;
    }

    private sealed class FakeSettingsWriter : IGameSettingsWriter
    {
        public Dictionary<string, GameRegistryValue> Values { get; } = new(StringComparer.Ordinal);
        public int CaptureCalls { get; private set; }
        public bool FailDistance { get; init; }
        public bool ThrowAfterGraphics { get; init; }
        public Action? OnFirstWrite { get; set; }
        public bool SupportsCapturedRestore => true;

        public GameRegistryCapture Capture()
        {
            string[] names = ["options", "resolution", "distance", "pad0",
                ..Enumerable.Range(0, GameSettingsVocabulary.BindingSlotCount).Select(i => $"k0_{i}"),
                ..Enumerable.Range(0, GameSettingsVocabulary.BindingSlotCount).Select(i => $"gp0_{i}")];
            return new GameRegistryCapture(names.ToDictionary(name => name,
                name => Values.GetValueOrDefault(name, new GameRegistryValue(null, null)), StringComparer.Ordinal));
        }

        public GameRegistryCapture Capture(IReadOnlyCollection<string> names)
        {
            CaptureCalls++;
            return new(names.Distinct(StringComparer.Ordinal)
                .ToDictionary(name => name, name => Values.GetValueOrDefault(name, new GameRegistryValue(null, null)), StringComparer.Ordinal));
        }

        public GameSettingsWriteResult RestoreCaptured(GameRegistryCapture capture)
        {
            foreach ((string name, GameRegistryValue value) in capture.Values)
                if (value.Value is null) Values.Remove(name); else Values[name] = value;
            return GameSettingsWriteResult.Ok("Fake full restore");
        }

        public GameSettingsWriteResult RestoreCapturedIfUnchanged(GameRegistryCapture before, GameRegistryCapture expected)
        {
            int preserved = 0;
            foreach ((string name, GameRegistryValue original) in before.Values)
            {
                GameRegistryValue current = Values.GetValueOrDefault(name, new GameRegistryValue(null, null));
                if (Same(current, original)) continue;
                if (Same(current, expected.Values[name]))
                {
                    if (original.Value is null) Values.Remove(name); else Values[name] = original;
                }
                else preserved++;
            }
            return GameSettingsWriteResult.Ok(preserved == 0 ? "Fake previous settings restored." :
                $"Fake previous settings restored; {preserved} value(s) changed later and were preserved.");
        }

        public GameSettingsWriteResult SetGraphicsOptions(GameGraphicsOptions wanted)
        {
            BeforeWrite();
            int options = Int("options");
            int mask = GameSettingsVocabulary.GraphicsOptions.Aggregate(0, (current, option) => current | (option.Bit ?? 0));
            int next = options & ~mask;
            foreach ((GameGraphicsOption option, bool enabled) in wanted.AsVocabulary())
                if (enabled && option.Bit is int bit) next |= bit;
            if (next != options) Values["options"] = new(next, RegistryValueKind.DWord);
            if (ThrowAfterGraphics) throw new OperationCanceledException("Simulated interruption after the first native write.");
            return GameSettingsWriteResult.Ok("Fake graphics applied");
        }

        public GameSettingsWriteResult SetResolution(int index)
        {
            BeforeWrite(); Values["resolution"] = new(index, RegistryValueKind.DWord);
            return GameSettingsWriteResult.Ok("Fake resolution applied");
        }

        public GameSettingsWriteResult SetDistance(int value)
        {
            if (FailDistance) return GameSettingsWriteResult.Failed("Injected distance write failure.");
            BeforeWrite();
            if (Int("distance") != value) Values["distance"] = new(value, RegistryValueKind.DWord);
            return GameSettingsWriteResult.Ok("Fake distance applied");
        }

        public GameSettingsWriteResult SetKeyboardBindings(IReadOnlyList<int> bindings)
        {
            BeforeWrite();
            for (int i = 0; i < bindings.Count; i++)
                if (Int($"k0_{i}") != bindings[i]) Values[$"k0_{i}"] = new(bindings[i], RegistryValueKind.DWord);
            return GameSettingsWriteResult.Ok("Fake keyboard applied");
        }

        public GameSettingsWriteResult SetGamepadBindings(IReadOnlyList<int> bindings)
        {
            BeforeWrite();
            for (int i = 0; i < bindings.Count; i++)
                if (Int($"gp0_{i}") != bindings[i]) Values[$"gp0_{i}"] = new(bindings[i], RegistryValueKind.DWord);
            return GameSettingsWriteResult.Ok("Fake gamepad applied");
        }

        public GameSettingsWriteResult SetGamepadDevice(string deviceName)
        {
            BeforeWrite();
            if (!string.Equals(Values.GetValueOrDefault("pad0")?.Value as string ?? string.Empty, deviceName, StringComparison.Ordinal))
                Values["pad0"] = new(deviceName, RegistryValueKind.String);
            return GameSettingsWriteResult.Ok("Fake device applied");
        }

        public GameSettingsWriteResult Restore() => GameSettingsWriteResult.Ok("Fake restore");

        public int Int(string name) => Values.GetValueOrDefault(name)?.Value switch
        {
            int value => value,
            long value => unchecked((int)value),
            _ => 0
        };

        public Dictionary<string, GameRegistryValue> CopyValues() => new(Values, StringComparer.Ordinal);

        private void BeforeWrite()
        {
            var callback = OnFirstWrite;
            if (callback is null) return;
            OnFirstWrite = null;
            callback();
        }

        private static bool Same(GameRegistryValue left, GameRegistryValue right) =>
            Equals(left.Value, right.Value) && (left.Value is null || left.Kind == right.Kind);
    }
}
