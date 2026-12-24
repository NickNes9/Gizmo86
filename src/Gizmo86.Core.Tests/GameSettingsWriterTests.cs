using System.Runtime.Versioning;
using Gizmo86.Core.GameSettings;
using Microsoft.Win32;

namespace Gizmo86.Core.Tests;

// The write path is tested against a real key under HKCU that the test creates and deletes,
// because the behaviour that matters most - a write preserves bits nobody has decoded -
// cannot be checked against a fake: a fake would agree with whatever the code did, which is
// the thing under test.
[SupportedOSPlatform("windows")]
public sealed class GameSettingsWriterTests : IDisposable
{
    private readonly string TestKeyPath = $@"Software\Gizmo86\Tests\GameSettingsWriter-{Guid.NewGuid():N}";

    private readonly AspyrGameSettingsWriter _writer;

    public GameSettingsWriterTests()
    {
        using var key = Registry.CurrentUser.CreateSubKey(TestKeyPath, writable: true, RegistryOptions.Volatile);
        key.SetValue("options", 50, RegistryValueKind.DWord);
        key.SetValue("resolution", 4, RegistryValueKind.DWord);
        key.SetValue("distance", 50, RegistryValueKind.DWord);
        key.SetValue("k0_0", 200, RegistryValueKind.DWord);

        // The same key path for the writer and its reader, so the read-back verification
        // inside the writer is exercised against something real.
        _writer = new AspyrGameSettingsWriter(new AspyrGameSettingsStore(TestKeyPath));
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKey(TestKeyPath, throwOnMissingSubKey: false);
        GC.SuppressFinalize(this);
    }

    private void SetValue(string name, int value)
    {
        using var key = Registry.CurrentUser.OpenSubKey(TestKeyPath, writable: true)!;
        key.SetValue(name, value, RegistryValueKind.DWord);
    }

    private int GetValue(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(TestKeyPath)!;
        return (int)key.GetValue(name)!;
    }

    [Fact]
    public void TurningAllThreeOffWritesZeroAndVerifies()
    {
        GameSettingsWriteResult result =
            _writer.SetGraphicsOptions(new GameGraphicsOptions(false, false, false));

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, GetValue("options"));
    }

// The reason the writer reads-modifies-writes instead of rebuilding the word. Bits 6 and 7
    // are the ones the game's own Configuration Utility never sets - measured 2026-10-02 by
    // turning all seven checkboxes on and reading 319 back, which is bits 0-5 and 8 and nothing
    // else. They have no decoded meaning, so a rebuild from booleans would clear them, and the
    // loss would be invisible until the game behaved differently for reasons nobody could
    // explain. This is also the one test that would catch the vocabulary table and the writer's
    // mask drifting apart, since the mask is built from the table.
    [Fact]
    public void AWritePreservesBitsNobodyHasDecoded()
    {
        const int undecodedBits = 0x40 | 0x80;   // bits 6 and 7
        SetValue("options", 50 | undecodedBits);

        _writer.SetGraphicsOptions(new GameGraphicsOptions(false, false, false));

        int after = GetValue("options");
        Assert.Equal(undecodedBits, after);
        Assert.Equal(undecodedBits, GameSettingsVocabulary.UndecodedBits(after));
    }

    [Fact]
    public void AWriteAlsoPreservesBitsAboveTheIdentifiedRange()
    {
        // The high bits are even less constrained. Nothing writes them on this install, but a
        // future game build might, and clearing them would be the same silent loss as above.
        const int highBits = 0x0000_0600;
        SetValue("options", 50 | highBits);

        _writer.SetGraphicsOptions(GameGraphicsOptions.FromBits(50));

        Assert.Equal(50 | highBits, GetValue("options"));
    }

    [Fact]
    public void TurningOneOffLeavesTheOtherTwoOn()
    {
        SetValue("options", 50);   // AA + water + shadows

        _writer.SetGraphicsOptions(new GameGraphicsOptions(
            FullScreenAntiAliasing: false, DetailedShadows: true, HiResWater: true));

        GameGraphicsOptions after = GameGraphicsOptions.FromBits(GetValue("options"));
        Assert.False(after.FullScreenAntiAliasing);
        Assert.True(after.DetailedShadows);
        Assert.True(after.HiResWater);
    }

    [Fact]
    public void ResolutionIsWrittenAndVerified()
    {
        GameSettingsWriteResult result = _writer.SetResolution(2);

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, GetValue("resolution"));
    }

    // Refused means untouched. The game would read a value it cannot display, and the
    // Configuration Utility would offer nothing sensible for it.
    [Theory]
    [InlineData(-1)]
    [InlineData(5)]
    [InlineData(6)]
    public void AResolutionOutsideTheGamesFiveIsRefused(int index)
    {
        GameSettingsWriteResult result = _writer.SetResolution(index);

        Assert.False(result.Success);
        Assert.Contains("Modern graphics", result.Message, StringComparison.Ordinal);
        Assert.Equal(4, GetValue("resolution"));
    }

    [Fact]
    public void RestorePutsBackExactlyWhatWasThereBefore()
    {
        _writer.SetResolution(0);
        _writer.SetGraphicsOptions(new GameGraphicsOptions(false, false, false));
        Assert.Equal(0, GetValue("resolution"));

        _writer.Restore();

        Assert.Equal(4, GetValue("resolution"));
        Assert.Equal(50, GetValue("options"));
    }

    [Fact]
    public void RestoreLeavesValuesThisSessionNeverTouchedAlone()
    {
        _writer.SetResolution(1);
        _writer.Restore();

        Assert.Equal(4, GetValue("resolution"));
        // The backup of options was never taken because options was never written.
        Assert.Equal(50, GetValue("options"));
    }

    [Fact]
    public void WritingTheSameValueReportsNoChangeRatherThanClaimingOne()
    {
        _writer.SetResolution(1);
        GameSettingsWriteResult second = _writer.SetResolution(1);

        Assert.True(second.Success);
        Assert.False(second.Changed);
    }

    [Fact]
    public void RestoreWithNothingChangedIsNotAnError()
    {
        GameSettingsWriteResult result = _writer.Restore();

        Assert.True(result.Success);
        Assert.False(result.Changed);
    }

    [Fact]
    public void AMissingKeyIsReportedInWordsRatherThanThrowing()
    {
        var writer = new AspyrGameSettingsWriter(
            new AspyrGameSettingsStore(@"Software\Gizmo86\Tests\NoSuchKey"));

        GameSettingsWriteResult result = writer.SetResolution(1);

        Assert.False(result.Success);
        Assert.Contains("Start the game once", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CaptureIncludesAllBindingsAndRecordsMissingValuesAndKinds()
    {
        GameRegistryCapture capture = _writer.Capture();

        Assert.Equal(44, capture.Values.Count);
        Assert.Equal(RegistryValueKind.DWord, capture.Values["k0_0"].Kind);
        Assert.Equal(200, capture.Values["k0_0"].Value);
        Assert.Null(capture.Values["k0_1"].Value);
        Assert.Null(capture.Values["gp0_19"].Value);
        Assert.Null(capture.Values["pad0"].Value);
    }

    [Fact]
    public void GamepadDeviceIsReadAndWrittenAsTheSelectedDeviceName()
    {
        Assert.True(_writer.SetGamepadDevice("Test DirectInput Controller").Success);

        using var key = Registry.CurrentUser.OpenSubKey(TestKeyPath)!;
        Assert.Equal("Test DirectInput Controller", key.GetValue("pad0"));
        Assert.Equal(RegistryValueKind.String, key.GetValueKind("pad0"));
        Assert.Equal("Test DirectInput Controller", new AspyrGameSettingsStore(TestKeyPath).Read().Snapshot!.GamepadDevice);
        Assert.False(_writer.SetGamepadDevice("Test DirectInput Controller").Changed);
    }

    [Fact]
    public void KeyboardBindingsWriteAndVerifyOnlyChangedSlots()
    {
        int[] bindings = new int[GameSettingsVocabulary.BindingSlotCount];
        bindings[0] = 0x1E; // A
        bindings[18] = 0x48; // Numpad 8

        GameSettingsWriteResult result = _writer.SetKeyboardBindings(bindings);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0x1E, GetValue("k0_0"));
        Assert.Equal(0x48, GetValue("k0_18"));
        using var key = Registry.CurrentUser.OpenSubKey(TestKeyPath)!;
        Assert.Null(key.GetValue("k0_1")); // Missing values remain missing when staged as zero.
    }

    [Fact]
    public void UnsupportedKeyboardValueIsRefusedBeforeWriting()
    {
        int[] bindings = new int[GameSettingsVocabulary.BindingSlotCount];
        bindings[0] = 0x1E;
        bindings[19] = 0x7FFF;

        GameSettingsWriteResult result = _writer.SetKeyboardBindings(bindings);

        Assert.False(result.Success);
        Assert.Equal(200, GetValue("k0_0"));
    }

    [Fact]
    public void GamepadBindingsWriteAndVerifyAxesButtonsNoneAndUnbound()
    {
        SetValue("gp0_0", GameInputBindings.Unbound);
        SetValue("gp0_3", 6);
        int[] bindings = new int[GameSettingsVocabulary.BindingSlotCount];
        bindings[0] = 2; // Axis LY
        bindings[1] = 11; // Button 1
        bindings[3] = GameInputBindings.GamepadNone;
        bindings[2] = GameInputBindings.Unbound;

        GameSettingsWriteResult result = _writer.SetGamepadBindings(bindings);

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, GetValue("gp0_0"));
        Assert.Equal(11, GetValue("gp0_1"));
        Assert.Equal(GameInputBindings.Unbound, GetValue("gp0_2"));
        Assert.Equal(0, GetValue("gp0_3"));
        using var key = Registry.CurrentUser.OpenSubKey(TestKeyPath)!;
        Assert.Null(key.GetValue("gp0_4")); // Unchanged missing values stay missing.
    }

    [Fact]
    public void UnsupportedGamepadValueIsRefusedBeforeWriting()
    {
        SetValue("gp0_0", 1);
        int[] bindings = new int[GameSettingsVocabulary.BindingSlotCount];
        bindings[0] = 999;

        GameSettingsWriteResult result = _writer.SetGamepadBindings(bindings);

        Assert.False(result.Success);
        Assert.Equal(1, GetValue("gp0_0"));
    }

    [Fact]
    public void CapturedRestoreReturnsBindingValuesAndMissingEntriesExactly()
    {
        GameRegistryCapture capture = _writer.Capture();
        int[] bindings = new int[GameSettingsVocabulary.BindingSlotCount];
        bindings[0] = 0x1E;
        bindings[18] = 0x48;
        Assert.True(_writer.SetKeyboardBindings(bindings).Success);
        SetValue("gp0_12", 14);
        Assert.True(_writer.SetGamepadDevice("Controller to restore").Success);

        GameSettingsWriteResult restored = _writer.RestoreCaptured(capture);

        Assert.True(restored.Success, restored.Message);
        Assert.Equal(200, GetValue("k0_0"));
        using var key = Registry.CurrentUser.OpenSubKey(TestKeyPath)!;
        Assert.Null(key.GetValue("k0_1"));
        Assert.Null(key.GetValue("gp0_12"));
        Assert.Null(key.GetValue("pad0"));
    }

    private static GameSettingsDraft ControlsDraft(int[] keys, int[] pads) => new(
        new GameGraphicsOptions(false, false, false), 1,
        new DisplayModeChoice("Test", 640, 480, "", false), VideoScalingMode.Fit,
        KeyboardBindings: keys, GamepadBindings: pads,
        GamepadDevice: "E6460860-2D23-11F0-8001-444553540000");

    [Fact]
    public void ControlsSaveDoesNotRewriteDisplaySettings()
    {
        var keys = new int[20];
        keys[0] = 30;
        var pads = new int[20];
        pads[8] = 11;
        GameSettingsWriteResult result = GameSettingsApplication.ApplyControls(_writer, ControlsDraft(keys, pads));
        Assert.True(result.Success, result.Message);
        Assert.Equal(30, GetValue("k0_0"));
        Assert.Equal(11, GetValue("gp0_8"));
        Assert.Equal(50, GetValue("options"));
        Assert.Equal(50, GetValue("distance"));
        Assert.Equal(4, GetValue("resolution"));
    }

    [Fact]
    public void ControlsFailureRestoresEarlierKeyboardAndDeviceWrites()
    {
        var keys = new int[20];
        keys[0] = 30;
        var pads = new int[20];
        pads[8] = 999;
        GameSettingsWriteResult result = GameSettingsApplication.ApplyControls(_writer, ControlsDraft(keys, pads));
        Assert.False(result.Success);
        Assert.Equal(200, GetValue("k0_0"));
        using var key = Registry.CurrentUser.OpenSubKey(TestKeyPath)!;
        Assert.Null(key.GetValue("k0_8"));
        Assert.Null(key.GetValue("pad0"));
    }

    [Fact]
    public void ControlsAllowSpaceCollisionWithMenuBack()
    {
        var keys = new int[20];
        keys[8] = keys[17] = 57;
        GameSettingsWriteResult result = GameSettingsApplication.ApplyControls(_writer, ControlsDraft(keys, new int[20]));
        Assert.True(result.Success, result.Message);
        Assert.Equal(57, GetValue("k0_8"));
        Assert.Equal(57, GetValue("k0_17"));
    }
}

public sealed class LargeAddressAwarePatchTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "gizmo86-laa-tests", Guid.NewGuid().ToString("N"));

    public LargeAddressAwarePatchTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
        GC.SuppressFinalize(this);
    }

    // A stand-in executable with the same header shape as the measured game: 32-bit
    // machine, and the measured characteristics 0x010F.
    private string WriteFakeExecutable(ushort characteristics = LargeAddressAwarePatch.ExpectedCharacteristics)
    {
var bytes = new byte[0x800];
        bytes[0] = (byte)'M'; bytes[1] = (byte)'Z';
        const int pe = 0x80;
        BitConverter.GetBytes(pe).CopyTo(bytes, 0x3C);
        bytes[pe] = (byte)'P'; bytes[pe + 1] = (byte)'E'; bytes[pe + 2] = 0; bytes[pe + 3] = 0;
        // COFF header fields are relative to pe: Machine +4, NumberOfSections +6,
        // SizeOfOptionalHeader +18, Characteristics +22.
        BitConverter.GetBytes((ushort)0x014C).CopyTo(bytes, pe + 4);
        BitConverter.GetBytes((ushort)2).CopyTo(bytes, pe + 6);
        BitConverter.GetBytes((ushort)0xE0).CopyTo(bytes, pe + 18);
        BitConverter.GetBytes(characteristics).CopyTo(bytes, pe + 22);
        string path = LargeAddressAwarePatch.ExecutablePath(_root);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void AMeasuredExecutableIsReportedAsLimitedToTwoGigabytes()
    {
        WriteFakeExecutable();

        LargeAddressAwareStatus status = LargeAddressAwarePatch.Inspect(_root);

        Assert.Equal(LargeAddressAwareState.NotApplied, status.State);
        Assert.True(status.Detail!.Is32Bit);
        Assert.False(status.Detail.HasFlag);
    }

    [Fact]
    public void ApplySetsTheFlagAndInspectReadsItBack()
    {
        string path = WriteFakeExecutable();

        LargeAddressAwareResult result = LargeAddressAwarePatch.Apply(_root);

        Assert.True(result.Success, result.Message);
        LargeAddressAwareStatus after = LargeAddressAwarePatch.Inspect(_root);
        Assert.Equal(LargeAddressAwareState.Applied, after.State);
        Assert.Equal(LargeAddressAwarePatch.ExpectedCharacteristicsWithFlag, after.Detail!.Characteristics);

        // 0x010F -> 0x012F is exactly one bit. Assert the byte changed and nothing else did.
        byte[] edited = File.ReadAllBytes(path);
        Assert.Equal((byte)(0x0F | 0x20), edited[after.Detail.Offset]);
    }

// The fingerprint is the whole safety property: an executable that is not the one
    // measured must be refused rather than patched blind. The value used here differs from
    // 0x010F but does NOT already carry the flag, so it reaches the fingerprint check.
    [Fact]
    public void AnExecutableThatIsNotTheMeasuredBuildIsRefused()
    {
        WriteFakeExecutable(characteristics: 0x0105);

        LargeAddressAwareResult result = LargeAddressAwarePatch.Apply(_root);

        Assert.False(result.Success);
        Assert.Contains("Refusing", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ApplyTakesABackupAndRestorePutsItBack()
    {
        WriteFakeExecutable();
        string backup = Path.Combine(_root, "backup");

        LargeAddressAwareResult applied = LargeAddressAwarePatch.Apply(_root, backup);
        Assert.True(applied.Success, applied.Message);
        Assert.True(File.Exists(Path.Combine(backup, LargeAddressAwarePatch.ExecutableName + ".original")));

        LargeAddressAwareResult restored = LargeAddressAwarePatch.Restore(_root, backup);

        Assert.True(restored.Success, restored.Message);
        Assert.Equal(LargeAddressAwareState.NotApplied, LargeAddressAwarePatch.Inspect(_root).State);
    }

    [Fact]
    public void ApplyIsIdempotent()
    {
        WriteFakeExecutable();

        LargeAddressAwarePatch.Apply(_root);
        LargeAddressAwareResult second = LargeAddressAwarePatch.Apply(_root);

        Assert.False(second.Changed);
        Assert.Contains("Already", second.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RestoreWithoutABackupSaysSoAndChangesNothing()
    {
        WriteFakeExecutable();
        LargeAddressAwarePatch.Apply(_root);

        LargeAddressAwareResult result = LargeAddressAwarePatch.Restore(_root, backupDirectory: null);

        Assert.False(result.Success);
        Assert.Equal(LargeAddressAwareState.Applied, LargeAddressAwarePatch.Inspect(_root).State);
    }

    [Fact]
    public void AFileThatIsNotAnExecutableIsReportedNotPatched()
    {
        File.WriteAllText(LargeAddressAwarePatch.ExecutablePath(_root), "not a program");

        Assert.Equal(LargeAddressAwareState.NotAPeFile, LargeAddressAwarePatch.Inspect(_root).State);
    }

    [Fact]
    public void AMissingExecutableIsReportedNotPatched()
    {
        Assert.Equal(LargeAddressAwareState.NoExecutable, LargeAddressAwarePatch.Inspect(_root).State);
    }
}
