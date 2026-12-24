using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using Microsoft.Win32.SafeHandles;

namespace Gizmo86.Desktop.ViewModels;

internal static partial class PcLaunchCheatService
{
    // Same preferred VA as Avasam's ASL zone field, and the owner-level field
    // Gizmo cross-checks against the active world in ReadRuntimeTelemetry.
    private const uint AutosplitterZoneRva = 0x00117088;
    private static readonly object AutosplitterReaderLock = new();
    private static SafeProcessHandle? autosplitterProcessHandle;
    private static int autosplitterProcessId;
    private static string? autosplitterExecutablePath;
    private static IntPtr autosplitterModuleBase;
    private static long autosplitterRetryAfterTimestamp;
    private static readonly long AutosplitterRetryDelayTicks = Math.Max(1,
        (long)(Stopwatch.Frequency * 0.25));

    internal static Task<PcAutosplitterState> ReadAutosplitterStateAsync(int processId, string expectedExecutablePath) =>
        Task.Run(() => ReadAutosplitterState(processId, expectedExecutablePath));

    internal static void CloseAutosplitterStateReader()
    {
        lock (AutosplitterReaderLock)
        {
            ResetAutosplitterReader();
            autosplitterRetryAfterTimestamp = 0;
        }
    }

    internal static PcAutosplitterState ReadAutosplitterState(int processId, string expectedExecutablePath, bool precision = false)
    {
        if (!OperatingSystem.IsWindows()) return new(null, null);

        lock (AutosplitterReaderLock)
        {
            try
            {
                string fullExpectedPath = Path.GetFullPath(expectedExecutablePath);
                if (autosplitterProcessHandle is null || autosplitterProcessHandle.IsInvalid ||
                    autosplitterProcessHandle.IsClosed || autosplitterProcessId != processId ||
                    !string.Equals(autosplitterExecutablePath, fullExpectedPath, StringComparison.OrdinalIgnoreCase))
                {
                    ResetAutosplitterReader();
                    if (Stopwatch.GetTimestamp() < autosplitterRetryAfterTimestamp)
                        return new(null, null);

                    using Process process = Process.GetProcessById(processId);
                    if (process.HasExited) return RetryAutosplitterReader();
                    process.Refresh();
                    ProcessModule? module = process.MainModule;
                    if (module is null || !string.Equals(Path.GetFullPath(module.FileName),
                            fullExpectedPath, StringComparison.OrdinalIgnoreCase) ||
                        !HasConfirmedExecutableFile(module.FileName) ||
                        module.BaseAddress.ToInt64() != 0x00400000 ||
                        module.ModuleMemorySize < Math.Max(
                            (long)AutosplitterLoadingFlagRva + sizeof(byte),
                            (long)RequestedLifecycleStateRva + sizeof(uint)))
                        return RetryAutosplitterReader();

                    SafeProcessHandle opened = OpenProcess(ProcessQueryInformation | ProcessVmRead,
                        false, checked((uint)processId));
                    if (opened.IsInvalid)
                    {
                        opened.Dispose();
                        return RetryAutosplitterReader();
                    }

                    autosplitterProcessHandle = opened;
                    autosplitterProcessId = processId;
                    autosplitterExecutablePath = fullExpectedPath;
                    autosplitterModuleBase = module.BaseAddress;
                    autosplitterRetryAfterTimestamp = 0;
                }

                SafeProcessHandle handle = autosplitterProcessHandle!;
                IntPtr moduleBase = autosplitterModuleBase;
                bool loadingRead = TryReadByte(handle, AddRva(moduleBase, AutosplitterLoadingFlagRva), out byte loadingValue);
                uint zone = 0;
                bool zoneRead;
                bool? isLoading = loadingRead && loadingValue <= 1 ? loadingValue != 0 : null;
                if (precision && isLoading != true)
                {
                    zoneRead = TryReadPrecisionWorld(handle, moduleBase, out zone);
                    // The guarded active-world chain is authoritative when it is
                    // readable. During world hand-off it may briefly be absent,
                    // so retain the AutoSplitter zone field as a transition-safe
                    // fallback instead of starving the precision timer.
                    if (isLoading == false && (!zoneRead || zone == 0))
                    {
                        zoneRead = TryReadUInt32(handle, AddRva(moduleBase, AutosplitterZoneRva), out zone) &&
                            zone != 0;
                    }
                    if (isLoading == false &&
                        (!TryReadByte(handle, AddRva(moduleBase, AutosplitterLoadingFlagRva), out byte trailingLoading) ||
                        trailingLoading != loadingValue))
                        return new(null, null);
                }
                else
                {
                    zoneRead = precision ? loadingRead : TryReadUInt32(handle, AddRva(moduleBase, AutosplitterZoneRva), out zone);
                }
                uint? zoneCrc = zoneRead && (precision || zone != 0) ? zone : null;
                if (!loadingRead && !zoneRead)
                    ResetAutosplitterReader();
                return new(isLoading, zoneCrc);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or
                                          Win32Exception or IOException or UnauthorizedAccessException or
                                          SecurityException or NotSupportedException)
            {
                return RetryAutosplitterReader();
            }
        }
    }

    // Cross-check the same live world identity as runtime telemetry. Zero is
    // a valid observation when initialized gameplay has no registered world.
    private static bool TryReadPrecisionWorld(SafeProcessHandle handle, IntPtr moduleBase, out uint zone)
    {
        zone = 0;
        if (!TryReadUInt32(handle, AddRva(moduleBase, CurrentLifecycleStateRva), out uint current) ||
            !TryReadUInt32(handle, AddRva(moduleBase, RequestedLifecycleStateRva), out uint requested))
            return false;
        if (current != InitializedLifecycleState || requested != InitializedLifecycleState)
            return true;

        IntPtr owner = AddRva(moduleBase, 0x517028);
        if (!TryReadUInt32(handle, AddAddress(owner, 0x60), out uint ownerLevel) ||
            !TryReadUInt32(handle, AddAddress(owner, 4), out uint controller))
            return false;
        if (!IsPlausibleRuntimePointer(controller)) return true;
        if (!TryReadUInt32(handle, new IntPtr(controller), out uint world)) return false;
        if (!IsPlausibleRuntimePointer(world)) return true;
        if (!TryReadUInt32(handle, new IntPtr(world), out uint worldType)) return false;
        if (worldType != (uint)(moduleBase.ToInt64() + LevelVtableRva)) return true;
        if (!TryReadUInt32(handle, AddAddress(new IntPtr(world), LevelResourceCrcOffset), out uint checkedLevel) ||
            checkedLevel != ownerLevel)
            return false;
        zone = checkedLevel;
        return true;
    }

    private static PcAutosplitterState RetryAutosplitterReader()
    {
        ResetAutosplitterReader();
        autosplitterRetryAfterTimestamp = Stopwatch.GetTimestamp() + AutosplitterRetryDelayTicks;
        return new(null, null);
    }

    private static void ResetAutosplitterReader()
    {
        autosplitterProcessHandle?.Dispose();
        autosplitterProcessHandle = null;
        autosplitterProcessId = 0;
        autosplitterExecutablePath = null;
        autosplitterModuleBase = IntPtr.Zero;
    }
}

internal sealed record PcAutosplitterState(bool? IsLoading, uint? ZoneCrc);
