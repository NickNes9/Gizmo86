using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Control;

namespace Gizmo86.Desktop.ViewModels;

internal static partial class PcLaunchCheatService
{
    private const int InstanceBoundsOffset = 0x3C;
    private const int InstanceBoundsLength = 24;
    private const int InstanceBoundsReadLength = InstanceBoundsOffset + InstanceBoundsLength;

    internal static Task<GizmoControlResponse> ReadLevelEntitiesAsync(int processId, string executablePath) =>
        Task.Run(() => ReadLevelEntities(processId, executablePath));

    internal static Task<GizmoControlResponse> FindLevelEntityAsync(int processId, string executablePath,
        uint levelCrc, uint entityId, PcPlacementKind kind) =>
        Task.Run(() => ReadLevelEntities(processId, executablePath, levelCrc, entityId, kind));

    private static GizmoControlResponse ReadLevelEntities(int processId, string executablePath,
        uint? expectedLevelCrc = null, uint? targetId = null, PcPlacementKind? targetKind = null)
    {
        if (!OperatingSystem.IsWindows()) return new(false, "Entity inspection requires Windows.");
        try
        {
            using Process process = Process.GetProcessById(processId);
            ProcessModule? module = process.MainModule;
            if (process.HasExited || module is null ||
                !string.Equals(Path.GetFullPath(module.FileName), Path.GetFullPath(executablePath), StringComparison.OrdinalIgnoreCase) ||
                !HasConfirmedExecutableFile(module.FileName)) return new(false, "The selected, verified Pitfall process is unavailable.");
            using SafeProcessHandle handle = OpenProcess(ProcessQueryInformation | ProcessVmRead, false, checked((uint)processId));
            if (handle.IsInvalid) return new(false, "Windows denied read-only entity inspection.");
            IntPtr moduleBase = module.BaseAddress;
            byte[]? Read(IntPtr address, int count)
            {
                var buffer = new byte[count];
                return ReadProcessMemory(handle, address, buffer, new UIntPtr((uint)count), out UIntPtr read) &&
                    read.ToUInt64() == (ulong)count ? buffer : null;
            }
            bool Initialized() => TryReadUInt32(handle, AddRva(moduleBase, CurrentLifecycleStateRva), out uint current) &&
                TryReadUInt32(handle, AddRva(moduleBase, RequestedLifecycleStateRva), out uint requested) &&
                current == InitializedLifecycleState && requested == InitializedLifecycleState;
            byte[] expected = Convert.FromHexString("558BEC83EC08894DF88B45088378040074218B4D088B51048955FC6A018B4508508B4DFC518B4DF881C19C050000E88D300D008BE55DC20400");
            if (!Initialized() || Read(AddRva(moduleBase, 0x226930), expected.Length) is not byte[] registration ||
                !registration.AsSpan().SequenceEqual(expected)) return new(false, "Entity registration layout is not verified in this loaded build.");
            if (!TryReadActiveCharacter(handle, moduleBase, out ActiveCharacter? actor, out _) || actor is null ||
                !TryReadUInt32(handle, AddAddress(new IntPtr(actor.ActorAddress), PlayerWorldPointerOffset), out uint world) ||
                !IsPlausibleRuntimePointer(world)) return new(false, "No initialized player world is available.");
            IntPtr worldAddress = new((long)world);
            if (!TryReadUInt32(handle, worldAddress, out uint worldType) ||
                worldType != unchecked((uint)(moduleBase.ToInt64() + LevelVtableRva)) ||
                !TryReadUInt32(handle, AddAddress(worldAddress, LevelResourceCrcOffset), out uint levelCrc) || levelCrc == 0)
                return new(false, "The player world does not match the supported level layout.");
            if (expectedLevelCrc is uint expectedLevel && levelCrc != expectedLevel)
                return new(false, "Pitfall is no longer in the selected level.");
            IntPtr map = AddAddress(worldAddress, 0x59c);
            if (Read(map, 20) is not byte[] header) return new(false, "The level entity index is unreadable.");
            uint count = BitConverter.ToUInt32(header, 16);
            uint node = BitConverter.ToUInt32(header, 4);
            if (count > 4096 || (count == 0 && node != 0))
                return new(false, "The entity index exceeds the bounded inspection profile.");
            var visited = new HashSet<uint>();
            var ids = new HashSet<uint>();
            var duplicateIds = new HashSet<uint>();
            var entries = new List<PcLevelEntityObservation>(targetId is null ? (int)count : 1);
            int instanceBoundsCount = 0;
            int zeroIdentityRows = 0;
            int duplicateIdentityRows = 0;
            bool? matchesNpcClass = null;
            uint? expectedVtableRva = targetKind switch
            {
                PcPlacementKind.Explorer => 0x00476400u,
                PcPlacementKind.Shaman => 0x00496C10u,
                _ => null
            };
            for (uint index = 0; index < count; ++index)
            {
                if (!IsPlausibleRuntimePointer(node) || !visited.Add(node) ||
                    Read(new IntPtr((long)node), 20) is not byte[] entry)
                    return new(false, "Entity traversal changed or contains an invalid link; retry after gameplay settles.");
                uint id = BitConverter.ToUInt32(entry, 12), instance = BitConverter.ToUInt32(entry, 16);
                node = BitConverter.ToUInt32(entry, 0);
                if (id == 0)
                {
                    zeroIdentityRows++;
                    continue;
                }
                if (!ids.Add(id))
                {
                    duplicateIdentityRows++;
                    duplicateIds.Add(id);
                    entries.RemoveAll(candidate => candidate.UniqueId == $"0x{id:X8}");
                    continue;
                }
                if (targetId is uint requestedId && id != requestedId) continue;
                uint? vtable = null;
                PcInstanceBounds? instanceBounds = null;
                if (instance != 0)
                {
                    if (!IsPlausibleRuntimePointer(instance) || Read(new IntPtr((long)instance), InstanceBoundsReadLength) is not byte[] entity ||
                        BitConverter.ToUInt32(entity, 4) != id || BitConverter.ToUInt32(entity, 12) != world)
                        return new(false, "An entity identity/world changed during inspection; retry after gameplay settles.");
                    vtable = BitConverter.ToUInt32(entity, 0);
                    if (expectedVtableRva is uint rva)
                        matchesNpcClass = vtable == (ulong)moduleBase.ToInt64() + rva;
                    instanceBounds = TryReadInstanceBounds(entity);
                    if (instanceBounds is not null) instanceBoundsCount++;
                }
                entries.Add(new($"0x{id:X8}", instance == 0 ? null : $"0x{instance:X8}",
                    vtable is uint type ? $"0x{type:X8}" : null, instanceBounds));
            }
            if (node != 0 || Read(map, 20) is not byte[] afterHeader || !afterHeader.AsSpan().SequenceEqual(header) ||
                !Initialized() || !TryReadActiveCharacter(handle, moduleBase, out ActiveCharacter? after, out _) ||
                after?.ActorAddress != actor.ActorAddress ||
                !TryReadUInt32(handle, AddAddress(new IntPtr(actor.ActorAddress), PlayerWorldPointerOffset), out uint afterWorld) ||
                afterWorld != world || !TryReadUInt32(handle, AddAddress(worldAddress, LevelResourceCrcOffset), out uint afterCrc) || afterCrc != levelCrc)
                return new(false, "The level or entity index changed during inspection; retry after gameplay settles.");
            if (targetId is uint requestedTarget)
            {
                if (duplicateIds.Contains(requestedTarget))
                    return new(false, $"Selected pin ID 0x{requestedTarget:X8} appears more than once in the live index; Gizmo will not guess which entity to use.");
                if (entries.Count == 0 || entries[0].InstanceAddress is null)
                    return new(false, $"No loaded entity matches pin ID 0x{requestedTarget:X8}.");
                PcLevelEntityObservation match = entries[0];
                string message = matchesNpcClass switch
                {
                    true => $"Live {targetKind} found ({match.UniqueId}).",
                    false => $"Live ID {match.UniqueId} has an unexpected class.",
                    null => $"Live ID {match.UniqueId} found. Pickup class unconfirmed."
                };
                Vector3? livePosition = null;
                if (matchesNpcClass == true &&
                    match.InstanceAddress is string instanceText &&
                    uint.TryParse(instanceText.AsSpan(2), System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture, out uint instanceAddress) &&
                    Read(AddAddress(new IntPtr((long)instanceAddress), 0x160), 64) is byte[] characterTransform)
                {
                    var candidate = new Vector3(
                        BitConverter.ToSingle(characterTransform, 12 * 4),
                        BitConverter.ToSingle(characterTransform, 13 * 4),
                        BitConverter.ToSingle(characterTransform, 14 * 4));
                    if (float.IsFinite(candidate.X) && float.IsFinite(candidate.Y) && float.IsFinite(candidate.Z) &&
                        MathF.Abs(candidate.X) <= 100_000f && MathF.Abs(candidate.Y) <= 100_000f &&
                        MathF.Abs(candidate.Z) <= 100_000f)
                        livePosition = candidate;
                }
                return new(matchesNpcClass != false, message, match with { LiveCharacterPosition = livePosition });
            }
            return new(true, "Read-only entity index observation. Consistency checks passed; this is not an atomic snapshot or spawn authorization.",
                new { processId, currentLevelCrc = $"0x{levelCrc:X8}", levelName = PcLevelNames.Resolve(levelCrc),
                    observedAtUtc = DateTimeOffset.UtcNow, atomic = false, traversalConsistent = true,
                    indexedEntryCount = count, usableUniqueEntryCount = entries.Count, zeroIdentityRows,
                    duplicateIdentityRows, ambiguousIdentityCount = duplicateIds.Count, instanceBoundsCount,
                    instanceBoundsSource = "EInstance_Data.m_bounds at +0x3C from the instance base; coordinate space is not yet runtime-confirmed.",
                    instanceBoundsNote = "These are engine AABB candidates, not proven exact collision shapes. Values with invalid ordering or non-finite coordinates are omitted.",
                    spawnSupported = false, entries });
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or
            IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException or OverflowException)
        {
            return new(false, $"Could not inspect the entity index: {error.Message}");
        }
    }

    private static PcInstanceBounds? TryReadInstanceBounds(byte[] instance)
    {
        float minX = BitConverter.ToSingle(instance, InstanceBoundsOffset);
        float minY = BitConverter.ToSingle(instance, InstanceBoundsOffset + 4);
        float minZ = BitConverter.ToSingle(instance, InstanceBoundsOffset + 8);
        float maxX = BitConverter.ToSingle(instance, InstanceBoundsOffset + 12);
        float maxY = BitConverter.ToSingle(instance, InstanceBoundsOffset + 16);
        float maxZ = BitConverter.ToSingle(instance, InstanceBoundsOffset + 20);
        const float maximumMagnitude = 100_000f;
        if (!float.IsFinite(minX) || !float.IsFinite(minY) || !float.IsFinite(minZ) ||
            !float.IsFinite(maxX) || !float.IsFinite(maxY) || !float.IsFinite(maxZ) ||
            minX > maxX || minY > maxY || minZ > maxZ ||
            MathF.Abs(minX) > maximumMagnitude || MathF.Abs(minY) > maximumMagnitude || MathF.Abs(minZ) > maximumMagnitude ||
            MathF.Abs(maxX) > maximumMagnitude || MathF.Abs(maxY) > maximumMagnitude || MathF.Abs(maxZ) > maximumMagnitude)
            return null;

        return new(minX, minY, minZ, maxX, maxY, maxZ);
    }
}

internal sealed record PcLevelEntityObservation(string UniqueId, string? InstanceAddress, string? VtableAddress,
    PcInstanceBounds? InstanceBounds, Vector3? LiveCharacterPosition = null);

internal sealed record PcInstanceBounds(float MinX, float MinY, float MinZ, float MaxX, float MaxY, float MaxZ);
