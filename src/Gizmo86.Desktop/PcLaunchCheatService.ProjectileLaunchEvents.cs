using System.IO.MemoryMappedFiles;

namespace Gizmo86.Desktop.ViewModels;

internal static partial class PcLaunchCheatService
{
    private const int ProjectileLaunchChannelMagic = 0x47504C35;
    private const int ProjectileLaunchRingCapacity = 128;
    private const int ProjectileLaunchRecordBytes = 96;
    private const int ProjectileLaunchChannelBytes = 8 + ProjectileLaunchRingCapacity * ProjectileLaunchRecordBytes;

    internal static bool TryReadNativeProjectileLaunches(int processId, long afterSequence,
        out long totalSequence, out long consumedThrough, out long overwritten,
        out IReadOnlyList<PcNativeProjectileLaunch> events)
    {
        totalSequence = 0;
        consumedThrough = afterSequence;
        overwritten = 0;
        events = [];
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            string name = $@"Local\Gizmo86-ProjectileLaunches-v5-{processId}";
            using MemoryMappedFile mapping = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read);
            using MemoryMappedViewAccessor view = mapping.CreateViewAccessor(0, ProjectileLaunchChannelBytes,
                MemoryMappedFileAccess.Read);
            if (view.ReadInt32(0) != ProjectileLaunchChannelMagic) return false;
            int total = view.ReadInt32(sizeof(int));
            if (total < 0) return false;
            totalSequence = total;
            long oldest = Math.Max(1, (long)total - ProjectileLaunchRingCapacity + 1);
            long firstNew = Math.Max(afterSequence + 1, oldest);
            if (afterSequence + 1 < oldest)
            {
                overwritten = oldest - (afterSequence + 1);
                consumedThrough = oldest - 1;
            }

            var captured = new List<PcNativeProjectileLaunch>(checked((int)Math.Min(total - oldest + 1, ProjectileLaunchRingCapacity)));
            for (long sequence = oldest; sequence <= total; sequence++)
            {
                int index = checked((int)((sequence - 1) % ProjectileLaunchRingCapacity));
                long offset = 2 * sizeof(int) + (long)index * ProjectileLaunchRecordBytes;
                int before = view.ReadInt32(offset);
                if (before != sequence) break;
                uint address = unchecked((uint)view.ReadInt32(offset + 4));
                uint vtableRva = unchecked((uint)view.ReadInt32(offset + 8));
                uint levelCrc = unchecked((uint)view.ReadInt32(offset + 12));
                int tickMs = view.ReadInt32(offset + 16);
                uint projectileTypeIdCandidate = unchecked((uint)view.ReadInt32(offset + 20));
                uint factoryTypeId = unchecked((uint)view.ReadInt32(offset + 24));
                bool isMagicCrystal = (view.ReadInt32(offset + 28) & 1) != 0;
                uint ownerAddress = unchecked((uint)view.ReadInt32(offset + 32));
                uint sourceAddress = unchecked((uint)view.ReadInt32(offset + 36));
                float launchDamage = view.ReadSingle(offset + 40);
                uint launchHitFlags = unchecked((uint)view.ReadInt32(offset + 44));
                bool launchProfileRead = view.ReadInt32(offset + 48) != 0;
                int firstHitState = view.ReadInt32(offset + 52);
                uint firstHitTargetAddress = unchecked((uint)view.ReadInt32(offset + 56));
                uint firstHitTargetId = unchecked((uint)view.ReadInt32(offset + 60));
                uint firstHitLevelCrc = unchecked((uint)view.ReadInt32(offset + 64));
                int firstHitTickMs = view.ReadInt32(offset + 68);
                uint firstHitFlags = unchecked((uint)view.ReadInt32(offset + 72));
                float firstHitHealthBefore = view.ReadSingle(offset + 76);
                float firstHitHealthAfter = view.ReadSingle(offset + 80);
                bool firstHitHealthBeforeValid = view.ReadInt32(offset + 84) != 0;
                bool firstHitHealthAfterValid = view.ReadInt32(offset + 88) != 0;
                uint firstHitResult = unchecked((uint)view.ReadInt32(offset + 92));
                int after = view.ReadInt32(offset);
                if (before != after) break;
                var launch = new PcNativeProjectileLaunch(sequence, address, vtableRva, levelCrc, tickMs,
                    projectileTypeIdCandidate, factoryTypeId, isMagicCrystal, ownerAddress, sourceAddress,
                    launchDamage, launchHitFlags, launchProfileRead, firstHitState, firstHitTargetAddress,
                    firstHitTargetId, firstHitLevelCrc, firstHitTickMs, firstHitFlags,
                    firstHitHealthBefore, firstHitHealthAfter, firstHitHealthBeforeValid,
                    firstHitHealthAfterValid, firstHitResult);
                if (sequence >= firstNew || firstHitState == 2) captured.Add(launch);
                if (sequence >= firstNew) consumedThrough = sequence;
            }
            if (total >= firstNew) consumedThrough = Math.Max(consumedThrough, total);
            events = captured;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or System.Security.SecurityException or ObjectDisposedException)
        {
            return false;
        }
    }
}

internal sealed record PcNativeProjectileLaunch(long Sequence, uint ProjectileAddress,
    uint ProjectileVtableRva, uint LevelCrc, int TickMs, uint ProjectileTypeIdCandidate,
    uint FactoryTypeId, bool IsMagicCrystal, uint OwnerAddress, uint SourceAddress,
    float LaunchDamage, uint LaunchHitFlags, bool LaunchProfileRead, int FirstHitState,
    uint FirstHitTargetAddress, uint FirstHitTargetId, uint FirstHitLevelCrc, int FirstHitTickMs,
    uint FirstHitFlags, float FirstHitHealthBefore, float FirstHitHealthAfter,
    bool FirstHitHealthBeforeValid, bool FirstHitHealthAfterValid, uint FirstHitResult);
