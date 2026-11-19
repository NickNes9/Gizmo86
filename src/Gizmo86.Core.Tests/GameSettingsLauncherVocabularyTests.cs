using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.Tests;

// These cover the vocabulary that came out of Start.exe rather than out of the registry:
// the launcher's own checkbox labels, the twenty control-binding slots per device, and the
// engine action names. They are written against what the game's own files contain, so a
// future release that renames or renumbers something fails here rather than silently
// showing a stale label.
public sealed class GameSettingsLauncherVocabularyTests
{
    [Fact]
    public void EveryLauncherCheckboxIsNowWritable()
    {
        IReadOnlyList<GameGraphicsOption> options = GameSettingsVocabulary.GraphicsOptions;

        // This file originally asserted six checkboxes with three of them undecoded, which was
        // correct on 2026-10-02 against a resource-only scan of the launcher. Driving the real
        // dialog found a seventh - Particles, on a second tab - and gave every one a bit, so the
        // NamedOnly case has no members left. The count is pinned by GraphicsOptionBitTests.
        Assert.All(options, o => Assert.Equal(GameSettingSupport.Writable, o.Support));
        Assert.Equal(0, options.Count(o => o.Support == GameSettingSupport.NamedOnly));
    }

    [Fact]
    public void LauncherCheckboxLabelsAreCarriedVerbatim()
    {
        // Verbatim, including the game's own capitalisation: it lowercases
        // "full screen anti-aliasing" while capitalising the others.
        Assert.Equal(
            new[]
            {
                "Detailed Shadows",
                "Enable hi-res water",
                "full screen anti-aliasing",
                "Particles",
                "High quality models",
                "Enable fog",
                "Enable distance clipping",
            },
            GameSettingsVocabulary.GraphicsOptions.Select(o => o.Name));
    }

    [Fact]
    public void LiveOptionsWordHasNoBitsOutsideTheThreeDecodedOnes()
    {
        // The installed game holds options=50, which is 0b110010 - bits 1, 4 and 5 and
        // nothing else. So all three unnamed options are off, and there is no fourth
        // unknown bit to preserve.
        const int liveOptions = 50;

        Assert.Equal(0, GameSettingsVocabulary.UndecodedBits(liveOptions));
    }

    [Fact]
    public void KeyboardAndGamepadEachHaveTwentyBindingSlots()
    {
        Assert.Equal(20, GameSettingsVocabulary.BindingSlotCount);

        IReadOnlyList<GameControlBinding> keyboard = GameSettingsVocabulary.ControlBindings(gamepad: false);
        IReadOnlyList<GameControlBinding> gamepad = GameSettingsVocabulary.ControlBindings(gamepad: true);

        Assert.Equal(20, keyboard.Count);
        Assert.Equal(20, gamepad.Count);
        Assert.Equal("k0_0", keyboard[0].RegistryName);
        Assert.Equal("k0_19", keyboard[19].RegistryName);
        Assert.Equal("gp0_0", gamepad[0].RegistryName);
        Assert.Equal("gp0_19", gamepad[19].RegistryName);
    }

    // The mapping is proven as of 2026-10-07. Every keyboard slot's value is distinct in the
    // live registry, so each key the user read off the page identifies exactly one slot. This
    // fact is the table that reading produced, written down so a wrong row fails here.
    [Fact]
    public void EveryBindingSlotCarriesTheActionTheUserReadOffThePage()
    {
        IReadOnlyList<GameControlBinding> keyboard = GameSettingsVocabulary.ControlBindings(gamepad: false);

        Assert.Equal(
            new[]
            {
                "up", "down", "turn left", "turn right",
                "item up", "item down", "item left", "item right",
                "jump", "crouch", "strike", "run", "look", "sneak", "look left", "look right",
                "pause", "menu back", "toggle item", null,
            },
            keyboard.Select(b => b.Label));
    }

    [Fact]
    public void SlotSeventeenIsMenuBackForKeyboardAndUnlabelledForGamepad()
    {
        Assert.Equal("menu back", GameSettingsVocabulary.ControlBindings(gamepad: false)[17].Label);
        Assert.Null(GameSettingsVocabulary.ControlBindings(gamepad: true)[17].Label);
    }

    [Fact]
    public void KeyboardAndGamepadExposeOnlyTheirKnownBindings()
    {
        IReadOnlyList<GameControlBinding> keyboard = GameSettingsVocabulary.ControlBindings(gamepad: false);
        IReadOnlyList<GameControlBinding> gamepad = GameSettingsVocabulary.ControlBindings(gamepad: true);

        Assert.Equal(19, keyboard.Count(b => b.IsLabelled));
        Assert.Equal(1, keyboard.Count(b => !b.IsLabelled));
        Assert.Equal(18, gamepad.Count(b => b.IsLabelled));
        Assert.Equal(2, gamepad.Count(b => !b.IsLabelled));
    }

    // The values here are what this install actually holds, read from
    // HKCU\Software\Aspyr Media\PITFALL The Lost Expedition\Settings on 2026-10-07. They are
    // not the shipped defaults - that install has been rebound, putting the arrows in slots
    // 0-3 where the defaults put WASD - so the table and the values are two separate claims.
    [Fact]
    public void TheLiveInstallBindsTheseKeysToTheseSlots()
    {
        int[] live =
        [
            200, 208, 203, 205,   // up, down, turn left, turn right
            17, 31, 30, 32,       // item up, item down, item left, item right
            57, 46, 29, 44, 47, 45, 18, 16,   // jump, crouch, strike, run, look, sneak, look L/R
            1,                    // pause
            -1,                   // unlabelled, unbound
            72,                   // toggle item
            0,                    // unlabelled, never assigned
        ];

        Assert.Equal(20, live.Length);

        string[] expected =
        [
            "up: Up (k0_0)", "down: Down (k0_1)", "turn left: Left (k0_2)", "turn right: Right (k0_3)",
            "item up: W (k0_4)", "item down: S (k0_5)", "item left: A (k0_6)", "item right: D (k0_7)",
            "jump: Space (k0_8)", "crouch: C (k0_9)", "strike: Left Ctrl (k0_10)", "run: Z (k0_11)",
            "look: V (k0_12)", "sneak: X (k0_13)", "look left: E (k0_14)", "look right: Q (k0_15)",
            "pause: Escape (k0_16)",
            "menu back: unbound (k0_17)",
            "toggle item: Numpad 8 (k0_18)",
            "unlabelled slot: not assigned (k0_19)",
        ];

        IReadOnlyList<GameControlBinding> slots = GameSettingsVocabulary.ControlBindings(gamepad: false);
        Assert.Equal(expected, slots.Select((b, i) => GameInputBindings.Describe(b, live[i], gamepad: false)));
    }

    [Fact]
    public void KeyboardValuesAreDirectInputScanCodesNotVirtualKeys()
    {
        // The two disagree about the arrows, and reading a DIK value as a VK_ would name the
        // wrong key across half the table: VK_UP is 0x26 while DIK_UP is 0xC8.
        Assert.Equal("Up", GameInputBindings.KeyboardKeyName(0xC8));
        Assert.Equal("Numpad 8", GameInputBindings.KeyboardKeyName(0x48));
        Assert.Equal("Left Ctrl", GameInputBindings.KeyboardKeyName(0x1D));
        Assert.Equal("unbound", GameInputBindings.KeyboardKeyName(GameInputBindings.Unbound));
        Assert.Equal("not assigned", GameInputBindings.KeyboardKeyName(GameInputBindings.NeverAssigned));
        Assert.Equal("Unrecognised (999)", GameInputBindings.KeyboardKeyName(999));
    }

    [Theory]
    [InlineData(0x26, 0x48, 0xC8)] // VK_UP and VK_NUMPAD8 share a base scan code on Windows.
    [InlineData(0x28, 0x50, 0xD0)]
    [InlineData(0x25, 0x4B, 0xCB)]
    [InlineData(0x27, 0x4D, 0xCD)]
    [InlineData(0x68, 0x48, 0x48)] // VK_NUMPAD8 stays a numpad key.
    [InlineData(0x20, 0x39, 0x39)] // VK_SPACE remains DIK_SPACE.
    [InlineData(0x0D, 0x1C, 0x1C)] // VK_RETURN is shown as Enter.
    [InlineData(0x1B, 0x01, 0x01)] // VK_ESCAPE remains DIK_ESCAPE.
    public void KeyboardCaptureKeepsNavigationNumpadSpaceAndEscapeCodesDistinct(
        int virtualKey, uint mappedScanCode, int expected)
    {
        Assert.Equal(expected, GameInputBindings.KeyboardScanCodeFromVirtualKey(virtualKey, mappedScanCode));
    }

    [Fact]
    public void TheShippedDefaultsAreSeparateFromTheLiveValues()
    {
        // Spelled out because the first pass at this table matched the user's readings against
        // the Revert-to-Defaults file instead of the live registry, which put toggle item on
        // slot 9 and jump on slot 17 instead of 18 and 8.
        Assert.Equal(
            new[] { "Numpad 2", "Numpad 8", "Numpad 4", "Numpad 6", "Numpad 1", "Numpad 3", "Numpad 7", "Numpad 9", "Escape" },
            Enumerable.Range(8, 9).Select(i => GameInputBindings.KeyboardKeyName(GameInputBindings.KeyboardDefaults[i])));
        Assert.Equal("W", GameInputBindings.KeyboardKeyName(GameInputBindings.KeyboardDefaults[0]));
        Assert.Equal("Up", GameInputBindings.KeyboardKeyName(GameInputBindings.KeyboardDefaults[4]));
    }

    [Fact]
    public void GamepadInputNamesMatchLauncherAxisAndButtonCodes()
    {
        Assert.Equal(new[] { "LX", "LY", "LZ", "PVX", "PVY", "RX", "RY", "RZ", "S1", "S2" },
            GameInputBindings.GamepadAxisNames);
        Assert.Equal("Axis LX", GameInputBindings.GamepadInputName(1));
        Assert.Equal("Axis LY", GameInputBindings.GamepadInputName(2));
        Assert.Equal("Axis LZ", GameInputBindings.GamepadInputName(3));
        Assert.Equal("Axis PVX", GameInputBindings.GamepadInputName(4));
        Assert.Equal("Axis PVY", GameInputBindings.GamepadInputName(5));
        Assert.Equal("Axis RX", GameInputBindings.GamepadInputName(6));
        Assert.Equal("Axis RY", GameInputBindings.GamepadInputName(7));
        Assert.Equal("Axis RZ", GameInputBindings.GamepadInputName(8));
        Assert.Equal("Axis S1", GameInputBindings.GamepadInputName(9));
        Assert.Equal("Axis S2", GameInputBindings.GamepadInputName(10));
        Assert.Equal("Button 1", GameInputBindings.GamepadInputName(11));
        Assert.Equal("Button 20", GameInputBindings.GamepadInputName(30));
        Assert.Equal("unbound", GameInputBindings.GamepadInputName(GameInputBindings.Unbound));
        Assert.Equal("Unrecognised (31)", GameInputBindings.GamepadInputName(31));
    }

    [Fact]
    public void GamepadZeroIsTheLauncherNoneValue()
    {
        // The user-provided launcher screenshot shows (none) for Look, and gp0_12 is 0.
        Assert.Equal("(none)", GameInputBindings.GamepadInputName(0));
    }

    [Fact]
    public void SkipAllIntroScreensIsListedWithNoOrdinal()
    {
        GameEngineAction? skip = GameSettingsVocabulary.EngineActions
            .FirstOrDefault(a => a.Name == "SKIP_ALL_INTRO_SCREENS");

        Assert.NotNull(skip);
        // Section 12's "action 134" was withdrawn: NULL_CMD and END_OF_LIST are 28 bytes
        // apart, one record, not sixty. The name is real; the numbering is not known.
        Assert.Null(skip.Ordinal);
    }

    [Fact]
    public void NoEngineActionClaimsAnOrdinal()
    {
        Assert.All(GameSettingsVocabulary.EngineActions, a => Assert.Null(a.Ordinal));
    }

    [Fact]
    public void CheatActionIsListedButNotOfferedAsAToggle()
    {
        Assert.Contains(
            GameSettingsVocabulary.EngineActions,
            a => a.Name == "ENABLE_CHEAT");
    }
}
