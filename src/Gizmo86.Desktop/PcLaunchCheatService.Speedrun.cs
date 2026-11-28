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

    private static PcAutosplitterState ReadAutosplitterState(int processId, string expectedExecutablePath)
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
                            (long)AutosplitterZoneRva + sizeof(uint)))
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
                bool zoneRead = TryReadUInt32(handle, AddRva(moduleBase, AutosplitterZoneRva), out uint zone);
                bool? isLoading = loadingRead && loadingValue <= 1 ? loadingValue != 0 : null;
                uint? zoneCrc = zoneRead && zone != 0 ? zone : null;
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
