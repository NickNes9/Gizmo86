using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Desktop.ViewModels;

internal sealed record PcLaunchCheatSelection(
    string Character,
    string Speed,
    bool BottomlessCanteen,
    bool Hyperpunch,
    bool StinkBombs,
    bool Pitfall1,
    bool Pitfall2)
{
    public int SelectedCount =>
        (Character is "None" or "Pitfall Harry" ? 0 : 1) +
        (Speed == "None" ? 0 : 1) +
        (BottomlessCanteen ? 1 : 0) +
        (Hyperpunch ? 1 : 0) +
        (StinkBombs ? 1 : 0) +
        (Pitfall1 ? 1 : 0) +
        (Pitfall2 ? 1 : 0);
}

/// <summary>
/// Applies the eleven memory flags confirmed by the 2026-10-14 PC capture. This is separate from
/// Memory Watch, which remains query/read-only. The exact executable fingerprint is required.
/// </summary>
internal static class PcLaunchCheatService
{
    private static readonly HashSet<string> ConfirmedExecutableSha256s = new(StringComparer.OrdinalIgnoreCase)
    {
        "1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F",
        "0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7"
    };
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint CurrentLifecycleStateRva = 0x0051062C;
    private const uint RequestedLifecycleStateRva = 0x00510630;
    private const uint InitializedLifecycleState = 0x2C;
    private const uint PlayerActorPointerRva = 0x00517034;
    private const uint PlayerActorVtableRva = 0x0047D300;
    private const uint PlayerResourceVtableRva = 0x004A5B4C;
    private const uint PlayerResourcePointerOffset = 0x1B4;
    private const uint PlayerResourceKeyOffset = 0x0C;

    private static readonly CheatFlag[] Flags =
    [
        new("Nicole", 0x0050DA18, selection => selection.Character == "Nicole"),
        new("Native Outfit", 0x0050DA19, selection => selection.Character == "Native Athlete"),
        new("Global Slow Motion", 0x0050DA1C, selection => selection.Speed == "Global Slow Motion"),
        new("Global Super Slow Motion", 0x0050DA1D, selection => selection.Speed == "Global Super Slow Motion"),
        new("Global Fast Motion", 0x0050DA1E, selection => selection.Speed == "Global Fast Motion"),
        new("Old School Harry", 0x0050DA1F, selection => selection.Character == "Old School Harry"),
        new("Pitfall 1 emulator", 0x0050DA20, selection => selection.Pitfall1),
        new("Pitfall 2 emulator", 0x0050DA21, selection => selection.Pitfall2),
        new("Stink Bombs", 0x0050DA22, selection => selection.StinkBombs),
        new("Bottomless Canteen", 0x0050DA23, selection => selection.BottomlessCanteen),
        new("Hyperpunch", 0x0050DA24, selection => selection.Hyperpunch)
    ];

    private static readonly IReadOnlyDictionary<uint, string> CharacterResourceNames = new Dictionary<uint, string>
    {
        [0xC9252A08] = "Pitfall Harry",
        [0x7BBEDDE3] = "Nicole",
        [0x182A7689] = "Native Athlete",
        [0xBF8D2C68] = "Old School Harry"
    };

    private static readonly IReadOnlyDictionary<string, uint> CharacterResourceKeys =
        CharacterResourceNames.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    public static Task<string> ApplyAfterLaunchAsync(Process process, string expectedExecutablePath,
        PcLaunchCheatSelection selection) =>
        Task.Run(() => ApplyAfterLaunch(process, expectedExecutablePath, selection));

    public static Task<string> ApplyLiveCheatsAsync(int processId, string expectedExecutablePath,
        string expectedShimPath, PcLaunchCheatSelection selection) =>
        Task.Run(() => ApplyLiveCheats(processId, expectedExecutablePath, expectedShimPath, selection));

    private static string ApplyLiveCheats(int processId, string expectedExecutablePath,
        string expectedShimPath, PcLaunchCheatSelection selection)
    {
        if (!OperatingSystem.IsWindows())
            return "Live cheat changes are supported only on Windows.";
        if (selection.Character is not ("Pitfall Harry" or "Nicole" or "Old School Harry" or "Native Athlete"))
            return "Choose one of the verified character options.";
        if (selection.Speed is not ("None" or "Global Slow Motion" or "Global Super Slow Motion" or "Global Fast Motion"))
            return "Choose one of the verified speed options.";

        using Process process = Process.GetProcessById(processId);
        if (process.HasExited)
            return "Pitfall has exited; no cheat flags were changed.";

        ProcessModule? module;
        try
        {
            process.Refresh();
            module = process.MainModule;
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            return $"Gizmo could not inspect the running Pitfall process: {error.Message}";
        }

        if (module is null || !string.Equals(Path.GetFullPath(module.FileName), Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase))
            return "No cheat flags were changed because the running process is not the selected Pitfall installation.";

        string hash;
        try
        {
            using FileStream executable = new(module.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            hash = Convert.ToHexString(SHA256.HashData(executable));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $"Gizmo could not verify the running game build: {error.Message}";
        }

        if (!IsConfirmedExecutableHash(hash))
            return "No cheat flags were changed because this executable build has not been verified.";

        uint largestRva = Math.Max(PlayerActorPointerRva, RequestedLifecycleStateRva);
        if (module.ModuleMemorySize <= largestRva)
            return "No cheat flags were changed because the running game's memory layout did not match the verified build.";

        uint access = ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
        using SafeProcessHandle handle = OpenProcess(access, false, checked((uint)process.Id));
        if (handle.IsInvalid)
            return $"Windows denied live cheat access (error {Marshal.GetLastWin32Error()}); no flags were changed.";

        IntPtr moduleBase = module.BaseAddress;
        if (!WaitForInitializedState(process, handle, moduleBase, TimeSpan.FromSeconds(15)))
            return process.HasExited
                ? "Pitfall exited before the live cheats could be applied."
                : "Pitfall did not reach a stable initialized state; no cheat flags were changed.";

        if (!TryReadActiveCharacter(handle, moduleBase, out ActiveCharacter? before, out string? readError))
            return $"Gizmo could not verify the active player safely: {readError} No cheat flags were changed.";

        byte[] original = new byte[Flags.Length];
        for (int index = 0; index < Flags.Length; index++)
        {
            if (!TryReadByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), out original[index]))
                return $"Gizmo could not read the verified {Flags[index].Name} flag. No cheat flags were changed.";
        }

        bool[] changed = new bool[Flags.Length];
        for (int index = 0; index < Flags.Length; index++)
        {
            byte desired = Flags[index].IsSelected(selection) ? (byte)1 : (byte)0;
            if (original[index] == desired) continue;
            if (!TryWriteByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), desired))
            {
                RollBackLiveFlags(handle, moduleBase, original, changed);
                return $"Gizmo could not set the {Flags[index].Name} flag. It restored any flags it had changed.";
            }
            changed[index] = true;
        }

        if (!TryVerifyLiveFlags(handle, moduleBase, selection, out string? flagError))
        {
            RollBackLiveFlags(handle, moduleBase, original, changed);
            return $"{flagError} Gizmo restored the flags it had changed.";
        }

        string character = selection.Character;
        int selectedCount = selection.SelectedCount;
        if (before?.Name == character)
            return $"Live cheat flags applied and verified ({selectedCount} selected). {character} is already active.";

        if (!TryVerifyLiveCharacterHelper(process, expectedExecutablePath, expectedShimPath, out string? helperError))
            return $"Live cheat flags applied and verified ({selectedCount} selected). Immediate character refresh is unavailable: {helperError} The character choice will apply when the game creates the player again.";

        Guid requestId = Guid.NewGuid();
        string gameDirectory = Path.GetDirectoryName(expectedExecutablePath)!;
        string requestStem = $"gizmo86-live-character-{processId}-{requestId:N}";
        string requestPath = Path.Combine(gameDirectory, requestStem + ".request");
        string temporaryPath = requestPath + ".tmp";
        string resultPath = Path.Combine(gameDirectory, requestStem + ".result");
        string resultTemporaryPath = resultPath + ".tmp";
        try
        {
            OwnedDisplayPreparation.EnsureOrdinaryPath(requestPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(temporaryPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(resultPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(resultTemporaryPath);
            byte[] request = System.Text.Encoding.ASCII.GetBytes(
                $"GIZMO86LIVE1\n{requestId:N}\n{CharacterResourceKeys[character]:X8}\n");
            using (FileStream output = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(request);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, requestPath);

            string? helperResult = null;
            DateTime deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline && !process.HasExited)
            {
                if (File.Exists(resultPath))
                {
                    string[] result = File.ReadAllLines(resultPath);
                    if (result.Length >= 3 && result[0] == "GIZMO86LIVE1" &&
                        Guid.TryParseExact(result[1], "N", out Guid returnedId) && returnedId == requestId)
                    {
                        helperResult = result[2];
                        break;
                    }
                }
                Thread.Sleep(100);
            }

            if (helperResult == "DEFERRED")
                return $"Live cheat flags applied and verified ({selectedCount} selected). No gameplay actor is active, so {character} will apply when one is created.";
            if (helperResult != "APPLIED")
                return helperResult is null
                    ? $"Live cheat flags applied and verified ({selectedCount} selected), but the character refresh did not answer in time. The character choice will apply when the game creates the player again."
                    : $"Live cheat flags applied and verified ({selectedCount} selected), but the character refresh safely rejected the active actor. The character choice will apply when the game creates the player again.";

            ActiveCharacter? after = before;
            deadline = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < deadline && !process.HasExited)
            {
                if (!TryReadActiveCharacter(handle, moduleBase, out ActiveCharacter? current, out readError))
                    return $"The game ran its character refresh, but Gizmo could not verify the active resource: {readError}";
                if (!TryVerifyLiveFlags(handle, moduleBase, selection, out flagError))
                    return $"The game ran its character refresh, but {flagError}";
                if (current is not null)
                {
                    after = current;
                    if (current.Name == character)
                        return $"Live cheat flags applied and verified ({selectedCount} selected). The active player resource switched to {character} and is verified.";
                }
                Thread.Sleep(100);
            }

            string afterName = after?.Name ?? "unavailable";
            return $"Live cheat flags applied and verified ({selectedCount} selected). The game accepted the character refresh, but the active resource still reads {afterName}.";
        }
        finally
        {
            TryDeleteFile(temporaryPath);
            TryDeleteFile(requestPath);
            TryDeleteFile(resultPath);
            TryDeleteFile(resultTemporaryPath);
        }
    }

    internal static bool TryVerifyLiveCharacterHelper(Process process, string expectedExecutablePath,
        string expectedShimPath, out string? error)
    {
        error = null;
        string gameDirectory = Path.GetDirectoryName(expectedExecutablePath)!;
        string configPath = DisplayShim.ConfigPath(gameDirectory);
        try
        {
            OwnedDisplayPreparation.EnsureOrdinaryPath(configPath);
            if (!File.Exists(configPath) || !File.ReadLines(configPath).Any(line =>
                    string.Equals(line.Trim(), "engine_display=1", StringComparison.OrdinalIgnoreCase)))
            {
                error = "the selected game settings do not have the verified engine bridge enabled.";
                return false;
            }

            ProcessModule? loadedProxy = process.Modules.Cast<ProcessModule>().FirstOrDefault(module =>
                string.Equals(module.ModuleName, DisplayShim.ShimFileName, StringComparison.OrdinalIgnoreCase));
            if (loadedProxy is null || !string.Equals(Path.GetFullPath(loadedProxy.FileName),
                    Path.GetFullPath(DisplayShim.ShimPath(gameDirectory)), StringComparison.OrdinalIgnoreCase))
            {
                error = "the running game did not load Gizmo's display helper from the selected folder. Restart it after applying Gizmo settings.";
                return false;
            }

            OwnedDisplayPreparation.EnsureOrdinaryPath(expectedShimPath);
            OwnedDisplayPreparation.EnsureOrdinaryPath(loadedProxy.FileName);
            using FileStream packaged = new(expectedShimPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using FileStream installed = new(loadedProxy.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            byte[] expectedHash = SHA256.HashData(packaged);
            byte[] installedHash = SHA256.HashData(installed);
            if (!CryptographicOperations.FixedTimeEquals(expectedHash, installedHash))
            {
                error = "the running game loaded an older display helper. Apply the current Gizmo settings and restart Pitfall.";
                return false;
            }
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           Win32Exception or InvalidOperationException or System.Security.SecurityException)
        {
            error = $"Gizmo could not verify its in-game display helper ({exception.Message}).";
            return false;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    private static bool TryReadActiveCharacter(SafeProcessHandle handle, IntPtr moduleBase,
        out ActiveCharacter? character, out string? error)
    {
        character = null;
        error = null;
        if (!TryReadUInt32(handle, AddRva(moduleBase, PlayerActorPointerRva), out uint actorAddress))
        {
            error = "the player pointer could not be read.";
            return false;
        }
        if (actorAddress == 0)
            return true;

        IntPtr actor = new(actorAddress);
        if (!TryReadUInt32(handle, actor, out uint actorVtable) ||
            actorVtable != unchecked((uint)(moduleBase.ToInt64() + PlayerActorVtableRva)))
        {
            error = "the player pointer did not identify the verified player actor.";
            return false;
        }
        if (!TryReadUInt32(handle, AddAddress(actor, PlayerResourcePointerOffset), out uint resourceAddress))
        {
            error = "the player resource pointer could not be read.";
            return false;
        }
        if (resourceAddress == 0)
            return true;

        IntPtr resource = new(resourceAddress);
        if (!TryReadUInt32(handle, resource, out uint resourceVtable) ||
            resourceVtable != unchecked((uint)(moduleBase.ToInt64() + PlayerResourceVtableRva)))
        {
            error = "the player resource did not match the verified resource type.";
            return false;
        }
        if (!TryReadUInt32(handle, AddAddress(resource, PlayerResourceKeyOffset), out uint resourceKey))
        {
            error = "the active player resource key could not be read.";
            return false;
        }

        string name = CharacterResourceNames.TryGetValue(resourceKey, out string? knownName)
            ? knownName
            : $"unknown resource 0x{resourceKey:X8}";
        character = new ActiveCharacter(name, resourceKey);
        return true;
    }

    private static void RollBackLiveFlags(SafeProcessHandle handle, IntPtr moduleBase,
        byte[] original, bool[] changed)
    {
        for (int index = changed.Length - 1; index >= 0; index--)
        {
            if (changed[index])
                TryWriteByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), original[index]);
        }
    }

    private static bool TryVerifyLiveFlags(SafeProcessHandle handle, IntPtr moduleBase,
        PcLaunchCheatSelection selection, out string? error)
    {
        error = null;
        for (int index = 0; index < Flags.Length; index++)
        {
            if (!TryReadByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), out byte actual))
            {
                error = $"Gizmo could not verify the {Flags[index].Name} flag.";
                return false;
            }

            byte expected = Flags[index].IsSelected(selection) ? (byte)1 : (byte)0;
            if (actual != expected)
            {
                error = $"The {Flags[index].Name} flag did not retain its requested value.";
                return false;
            }
        }
        return true;
    }

    internal static bool IsConfirmedExecutableHash(string hash) => ConfirmedExecutableSha256s.Contains(hash);

    private static IntPtr AddAddress(IntPtr address, uint offset) => new(address.ToInt64() + offset);

    private static string ApplyAfterLaunch(Process process, string expectedExecutablePath,
        PcLaunchCheatSelection selection)
    {
        using (process)
        {
            if (selection.SelectedCount == 0)
                return "Pitfall launched. No launch cheats are selected.";
            if (!OperatingSystem.IsWindows())
                return "Pitfall launched, but launch cheats are supported only on Windows.";

            ProcessModule? module = null;
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    if (process.HasExited)
                        return "Pitfall exited before its launch cheats could be applied.";
                    process.Refresh();
                    module = process.MainModule;
                    if (module is not null &&
                        (process.MainWindowHandle != IntPtr.Zero || process.WaitForInputIdle(100)))
                        break;
                }
                catch (InvalidOperationException)
                {
                    return "Pitfall exited before its launch cheats could be applied.";
                }
                catch (Win32Exception)
                {
                    // The process can briefly deny module access while the loader is starting.
                }

                Thread.Sleep(100);
            }

            if (module is null || DateTime.UtcNow >= deadline)
                return "Pitfall launched, but Gizmo could not reach its startup screen to apply cheats.";

            string actualPath = module.FileName;
            if (!string.Equals(Path.GetFullPath(actualPath), Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase))
                return "Pitfall launched, but cheats were not applied because the running executable path changed.";

            string hash;
            using (FileStream executable = new(actualPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                hash = Convert.ToHexString(SHA256.HashData(executable));
            if (!IsConfirmedExecutableHash(hash))
                return "Pitfall launched, but cheats were not applied because this executable build has not been verified.";

            uint largestRva = Flags.Max(flag => flag.ModuleRva);
            if (module.ModuleMemorySize <= Math.Max(largestRva, RequestedLifecycleStateRva))
                return "Pitfall launched, but cheats were not applied because its memory layout did not match the verified build.";

            uint access = ProcessQueryInformation | ProcessVmOperation | ProcessVmRead | ProcessVmWrite;
            using SafeProcessHandle handle = OpenProcess(access, false, checked((uint)process.Id));
            if (handle.IsInvalid)
                return $"Pitfall launched, but Windows denied access to apply launch cheats (error {Marshal.GetLastWin32Error()}).";

            IntPtr moduleBase = module.BaseAddress;
            // EPitfall::Init clears these flags after the process window is created. Wait until
            // both observed lifecycle values are stable at 0x2C, which is also true on the
            // Press ESC title screen before a gameplay actor exists, then write the selections
            // so normal player creation consumes the character flag. Do not call the live actor
            // refresh routine during a launch transition: the last run left that request stuck
            // in the game-thread bridge while the level was loading.
            if (!WaitForInitializedState(process, handle, moduleBase, TimeSpan.FromSeconds(30)))
                return process.HasExited
                    ? "Pitfall exited before reaching the verified title-screen state; no launch cheats were changed."
                    : "Pitfall did not reach the verified title-screen state; no launch cheats were changed.";

            var original = new byte[Flags.Length];
            for (int index = 0; index < Flags.Length; index++)
            {
                IntPtr address = AddRva(moduleBase, Flags[index].ModuleRva);
                if (!TryReadByte(handle, address, out original[index]))
                    return $"Pitfall launched, but Gizmo could not read the verified {Flags[index].Name} state. No cheat flags were changed.";
            }

            int writtenCount = 0;
            for (int index = 0; index < Flags.Length; index++)
            {
                byte desired = Flags[index].IsSelected(selection) ? (byte)1 : (byte)0;
                if (!TryWriteByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), desired))
                {
                    RollBack(handle, moduleBase, original, writtenCount);
                    return $"Pitfall launched, but Gizmo could not set {Flags[index].Name}. It restored the flags it had changed.";
                }
                writtenCount++;
            }

            for (int index = 0; index < Flags.Length; index++)
            {
                if (!TryReadByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), out byte actual) ||
                    actual != (Flags[index].IsSelected(selection) ? 1 : 0))
                {
                    RollBack(handle, moduleBase, original, writtenCount);
                    return "Pitfall launched, but cheat state did not verify. Gizmo restored the flags it had changed.";
                }
            }

            return $"Applied {selection.SelectedCount} selected cheat{(selection.SelectedCount == 1 ? "" : "s")} to the verified PC build after startup initialization.";
        }
    }

    private static bool WaitForInitializedState(Process process, SafeProcessHandle handle, IntPtr moduleBase, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow.Add(timeout);
        int stableSamples = 0;
        while (DateTime.UtcNow < deadline)
        {
            if (process.HasExited) return false;
            bool initialized = TryReadUInt32(handle, AddRva(moduleBase, CurrentLifecycleStateRva), out uint currentState) &&
                TryReadUInt32(handle, AddRva(moduleBase, RequestedLifecycleStateRva), out uint requestedState) &&
                currentState == InitializedLifecycleState && requestedState == InitializedLifecycleState;
            stableSamples = initialized ? stableSamples + 1 : 0;
            if (stableSamples >= 4) return true;
            Thread.Sleep(250);
        }
        return false;
    }
    private static void RollBack(SafeProcessHandle handle, IntPtr moduleBase, byte[] original, int writtenCount)
    {
        for (int index = writtenCount - 1; index >= 0; index--)
            TryWriteByte(handle, AddRva(moduleBase, Flags[index].ModuleRva), original[index]);
    }

    private static IntPtr AddRva(IntPtr moduleBase, uint rva) => new(moduleBase.ToInt64() + rva);

    private static bool TryReadUInt32(SafeProcessHandle process, IntPtr address, out uint value)
    {
        byte[] buffer = new byte[sizeof(uint)];
        bool success = ReadProcessMemory(process, address, buffer, new UIntPtr((uint)buffer.Length), out UIntPtr read);
        value = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
        return success && read.ToUInt64() == (ulong)buffer.Length;
    }
    private static bool TryReadByte(SafeProcessHandle process, IntPtr address, out byte value)
    {
        byte[] buffer = new byte[1];
        bool success = ReadProcessMemory(process, address, buffer, new UIntPtr(1), out UIntPtr read);
        value = buffer[0];
        return success && read.ToUInt64() == 1;
    }

    private static bool TryWriteByte(SafeProcessHandle process, IntPtr address, byte value)
    {
        byte[] buffer = [value];
        bool success = WriteProcessMemory(process, address, buffer, new UIntPtr(1), out UIntPtr written);
        return success && written.ToUInt64() == 1;
    }

    private sealed record CheatFlag(string Name, uint ModuleRva, Func<PcLaunchCheatSelection, bool> IsSelected);
    private sealed record ActiveCharacter(string Name, uint ResourceKey);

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
