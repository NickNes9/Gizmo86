using System.Buffers.Binary;
using System.Text;

namespace Gizmo86.Core.Tests;

internal static class DiscImageFixture
{
    public const int SectorSize = 2048;
    public const uint RootSector = 20;

    internal sealed record Entry(string Name, uint Sector, uint Size, bool IsDirectory = false);
    internal sealed record XboxFile(
        string Name,
        uint Sector,
        byte[] Payload,
        bool IsDirectory = false,
        IReadOnlyList<XboxFile>? Children = null);

    public static byte[] BuildIso(IReadOnlyList<Entry> rootEntries,
        IReadOnlyDictionary<uint, Entry[]>? childDirectories = null,
        IReadOnlyDictionary<uint, byte[]>? filePayloads = null)
    {
        uint lastSector = RootSector;
        foreach (Entry entry in rootEntries.Concat(childDirectories?.Values.SelectMany(entries => entries) ?? []))
            lastSector = Math.Max(lastSector, checked(entry.Sector + Math.Max(1u, (entry.Size + SectorSize - 1) / SectorSize) - 1));
        if (childDirectories is not null)
            foreach (uint sector in childDirectories.Keys) lastSector = Math.Max(lastSector, sector);
        if (filePayloads is not null)
            foreach (var (sector, payload) in filePayloads)
                lastSector = Math.Max(lastSector, checked(sector + (uint)Math.Max(1, (payload.Length + SectorSize - 1) / SectorSize) - 1));

        var image = new byte[checked((int)(lastSector + 1) * SectorSize)];
        WriteIsoDescriptor(image);
        WriteDirectory(image, RootSector, RootSector, rootEntries);
        if (childDirectories is not null)
            foreach (var (sector, entries) in childDirectories)
                WriteDirectory(image, sector, RootSector, entries);
        if (filePayloads is not null)
            foreach (var (sector, payload) in filePayloads)
                payload.CopyTo(image, checked((int)sector * SectorSize));
        return image;
    }

    public static byte[] BuildXbox(string filename, uint fileSector, byte[] payload) =>
        BuildXbox([new XboxFile(filename, fileSector, payload)]);

    public static byte[] BuildXbox(IReadOnlyList<XboxFile> files)
    {
        if (files.Count == 0) throw new ArgumentException("At least one Xbox root entry is required.", nameof(files));
        byte[] rootDirectory = EncodeXboxDirectory(files);
        var directoryData = new List<(uint Sector, byte[] Bytes)> { (RootSector, rootDirectory) };
        var fileData = new List<(uint Sector, byte[] Bytes)>();
        CollectPayloads(files, directoryData, fileData);
        uint lastSector = 33;
        foreach (var (sector, bytes) in directoryData.Concat(fileData))
            lastSector = Math.Max(lastSector, checked(sector + (uint)Math.Max(1,
                (bytes.Length + SectorSize - 1) / SectorSize) - 1));
        var image = new byte[checked((int)(lastSector + 1) * SectorSize)];
        int header = 32 * SectorSize;
        "MICROSOFT*XBOX*MEDIA"u8.CopyTo(image.AsSpan(header));
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(header + 20), RootSector);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(header + 24), (uint)rootDirectory.Length);
        foreach (var (sector, bytes) in directoryData.Concat(fileData))
            bytes.CopyTo(image, checked((int)sector * SectorSize));
        return image;
    }

    private static byte[] EncodeXboxDirectory(IReadOnlyList<XboxFile> files)
    {
        var names = files.Select(file => Encoding.ASCII.GetBytes(file.Name)).ToArray();
        if (names.Any(name => name.Length is 0 or > byte.MaxValue))
            throw new ArgumentOutOfRangeException(nameof(files), "Xbox fixture names must contain 1 to 255 bytes.");
        int[] offsets = new int[files.Count];
        int length = 0;
        for (int index = 0; index < files.Count; index++)
        {
            offsets[index] = length;
            length = checked(length + Align4(14 + names[index].Length));
        }
        if (length / 4 > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(files), "Xbox fixture directory exceeds the link range.");

        var data = new byte[length];
        for (int index = 0; index < files.Count; index++)
        {
            XboxFile file = files[index];
            int at = offsets[index];
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at + 4), file.Sector);
            byte[] contents = file.IsDirectory
                ? EncodeXboxDirectory(file.Children ?? [])
                : file.Payload;
            if (!file.IsDirectory && file.Children is { Count: > 0 })
                throw new ArgumentException($"Xbox file '{file.Name}' cannot contain child entries.", nameof(files));
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at + 8), checked((uint)contents.Length));
            data[at + 12] = file.IsDirectory ? (byte)16 : (byte)0;
            data[at + 13] = checked((byte)names[index].Length);
            names[index].CopyTo(data, at + 14);
        }

        // The record at offset zero is the directory's entry point and zero is also the
        // filesystem's null-link value, so only later records can be linked targets.
        // Alternate left/right links to cover both traversal branches with any list size.
        for (int index = 0; index < files.Count - 1; index++)
        {
            int at = offsets[index];
            ushort next = checked((ushort)(offsets[index + 1] / 4));
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at + (index % 2 == 0 ? 2 : 0)), next);
        }
        return data;
    }

    private static void CollectPayloads(
        IReadOnlyList<XboxFile> files,
        List<(uint Sector, byte[] Bytes)> directories,
        List<(uint Sector, byte[] Bytes)> payloads)
    {
        foreach (XboxFile file in files)
        {
            if (file.IsDirectory)
            {
                byte[] childDirectory = EncodeXboxDirectory(file.Children ?? []);
                directories.Add((file.Sector, childDirectory));
                CollectPayloads(file.Children ?? [], directories, payloads);
            }
            else
            {
                payloads.Add((file.Sector, file.Payload));
            }
        }
    }

    private static int Align4(int value) => checked((value + 3) & ~3);

    private static void WriteIsoDescriptor(byte[] image)
    {
        int at = 16 * SectorSize;
        image[at] = 1;
        "CD001"u8.CopyTo(image.AsSpan(at + 1));
        image[at + 6] = 1;
        WriteBothEndian16(image.AsSpan(at + 128), SectorSize);
        byte[] rootRecord = IsoRecord([0], RootSector, SectorSize, isDirectory: true);
        rootRecord.CopyTo(image, at + 156);
    }

    private static void WriteDirectory(byte[] image, uint sector, uint parentSector, IReadOnlyList<Entry> entries)
    {
        var records = new List<byte[]>
        {
            IsoRecord([0], sector, SectorSize, isDirectory: true),
            IsoRecord([1], parentSector, SectorSize, isDirectory: true)
        };
        records.AddRange(entries.Select(entry => IsoRecord(Encoding.ASCII.GetBytes(entry.Name), entry.Sector,
            entry.Size, entry.IsDirectory)));
        int total = records.Sum(record => record.Length);
        if (total > SectorSize) throw new ArgumentException("Synthetic directory does not fit in one sector.", nameof(entries));

        int offset = checked((int)sector * SectorSize);
        foreach (byte[] record in records)
        {
            record.CopyTo(image, offset);
            offset += record.Length;
        }
    }

    private static byte[] IsoRecord(byte[] name, uint sector, uint size, bool isDirectory)
    {
        int length = 33 + name.Length + (name.Length % 2 == 0 ? 1 : 0);
        var record = new byte[length];
        record[0] = checked((byte)length);
        WriteBothEndian32(record.AsSpan(2), sector);
        WriteBothEndian32(record.AsSpan(10), size);
        record[18] = 126; // 2026, as years since 1900.
        record[19] = 1;
        record[20] = 1;
        record[25] = isDirectory ? (byte)2 : (byte)0;
        WriteBothEndian16(record.AsSpan(28), 1);
        record[32] = checked((byte)name.Length);
        name.CopyTo(record, 33);
        return record;
    }

    private static void WriteBothEndian16(Span<byte> destination, int value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(destination, checked((ushort)value));
        BinaryPrimitives.WriteUInt16BigEndian(destination[2..], checked((ushort)value));
    }

    private static void WriteBothEndian32(Span<byte> destination, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(destination, value);
        BinaryPrimitives.WriteUInt32BigEndian(destination[4..], value);
    }
}
