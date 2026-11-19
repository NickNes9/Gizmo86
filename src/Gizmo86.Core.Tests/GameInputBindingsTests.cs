using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.Tests;

public sealed class GameInputBindingsTests
{
    [Fact]
    public void StatusMapsIncludeOnlyLoadedLabelledSlots()
    {
        int[] values = Enumerable.Range(0, GameSettingsVocabulary.BindingSlotCount).ToArray();

        IReadOnlyDictionary<int, int> labelled = GameInputBindings.LabelledSlotValues(values);

        Assert.Equal(19, labelled.Count);
        Assert.Equal(0, labelled[0]);
        Assert.Equal(16, labelled[16]);
        Assert.Equal(17, labelled[17]);
        Assert.Equal(18, labelled[18]);
        Assert.False(labelled.ContainsKey(19));
        Assert.Equal(18, GameInputBindings.LabelledSlotValues(values, gamepad: true).Count);
    }

    [Fact]
    public void SparseKeyboardEditsPreserveUnspecifiedAndUnlabelledSlots()
    {
        int[] current = GameInputBindings.KeyboardDefaults.ToArray();
        current[17] = 0x44;
        current[19] = 0x45;

        bool valid = GameInputBindings.TryMergeSparseBindings(current,
            new Dictionary<int, int> { [0] = 0x12, [1] = 0x1E, [2] = 0x1F }, gamepad: false,
            out int[] merged, out string? error);

        Assert.True(valid, error);
        Assert.Equal(0x12, merged[0]);
        Assert.Equal(0x1E, merged[1]);
        Assert.Equal(0x1F, merged[2]);
        Assert.Equal(current[17], merged[17]);
        Assert.Equal(current[19], merged[19]);
    }

    [Theory]
    [InlineData(-1, 0x1E)]
    [InlineData(20, 0x1E)]
    [InlineData(19, 0x1E)]
    [InlineData(0, 999)]
    public void InvalidKeyboardSparseEditIsRejected(int slot, int value)
    {
        bool valid = GameInputBindings.TryMergeSparseBindings(GameInputBindings.KeyboardDefaults,
            new Dictionary<int, int> { [slot] = value }, gamepad: false,
            out _, out string? error);

        Assert.False(valid);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void KeyboardSparseEditCanDuplicateAnotherAction()
    {
        bool valid = GameInputBindings.TryMergeSparseBindings(GameInputBindings.KeyboardDefaults,
            new Dictionary<int, int> { [0] = GameInputBindings.KeyboardDefaults[1] }, gamepad: false,
            out int[] merged, out string? error);

        Assert.True(valid, error);
        Assert.Equal(merged[0], merged[1]);
    }

    [Fact]
    public void KeyboardMenuBackIsNamedAndDefaultsUnbound()
    {
        Assert.Equal("menu back", GameInputBindings.KeyboardActionLabels[17]);
        Assert.Equal(GameInputBindings.Unbound, GameInputBindings.KeyboardDefaults[17]);
        Assert.Null(GameInputBindings.ActionLabels[17]);
    }

    [Fact]
    public void KeyboardSpaceCanBeAssignedToJumpWhileMenuBackUsesSpace()
    {
        int[] current = GameInputBindings.KeyboardDefaults.ToArray();
        current[17] = 0x39;

        bool valid = GameInputBindings.TryMergeSparseBindings(current,
            new Dictionary<int, int> { [8] = 0x39 }, gamepad: false,
            out int[] merged, out string? error);

        Assert.True(valid, error);
        Assert.Equal(0x39, merged[8]);
        Assert.Equal(0x39, merged[17]);
    }

    [Fact]
    public void KeyboardSpaceCanBeUsedForJumpAfterMenuBackIsUnbound()
    {
        bool valid = GameInputBindings.TryMergeSparseBindings(GameInputBindings.KeyboardDefaults,
            new Dictionary<int, int> { [8] = 0x39, [17] = GameInputBindings.Unbound }, gamepad: false,
            out int[] merged, out string? error);

        Assert.True(valid, error);
        Assert.Equal(0x39, merged[8]);
        Assert.Equal(GameInputBindings.Unbound, merged[17]);
    }

    [Fact]
    public void SparseGamepadEditsPreserveUnspecifiedAndUnlabelledSlots()
    {
        int[] current = Enumerable.Range(0, GameSettingsVocabulary.BindingSlotCount).Select(i => i + 1).ToArray();
        current[17] = 23;
        current[19] = 24;

        bool valid = GameInputBindings.TryMergeSparseBindings(current,
            new Dictionary<int, int> { [8] = 0, [10] = GameInputBindings.Unbound }, gamepad: true,
            out int[] merged, out string? error);

        Assert.True(valid, error);
        Assert.Equal(0, merged[8]);
        Assert.Equal(GameInputBindings.Unbound, merged[10]);
        Assert.Equal(current[9], merged[9]);
        Assert.Equal(current[17], merged[17]);
        Assert.Equal(current[19], merged[19]);
    }

    [Fact]
    public void UnsupportedGamepadSparseEditIsRejected()
    {
        bool valid = GameInputBindings.TryMergeSparseBindings(new int[GameSettingsVocabulary.BindingSlotCount],
            new Dictionary<int, int> { [8] = 31 }, gamepad: true,
            out _, out string? error);

        Assert.False(valid);
        Assert.Contains("supported gamepad input", error);
    }

    [Theory]
    [InlineData("LX", true, "Left")]
    [InlineData("LX", false, "Right")]
    [InlineData("LY", true, "Up")]
    [InlineData("LY", false, "Down")]
    [InlineData("PVX", true, "Left")]
    [InlineData("PVY", false, "Down")]
    public void GamepadAxisNamesShowCapturedSignInPlayerTerms(string axis, bool negative, string expected)
    {
        Assert.Equal(expected, GameInputBindings.GamepadAxisDirectionName(axis, negative));
    }
}
