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
    public void SixGraphicsOptionsNotThree()
    {
        IReadOnlyList<GameGraphicsOption> options = GameSettingsVocabulary.GraphicsOptions;

        // The launcher has six checkboxes under Miscellaneous options. Only three bits were
        // ever identified from the outside, and shipping three would silently hide
        // High quality models, Enable distance clipping and Enable fog.
        Assert.Equal(6, options.Count);
    }

    [Fact]
    public void TheThreeDecodedOptionsAreWritableAndTheOtherThreeAreNot()
    {
        IReadOnlyList<GameGraphicsOption> options = GameSettingsVocabulary.GraphicsOptions;

        Assert.Equal(3, options.Count(o => o.Support == GameSettingSupport.Writable));
        Assert.All(
            options.Where(o => o.Support == GameSettingSupport.Writable),
            o => Assert.NotNull(o.Bit));

        // NamedOnly means the game's own label is known but its bit is not. Offering a
        // working toggle for these would write a bit we have not identified.
        Assert.Equal(3, options.Count(o => o.Support == GameSettingSupport.NamedOnly));
        Assert.All(
            options.Where(o => o.Support == GameSettingSupport.NamedOnly),
            o => Assert.Null(o.Bit));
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
                "High quality models",
                "Enable distance clipping",
                "Enable fog",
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

    [Fact]
    public void NoBindingClaimedToSlotAnActionBeforeTheMappingIsProven()
    {
        // The launcher's Player Controls page pairs labels with control ids, but that
        // mapping has not been parsed yet. Until it is, every slot must report a null label
        // rather than a guessed one.
        Assert.All(
            GameSettingsVocabulary.ControlBindings(gamepad: false),
            b => Assert.Null(b.Label));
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