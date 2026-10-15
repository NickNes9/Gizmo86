using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Desktop.ViewModels;

internal sealed record PcLiveResourceAmounts(int HealthCurrent, int HealthMaximum,
    int CanteenCurrent, int CanteenMaximum)
{
    public bool IsValid => HealthMaximum is >= 1 and <= 10 && HealthCurrent >= 0 && HealthCurrent <= HealthMaximum &&
        CanteenMaximum is >= 1 and <= 10 && CanteenCurrent >= 0 && CanteenCurrent <= CanteenMaximum;
}

internal sealed record PcLiveResourceAmountResult(bool Success, string Message,
    PcLiveResourceAmounts? Amounts = null);

/// <summary>Reads and changes the verified health/canteen values for the supported PC executable.</summary>
internal static class PcLiveResourceAmountService
{
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint CurrentLifecycleStateRva = 0x0051062C;
    private const uint RequestedLifecycleStateRva = 0x00510630;
    private const uint InitializedLifecycleState = 0x2C;
    private const uint HealthObjectPointerRva = 0x00517034;
    private const uint HealthObjectVtableRva = 0x0047D300;
    private const uint HealthMaximumOffset = 0x634;
    private const uint HealthCurrentOffset = 0x638;
    private const uint CanteenObjectPointerRva = 0x004EEC58;
    private const uint CanteenCurrentOffset = 0x78;
    private const uint CanteenMaximumOffset = 0x7C;

    public static Task<PcLiveResourceAmountResult> ReadAsync(int processId, string expectedExecutablePath) =>
        Task.Run(() => Read(processId, expectedExecutablePath));

    public static Task<PcLiveResourceAmountResult> ApplyAsync(int processId, string expectedExecutablePath,
        string expectedShimPath, PcLiveResourceAmounts requested) =>
        Task.Run(() => Apply(processId, expectedExecutablePath, expectedShimPath, requested));

    private static PcLiveResourceAmountResult Read(int processId, string expectedExecutablePath)
    {
        if (!OperatingSystem.IsWindows())
            return new(false, "Live health and canteen controls are supported only on Windows.");
        if (!TryOpenVerifiedGame(processId, expectedExecutablePath, out Process? process,
                out SafeProcessHandle? handle, out IntPtr moduleBase, out string error))
            return new(false, error);

        Process game = process!;
        SafeProcessHandle memory = handle!;
        using (game)
        using (memory)
        {
            if (!WaitForInitializedState(game, memory, moduleBase, TimeSpan.FromSeconds(3)))
                return new(false, game.HasExited ? "Pitfall has exited." : "Pitfall is not ready to read gameplay amounts yet.");
            if (!TryReadAmounts(memory, moduleBase, out PcLiveResourceAmounts? amounts,
                    out _, out _, out _, out _, out error))
                return new(false, error);
            return amounts is null
                ? new(false, "Gizmo could not read the current gameplay amounts safely.")
                : new(true, "Current health and canteen values loaded from Pitfall.", amounts);
        }
    }

    private static PcLiveResourceAmountResult Apply(int processId, string expectedExecutablePath,
        string expectedShimPath, PcLiveResourceAmounts requested)
    {
        if (!OperatingSystem.IsWindows())
            return new(false, "Live health and canteen controls are supported only on Windows.");
        if (!requested.IsValid)
            return new(false, "Health and canteen values must be whole numbers from 0 to 10, with current values no greater than their maximums.");
        if (!TryOpenVerifiedGame(processId, expectedExecutablePath, out Process? process,
                out SafeProcessHandle? handle, out IntPtr moduleBase, out string error))
            return new(false, error);

        Process game = process!;
        SafeProcessHandle memory = handle!;
        using (game)
        using (memory)
        {
            if (!PcLaunchCheatService.TryVerifyLiveCharacterHelper(game, expectedExecutablePath,
                    expectedShimPath, out string? helperError))
                return new(false, $"No amounts were changed because the verified in-game refresh helper is unavailable: {helperError}");
            if (!WaitForInitializedState(game, memory, moduleBase, TimeSpan.FromSeconds(3)))
                return new(false, game.HasExited ? "Pitfall has exited; no amounts were changed." : "Pitfall is not ready; no amounts were changed.");
            if (!TryReadAmounts(memory, moduleBase, out PcLiveResourceAmounts? before,
                    out IntPtr healthCurrent, out IntPtr healthMaximum,
                    out IntPtr canteenCurrent, out IntPtr canteenMaximum, out error))
                return new(false, $"No amounts were changed. {error}");

            bool healthWritten = WritePair(memory, healthCurrent, healthMaximum,
                (uint)before!.HealthCurrent, requested.HealthCurrent, requested.HealthMaximum);
            bool canteenWritten = healthWritten && WritePair(memory, canteenCurrent, canteenMaximum,
                (uint)before.CanteenCurrent, requested.CanteenCurrent, requested.CanteenMaximum);
            if (!healthWritten || !canteenWritten)
            {
                bool restored = TryRestorePreviousAmounts(memory, moduleBase, healthCurrent, healthMaximum,
                    canteenCurrent, canteenMaximum, before);
                return new(false, restored
                    ? "Gizmo could not complete the amount write and restored the previous values."
                    : "Gizmo could not complete the amount write. The player changed during the write, so it did not write back to possibly stale pointers.");
            }

            if (!TryReadAmounts(memory, moduleBase, out PcLiveResourceAmounts? verified,
                    out _, out _, out _, out _, out error) || verified is null)
                return new(false, $"Gizmo wrote the requested values but could not verify the live player afterward. It left the game state untouched: {error}");

            string refreshResult = RequestHudRefresh(game, expectedExecutablePath, out string refreshError);
            if (refreshResult == "REFRESHED")
            {
                if (TryReadAmounts(memory, moduleBase, out PcLiveResourceAmounts? afterRefresh,
                        out _, out _, out _, out _, out _) && afterRefresh is not null)
                    verified = afterRefresh;
                string refreshedValue = verified == requested
                    ? "Health and canteen amounts applied."
                    : $"Pitfall adjusted values; it now reads health {verified.HealthCurrent}/{verified.HealthMaximum} and canteen {verified.CanteenCurrent}/{verified.CanteenMaximum}.";
                return new(true, $"{refreshedValue} The in-game HUD was refreshed.", verified);
            }

            string valueResult = verified == requested
                ? "Health and canteen amounts applied."
                : $"Pitfall adjusted values; it now reads health {verified.HealthCurrent}/{verified.HealthMaximum} and canteen {verified.CanteenCurrent}/{verified.CanteenMaximum}.";
            string detail = refreshResult switch
            {
                "NO_LIFEMETER" => "No active LifeMeter was available to refresh. Enter gameplay and read the values again.",
                "REJECTED" => "The in-game HUD refresh was safely rejected. The HUD will refresh on its next normal update.",
                _ => $"The HUD refresh did not answer. {refreshError}"
            };
            return new(true, $"{valueResult} {detail}", verified);
        }
    }

    private static bool TryOpenVerifiedGame(int processId, string expectedExecutablePath,
        out Process? process, out SafeProcessHandle? handle, out IntPtr moduleBase, out string error)
    {
        process = null;
        handle = null;
        moduleBase = IntPtr.Zero;
        error = "";
        Process target;
        try
        {
            target = Process.GetProcessById(processId);
            if (target.HasExited) { target.Dispose(); error = "Pitfall has exited."; return false; }
            target.Refresh();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception)
        {
            error = $"Gizmo could not inspect the running Pitfall process: {exception.Message}";
            return false;
        }

        ProcessModule? module;
        try { module = target.MainModule; }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            target.Dispose(); error = $"Gizmo could not inspect the game executable: {exception.Message}"; return false;
        }
        if (module is null || !string.Equals(Path.GetFullPath(module.FileName), Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase))
        {
            target.Dispose(); error = "No amounts were changed because the running process is not the selected Pitfall installation."; return false;
        }

        string hash;
        try
        {
            using FileStream executable = new(module.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            hash = Convert.ToHexString(SHA256.HashData(executable));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            target.Dispose(); error = $"Gizmo could not verify the running game build: {exception.Message}"; return false;
        }
        if (!PcLaunchCheatService.IsConfirmedExecutableHash(hash))
        {
            target.Dispose(); error = "No amounts were changed because this executable build has not been verified."; return false;
        }

        uint largestRva = Math.Max(HealthObjectPointerRva + HealthCurrentOffset,
            CanteenObjectPointerRva + sizeof(uint));
        if (module.ModuleMemorySize <= largestRva)
        {
            target.Dispose(); error = "No amounts were changed because the running game's memory layout did not match the verified build."; return false;
        }

        uint access = ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
        SafeProcessHandle opened = OpenProcess(access, false, checked((uint)target.Id));
        if (opened.IsInvalid)
        {
            int win32Error = Marshal.GetLastWin32Error(); opened.Dispose(); target.Dispose();
            error = $"Windows denied live health/canteen access (error {win32Error}); no amounts were changed.";
            return false;
        }
        process = target;
        handle = opened;
        moduleBase = module.BaseAddress;
        return true;
    }

    private static bool TryReadAmounts(SafeProcessHandle handle, IntPtr moduleBase,
        out PcLiveResourceAmounts? amounts, out IntPtr healthCurrent, out IntPtr healthMaximum,
        out IntPtr canteenCurrent, out IntPtr canteenMaximum, out string error)
    {
        amounts = null;
        healthCurrent = healthMaximum = canteenCurrent = canteenMaximum = IntPtr.Zero;
        error = "The health or canteen pointer did not match the verified gameplay fields.";
        if (!TryReadUInt32(handle, AddRva(moduleBase, HealthObjectPointerRva), out uint healthObject) || healthObject < 0x10000 ||
            !TryReadUInt32(handle, new IntPtr((long)healthObject), out uint healthVtable) ||
            healthVtable != unchecked((uint)(moduleBase.ToInt64() + HealthObjectVtableRva))) return false;
        if (!TryReadUInt32(handle, AddAddress(new IntPtr((long)healthObject), HealthCurrentOffset), out uint healthNow) ||
            !TryReadUInt32(handle, AddAddress(new IntPtr((long)healthObject), HealthMaximumOffset), out uint healthMax)) return false;
        if (!TryReadUInt32(handle, AddRva(moduleBase, CanteenObjectPointerRva), out uint canteenObject) || canteenObject < 0x10000 ||
            !TryReadUInt32(handle, AddAddress(new IntPtr((long)canteenObject), CanteenCurrentOffset), out uint canteenNow) ||
            !TryReadUInt32(handle, AddAddress(new IntPtr((long)canteenObject), CanteenMaximumOffset), out uint canteenMax)) return false;

        if (!IsValidPair(healthNow, healthMax) || !IsValidPair(canteenNow, canteenMax))
        {
            error = "The live values are outside the verified 0–10 range or the pointer chain is not in gameplay.";
            return false;
        }
        healthCurrent = AddAddress(new IntPtr((long)healthObject), HealthCurrentOffset);
        healthMaximum = AddAddress(new IntPtr((long)healthObject), HealthMaximumOffset);
        canteenCurrent = AddAddress(new IntPtr((long)canteenObject), CanteenCurrentOffset);
        canteenMaximum = AddAddress(new IntPtr((long)canteenObject), CanteenMaximumOffset);
        amounts = new((int)healthNow, (int)healthMax, (int)canteenNow, (int)canteenMax);
        error = "";
        return true;
    }

    private static bool IsValidPair(uint current, uint maximum) => maximum is >= 1 and <= 10 && current <= maximum;

    private static bool WritePair(SafeProcessHandle handle, IntPtr currentAddress, IntPtr maximumAddress,
        uint oldCurrent, int current, int maximum)
    {
        bool currentFirst = maximum < oldCurrent;
        if (currentFirst)
            return TryWriteUInt32(handle, currentAddress, (uint)current) && TryWriteUInt32(handle, maximumAddress, (uint)maximum);
        return TryWriteUInt32(handle, maximumAddress, (uint)maximum) && TryWriteUInt32(handle, currentAddress, (uint)current);
    }

    private static bool TryRestorePreviousAmounts(SafeProcessHandle handle, IntPtr moduleBase,
        IntPtr healthCurrent, IntPtr healthMaximum, IntPtr canteenCurrent, IntPtr canteenMaximum,
        PcLiveResourceAmounts previous)
    {
        if (!TryReadAmounts(handle, moduleBase, out PcLiveResourceAmounts? current,
                out IntPtr liveHealthCurrent, out IntPtr liveHealthMaximum,
                out IntPtr liveCanteenCurrent, out IntPtr liveCanteenMaximum, out _) || current is null ||
            liveHealthCurrent != healthCurrent || liveHealthMaximum != healthMaximum ||
            liveCanteenCurrent != canteenCurrent || liveCanteenMaximum != canteenMaximum)
            return false;

        bool restored = WritePair(handle, healthCurrent, healthMaximum, (uint)current.HealthCurrent,
                previous.HealthCurrent, previous.HealthMaximum) &&
            WritePair(handle, canteenCurrent, canteenMaximum, (uint)current.CanteenCurrent,
                previous.CanteenCurrent, previous.CanteenMaximum);
        return restored && TryReadAmounts(handle, moduleBase, out PcLiveResourceAmounts? verified,
            out _, out _, out _, out _, out _) && verified == previous;
    }

    private static string RequestHudRefresh(Process process, string executablePath, out string error)
    {
        error = "";
        string gameDirectory = Path.GetDirectoryName(executablePath)!;
        int processId = process.Id;
        Guid requestId = Guid.NewGuid();
        string stem = $"gizmo86-hud-refresh-{processId}-{requestId:N}";
        string requestPath = Path.Combine(gameDirectory, stem + ".request");
        string temporaryPath = requestPath + ".tmp";
        string resultPath = Path.Combine(gameDirectory, stem + ".result");
        string resultTemporaryPath = resultPath + ".tmp";
        try
        {
            OwnedDisplayPreparation.EnsureOrdinaryPath(requestPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(temporaryPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(resultPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(resultTemporaryPath);
            byte[] request = System.Text.Encoding.ASCII.GetBytes($"GIZMO86HUD1\n{requestId:N}\n");
            using (FileStream output = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(request);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, requestPath);
            DateTime deadline = DateTime.UtcNow.AddSeconds(4);
            while (DateTime.UtcNow < deadline && !process.HasExited)
            {
                if (File.Exists(resultPath))
                {
                    string[] lines = File.ReadAllLines(resultPath);
                    if (lines.Length >= 3 && lines[0] == "GIZMO86HUD1" &&
                        Guid.TryParseExact(lines[1], "N", out Guid returnedId) && returnedId == requestId)
                        return lines[2];
                }
                Thread.Sleep(100);
            }
            error = process.HasExited ? "Pitfall exited while the HUD refresh was pending." : "The in-game refresh helper did not answer.";
            return "TIMEOUT";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidOperationException or System.Security.SecurityException)
        {
            error = $"The HUD refresh request could not be completed: {exception.Message}";
            return "TIMEOUT";
        }
        finally
        {
            TryDelete(temporaryPath);
            TryDelete(requestPath);
            TryDelete(resultPath);
            TryDelete(resultTemporaryPath);
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    private static bool WaitForInitializedState(Process process, SafeProcessHandle handle, IntPtr moduleBase, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow.Add(timeout);
        int stableSamples = 0;
        while (DateTime.UtcNow < deadline && !process.HasExited)
        {
            bool initialized = TryReadUInt32(handle, AddRva(moduleBase, CurrentLifecycleStateRva), out uint current) &&
                TryReadUInt32(handle, AddRva(moduleBase, RequestedLifecycleStateRva), out uint requested) &&
                current == InitializedLifecycleState && requested == InitializedLifecycleState;
            stableSamples = initialized ? stableSamples + 1 : 0;
            if (stableSamples >= 3) return true;
            Thread.Sleep(100);
        }
        return false;
    }

    private static IntPtr AddRva(IntPtr moduleBase, uint rva) => new(moduleBase.ToInt64() + rva);
    private static IntPtr AddAddress(IntPtr address, uint offset) => new(address.ToInt64() + offset);

    private static bool TryReadUInt32(SafeProcessHandle process, IntPtr address, out uint value)
    {
        byte[] buffer = new byte[sizeof(uint)];
        bool success = ReadProcessMemory(process, address, buffer, new UIntPtr((uint)buffer.Length), out UIntPtr read);
        value = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
        return success && read.ToUInt64() == (ulong)buffer.Length;
    }

    private static bool TryWriteUInt32(SafeProcessHandle process, IntPtr address, uint value)
    {
        byte[] buffer = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        bool success = WriteProcessMemory(process, address, buffer, new UIntPtr((uint)buffer.Length), out UIntPtr written);
        return success && written.ToUInt64() == (ulong)buffer.Length;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(SafeProcessHandle process, IntPtr address,
        [Out] byte[] buffer, UIntPtr size, out UIntPtr bytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WriteProcessMemory(SafeProcessHandle process, IntPtr address,
        byte[] buffer, UIntPtr size, out UIntPtr bytesWritten);
}
