namespace Gizmo86.Core.GameSettings;

/// <summary>
/// Which action each control-binding slot carries, and what the stored numbers mean.
/// </summary>
/// <remarks>
/// <para>
/// <b>Provenance, 2026-10-07.</b> The launcher's own <c>Player Controls</c> dialog does not
/// expose the slot names through <c>GetWindowText</c> - it draws each key itself - so the
/// action-to-slot table was settled by reading the key shown beside each row label and
/// matching it against the live registry, where all twenty keyboard values are distinct.
///
/// <para>
/// <b>The live registry is not the defaults file.</b> An earlier pass matched the user's
/// readings against
/// <c>artifacts/verification/registry-baseline-20261007-124723/revert-result-full.txt</c>,
/// which is the result of the launcher's own <i>Revert to Defaults</i> button. This install
/// has since been rebound: the defaults put W/S/A/D in slots 0-3 and the arrow keys in 4-7,
/// while the live values put the arrows in 0-3 and WASD in 4-7. Matching the defaults would
/// have placed toggle item at slot 9 and jump at slot 17; the live values place them at 18
/// and 8. Only the live table is what the dialog shows, so only the live table identifies a
/// row. See docs/RUNTIME-U04-BINDINGS.md.
///
/// <para>
/// The gamepad table is the same shape, because the user describes the dialog as two pages -
/// keyboard and gamepad - of the same two-column layout, one row per slot in the same order.
/// That is the launcher's own row layout rather than an inference from the values. A controller
/// has since been detected by Windows, but its assigned-button response has not been checked in
/// Pitfall; gamepad names here come from the DirectInput enumeration.
/// </para>
/// </remarks>
public static class GameInputBindings
{
    /// <summary>
    /// The action each slot carries, indexed by slot, for both devices. A null entry is a
    /// slot the dialog does not label: twenty slots, eighteen actions, two spare rows.
    /// </summary>
    public static IReadOnlyList<string?> ActionLabels { get; } =
    [
        "up",              // 0
        "down",            // 1
        "turn left",       // 2
        "turn right",      // 3
        "item up",         // 4
        "item down",       // 5
        "item left",       // 6
        "item right",      // 7
        "jump",            // 8
        "crouch",          // 9
        "strike",          // 10
        "run",             // 11
        "look",            // 12
        "sneak",           // 13
        "look left",       // 14
        "look right",      // 15
        "pause",           // 16
        null,              // 17 - unbound in this install
        "toggle item",     // 18
        null,              // 19 - zero, i.e. never assigned
    ];

    /// <summary>
    /// The value a slot holds when the row has no key at all. The launcher writes
    /// <c>0xFFFFFFFF</c> for this, which arrives from the registry as -1.
    /// </summary>
    public const int Unbound = -1;

    /// <summary>The value a slot holds before it has ever been assigned.</summary>
    public const int NeverAssigned = 0;

    /// <summary>
    /// The keyboard value the launcher ships for a slot, as <i>Revert to Defaults</i> writes
    /// it. This is not the live install's value - see the remarks above - but it is the one a
    /// fresh player starts from, so it is the vocabulary's default and not a guess.
    /// </summary>
    public static IReadOnlyList<int> KeyboardDefaults { get; } =
    [
        0x11, // up            W
        0x1F, // down          S
        0x1E, // turn left     A
        0x20, // turn right    D
        0xC8, // item up       Up arrow
        0xD0, // item down     Down arrow
        0xCB, // item left     Left arrow
        0xCD, // item right    Right arrow
        0x50, // jump          Numpad 2
        0x48, // crouch        Numpad 8
        0x4B, // strike        Numpad 4
        0x4D, // run           Numpad 6
        0x4F, // look          Numpad 1
        0x51, // sneak         Numpad 3
        0x47, // look left     Numpad 7
        0x49, // look right    Numpad 9
        0x01, // pause         Escape
        0x39, // unused        Space
        0x4C, // toggle item   Numpad 5
        0x00, // unused        none
    ];

    /// <summary>
    /// Names a keyboard slot value. These are DirectInput scan codes, the <c>DIK_*</c>
    /// constants the launcher stores, not virtual-key codes - the two disagree about the
    /// arrows and the numpad, so reading a registry value as a <c>VK_</c> would name the
    /// wrong key on half the table.
    /// </summary>
    /// <param name="value">The raw <c>k0_i</c> value.</param>
    public static string KeyboardKeyName(int value)
    {
        if (value == Unbound) return "unbound";
        if (value == NeverAssigned) return "not assigned";
        return DirectInputKeys.GetValueOrDefault(value) ?? $"Unrecognised ({value})";
    }

    /// <summary>Every keyboard scan code recognized by the game's configuration utility.</summary>
    public static IReadOnlyList<int> KnownKeyboardValues => DirectInputKeys.Keys.Order().ToArray();

    /// <summary>Whether a value can be assigned to a keyboard slot by Gizmo.</summary>
    public static bool IsSupportedKeyboardValue(int value) =>
        value is Unbound or NeverAssigned || DirectInputKeys.ContainsKey(value);

    /// <summary>
    /// Names a gamepad slot value. DirectInput numbers the buttons 0-19 on a single pad with
    /// up to four axes, and the layout below is that enumeration. The face-button names follow
    /// the usual lettering; the connected pad has been detected, but an in-game response check
    /// has not yet confirmed how this particular device is interpreted by Pitfall.
    /// </summary>
    /// <param name="value">The raw <c>gp0_i</c> value.</param>
    public static string GamepadButtonName(int value)
    {
        if (value == Unbound) return "unbound";

        // A zero read from existing settings is ambiguous: it can name DirectInput button 0
        // (A), or be the launcher's empty marker. Keep that ambiguity visible until the user
        // changes the binding and confirms the resulting action in game.
        if (value == NeverAssigned) return "0 (A button, or unassigned)";
        return DirectInputButtons.GetValueOrDefault(value) ?? $"Unrecognised ({value})";
    }

    /// <summary>Whether a gamepad slot can be assigned one of the game's known DirectInput values.</summary>
    public static bool IsSupportedGamepadValue(int value) =>
        value == Unbound || DirectInputButtons.ContainsKey(value);

    /// <summary>Returns the loaded values for labelled slots, keyed by zero-based slot number.</summary>
    public static IReadOnlyDictionary<int, int> LabelledSlotValues(IReadOnlyList<int> values) =>
        Enumerable.Range(0, Math.Min(values.Count, GameSettingsVocabulary.BindingSlotCount))
            .Where(slot => ActionLabels[slot] is not null)
            .ToDictionary(slot => slot, slot => values[slot]);

    /// <summary>Validates sparse slot edits and merges them into a complete current binding table.</summary>
    public static bool TryMergeSparseBindings(IReadOnlyList<int> current,
        IReadOnlyDictionary<int, int> edits, bool gamepad, out int[] merged, out string? error)
    {
        merged = current.ToArray();
        error = null;
        if (current.Count != GameSettingsVocabulary.BindingSlotCount)
        {
            error = $"The current {(gamepad ? "gamepad" : "keyboard")} binding table must contain twenty slots.";
            return false;
        }

        foreach ((int slot, int value) in edits)
        {
            if (slot < 0 || slot >= GameSettingsVocabulary.BindingSlotCount)
            {
                error = $"Binding slot {slot} is outside the supported range 0–19.";
                return false;
            }
            if (ActionLabels[slot] is null)
            {
                error = $"Binding slot {slot} is unlabelled and cannot be changed.";
                return false;
            }
            bool supported = gamepad ? IsSupportedGamepadValue(value) : IsSupportedKeyboardValue(value);
            if (!supported)
            {
                string name = gamepad ? GamepadButtonName(value) : KeyboardKeyName(value);
                error = $"{name} is not a supported {(gamepad ? "gamepad button" : "keyboard key")} for slot {slot}.";
                return false;
            }
            merged[slot] = value;
        }

        if (!gamepad)
        {
            var duplicate = merged.Select((value, slot) => (value, slot))
                .Where(x => ActionLabels[x.slot] is not null && x.value is not (Unbound or NeverAssigned))
                .GroupBy(x => x.value)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicate is not null)
            {
                error = $"{KeyboardKeyName(duplicate.Key)} is assigned to more than one action.";
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// One line for the settings page: the action, its key or button, and the registry name it
    /// lives in. An unlabelled slot says so rather than being dropped, because a slot the game
    /// still writes is not the same thing as a slot that does not exist.
    /// </summary>
    /// <param name="binding">The slot and its action name.</param>
    /// <param name="value">The raw value the game currently holds.</param>
    /// <param name="gamepad">True for the gamepad page, false for the keyboard page.</param>
    public static string Describe(GameControlBinding binding, int value, bool gamepad)
    {
        string key = gamepad ? GamepadButtonName(value) : KeyboardKeyName(value);
        return binding.Label is null
            ? $"unlabelled slot: {key} ({binding.RegistryName})"
            : $"{binding.Label}: {key} ({binding.RegistryName})";
    }

    private static readonly Dictionary<int, string> DirectInputKeys = new()
    {
        [0x01] = "Escape",
        [0x02] = "1", [0x03] = "2", [0x04] = "3", [0x05] = "4", [0x06] = "5",
        [0x07] = "6", [0x08] = "7", [0x09] = "8", [0x0A] = "9", [0x0B] = "0",
        [0x0C] = "-", [0x0D] = "=", [0x0E] = "Backspace", [0x0F] = "Tab",
        [0x10] = "Q", [0x11] = "W", [0x12] = "E", [0x13] = "R", [0x14] = "T",
        [0x15] = "Y", [0x16] = "U", [0x17] = "I", [0x18] = "O", [0x19] = "P",
        [0x1A] = "[", [0x1B] = "]", [0x1C] = "Return",
        [0x1D] = "Left Ctrl", [0x1E] = "A", [0x1F] = "S", [0x20] = "D", [0x21] = "F",
        [0x22] = "G", [0x23] = "H", [0x24] = "J", [0x25] = "K", [0x26] = "L",
        [0x27] = ";", [0x28] = "'", [0x29] = "`",
        [0x2A] = "Left Shift", [0x2B] = "\\",
        [0x2C] = "Z", [0x2D] = "X", [0x2E] = "C", [0x2F] = "V", [0x30] = "B",
        [0x31] = "N", [0x32] = "M", [0x33] = ",", [0x34] = ".", [0x35] = "/",
        [0x36] = "Right Shift", [0x37] = "Numpad *", [0x38] = "Left Alt",
        [0x39] = "Space", [0x3A] = "Caps Lock",
        [0x3B] = "F1", [0x3C] = "F2", [0x3D] = "F3", [0x3E] = "F4", [0x3F] = "F5",
        [0x40] = "F6", [0x41] = "F7", [0x42] = "F8", [0x43] = "F9", [0x44] = "F10",
        [0x45] = "Num Lock", [0x46] = "Scroll Lock",
        [0x47] = "Numpad 7", [0x48] = "Numpad 8", [0x49] = "Numpad 9",
        [0x4A] = "Numpad -", [0x4B] = "Numpad 4", [0x4C] = "Numpad 5", [0x4D] = "Numpad 6",
        [0x4E] = "Numpad +", [0x4F] = "Numpad 1", [0x50] = "Numpad 2", [0x51] = "Numpad 3",
        [0x52] = "Numpad 0", [0x53] = "Numpad .",
        [0x57] = "F11", [0x58] = "F12",
        [0xC5] = "Pause",
        [0xC7] = "Home", [0xC8] = "Up", [0xC9] = "Page Up",
        [0xCB] = "Left", [0xCD] = "Right",
        [0xCF] = "End", [0xD0] = "Down", [0xD1] = "Page Down",
        [0xD2] = "Insert", [0xD3] = "Delete",
    };

    private static readonly Dictionary<int, string> DirectInputButtons = new()
    {
        [0] = "A", [1] = "B", [2] = "X", [3] = "Y",
        [4] = "Left shoulder", [5] = "Right shoulder",
        [6] = "Left trigger", [7] = "Right trigger",
        [8] = "Back", [9] = "Start",
        [10] = "Left thumb", [11] = "Right thumb",
        [12] = "D-pad up", [13] = "D-pad down", [14] = "D-pad left", [15] = "D-pad right",
        [16] = "Start (secondary)", [17] = "Back (secondary)",
        [18] = "Left thumb (pressed)", [19] = "Right thumb (pressed)",
    };
}
