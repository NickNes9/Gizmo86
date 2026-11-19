namespace Gizmo86.Core.GameSettings;

/// <summary>
/// One reading of the game's settings. Immutable, and a snapshot of one moment: it is
/// not live, and nothing writes it back.
/// </summary>
/// <param name="ResolutionIndex">The raw <c>resolution</c> value.</param>
/// <param name="Resolution">What that index means, which is unknown if the index is not in the table.</param>
/// <param name="ResolutionIsKnown">False when the index is outside the measured table.</param>
/// <param name="Options">The raw <c>options</c> word, kept so undecoded bits stay visible.</param>
/// <param name="Graphics">The three toggles this design has decoded.</param>
/// <param name="UndecodedOptionBits">Bits of <paramref name="Options"/> with no decoded meaning.</param>
/// <param name="Distance">The raw <c>distance</c> value, undecoded and presented as such.</param>
/// <param name="KeyboardBindings">
/// Raw <c>k0_0..k0_19</c> values - DirectInput scan codes. Which action each slot carries is
/// in <see cref="GameInputBindings"/>.
/// </param>
/// <param name="GamepadBindings">
/// Raw <c>gp0_0..gp0_19</c> values, on the same row layout. These codes can represent gamepad
/// inputs; do not assume each value is a physical button number.
/// </param>
/// <param name="GamepadDevice">The raw <c>pad0</c> selected DirectInput device name.</param>
public sealed record GameSettingsSnapshot(
    int ResolutionIndex,
    GameResolution Resolution,
    bool ResolutionIsKnown,
    int Options,
    GameGraphicsOptions Graphics,
    int UndecodedOptionBits,
    int Distance,
    IReadOnlyList<int> KeyboardBindings,
    IReadOnlyList<int> GamepadBindings,
    string GamepadDevice = "")
{
    public bool HasUndecodedOptionBits => UndecodedOptionBits != 0;
}

/// <summary>
/// The outcome of reading the settings. Reading can fail for reasons a user needs to
/// be told about in words — the platform does not support it, the game has never been
/// run, the key is missing — so failure is a value rather than an exception.
/// </summary>
public sealed record GameSettingsRead(bool IsSupported, string Reason, GameSettingsSnapshot? Snapshot)
{
    public static GameSettingsRead Success(GameSettingsSnapshot snapshot) =>
        new(true, "Read from the game's settings.", snapshot);

    public static GameSettingsRead Unsupported(string reason) =>
        new(false, reason, null);

    public static GameSettingsRead Failed(string reason) =>
        new(false, reason, null);
}

/// <summary>
/// Reads the game's graphics settings.
/// </summary>
/// <remarks>
/// Read-only, deliberately and in full. There is no Write, no snapshot and no restore
/// on this interface: a member with no caller is exactly what DependencyHygieneTests
/// exists to prevent, and the reason StbImageSharp was removed from this repository.
/// The write seam arrives in the same change as the code that writes.
/// </remarks>
public interface IGameSettingsStore
{
    GameSettingsRead Read();
}
