using System.IO.Compression;
using System.Text;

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

    private const uint EndOfCentralDirectory = 0x06054b50;
    private const uint CentralFileHeader = 0x02014b50;

    /// <summary>
    /// Rewrites one central directory record so it claims more compressed bytes than the entry
    /// actually holds. The archive still opens as a ZIP and still lists the entry correctly, so
    /// the damage only surfaces when the reader tries to read that entry's data - which is the
    /// point: it proves the framework throws from inside the read loop rather than from the
    /// ZipArchive constructor. Offsets below are the fixed central directory file header layout
    /// (compressed size at +20, name length at +28, extra at +30, comment at +32, name at +46).
    /// </summary>
    public static void InflateEntryCompressedSizeInCentralDirectory(string path, string entryName)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int eocd = LastIndexOf(bytes, EndOfCentralDirectory);
        if (eocd < 0)
            throw new InvalidOperationException("No end-of-central-directory record found.");

        int count = BitConverter.ToUInt16(bytes, eocd + 10);
        int offset = (int)BitConverter.ToUInt32(bytes, eocd + 16);
        byte[] name = Encoding.ASCII.GetBytes(entryName);

        for (int record = 0; record < count; record++)
        {
            if (BitConverter.ToUInt32(bytes, offset) != CentralFileHeader)
                throw new InvalidOperationException("Malformed central directory.");

            int nameLength = BitConverter.ToUInt16(bytes, offset + 28);
            int extraLength = BitConverter.ToUInt16(bytes, offset + 30);
            int commentLength = BitConverter.ToUInt16(bytes, offset + 32);

            if (nameLength == name.Length && bytes.AsSpan(offset + 46, nameLength).SequenceEqual(name))
            {
                uint claimed = BitConverter.ToUInt32(bytes, offset + 20);
                BitConverter.TryWriteBytes(bytes.AsSpan(offset + 20), claimed + 4096);
                File.WriteAllBytes(path, bytes);
                return;
            }

            offset += 46 + nameLength + extraLength + commentLength;
        }

        throw new InvalidOperationException($"No central directory record named '{entryName}'.");
    }

    private static int LastIndexOf(byte[] haystack, uint value)
    {
        byte[] needle = BitConverter.GetBytes(value);
        for (int start = haystack.Length - needle.Length; start >= 0; start--)
        {
            bool hit = true;
            for (int index = 0; index < needle.Length; index++)
            {
                if (haystack[start + index] != needle[index])
                {
                    hit = false;
                    break;
                }
            }

            if (hit)
                return start;
        }

        return -1;
    }
}
