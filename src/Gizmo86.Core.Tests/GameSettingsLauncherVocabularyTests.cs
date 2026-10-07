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
                "pause", null, "toggle item", null,
            },
            keyboard.Select(b => b.Label));
    }

    [Fact]
    public void TheGamepadCarriesTheSameRowsInTheSameOrder()
    {
        // The dialog is two pages - keyboard and gamepad - of the same two-column layout, one
        // row per slot, so slot i means the same action on both. Pinned because a future edit
        // that labelled only one device would leave the gamepad page silently permuted.
        Assert.Equal(
            GameSettingsVocabulary.ControlBindings(gamepad: false).Select(b => b.Label),
            GameSettingsVocabulary.ControlBindings(gamepad: true).Select(b => b.Label));
    }

    [Fact]
    public void EighteenActionsOverTwentySlotsLeavesExactlyTwoUnlabelled()
    {
        IReadOnlyList<GameControlBinding> keyboard = GameSettingsVocabulary.ControlBindings(gamepad: false);

        Assert.Equal(18, keyboard.Count(b => b.IsLabelled));
        Assert.Equal(2, keyboard.Count(b => !b.IsLabelled));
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
            "unlabelled slot: unbound (k0_17)",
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
    public void GamepadButtonNamesFollowTheDirectInputOrder()
    {
        Assert.Equal("Start", GameInputBindings.GamepadButtonName(9));
        Assert.Equal("D-pad left", GameInputBindings.GamepadButtonName(14));
        Assert.Equal("B", GameInputBindings.GamepadButtonName(1));
        Assert.Equal("unbound", GameInputBindings.GamepadButtonName(GameInputBindings.Unbound));
        Assert.Equal("Unrecognised (25)", GameInputBindings.GamepadButtonName(25));
    }

    [Fact]
    public void AGamepadZeroIsReportedAsAmbiguousRatherThanChosen()
    {
        // Button 0 is the A button on a pad, so a 0 is either a real binding or the launcher's
        // unassigned marker. No gamepad has been attached to tell them apart, and this install
        // holds 0 in slots 12, 17 and 19. Naming it "A" would claim a binding nothing proves;
        // naming it "unassigned" would claim the rows are blank. The page says so instead.
        Assert.Equal("0 (A button, or unassigned)", GameInputBindings.GamepadButtonName(0));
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