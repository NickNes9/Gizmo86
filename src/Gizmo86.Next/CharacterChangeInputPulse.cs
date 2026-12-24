using System.Runtime.InteropServices;
using System.Windows.Forms;

/// <summary>Result of the deliberately short gameplay-input tap used after a character swap.</summary>
internal enum CharacterChangePulseResult
{
    Sent,
    InvalidTarget,
    NotInGameplay,
    GameNotForeground,
    MovementKeyAlreadyHeld,
    KeyDownRejected,
    KeyUpRejected,
    WaitFailed
}

internal interface ICharacterChangePulseTransport
{
    bool IsTargetForeground(int processId);
    bool IsKeyDown(ushort virtualKey);
    bool SendKey(ushort virtualKey, bool down);
    Task WaitAsync(TimeSpan duration);
}

/// <summary>
/// Sends one bounded up-movement tap after a successful character swap. The transport seam
/// keeps the safety decisions deterministic in tests and makes the Win32 side effects explicit.
/// </summary>
internal sealed class CharacterChangeInputPulse(ICharacterChangePulseTransport transport)
{
    public static readonly TimeSpan KeyDownDuration = TimeSpan.FromMilliseconds(20);

    public async Task<CharacterChangePulseResult> TrySendAsync(
        int processId, ushort virtualKey, bool gameplayReady)
    {
        if (processId <= 0 || virtualKey == 0) return CharacterChangePulseResult.InvalidTarget;
        if (!gameplayReady) return CharacterChangePulseResult.NotInGameplay;
        if (!transport.IsTargetForeground(processId)) return CharacterChangePulseResult.GameNotForeground;
        if (transport.IsKeyDown(virtualKey)) return CharacterChangePulseResult.MovementKeyAlreadyHeld;
        if (!transport.SendKey(virtualKey, down: true)) return CharacterChangePulseResult.KeyDownRejected;

        bool released = false;
        bool waitSucceeded = true;
        try
        {
            await transport.WaitAsync(KeyDownDuration).ConfigureAwait(false);
        }
        catch
        {
            waitSucceeded = false;
        }
        finally
        {
            // Always enqueue key-up after an accepted key-down, even if the wait fails.
            released = transport.SendKey(virtualKey, down: false);
        }

        if (!released) return CharacterChangePulseResult.KeyUpRejected;
        return waitSucceeded ? CharacterChangePulseResult.Sent : CharacterChangePulseResult.WaitFailed;
    }
}

internal sealed class WindowsCharacterChangePulseTransport : ICharacterChangePulseTransport
{
    const uint InputKeyboard = 1;
    const uint KeyUpFlag = 0x0002;
    const short AsyncKeyDownMask = unchecked((short)0x8000);

    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public nuint ExtraInfo;
    }

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint inputCount, [In] Input[] inputs, int inputSize);

    public bool IsTargetForeground(int processId)
    {
        IntPtr foreground = GetForegroundWindow();
        return foreground != IntPtr.Zero &&
            GetWindowThreadProcessId(foreground, out uint foregroundProcessId) != 0 &&
            foregroundProcessId == (uint)processId;
    }

    public bool IsKeyDown(ushort virtualKey) =>
        (GetAsyncKeyState(virtualKey) & AsyncKeyDownMask) != 0;

    public bool SendKey(ushort virtualKey, bool down)
    {
        var input = new Input
        {
            Type = InputKeyboard,
            Data = new InputUnion
            {
                Keyboard = new KeyboardInput
                {
                    VirtualKey = virtualKey,
                    Flags = down ? 0 : KeyUpFlag
                }
            }
        };
        return SendInput(1, [input], Marshal.SizeOf<Input>()) == 1;
    }

    public Task WaitAsync(TimeSpan duration) => Task.Delay(duration);

    public static ushort? TryGetVirtualKey(int directInputCode)
    {
        string name = Gizmo86.Core.GameSettings.GameInputBindings.KeyboardKeyName(directInputCode);
        if (Enum.TryParse(name.Replace(" ", "", StringComparison.Ordinal), ignoreCase: true,
                out Keys key) && key is not Keys.None)
        {
            int value = (int)(key & Keys.KeyCode);
            return value is > 0 and <= ushort.MaxValue ? (ushort)value : null;
        }

        return name switch
        {
            "Page Up" => 0x21,
            "Page Down" => 0x22,
            "Left Ctrl" => 0xA2,
            "Right Ctrl" => 0xA3,
            "Left Shift" => 0xA0,
            "Right Shift" => 0xA1,
            "Left Alt" => 0xA4,
            "Right Alt" => 0xA5,
            _ => null
        };
    }
}
