using System.IO.MemoryMappedFiles;

namespace Gizmo86.Desktop.ViewModels;

internal static partial class PcLaunchCheatService
{
    private const int ProjectileLaunchChannelMagic = 0x47504C32;
    private const int ProjectileLaunchRingCapacity = 128;
    private const int ProjectileLaunchRecordBytes = 24;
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
            string name = $@"Local\Gizmo86-ProjectileLaunches-v2-{processId}";
            using MemoryMappedFile mapping = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read);
            using MemoryMappedViewAccessor view = mapping.CreateViewAccessor(0, ProjectileLaunchChannelBytes,
                MemoryMappedFileAccess.Read);
            if (view.ReadInt32(0) != ProjectileLaunchChannelMagic) return false;
            int total = view.ReadInt32(sizeof(int));
            if (total < 0) return false;
            totalSequence = total;
            if (total <= afterSequence) return true;

            long first = afterSequence + 1;
            long oldest = Math.Max(1, (long)total - ProjectileLaunchRingCapacity + 1);
            if (first < oldest)
            {
                overwritten = oldest - first;
                first = oldest;
                consumedThrough = first - 1;
            }

            var captured = new List<PcNativeProjectileLaunch>(checked((int)(total - first + 1)));
            for (long sequence = first; sequence <= total; sequence++)
            {
                int index = checked((int)((sequence - 1) % ProjectileLaunchRingCapacity));
                long offset = 2 * sizeof(int) + (long)index * ProjectileLaunchRecordBytes;
                int before = view.ReadInt32(offset);
                if (before != sequence) break;
                uint address = unchecked((uint)view.ReadInt32(offset + 4));
                uint vtableRva = unchecked((uint)view.ReadInt32(offset + 8));
                uint levelCrc = unchecked((uint)view.ReadInt32(offset + 12));
                int tickMs = view.ReadInt32(offset + 16);
                uint typeInfoResourceCrcCandidate = unchecked((uint)view.ReadInt32(offset + 20));
                int after = view.ReadInt32(offset);
                if (before != after) break;
                captured.Add(new(sequence, address, vtableRva, levelCrc, tickMs,
                    typeInfoResourceCrcCandidate));
                consumedThrough = sequence;
            }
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
    uint ProjectileVtableRva, uint LevelCrc, int TickMs, uint TypeInfoResourceCrcCandidate);
