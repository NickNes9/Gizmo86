namespace Gizmo86.Core.GameSettings;

/// <summary>
/// One of the five resolutions the game's own Configuration Utility offers.
/// </summary>
/// <param name="Name">The game's own label, verbatim.</param>
public sealed record GameResolution(string Name, int Width, int Height)
{
    // Just the name: every name in the table already carries its own dimensions
    // ("Extreme (1600 x 1200)"), so appending them again produced
    // "Extreme (1600 x 1200) (1600 x 1200)" on the page.
    public override string ToString() => Name;
}

/// <summary>
/// One control-binding slot. The game keeps twenty of them per device family:
/// <c>k0_0..k0_19</c> for the keyboard and <c>gp0_0..gp0_19</c> for the gamepad.
/// </summary>
/// <param name="Slot">The index in the registry name.</param>
/// <param name="Label">
/// The action's name in the game's own Configuration Utility, or a Gizmo label for a known
/// legacy input that the dialog leaves unnamed. <c>null</c> when the slot's purpose is unknown.
/// See <see cref="GameInputBindings"/>.
/// </param>
public sealed record GameControlBinding(int Slot, string? Label, string RegistryName)
{
    /// <summary>False for a slot the launcher writes but does not put a row on the page.</summary>
    public bool IsLabelled => Label is not null;

    public override string ToString() => Label is null ? RegistryName : $"{Label} ({RegistryName})";
}

/// <summary>
/// How much confidence the design has in an option, which decides whether the page offers
/// a working toggle or only reports the value. A setting is never shown as editable unless
/// its bit is known and a write has been proven end to end.
/// </summary>
public enum GameSettingSupport
{
    /// <summary>Bit or index identified, and writing it is proven.</summary>
    Writable,

    /// <summary>The game's own name is known but its bit is not identified yet.</summary>
    NamedOnly,

    /// <summary>Nothing beyond the registry value itself is known.</summary>
    Undecoded,
}

/// <summary>One graphics option from the Configuration Utility, with what is known of it.</summary>
/// <param name="Name">The game's own label, verbatim from <c>Start.exe</c>.</param>
/// <param name="Bit">Its bit in <c>options</c>, when identified.</param>
/// <param name="Support">Whether the page may offer a working toggle.</param>
public sealed record GameGraphicsOption(string Name, int? Bit, GameSettingSupport Support)
{
    public bool CanToggle => Support == GameSettingSupport.Writable;
}

/// <summary>One engine action as the page shows it.</summary>
/// <param name="Name">The engine's own name.</param>
/// <param name="Meaning">What it does, where that is known.</param>
/// <param name="OrdinalText">
/// The action's number, where proven. Empty rather than a guess: section 12's "action 134"
/// was withdrawn, and a wrong number here would read as a fact.
/// </param>
public sealed record GameEngineActionRow(string Name, string? Meaning, string OrdinalText);

/// <summary>
/// One action the engine exposes, from its own strings in the unpacked image.
/// </summary>
/// <param name="Name">The engine's name for it, e.g. <c>SKIP_ALL_INTRO_SCREENS</c>.</param>
/// <param name="Ordinal">Its numeric id, where one has been proven. Null otherwise.</param>
/// <param name="Meaning">What it does, where that has been established.</param>
public sealed record GameEngineAction(string Name, int? Ordinal, string? Meaning);

/// <summary>
/// The graphics toggles the game exposes, under the names the Configuration Utility
/// gives them. Each is an independent bit of the <c>options</c> value; they
/// are not a mode list and they do not imply one another.
/// </summary>
public sealed record GameGraphicsOptions(
    bool FullScreenAntiAliasing,
    bool DetailedShadows,
    bool HiResWater,
    bool EnableFog = false,
    bool Particles = false,
    bool HighQualityModels = false,
    bool EnableDistanceClipping = false)
{
    public static GameGraphicsOptions FromBits(int options) => new(
        FullScreenAntiAliasing: (options & GameSettingsVocabulary.OptionFullScreenAntiAliasing) != 0,
        DetailedShadows: (options & GameSettingsVocabulary.OptionDetailedShadows) != 0,
        HiResWater: (options & GameSettingsVocabulary.OptionHiResWater) != 0,
        EnableFog: (options & GameSettingsVocabulary.OptionEnableFog) != 0,
        Particles: (options & GameSettingsVocabulary.OptionParticles) != 0,
        HighQualityModels: (options & GameSettingsVocabulary.OptionHighQualityModels) != 0,
        EnableDistanceClipping: (options & GameSettingsVocabulary.OptionEnableDistanceClipping) != 0);

    /// <summary>This record as the game's seven-checkbox vocabulary, for the settings page.</summary>
    public IReadOnlyList<(GameGraphicsOption Option, bool IsOn)> AsVocabulary() =>
        GameSettingsVocabulary.GraphicsOptions
            .Select(o => (o, IsOn(o.Name)))
            .ToList();

    private bool IsOn(string name) => name switch
    {
        "Detailed Shadows" => DetailedShadows,
        "Enable hi-res water" => HiResWater,
        "full screen anti-aliasing" => FullScreenAntiAliasing,
        "Particles" => Particles,
        "High quality models" => HighQualityModels,
        "Enable fog" => EnableFog,
        "Enable distance clipping" => EnableDistanceClipping,
        _ => false,
    };
}

/// <summary>
/// The game's graphics vocabulary, decoded from values rather than guessed.
///
/// Every member here was measured on 2026-10-02 against the installed PC game by
/// driving the Configuration Utility and diffing the registry, restoring the key and
/// proving the restore by export hash after every change. The sources are
/// <c>HKCU\Software\Aspyr Media\PITFALL The Lost Expedition\Settings</c> and the
/// utility at <c>Start.exe</c>; see docs/GAME-RUNTIME.md.
/// </summary>
public static class GameSettingsVocabulary
{
    // options bits. Measured, not inferred: each was toggled in the game's own
    // utility and the resulting registry value diffed.
    public const int OptionDetailedShadows = 1 << 1;           // 0x02
    public const int OptionHiResWater = 1 << 4;                // 0x10
    public const int OptionFullScreenAntiAliasing = 1 << 5;    // 0x20

    // The three the launcher calls something this project had never heard of, each identified
    // by toggling the launcher's own checkbox, saving through the launcher, and diffing the
    // registry - the same method that gave the three above. See docs/GAME-RUNTIME.md.
    public const int OptionEnableDistanceClipping = 1 << 8;    // 0x100
    public const int OptionParticles = 1 << 2;                 // 0x04
    public const int OptionHighQualityModels = 1 << 3;         // 0x08
    public const int OptionEnableFog = 1 << 0;                 // 0x01

    /// <summary>
    /// Every checkbox the Configuration Utility's <c>Miscellaneous options</c> group
    /// offers, in the utility's own words. Six, not three - the three names below
    /// <c>High quality models</c> had never been identified from the outside.
    ///
    /// The labels come from <c>Start.exe</c>'s UTF-16 dialog strings, which are readable
    /// because the launcher is unpacked. Only the first three have identified bits, and
    /// <c>options=50</c> is <c>0b110010</c>, so all three unnamed options are off in the
    /// live install. Their bits are found by toggling one checkbox at a time in the
    /// launcher's own UI and diffing the registry; nothing here guesses.
    /// </summary>
    public static readonly IReadOnlyList<GameGraphicsOption> GraphicsOptions =
    [
        new("Detailed Shadows", OptionDetailedShadows, GameSettingSupport.Writable),
        new("Enable hi-res water", OptionHiResWater, GameSettingSupport.Writable),
        new("full screen anti-aliasing", OptionFullScreenAntiAliasing, GameSettingSupport.Writable),
        new("Particles", OptionParticles, GameSettingSupport.Writable),
        new("High quality models", OptionHighQualityModels, GameSettingSupport.Writable),
        new("Enable fog", OptionEnableFog, GameSettingSupport.Writable),
        new("Enable distance clipping", OptionEnableDistanceClipping, GameSettingSupport.Writable),
    ];

    /// <summary>
    /// Every checkbox on the launcher's Miscellaneous options page, all seven of them. This is
    /// not the six of 2026-10-02's earlier reading: a fourth of those - <c>Particles</c> - is on
    /// a second, non-default tab of the same dialog and was invisible to a resource-only scan
    /// because UIA reported it as not visible.
    /// </summary>
    public const int GraphicsOptionCount = 7;

    /// <summary>
    /// The control-binding slots: twenty keyboard values <c>k0_0..k0_19</c> and twenty
    /// gamepad values <c>gp0_0..gp0_19</c>. Slot 17 is unlabelled for both device tables;
    /// its keyboard value is preserved without assigning it an action meaning.
    ///
    /// The Configuration Utility is the only writer of these - the engine imports no write API
    /// at all (docs/GAME-RUNTIME.md) - and it builds the names at run time with the format
    /// strings <c>k%i_%i</c> and <c>gp%i_%i</c> (VAs 0x424b10 and 0x424b08), writing them
    /// from two 20-iteration loops at 0x4043ab and 0x4043f5. So the second number in the name
    /// is the slot, and the action labels come from GameInputBindings rather than from the name.
    /// </summary>
    public static IReadOnlyList<GameControlBinding> ControlBindings(bool gamepad)
    {
        IReadOnlyList<string?> labels = GameInputBindings.ActionLabelsFor(gamepad);
        return Enumerable.Range(0, BindingSlotCount).Select(i => new GameControlBinding(
            i,
            Label: labels[i],
            RegistryName: $"{(gamepad ? "gp" : "k")}0_{i}")).ToList();
    }

    /// <summary>Slots per device family, as shipped.</summary>
    public const int BindingSlotCount = 20;

    /// <summary>
    /// The actions the engine names in its own strings. These come from the unpacked
    /// module image, not from the launcher.
    ///
    /// <b>No ordinals are claimed.</b> Section 12 of docs/GAME-RUNTIME.md originally
    /// claimed records 76-135 between <c>NULL_CMD</c> and <c>END_OF_LIST</c>, and that was
    /// withdrawn: those two strings sit 28 bytes apart, which is one record, not sixty.
    /// What is established is that the names exist and are referenced; what is not is any
    /// numbering, so the mapping from a binding slot to an action is still open.
    /// </summary>
    public static readonly IReadOnlyList<GameEngineAction> EngineActions =
    [
        new("SKIP_ALL_INTRO_SCREENS", null, "Skips every intro screen - the one the user asked for"),
        new("SKIP_THIS_INTRO_SCREEN", null, "Skips the current intro screen"),
        new("SKIP_CINEMATIC", null, "Skips a cutscene"),
        new("ENABLE_CHEAT", null, "Enables cheat codes; deliberately not exposed as a toggle"),
        new("DISPLAY_LEGEND", null, null),
        new("DEBUG_MENU", null, null),
        new("DEBUG_PHYSICS", null, null),
        new("DEBUG_SCREEN_SHOT", null, null),
        new("TOGGLE_QUICK_ITEM0", null, "Cycle quick items"),
        new("TOGGLE_QUICK_ITEM1", null, "Cycle quick items"),
        new("TOGGLE_QUICK_ITEM2", null, "Cycle quick items"),
        new("TOGGLE_QUICK_ITEM3", null, "Cycle quick items"),
        new("STRIKE", null, "Matches the launcher's Strike label"),
        new("CROUCH", null, "Matches the launcher's Crouch label"),
        new("SNEAK", null, "Matches the launcher's Sneak label"),
        new("LOOK_AROUND", null, "Matches the launcher's Look label"),
        new("SUBMERGE", null, null),
        new("PAUSE", null, "Matches the launcher's Pause label"),
        new("SELECT", null, null),
        new("START_GAME", null, null),
        new("NAVIGATE_UP", null, "Matches Item Up"),
        new("NAVIGATE_DOWN", null, "Matches Item Down"),
        new("NAVIGATE_LEFT", null, "Matches Item Left"),
        new("NAVIGATE_RIGHT", null, "Matches Item Right"),
    ];

    /// <summary>
    /// The resolution table, indexed by the <c>resolution</c> value. Five entries, and
    /// five is all there is: <c>resolution=6</c> was tried and the utility still offered
    /// only these. A windowed mode or a custom size cannot come from this setting.
    /// </summary>
    public static readonly IReadOnlyList<GameResolution> Resolutions =
    [
        new GameResolution("Low (640 x 480)", 640, 480),
        new GameResolution("Medium (800 x 600)", 800, 600),
        new GameResolution("High (1024 x 768)", 1024, 768),
        new GameResolution("Very High (1280 x 1024)", 1280, 1024),
        new GameResolution("Extreme (1600 x 1200)", 1600, 1200),
    ];

    public static int KnownResolutionCount => Resolutions.Count;

    /// <summary>
    /// The far clip distance's own scale. This is not a graphics option - it is a separate
    /// registry value that the game's Configuration Utility shows as a Near/Far slider, and the
    /// slider's range is the authority. Measured 2026-10-02 by driving the slider and reading the
    /// registry: positions 1, 25, 75 and 100 each landed exactly, and the shipped install holds 50.
    /// </summary>
    public const int DistanceMinimum = 1;
    public const int DistanceMaximum = 100;

    /// <summary>Whether the value is currently doing anything.</summary>
    /// <param name="distance">The stored <c>distance</c> value.</param>
    /// <param name="options">The stored <c>options</c> word.</param>
    /// <returns>
    /// False when bit 8 is off. The launcher's slider still writes the value in that state, so
    /// this reports the game's behaviour rather than refusing the setting.
    /// </returns>
    public static bool DistanceIsActive(int distance, int options)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(distance);
        return (options & OptionEnableDistanceClipping) != 0;
    }

    /// <summary>
    /// Decodes a <c>resolution</c> value. An index the table does not cover is reported
    /// honestly as unknown rather than clamped or thrown, because the page's job is to
    /// show what the game actually holds.
    /// </summary>
    public static GameResolution DecodeResolution(int index, out bool known)
    {
        if (index >= 0 && index < Resolutions.Count)
        {
            known = true;
            return Resolutions[index];
        }

        known = false;
        return new GameResolution($"Unrecognised ({index})", 0, 0);
    }

    /// <summary>
    /// True when the value carries bits this design has not decoded. The page lists
    /// these rather than pretending the whole word is understood, and a future write
    /// would have to preserve them.
    /// </summary>
    public static int UndecodedBits(int options)
    {
        int mask = OptionEnableFog | OptionDetailedShadows | OptionParticles | OptionHighQualityModels |
                   OptionHiResWater | OptionFullScreenAntiAliasing | OptionEnableDistanceClipping;
        return options & ~mask;
    }
}
