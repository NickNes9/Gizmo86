using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;

namespace Gizmo86.Desktop;

internal static class PcLiveDebug
{
    public const int Count = 4;
    private const int Magic = 0x47384432;
    private const int Bytes = sizeof(int) * (1 + Count * 2);
    private static string Name(int pid) => $@"Local\Gizmo86-LiveDebug-v2-{pid}";

    [SupportedOSPlatform("windows")]
    public static bool TryRead(int pid, out int[] requested, out int[] applied)
    {
        requested = new int[Count];
        applied = new int[Count];
        using var map = MemoryMappedFile.OpenExisting(Name(pid), MemoryMappedFileRights.Read);
        using var view = map.CreateViewAccessor(0, Bytes, MemoryMappedFileAccess.Read);
        if (view.ReadInt32(0) != Magic) return false;
        for (int i = 0; i < Count; i++)
        {
            requested[i] = view.ReadInt32((1 + i) * sizeof(int));
            applied[i] = view.ReadInt32((1 + Count + i) * sizeof(int));
        }
        return true;
    }

    [SupportedOSPlatform("windows")]
    public static bool Request(int pid, int feature, bool enabled)
    {
        if ((uint)feature >= Count) return false;
        using var map = MemoryMappedFile.OpenExisting(Name(pid), MemoryMappedFileRights.ReadWrite);
        using var view = map.CreateViewAccessor(0, Bytes, MemoryMappedFileAccess.ReadWrite);
        if (view.ReadInt32(0) != Magic) return false;
        view.Write((1 + feature) * sizeof(int), enabled ? 1 : 0);
        return true;
    }
}
