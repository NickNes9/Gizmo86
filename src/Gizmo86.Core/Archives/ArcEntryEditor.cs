namespace Gizmo86.Core.Archives;

/// <summary>Replace one existing PC payload without serializing the table or touching the source.</summary>
public static class ArcEntryEditor
{
    public const int MaxBytes = 128 * 1024 * 1024;

    private static ArcEntry Find(Stream source, string name)
    {
        var archive = new ArcArchiveReader(source, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads).Read();
        var entry = archive.Entries.SingleOrDefault(x => x.Name == name)
            ?? throw new InvalidDataException("No exact ARC entry named " + name);
        if (entry.Size is <= 0 or > MaxBytes)
            throw new InvalidDataException("Entry must be nonempty and at most 128 MiB.");
        return entry;
    }

    private static byte[] Read(Stream source, ArcEntry entry)
    {
        source.Position = entry.Offset;
        byte[] data = new byte[(int)entry.Size];
        source.ReadExactly(data);
        return data;
    }

    public static byte[] Read(string archive, string name)
    {
        using var source = File.OpenRead(archive);
        return Read(source, Find(source, name));
    }

    public static void Replace(string archive, string name, string output, Func<byte[], byte[]> edit)
    {
        string destination = Path.GetFullPath(output);
        if (File.Exists(destination)) throw new IOException("Choose a new output path. Existing files are never replaced.");
        using var source = File.OpenRead(archive);
        var entry = Find(source, name);
        byte[] replacement = edit(Read(source, entry));
        if (replacement.Length != entry.Size)
            throw new InvalidDataException($"Expected {entry.Size} bytes, received {replacement.Length}. Resizing requires a different layout.");
        Stage(source, destination, new Dictionary<ArcEntry, byte[]> { [entry] = replacement });
    }

    internal static void Stage(FileStream source, string output, Dictionary<ArcEntry, byte[]> edits)
    {
        string destination = Path.GetFullPath(output);
        if (File.Exists(destination)) throw new IOException("Choose a new output path.");
        string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try
        {
            using (var target = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                created = true;
                source.Position = 0;
                source.CopyTo(target);
                byte[] buffer = new byte[65536];
                foreach (var (entry, bytes) in edits)
                {
                    source.Position = entry.Offset;
                    for (int pos = 0; pos < bytes.Length; pos += buffer.Length)
                    {
                        int length = Math.Min(buffer.Length, bytes.Length - pos);
                        source.ReadExactly(buffer.AsSpan(0, length));
                        for (int i = 0; i < length;)
                        {
                            if (buffer[i] == bytes[pos + i]) { i++; continue; }
                            int start = i++;
                            while (i < length && buffer[i] != bytes[pos + i]) i++;
                            target.Position = entry.Offset + pos + start;
                            target.Write(bytes, pos + start, i - start);
                        }
                    }
                }
                target.Flush(true);
                if (target.Length != source.Length) throw new InvalidDataException("ARC length changed.");
                // Compare every byte, including padding, the directory and any opaque trailer.
                byte[] before = new byte[65536], after = new byte[65536];
                source.Position = target.Position = 0;
                for (long pos = 0; pos < source.Length; )
                {
                    int n = (int)Math.Min(before.Length, source.Length - pos);
                    source.ReadExactly(before.AsSpan(0, n));
                    target.ReadExactly(after.AsSpan(0, n));
                    foreach (var (entry, replacement) in edits)
                    {
                        long start = Math.Max(pos, entry.Offset), end = Math.Min(pos + n, entry.Offset + entry.Size);
                        if (start < end)
                            replacement.AsSpan((int)(start - entry.Offset), (int)(end - start)).CopyTo(before.AsSpan((int)(start - pos)));
                    }
                    if (!before.AsSpan(0, n).SequenceEqual(after.AsSpan(0, n)))
                        throw new InvalidDataException($"Write verification failed near byte {pos}.");
                    pos += n;
                }
            }
            File.Move(temp, destination);
            created = false;
        }
        finally { if (created) File.Delete(temp); }
    }
}
