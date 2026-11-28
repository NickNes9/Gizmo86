using System.IO.MemoryMappedFiles;

namespace Gizmo86.Desktop.ViewModels;

internal static partial class PcLaunchCheatService
{
    private const int EnemyDeathChannelMagic = 0x474B4437;
    private const int EnemyDeathRingCapacity = 128;
    private const int EnemyDeathRecordBytes = 56;
    private const int EnemyDeathChannelBytes = 8 + EnemyDeathRingCapacity * EnemyDeathRecordBytes;

    internal static bool TryReadNativeEnemyDeaths(int processId, long afterSequence,
        out long totalSequence, out long consumedThrough, out long overwritten,
        out IReadOnlyList<PcNativeEnemyDeath> events) =>
        TryReadNativeEnemyDeaths(processId, afterSequence, out totalSequence, out consumedThrough,
            out overwritten, out events, out _);

    internal static bool TryReadNativeEnemyDeaths(int processId, long afterSequence,
        out long totalSequence, out long consumedThrough, out long overwritten,
        out IReadOnlyList<PcNativeEnemyDeath> events, out string? failureReason)
    {
        totalSequence = 0;
        consumedThrough = afterSequence;
        overwritten = 0;
        events = [];
        failureReason = null;
        if (!OperatingSystem.IsWindows())
        {
            failureReason = "Native enemy events require Windows.";
            return false;
        }
        try
        {
            string name = $@"Local\Gizmo86-EnemyDeaths-v7-{processId}";
            using MemoryMappedFile mapping = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read);
            using MemoryMappedViewAccessor view = mapping.CreateViewAccessor(0, EnemyDeathChannelBytes, MemoryMappedFileAccess.Read);
            if (view.ReadInt32(0) != EnemyDeathChannelMagic)
            {
                failureReason = "The helper's enemy-event channel version does not match this Gizmo source.";
                return false;
            }
            int total = view.ReadInt32(sizeof(int));
            if (total < 0)
            {
                failureReason = "The helper returned an invalid enemy-event sequence.";
                return false;
            }
            totalSequence = total;
            if (total <= afterSequence) return true;

            long first = afterSequence + 1;
            long oldest = Math.Max(1, (long)total - EnemyDeathRingCapacity + 1);
            if (first < oldest)
            {
                overwritten = oldest - first;
                first = oldest;
                consumedThrough = first - 1;
            }

            var captured = new List<PcNativeEnemyDeath>(checked((int)(total - first + 1)));
            for (long sequence = first; sequence <= total; sequence++)
            {
                int index = checked((int)((sequence - 1) % EnemyDeathRingCapacity));
                long offset = 2 * sizeof(int) + (long)index * EnemyDeathRecordBytes;
                int before = view.ReadInt32(offset);
                if (before != sequence) break;
                uint entityId = unchecked((uint)view.ReadInt32(offset + 4));
                uint vtableRva = unchecked((uint)view.ReadInt32(offset + 8));
                uint levelCrc = unchecked((uint)view.ReadInt32(offset + 12));
                int tickMs = view.ReadInt32(offset + 16);
                uint lastHitSourceVtableRva = unchecked((uint)view.ReadInt32(offset + 20));
                uint lastHitFlags = unchecked((uint)view.ReadInt32(offset + 24));
                int lastHitAgeMs = view.ReadInt32(offset + 28);
                bool lastHitSourceEqualsPlayer = view.ReadInt32(offset + 32) == 1;
                int lastHitSourceIsPlayerType = view.ReadInt32(offset + 36);
                if (lastHitSourceIsPlayerType is < -1 or > 1) lastHitSourceIsPlayerType = -1;
                int lastHitProjectileFiredByPlayer = view.ReadInt32(offset + 40);
                if (lastHitProjectileFiredByPlayer is < 0 or > 1) lastHitProjectileFiredByPlayer = 0;
                bool lastHitCrossedHealthZero = view.ReadInt32(offset + 44) == 1;
                int lastHitTickMs = view.ReadInt32(offset + 48);
                bool lastHitCausedDeath = view.ReadInt32(offset + 52) == 1;
                int after = view.ReadInt32(offset);
                if (before != after) break;
                string enemyType = TrackedEnemyVtableRvas.TryGetValue(vtableRva, out string? knownType)
                    ? knownType
                    : $"Unmapped EIBeast 0x{vtableRva:X8}";
                captured.Add(new(sequence, entityId, vtableRva, levelCrc, tickMs, enemyType,
                    lastHitSourceVtableRva, lastHitFlags, lastHitAgeMs, lastHitSourceEqualsPlayer,
                    lastHitSourceIsPlayerType, lastHitProjectileFiredByPlayer, lastHitCrossedHealthZero,
                    lastHitTickMs, lastHitCausedDeath));
                consumedThrough = sequence;
            }
            events = captured;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or System.Security.SecurityException or ObjectDisposedException)
        {
            failureReason = $"{error.GetType().Name}: {error.Message}";
            return false;
        }
    }
}

internal sealed record PcNativeEnemyDeath(long Sequence, uint EntityId, uint VtableRva,
    uint LevelCrc, int TickMs, string EnemyType, uint LastHitSourceVtableRva,
    uint LastHitFlags, int LastHitAgeMs, bool LastHitSourceEqualsPlayer,
    int LastHitSourceIsPlayerType, int LastHitProjectileFiredByPlayer,
    bool LastHitCrossedHealthZero, int LastHitTickMs, bool LastHitCausedDeath);
