namespace Gizmo86.Core.GameSettings;

/// <summary>
/// Which action each control-binding slot carries, and what the stored numbers mean.
/// </summary>
/// <remarks>
/// <para>
/// <b>Provenance, 2026-10-07 and 2026-10-21.</b> The launcher's own <c>Player Controls</c>
/// dialog does not expose the slot names through <c>GetWindowText</c> - it draws each key
/// itself - so the action-to-slot table was settled by reading the displayed rows and
/// matching them against registry values.
///
/// <para>
/// The live registry can differ from defaults. A 2026-10-07 capture recorded a rebound table,
/// but a read-only capture on 2026-10-21 matches the user's current keyboard screenshot and the
/// launcher's defaults: W/S/A/D in slots 0-3, arrow keys in 4-7, jump in 8, and toggle item in
/// 18. Keep the historical capture distinct from the current table; see
/// docs/RUNTIME-U04-BINDINGS.md.
///
/// <para>
/// The gamepad table has the same action rows. Its stored values combine a no-input marker,
/// game-axis identifiers, and button identifiers. The configuration screenshot and saved gp0_*
/// values cross-check this encoding.
/// </para>
/// </remarks>
public static class GameInputBindings
{
    /// <summary>
    /// The game's player actions for the gamepad table. A null entry is a slot the
    /// configuration dialog does not label. Gamepad slot 17 remains
    /// unlabelled. The user confirmed that keyboard slot 17's Space binding triggers Menu Back,
    /// so the keyboard table exposes it as an editable action.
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
        null,              // 17 - keyboard-specific Menu Back; gamepad slot is unlabeled
        "toggle item",     // 18
        null,              // 19 - zero, i.e. never assigned
    ];

    /// <summary>Keyboard action labels, including the user-confirmed Menu Back slot.</summary>
    public static IReadOnlyList<string?> KeyboardActionLabels { get; } =
        ActionLabels.Select((label, slot) => slot == 17 ? "menu back" : label).ToArray();

    /// <summary>Returns labels for one device table; gamepad slot 17 remains unidentified.</summary>
    public static IReadOnlyList<string?> ActionLabelsFor(bool gamepad) =>
        gamepad ? ActionLabels : KeyboardActionLabels;

    /// <summary>
    /// The value a slot holds when the row has no key at all. The launcher writes
    /// <c>0xFFFFFFFF</c> for this, which arrives from the registry as -1.
    /// </summary>
    public const int Unbound = -1;

    /// <summary>The value a slot holds before it has ever been assigned.</summary>
    public const int NeverAssigned = 0;

    /// <summary>Gamepad binding code 0 means the launcher's visible "(none)" choice.</summary>
    public const int GamepadNone = 0;

    /// <summary>Gamepad axis codes are the launcher's listed axes, in this exact order.</summary>
    public static IReadOnlyList<string> GamepadAxisNames { get; } =
        ["LX", "LY", "LZ", "PVX", "PVY", "RX", "RY", "RZ", "S1", "S2"];

    public const int GamepadAxisCodeFirst = 1;
    public const int GamepadAxisCodeLast = 10;
    public const int GamepadButtonCodeFirst = 11;
    public const int GamepadButtonCodeLast = 30;

    /// <summary>
    /// Gizmo's keyboard defaults based on the launcher's shipped layout, with Menu Back
    /// deliberately unbound so Space can be used for gameplay without triggering menu Back.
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
        Unbound, // menu back   deliberately unbound so Space remains available for gameplay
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

    /// <summary>Converts a Win32 virtual key and MapVirtualKeyW result to the DirectInput code the game stores.</summary>
    /// <remarks>
    /// MapVirtualKeyW can return the same base scan code for an extended navigation key and
    /// its numpad counterpart (for example VK_UP and VK_NUMPAD8 both return 0x48). Preserve
    /// the navigation-key identity before adding the DirectInput extended-key bit.
    /// </remarks>
    public static int KeyboardScanCodeFromVirtualKey(int virtualKey, uint mappedScanCode)
    {
        int known = virtualKey switch
        {
            0x1B => 0x01, // VK_ESCAPE
            0x20 => 0x39, // VK_SPACE
            0x0D => 0x1C, // VK_RETURN
            0x13 => 0xC5, // VK_PAUSE (the Pause/Break key has a special DIK code)
            0x21 => 0xC9, // VK_PRIOR / Page Up
            0x22 => 0xD1, // VK_NEXT / Page Down
            0x23 => 0xCF, // VK_END
            0x24 => 0xC7, // VK_HOME
            0x25 => 0xCB, // VK_LEFT
            0x26 => 0xC8, // VK_UP
            0x27 => 0xCD, // VK_RIGHT
            0x28 => 0xD0, // VK_DOWN
            0x2D => 0xD2, // VK_INSERT
            0x2E => 0xD3, // VK_DELETE
            _ => -1,
        };
        if (known >= 0) return known;
        if (mappedScanCode == 0) return NeverAssigned;

        int scanCode = (int)(mappedScanCode & 0xFF);
        return scanCode | ((mappedScanCode & 0xFF00) == 0xE000 ? 0x80 : 0);
    }

    /// <summary>Every keyboard scan code recognized by the game's configuration utility.</summary>
    public static IReadOnlyList<int> KnownKeyboardValues => DirectInputKeys.Keys.Order().ToArray();

    /// <summary>Whether a value can be assigned to a keyboard slot by Gizmo.</summary>
    public static bool IsSupportedKeyboardValue(int value) =>
        value is Unbound or NeverAssigned || DirectInputKeys.ContainsKey(value);

    /// <summary>
    /// Names a gamepad input code as the game Configuration Utility displays it.
    /// </summary>
    /// <param name="value">The raw <c>gp0_i</c> value.</param>
    public static string GamepadInputName(int value)
    {
        if (value == Unbound) return "unbound";
        if (value == GamepadNone) return "(none)";
        if (value is >= GamepadAxisCodeFirst and <= GamepadAxisCodeLast)
            return $"Axis {GamepadAxisNames[value - GamepadAxisCodeFirst]}";
        if (value is >= GamepadButtonCodeFirst and <= GamepadButtonCodeLast)
            return $"Button {value - GamepadButtonCodeFirst + 1}";
        return $"Unrecognised ({value})";
    }

    /// <summary>Whether a gamepad slot can be assigned a known axis, button, none, or unbound value.</summary>
    public static bool IsSupportedGamepadValue(int value) =>
        value == Unbound || value is >= GamepadNone and <= GamepadButtonCodeLast;

    /// <summary>Returns the game's stored code for one listed gamepad axis, or null if unknown.</summary>
    public static int? GamepadAxisCode(string axisName)
    {
        for (int index = 0; index < GamepadAxisNames.Count; index++)
            if (string.Equals(GamepadAxisNames[index], axisName, StringComparison.OrdinalIgnoreCase))
                return GamepadAxisCodeFirst + index;
        return null;
    }

    /// <summary>Names the sign of an axis input in player terms rather than raw numeric polarity.</summary>
    public static string GamepadAxisDirectionName(string axisName, bool negative) => axisName.ToUpperInvariant() switch
    {
        "LX" or "PVX" => negative ? "Left" : "Right",
        "LY" or "PVY" => negative ? "Up" : "Down",
        _ => negative ? "Negative" : "Positive",
    };

    /// <summary>Returns the loaded values for labelled slots, keyed by zero-based slot number.</summary>
    public static IReadOnlyDictionary<int, int> LabelledSlotValues(IReadOnlyList<int> values, bool gamepad = false) =>
        Enumerable.Range(0, Math.Min(values.Count, GameSettingsVocabulary.BindingSlotCount))
            .Where(slot => ActionLabelsFor(gamepad)[slot] is not null)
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

        IReadOnlyList<string?> labels = ActionLabelsFor(gamepad);
        foreach ((int slot, int value) in edits)
        {
            if (slot < 0 || slot >= GameSettingsVocabulary.BindingSlotCount)
            {
                error = $"Binding slot {slot} is outside the supported range 0–19.";
                return false;
            }
            if (labels[slot] is null)
            {
                error = $"Binding slot {slot} is unlabelled and cannot be changed.";
                return false;
            }
            bool supported = gamepad ? IsSupportedGamepadValue(value) : IsSupportedKeyboardValue(value);
            if (!supported)
            {
                string name = gamepad ? GamepadInputName(value) : KeyboardKeyName(value);
                error = $"{name} is not a supported {(gamepad ? "gamepad input" : "keyboard key")} for slot {slot}.";
                return false;
            }
            merged[slot] = value;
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
        string key = gamepad ? GamepadInputName(value) : KeyboardKeyName(value);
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
        [0x1A] = "[", [0x1B] = "]", [0x1C] = "Enter",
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

}
