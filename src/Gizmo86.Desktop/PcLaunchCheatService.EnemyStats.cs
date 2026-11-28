using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace Gizmo86.Desktop.ViewModels;

internal static partial class PcLaunchCheatService
{
    private const uint EnemyDeadFlagInstanceOffset = 0x610;
    private const uint EnemyDyingFlagInstanceOffset = 0x6a4;
    private const uint EnemyVtableScanLimitRva = 0x00499C80;

    // RVAs were mapped from DaveUltra's PC Ghidra project, then checked against
    // the preserved read-only capture of the exact supported executable. These
    // classes are combat enemies; friendly and ambient EIBeast classes are omitted.
    private static readonly IReadOnlyDictionary<uint, string> TrackedEnemyVtableRvas =
        new Dictionary<uint, string>
        {
            [0x0046D1D8] = "Bush Ninja",
            [0x0046FD18] = "Crocodile",
            [0x00473B68] = "Electric Eel",
            [0x00474688] = "Evil Harry (Mega Monkey)",
            [0x00475240] = "Evil Harry",
            [0x00475B30] = "Evil Harry (Snow)",
            [0x00481BE8] = "Henchman",
            [0x004822D0] = "Howler Monkey",
            [0x00489700] = "Mega Monkey Child",
            [0x0048A2C0] = "Mega Monkey",
            [0x0048AFE8] = "Native",
            [0x0048B4F0] = "Ninja Bush",
            [0x0048E8C8] = "Penguin",
            [0x0048F078] = "Piranha",
            [0x00490400] = "Pit Monster",
            [0x00490A40] = "Plant Nox",
            [0x004925A8] = "Porcupine",
            [0x00493EA8] = "Pusca",
            [0x00494398] = "Pusca Minion",
            [0x00496438] = "Scorpion",
            [0x00498660] = "Snow Scarab",
            [0x00498C20] = "Spinjas",
            [0x004999C8] = "Supai"
        };

    internal static Task<PcEnemyDeathSnapshot?> ReadEnemyDeathSnapshotAsync(int processId,
        string expectedExecutablePath) => Task.Run(() => ReadEnemyDeathSnapshot(processId, expectedExecutablePath));

    private static PcEnemyDeathSnapshot? ReadEnemyDeathSnapshot(int processId, string expectedExecutablePath)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            using Process process = Process.GetProcessById(processId);
            ProcessModule? module = process.MainModule;
            if (process.HasExited || module is null ||
                !string.Equals(Path.GetFullPath(module.FileName), Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase) ||
                !HasConfirmedExecutableFile(module.FileName) || module.ModuleMemorySize <= EnemyVtableScanLimitRva)
                return null;

            using SafeProcessHandle handle = OpenProcess(ProcessQueryInformation | ProcessVmRead,
                false, checked((uint)processId));
            if (handle.IsInvalid) return null;
            IntPtr moduleBase = module.BaseAddress;

            byte[]? Read(IntPtr address, int count)
            {
                byte[] buffer = new byte[count];
                return ReadProcessMemory(handle, address, buffer, new UIntPtr((uint)count), out UIntPtr read) &&
                    read.ToUInt64() == (ulong)count ? buffer : null;
            }

            bool Initialized() =>
                TryReadUInt32(handle, AddRva(moduleBase, CurrentLifecycleStateRva), out uint current) &&
                TryReadUInt32(handle, AddRva(moduleBase, RequestedLifecycleStateRva), out uint requested) &&
                current == InitializedLifecycleState && requested == InitializedLifecycleState;

            byte[] expectedRegistration = Convert.FromHexString(
                "558BEC83EC08894DF88B45088378040074218B4D088B51048955FC6A018B4508508B4DFC518B4DF881C19C050000E88D300D008BE55DC20400");
            if (!Initialized() || Read(AddRva(moduleBase, 0x226930), expectedRegistration.Length) is not byte[] registration ||
                !registration.AsSpan().SequenceEqual(expectedRegistration) ||
                !TryReadActiveCharacter(handle, moduleBase, out ActiveCharacter? actor, out _) || actor is null ||
                !TryReadUInt32(handle, AddAddress(new IntPtr(actor.ActorAddress), PlayerWorldPointerOffset), out uint world) ||
                !IsPlausibleRuntimePointer(world))
                return null;

            IntPtr worldAddress = new((long)world);
            if (!TryReadUInt32(handle, worldAddress, out uint worldType) ||
                worldType != unchecked((uint)(moduleBase.ToInt64() + LevelVtableRva)) ||
                !TryReadUInt32(handle, AddAddress(worldAddress, LevelResourceCrcOffset), out uint levelCrc) || levelCrc == 0)
                return null;

            IntPtr map = AddAddress(worldAddress, 0x59c);
            if (Read(map, 20) is not byte[] header) return null;
            uint count = BitConverter.ToUInt32(header, 16);
            uint node = BitConverter.ToUInt32(header, 4);
            if (count > 4096 || (count == 0 && node != 0)) return null;

            var visited = new HashSet<uint>();
            var ids = new HashSet<uint>();
            var duplicateIds = new HashSet<uint>();
            var enemies = new List<PcEnemyDeathObservation>();
            int zeroIdentityRows = 0;
            int duplicateIdentityRows = 0;
            for (uint index = 0; index < count; index++)
            {
                if (!IsPlausibleRuntimePointer(node) || !visited.Add(node) ||
                    Read(new IntPtr((long)node), 20) is not byte[] entry)
                    return null;

                uint id = BitConverter.ToUInt32(entry, 12);
                uint instance = BitConverter.ToUInt32(entry, 16);
                if (id == 0)
                {
                    zeroIdentityRows++;
                    node = BitConverter.ToUInt32(entry, 0);
                    continue;
                }
                if (!ids.Add(id))
                {
                    duplicateIdentityRows++;
                    duplicateIds.Add(id);
                    enemies.RemoveAll(enemy => enemy.EntityId == id);
                    node = BitConverter.ToUInt32(entry, 0);
                    continue;
                }
                if (instance != 0)
                {
                    if (!IsPlausibleRuntimePointer(instance) ||
                        Read(new IntPtr((long)instance), 16) is not byte[] entity ||
                        BitConverter.ToUInt32(entity, 4) != id || BitConverter.ToUInt32(entity, 12) != world)
                        return null;

                    uint vtable = BitConverter.ToUInt32(entity, 0);
                    uint vtableRva = unchecked(vtable - (uint)moduleBase.ToInt64());
                    if (TrackedEnemyVtableRvas.TryGetValue(vtableRva, out string? enemyType))
                    {
                        byte[]? deadFlag = Read(AddAddress(new IntPtr((long)instance), EnemyDeadFlagInstanceOffset), 1);
                        byte[]? dyingFlag = Read(AddAddress(new IntPtr((long)instance), EnemyDyingFlagInstanceOffset), 1);
                        if (deadFlag is null || deadFlag[0] > 1 || dyingFlag is null || dyingFlag[0] > 1) return null;
                        enemies.Add(new(id, enemyType, deadFlag[0] != 0, dyingFlag[0] != 0));
                    }
                }
                node = BitConverter.ToUInt32(entry, 0);
            }

            if (node != 0 || Read(map, 20) is not byte[] afterHeader || !afterHeader.AsSpan().SequenceEqual(header) ||
                !Initialized() || !TryReadActiveCharacter(handle, moduleBase, out ActiveCharacter? after, out _) ||
                after?.ActorAddress != actor.ActorAddress ||
                !TryReadUInt32(handle, AddAddress(new IntPtr(actor.ActorAddress), PlayerWorldPointerOffset), out uint afterWorld) ||
                afterWorld != world ||
                !TryReadUInt32(handle, AddAddress(worldAddress, LevelResourceCrcOffset), out uint afterLevelCrc) ||
                afterLevelCrc != levelCrc)
                return null;

            return new(levelCrc, (int)count, DateTimeOffset.UtcNow, enemies,
                zeroIdentityRows, duplicateIdentityRows, duplicateIds.Count);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception or
            IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException or OverflowException)
        {
            return null;
        }
    }
}

internal sealed record PcEnemyDeathObservation(uint EntityId, string EnemyType, bool IsDead, bool IsDying);

internal sealed record PcEnemyDeathSnapshot(uint LevelCrc, int IndexedEntityCount,
    DateTimeOffset ObservedAtUtc, IReadOnlyList<PcEnemyDeathObservation> Enemies,
    int ZeroIdentityRows = 0, int DuplicateIdentityRows = 0, int AmbiguousIdentityCount = 0);
