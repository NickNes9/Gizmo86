using System.Runtime.InteropServices;

namespace Gizmo86.Desktop;

/// <summary>Reads the attached game-controller names the Pitfall utility can select.</summary>
public static class DirectInputGamepadDiscovery
{
    private const uint DirectInputVersion = 0x0800;
    private const uint GameControllerClass = 4; // DI8DEVCLASS_GAMECTRL
    private const uint AttachedOnly = 1;        // DIEDFL_ATTACHEDONLY
    private static readonly Guid DirectInput8InterfaceId =
        new("BF798031-483A-4DA2-AA99-5D64ED369700");

    public static IReadOnlyList<DirectInputGamepadDevice> EnumerateDevices()
    {
        if (!OperatingSystem.IsWindows()) return Array.Empty<DirectInputGamepadDevice>();

        Guid interfaceId = DirectInput8InterfaceId;
        int result = DirectInput8Create(Marshal.GetHINSTANCE(typeof(DirectInputGamepadDiscovery).Module),
            DirectInputVersion, ref interfaceId, out IDirectInput8W directInput, IntPtr.Zero);
        Marshal.ThrowExceptionForHR(result);

        try
        {
            var devices = new List<DirectInputGamepadDevice>();
            EnumDevicesCallback callback = (ref DeviceInstance instance, IntPtr _) =>
            {
                string name = instance.InstanceName?.TrimEnd('\0').Trim() ?? string.Empty;
                Guid instanceGuid = instance.InstanceGuid;
                if (name.Length > 0 && devices.All(device => device.InstanceGuid != instanceGuid))
                    devices.Add(new(instanceGuid, name));
                return true;
            };

            result = directInput.EnumDevices(GameControllerClass,
                Marshal.GetFunctionPointerForDelegate(callback), IntPtr.Zero, AttachedOnly);
            Marshal.ThrowExceptionForHR(result);
            GC.KeepAlive(callback);
            return devices.OrderBy(device => device.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        finally
        {
            if (Marshal.IsComObject(directInput)) Marshal.FinalReleaseComObject(directInput);
        }
    }

    public static IReadOnlyList<string> EnumerateDeviceNames() =>
        EnumerateDevices().Select(device => device.Name).ToArray();

    [DllImport("dinput8.dll", ExactSpelling = true, PreserveSig = true)]
    private static extern int DirectInput8Create(IntPtr instance, uint version, ref Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out IDirectInput8W directInput, IntPtr outerUnknown);

    [ComImport]
    [Guid("BF798031-483A-4DA2-AA99-5D64ED369700")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDirectInput8W
    {
        [PreserveSig]
        int CreateDevice(ref Guid deviceInstance, out IntPtr device, IntPtr outerUnknown);

        [PreserveSig]
        int EnumDevices(uint deviceClass, IntPtr callback, IntPtr context, uint flags);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool EnumDevicesCallback([In] ref DeviceInstance instance, IntPtr context);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DeviceInstance
    {
        public uint Size;
        public Guid InstanceGuid;
        public Guid ProductGuid;
        public uint DeviceType;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string? InstanceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string? ProductName;
        public Guid ForceFeedbackDriver;
        public ushort UsagePage;
        public ushort Usage;
    }
}

public sealed record DirectInputGamepadDevice(Guid InstanceGuid, string Name);
