using System.IO.Compression;

namespace Gizmo86.Core.Tests;

// Builds ZIPs a conforming writer would never produce, so the reader's rejection paths can be
// exercised against real archives rather than against a mock.
public static class ModPackageTestZip
{
    public static string WriteTemporary(Action<ZipArchive> populate)
    {
        string path = Path.Combine(Path.GetTempPath(), $"hostile_{Guid.NewGuid():N}.TNT");
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false);
        populate(archive);
        return path;
    }

    public static void AddStored(ZipArchive archive, string name, byte[] bytes)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
        using Stream target = entry.Open();
        target.Write(bytes);
    }
}
