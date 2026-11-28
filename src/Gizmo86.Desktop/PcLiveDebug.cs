using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;

namespace Gizmo86.Desktop;

internal static class PcLiveDebug
{
    public const int Count = 7;
    private const int Magic = 0x47384437;
    private const int MenuOffset = sizeof(int) * (1 + Count * 2);
    private const int CameraSmoothingOffset = MenuOffset + sizeof(int);
    private const int Bytes = CameraSmoothingOffset + sizeof(int);
    private static string Name(int pid) => $@"Local\Gizmo86-LiveDebug-v7-{pid}";

    [SupportedOSPlatform("windows")]
    public static bool TryRead(int pid, out int[] requested, out int[] applied) =>
        TryRead(pid, out requested, out applied, out _, out _);

    [SupportedOSPlatform("windows")]
    public static bool TryRead(int pid, out int[] requested, out int[] applied, out int menu)
        => TryRead(pid, out requested, out applied, out menu, out _);

    [SupportedOSPlatform("windows")]
    public static bool TryRead(int pid, out int[] requested, out int[] applied, out int menu,
        out int cameraSmoothing)
    {
        requested = new int[Count];
        applied = new int[Count];
        menu = 0;
        cameraSmoothing = 25;
        using var map = MemoryMappedFile.OpenExisting(Name(pid), MemoryMappedFileRights.Read);
        using var view = map.CreateViewAccessor(0, Bytes, MemoryMappedFileAccess.Read);
        if (view.ReadInt32(0) != Magic) return false;
        for (int i = 0; i < Count; i++)
        {
            requested[i] = view.ReadInt32((1 + i) * sizeof(int));
            applied[i] = view.ReadInt32((1 + Count + i) * sizeof(int));
        }
        menu = view.ReadInt32(MenuOffset);
        cameraSmoothing = Math.Clamp(view.ReadInt32(CameraSmoothingOffset), 0, 100);
        return true;
    }

    [SupportedOSPlatform("windows")]
    public static bool SetCameraSmoothing(int pid, int value)
    {
        using var map = MemoryMappedFile.OpenExisting(Name(pid), MemoryMappedFileRights.ReadWrite);
        using var view = map.CreateViewAccessor(0, Bytes, MemoryMappedFileAccess.ReadWrite);
        if (view.ReadInt32(0) != Magic) return false;
        view.Write(CameraSmoothingOffset, Math.Clamp(value, 0, 100));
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
