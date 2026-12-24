using System.Runtime.InteropServices;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Desktop;

/// <summary>
/// Reads DirectInput buttons, stick axes, and POV directions, then maps them into the
/// axis/button codes used by Pitfall's GP binding table.
/// </summary>
internal static class DirectInputGamepadCapture
{
    private const uint DirectInputVersion = 0x0800;
    private const uint GameControllerClass = 4; // DI8DEVCLASS_GAMECTRL
    private const uint AttachedOnly = 1;        // DIEDFL_ATTACHEDONLY
    private const uint ButtonType = 0x0C;       // DIDFT_BUTTON
    private const uint AxisType = 0x03;         // DIDFT_AXIS
    private const uint PovType = 0x10;          // DIDFT_POV
    private const uint InputObjectTypes = ButtonType | AxisType | PovType;
    // Microsoft documents 0..0xFFFF as DirectInput's normal absolute-axis range.
    private const int DefaultAxisMinimum = 0;
    private const int DefaultAxisMaximum = ushort.MaxValue;
    private const uint CooperativeLevel = 0x0A; // DISCL_BACKGROUND | DISCL_NONEXCLUSIVE
    private const int InputLost = unchecked((int)0x8007001E);
    private const int NotAcquired = unchecked((int)0x8007000C);
    private const int RpcChangedMode = unchecked((int)0x80010106);
    private static readonly Guid DirectInput8InterfaceId =
        new("BF798031-483A-4DA2-AA99-5D64ED369700");
    // DIPROP_* values use MAKEDIPROP: special pointer-valued REFGUIDs,
    // not memory containing a GUID with Data1=4. See the SDK dinput.h.
    private static readonly IntPtr RangePropertyId = new(4); // DIPROP_RANGE

    /// <summary>
    /// Continuously reads every DirectInput button, axis, and POV hat exposed by a device.
    /// The readout is diagnostic; gamepad action assignments are staged separately.
    /// </summary>
    internal static void MonitorInputs(Guid deviceGuid, IntPtr windowHandle,
        Action<IReadOnlyList<DirectInputGamepadInput>> onLayout,
        Action<IReadOnlyList<DirectInputGamepadInputReading>> onReadings,
        CancellationToken cancellationToken,
        Func<IReadOnlyList<DirectInputGamepadInputReading>, bool>? stopWhen = null,
        double deadzone = 0.20)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("DirectInput capture is available on Windows only.");
        if (deviceGuid == Guid.Empty) throw new ArgumentException("Select a detected controller first.", nameof(deviceGuid));
        if (windowHandle == IntPtr.Zero) throw new InvalidOperationException("The Gizmo window is not ready for controller capture.");

        int initializeResult = CoInitializeEx(IntPtr.Zero, 0);
        bool shouldUninitialize = initializeResult is 0 or 1;
        if (initializeResult < 0 && initializeResult != RpcChangedMode)
            Marshal.ThrowExceptionForHR(initializeResult);

        IDirectInput8W? directInput = null;
        IDirectInputDevice8W? device = null;
        IntPtr objectData = IntPtr.Zero;
        IntPtr objectGuids = IntPtr.Zero;
        IntPtr stateBuffer = IntPtr.Zero;
        bool acquired = false;
        try
        {
            Guid interfaceId = DirectInput8InterfaceId;
            int result = DirectInput8Create(Marshal.GetHINSTANCE(typeof(DirectInputGamepadCapture).Module),
                DirectInputVersion, ref interfaceId, out directInput, IntPtr.Zero);
            Marshal.ThrowExceptionForHR(result);

            Guid requestedDevice = deviceGuid;
            result = directInput.CreateDevice(ref requestedDevice, out device, IntPtr.Zero);
            Marshal.ThrowExceptionForHR(result);

            var enumerated = new List<EnumeratedInput>();
            EnumObjectsCallback callback = (IntPtr objectPointer, IntPtr _) =>
            {
                DeviceObjectInstance instance = Marshal.PtrToStructure<DeviceObjectInstance>(objectPointer);
                uint type = instance.Type;
                uint category = type & 0x1F;
                bool isButton = (category & ButtonType) != 0;
                bool isAxis = (category & AxisType) != 0;
                bool isPov = (category & PovType) != 0;
                if (!isButton && !isAxis && !isPov) return true;

                string name = instance.Name?.TrimEnd('\0').Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name))
                    name = isButton ? "Button" : isAxis ? "Axis" : "D-pad";
                int instanceNumber = (int)((type & 0x00FFFF00) >> 8);
                string kind = isButton ? "Button" : isAxis ? "Axis" : "D-pad";
                enumerated.Add(new(type, instance.ObjectGuid, instanceNumber, kind, name));
                return true;
            };
            result = device.EnumObjects(Marshal.GetFunctionPointerForDelegate(callback), IntPtr.Zero, InputObjectTypes);
            Marshal.ThrowExceptionForHR(result);
            GC.KeepAlive(callback);

            EnumeratedInput[] controls = enumerated
                .DistinctBy(input => (input.Type & 0x00FFFF1F, input.InstanceNumber))
                .OrderBy(input => input.Kind == "Axis" ? 0 : input.Kind == "D-pad" ? 1 : 2)
                .ThenBy(input => input.InstanceNumber).ToArray();
            if (controls.Length == 0)
                throw new InvalidOperationException("This DirectInput controller exposes no buttons, axes, or D-pad controls.");

            int objectSize = Marshal.SizeOf<DeviceObjectDataFormat>();
            objectData = Marshal.AllocHGlobal(checked(objectSize * controls.Length));
            objectGuids = Marshal.AllocHGlobal(checked(Marshal.SizeOf<Guid>() * controls.Length));
            var layout = new DirectInputGamepadInput[controls.Length];
            int dataSize = 0;
            for (int index = 0; index < controls.Length; index++)
            {
                EnumeratedInput input = controls[index];
                bool isButton = input.Kind == "Button";
                dataSize = isButton ? dataSize : (dataSize + 3) & ~3;
                int controlOffset = dataSize;
                dataSize = checked(dataSize + (isButton ? 1 : sizeof(int)));

                IntPtr guidPointer = IntPtr.Add(objectGuids, index * Marshal.SizeOf<Guid>());
                Marshal.StructureToPtr(input.ObjectGuid, guidPointer, false);
                var formatObject = new DeviceObjectDataFormat
                {
                    ObjectGuid = guidPointer,
                    Offset = (uint)controlOffset,
                    Type = input.Type & 0x00FFFF1F,
                    Flags = 0,
                };
                Marshal.StructureToPtr(formatObject, IntPtr.Add(objectData, index * objectSize), false);
                input.Offset = controlOffset;
                int? code = input.Kind == "Axis" ? GameInputBindings.GamepadAxisCode(input.AxisLabel)
                    : input.Kind == "Button" && input.InstanceNumber is >= 0 and < 20
                        ? GameInputBindings.GamepadButtonCodeFirst + input.InstanceNumber : null;
                layout[index] = new(input.Key, input.Kind, input.DisplayName, code);
            }
            dataSize = (dataSize + 3) & ~3;

            var format = new DeviceDataFormat
            {
                Size = (uint)Marshal.SizeOf<DeviceDataFormat>(),
                ObjectSize = (uint)objectSize,
                Flags = 0,
                DataSize = (uint)dataSize,
                ObjectCount = (uint)controls.Length,
                Objects = objectData,
            };
            result = device.SetCooperativeLevel(windowHandle, CooperativeLevel);
            Marshal.ThrowExceptionForHR(result);
            result = device.SetDataFormat(ref format);
            Marshal.ThrowExceptionForHR(result);
            foreach (EnumeratedInput input in controls.Where(input => input.Kind == "Axis"))
                input.AxisRange = TryGetAxisRange(device, (uint)input.Offset);
            result = device.Acquire();
            Marshal.ThrowExceptionForHR(result);
            acquired = true;
            stateBuffer = Marshal.AllocHGlobal(dataSize);
            var state = new byte[dataSize];
            ReadControllerState(device, stateBuffer, state, cancellationToken);
            var axisCenters = controls.Where(input => input.Kind == "Axis")
                .ToDictionary(input => input.Offset, input => input.AxisRange is { } range
                    ? (int)Math.Round(range.Minimum + (range.Maximum - (double)range.Minimum) / 2.0)
                    : (DefaultAxisMinimum + DefaultAxisMaximum) / 2);
            onLayout(layout);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReadControllerState(device, stateBuffer, state, cancellationToken);
                var readings = new DirectInputGamepadInputReading[controls.Length];
                for (int index = 0; index < controls.Length; index++)
                {
                    EnumeratedInput input = controls[index];
                    DirectInputGamepadInputReading reading = input.Kind switch
                    {
                        "Button" => CreateButtonReading(input, (state[input.Offset] & 0x80) != 0),
                        "D-pad" => CreatePovReading(input, Marshal.ReadInt32(stateBuffer, input.Offset)),
                        "Axis" => CreateAxisReading(input, Marshal.ReadInt32(stateBuffer, input.Offset),
                            axisCenters[input.Offset], deadzone),
                        _ => new(input.Key, "—", false, null),
                    };
                    readings[index] = reading;
                }
                onReadings(readings);
                if (stopWhen?.Invoke(readings) == true) return;
                cancellationToken.WaitHandle.WaitOne(70);
            }
        }
        finally
        {
            if (acquired && device is not null) _ = device.Unacquire();
            if (stateBuffer != IntPtr.Zero) Marshal.FreeHGlobal(stateBuffer);
            if (objectData != IntPtr.Zero) Marshal.FreeHGlobal(objectData);
            if (objectGuids != IntPtr.Zero) Marshal.FreeHGlobal(objectGuids);
            if (device is not null && Marshal.IsComObject(device)) Marshal.FinalReleaseComObject(device);
            if (directInput is not null && Marshal.IsComObject(directInput)) Marshal.FinalReleaseComObject(directInput);
            if (shouldUninitialize) CoUninitialize();
        }
    }

    private static AxisRange? TryGetAxisRange(IDirectInputDevice8W device, uint dataOffset)
    {
        var range = new DevicePropertyRange
        {
            Header = new DevicePropertyHeader
            {
                Size = (uint)Marshal.SizeOf<DevicePropertyRange>(),
                HeaderSize = (uint)Marshal.SizeOf<DevicePropertyHeader>(),
                Object = dataOffset,
                How = 1, // DIPH_BYOFFSET
            },
        };
        IntPtr pointer = Marshal.AllocHGlobal(Marshal.SizeOf<DevicePropertyRange>());
        try
        {
            Marshal.StructureToPtr(range, pointer, false);
            int result = device.GetProperty(RangePropertyId, pointer);
            if (result < 0) return null;
            range = Marshal.PtrToStructure<DevicePropertyRange>(pointer);
            return range.Maximum > range.Minimum ? new(range.Minimum, range.Maximum) : null;
        }
        finally { Marshal.FreeHGlobal(pointer); }
    }

    private static string FormatAxis(int value, AxisRange? range, int center, string axisLabel, bool active)
    {
        if (range is not { } limits)
        {
            long delta = (long)value - center;
            string direction = active ? AxisDirection(axisLabel, delta < 0) : "Center";
            return $"{direction} (Δ {delta:+#;-#;0}; raw {value:N0})";
        }

        double normalized = ((double)value - limits.Minimum) / (limits.Maximum - (double)limits.Minimum) * 2.0 - 1.0;
        string rangeDirection = active ? AxisDirection(axisLabel, value < center) : "Center";
        return $"{rangeDirection} ({normalized:+0.00;-0.00;0.00}; {value:N0})";
    }

    private static DirectInputGamepadInputReading CreateButtonReading(EnumeratedInput input, bool pressed)
    {
        int? code = input.InstanceNumber is >= 0 and < 20
            ? GameInputBindings.GamepadButtonCodeFirst + input.InstanceNumber
            : null;
        string value = pressed ? "Pressed" : "Released";
        if (pressed && code is int gameCode) value += $" · {GameInputBindings.GamepadInputName(gameCode)}";
        return new(input.Key, value, pressed, code);
    }

    private static DirectInputGamepadInputReading CreateAxisReading(EnumeratedInput input, int value, int center, double deadzone)
    {
        long delta = (long)value - center;
        double halfRange = input.AxisRange is { } range
            ? (range.Maximum - (double)range.Minimum) / 2.0
            : (DefaultAxisMaximum - (double)DefaultAxisMinimum) / 2.0;
        double normalized = input.AxisRange is { } limits
            ? Math.Clamp(((double)value - limits.Minimum) / (limits.Maximum - (double)limits.Minimum) * 2.0 - 1.0, -1, 1)
            : Math.Clamp(delta / halfRange, -1, 1);
        bool active = Math.Abs((long)delta) > halfRange * Math.Clamp(deadzone, 0, 0.8);
        int? code = GameInputBindings.GamepadAxisCode(input.AxisLabel);
        string reading = FormatAxis(value, input.AxisRange, center, input.AxisLabel, active);
        if (active && code is int gameCode) reading += $" · {GameInputBindings.GamepadInputName(gameCode)}";
        string? direction = active
            ? $"{(value < center ? "−" : "+")} {GameInputBindings.GamepadAxisDirectionName(input.AxisLabel, value < center)}"
            : null;
        return new(input.Key, reading, active, code, direction, normalized);
    }

    private static DirectInputGamepadInputReading CreatePovReading(EnumeratedInput input, int value)
    {
        bool centered = value < 0 || value == ushort.MaxValue;
        (int? code, string? direction) = GetPovGamepadBinding(value);
        return new(input.Key, FormatPov(value), !centered, code, direction);
    }

    private static (int? Code, string? Direction) GetPovGamepadBinding(int value)
    {
        if (value < 0 || value == ushort.MaxValue) return (null, null);
        int index = (int)Math.Round((value % 36000) / 4500.0, MidpointRounding.AwayFromZero) % 8;
        int x = (int)Math.Round(Math.Sin(index * Math.PI / 4.0), MidpointRounding.AwayFromZero);
        int y = (int)Math.Round(-Math.Cos(index * Math.PI / 4.0), MidpointRounding.AwayFromZero);
        if (x != 0 && y != 0) return (null, null); // Require one cardinal direction to identify PVX or PVY.
        string axisName = x != 0 ? "PVX" : "PVY";
        bool negative = x != 0 ? x < 0 : y < 0;
        string sign = negative ? "−" : "+";
        return (GameInputBindings.GamepadAxisCode(axisName),
            $"{sign} {GameInputBindings.GamepadAxisDirectionName(axisName, negative)}");
    }

    private static string FormatPov(int value)
    {
        if (value < 0 || value == ushort.MaxValue) return "Centered";
        string[] directions = ["Up", "Up-right", "Right", "Down-right", "Down", "Down-left", "Left", "Up-left"];
        int index = (int)Math.Round((value % 36000) / 4500.0, MidpointRounding.AwayFromZero) % directions.Length;
        int x = (int)Math.Round(Math.Sin(index * Math.PI / 4.0), MidpointRounding.AwayFromZero);
        int y = (int)Math.Round(-Math.Cos(index * Math.PI / 4.0), MidpointRounding.AwayFromZero);
        return $"{directions[index]} (PVX={x * 100:+#;-#;0}%, PVY={y * 100:+#;-#;0}%)";
    }

    private static string AxisDirection(string axisLabel, bool negative)
    {
        if (axisLabel == "LX") return negative ? "Left" : "Right";
        if (axisLabel == "LY") return negative ? "Up" : "Down";
        return negative ? "Negative" : "Positive";
    }

    private static string GameAxisLabel(string name, int instanceNumber)
    {
        string normalized = string.Concat(name.Where(char.IsLetterOrDigit));
        if (normalized.Equals("XAxis", StringComparison.OrdinalIgnoreCase)) return "LX";
        if (normalized.Equals("YAxis", StringComparison.OrdinalIgnoreCase)) return "LY";
        if (normalized.Equals("ZAxis", StringComparison.OrdinalIgnoreCase)) return "LZ";
        if (normalized.Equals("XRotation", StringComparison.OrdinalIgnoreCase) || normalized.Equals("RxAxis", StringComparison.OrdinalIgnoreCase)) return "RX";
        if (normalized.Equals("YRotation", StringComparison.OrdinalIgnoreCase) || normalized.Equals("RyAxis", StringComparison.OrdinalIgnoreCase)) return "RY";
        if (normalized.Equals("ZRotation", StringComparison.OrdinalIgnoreCase) || normalized.Equals("RzAxis", StringComparison.OrdinalIgnoreCase)) return "RZ";
        if (normalized.StartsWith("Slider", StringComparison.OrdinalIgnoreCase))
        {
            string suffix = normalized["Slider".Length..];
            if (int.TryParse(suffix, out int sliderNumber))
                return sliderNumber switch { 0 => "S1", 1 => "S2", _ => string.Empty };
            return instanceNumber switch { 0 => "S1", 1 => "S2", _ => string.Empty };
        }
        return string.Empty;
    }

    /// <summary>
    /// Captures a gamepad input code per action: 1-10 are named game axes, 11-30 are
    /// DirectInput button instances, and 0 means none. Axis/POV direction is interpreted by
    /// the game's action, so either sign captures the same axis identifier.
    /// </summary>
    internal static CapturedGamepadInput[] CaptureGamepadInputs(Guid deviceGuid, IntPtr windowHandle, int count,
        Action<int> onWaitingForInput, Action<int, CapturedGamepadInput> onCaptured,
        Action<string> onUnsupportedInput, CancellationToken cancellationToken, double deadzone = 0.20)
    {
        if (count < 1) return [];
        var captured = new CapturedGamepadInput[count];
        int capturedCount = 0;
        bool waitingForRelease = true;
        string? lastUnsupportedKey = null;

        MonitorInputs(deviceGuid, windowHandle, _ => { }, readings =>
        {
            if (waitingForRelease)
            {
                if (readings.All(reading => !reading.IsActive))
                {
                    waitingForRelease = false;
                    lastUnsupportedKey = null;
                    onWaitingForInput(capturedCount + 1);
                }
                return;
            }

            DirectInputGamepadInputReading? candidate = readings
                .Where(reading => reading.IsActive)
                .OrderByDescending(reading => reading.GamepadInputCode is >= GameInputBindings.GamepadButtonCodeFirst
                    and <= GameInputBindings.GamepadButtonCodeLast ? 3
                    : reading.GamepadInputCode is >= GameInputBindings.GamepadAxisCodeFirst
                        and <= GameInputBindings.GamepadAxisCodeLast ? 2 : 1)
                .FirstOrDefault();
            if (candidate is null) return;
            if (candidate.GamepadInputCode is not int gamepadCode)
            {
                if (lastUnsupportedKey != candidate.Key)
                {
                    lastUnsupportedKey = candidate.Key;
                    onUnsupportedInput(candidate.Value);
                }
                return;
            }

            var capturedInput = new CapturedGamepadInput(gamepadCode, candidate.DirectionLabel);
            captured[capturedCount] = capturedInput;
            capturedCount++;
            onCaptured(capturedCount, capturedInput);
            waitingForRelease = capturedCount < count;
        }, cancellationToken, _ => capturedCount >= count, deadzone);

        return captured;
    }

    private static void ReadControllerState(IDirectInputDevice8W device, IntPtr stateBuffer,
        byte[] state, CancellationToken token)
    {
        long retryStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            int pollResult = device.Poll();
            if (pollResult < 0 && pollResult is not (InputLost or NotAcquired) && pollResult != unchecked((int)0x80004001))
                Marshal.ThrowExceptionForHR(pollResult);
            int result = device.GetDeviceState((uint)state.Length, stateBuffer);
            if (result >= 0)
            {
                Marshal.Copy(stateBuffer, state, 0, state.Length);
                return;
            }
            if (result is not (InputLost or NotAcquired)) Marshal.ThrowExceptionForHR(result);
            // A removed device can keep returning INPUTLOST indefinitely. Return
            // control to the page so it can clear stale input and offer refresh.
            if (System.Diagnostics.Stopwatch.GetElapsedTime(retryStarted) >= TimeSpan.FromSeconds(2))
                throw new TimeoutException("The controller stopped responding. Reconnect it and refresh.");
            int acquireResult = device.Acquire();
            if (acquireResult < 0 && acquireResult is not (InputLost or NotAcquired))
                Marshal.ThrowExceptionForHR(acquireResult);
            token.WaitHandle.WaitOne(10);
        }
    }

    private sealed class EnumeratedInput(uint type, Guid objectGuid, int instanceNumber, string kind, string name)
    {
        public uint Type { get; } = type;
        public Guid ObjectGuid { get; } = objectGuid;
        public int InstanceNumber { get; } = instanceNumber;
        public string Kind { get; } = kind;
        public string Name { get; } = name;
        public string AxisLabel => GameAxisLabel(Name, InstanceNumber);
        public string DisplayName => Kind switch
        {
            "D-pad" => $"{Name} (PVX/PVY)",
            "Axis" when AxisLabel.Length > 0 => $"{AxisLabel} · {Name}",
            "Button" when InstanceNumber is >= 0 and < 20 =>
                GameInputBindings.GamepadInputName(GameInputBindings.GamepadButtonCodeFirst + InstanceNumber),
            _ => Name,
        };
        public int Offset { get; set; }
        public AxisRange? AxisRange { get; set; }
        public string Key => $"{Type & 0x00FFFF1F:X8}:{InstanceNumber}";
    }

    private readonly record struct AxisRange(int Minimum, int Maximum);

    [DllImport("dinput8.dll", ExactSpelling = true, PreserveSig = true)]
    private static extern int DirectInput8Create(IntPtr instance, uint version, ref Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out IDirectInput8W directInput, IntPtr outerUnknown);

    [DllImport("ole32.dll", ExactSpelling = true, PreserveSig = true)]
    private static extern int CoInitializeEx(IntPtr reserved, uint concurrencyModel);

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern void CoUninitialize();

    [ComImport]
    [Guid("BF798031-483A-4DA2-AA99-5D64ED369700")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDirectInput8W
    {
        [PreserveSig]
        int CreateDevice(ref Guid deviceInstance, [MarshalAs(UnmanagedType.Interface)] out IDirectInputDevice8W device,
            IntPtr outerUnknown);
    }

    [ComImport]
    [Guid("54D41081-DC15-4833-A41B-748F73A38179")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDirectInputDevice8W
    {
        [PreserveSig] int GetCapabilities(IntPtr capabilities);
        [PreserveSig] int EnumObjects(IntPtr callback, IntPtr context, uint flags);
        [PreserveSig] int GetProperty(IntPtr property, IntPtr header);
        [PreserveSig] int SetProperty(ref Guid property, IntPtr header);
        [PreserveSig] int Acquire();
        [PreserveSig] int Unacquire();
        [PreserveSig] int GetDeviceState(uint dataSize, IntPtr data);
        [PreserveSig] int GetDeviceData(uint objectDataSize, IntPtr data, ref uint elements, uint flags);
        [PreserveSig] int SetDataFormat(ref DeviceDataFormat format);
        [PreserveSig] int SetEventNotification(IntPtr eventHandle);
        [PreserveSig] int SetCooperativeLevel(IntPtr windowHandle, uint flags);
        [PreserveSig] int GetObjectInfo(IntPtr objectInstance, uint objectId, uint how);
        [PreserveSig] int GetDeviceInfo(IntPtr deviceInstance);
        [PreserveSig] int RunControlPanel(IntPtr windowHandle, uint flags);
        [PreserveSig] int Initialize(IntPtr instance, uint version, ref Guid deviceInstance);
        [PreserveSig] int CreateEffect(ref Guid effectGuid, IntPtr effect, out IntPtr createdEffect, IntPtr outerUnknown);
        [PreserveSig] int EnumEffects(IntPtr callback, IntPtr context, uint flags);
        [PreserveSig] int GetEffectInfo(IntPtr effectInfo, ref Guid effectGuid);
        [PreserveSig] int GetForceFeedbackState(out uint state);
        [PreserveSig] int SendForceFeedbackCommand(uint flags);
        [PreserveSig] int EnumCreatedEffects(IntPtr callback, IntPtr context, uint flags);
        [PreserveSig] int Escape(IntPtr escape);
        [PreserveSig] int Poll();
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool EnumObjectsCallback(IntPtr instance, IntPtr context);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DeviceObjectInstance
    {
        public uint Size;
        public Guid ObjectGuid;
        public uint Offset;
        public uint Type;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string? Name;
        public uint ForceFeedbackMaxForce;
        public uint ForceFeedbackResolution;
        public ushort CollectionNumber;
        public ushort DesignatorIndex;
        public ushort UsagePage;
        public ushort Usage;
        public uint Dimension;
        public ushort Exponent;
        public ushort ReportId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceObjectDataFormat
    {
        public IntPtr ObjectGuid;
        public uint Offset;
        public uint Type;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceDataFormat
    {
        public uint Size;
        public uint ObjectSize;
        public uint Flags;
        public uint DataSize;
        public uint ObjectCount;
        public IntPtr Objects;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevicePropertyHeader
    {
        public uint Size;
        public uint HeaderSize;
        public uint Object;
        public uint How;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevicePropertyRange
    {
        public DevicePropertyHeader Header;
        public int Minimum;
        public int Maximum;
    }
}

internal sealed record DirectInputGamepadInput(string Key, string Kind, string Name, int? GamepadInputCode = null);
internal sealed record DirectInputGamepadInputReading(
    string Key, string Value, bool IsActive, int? GamepadInputCode, string? DirectionLabel = null,
    double? NormalizedValue = null);
internal sealed record CapturedGamepadInput(int GamepadInputCode, string? DirectionLabel);
