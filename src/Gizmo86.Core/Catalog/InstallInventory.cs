using System.Security.Cryptography;
using System.Buffers.Binary;
using System.Text.Json;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Catalog;

public sealed record InventoryItem(string Id, string File, long Offset, long Length,
    string Sha256, string Signature, string Format, string Coverage, string? Note, int Depth, string? Detail = null);
public sealed record InstallInventory(string Root, IReadOnlyList<InventoryItem> Items)
{
    public IEnumerable<InventoryItem> Search(string text) => Items.Where(x =>
        x.Id.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        x.Format.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        x.Coverage.Contains(text, StringComparison.OrdinalIgnoreCase) ||
        x.Detail?.Contains(text, StringComparison.OrdinalIgnoreCase) == true);
}

// Physical files and archive ranges have independent identities. Names never become output paths.
public static class InstallInventoryReader
{
    public static InstallInventory Read(string root, CancellationToken token = default, Action<string>? progress = null)
    {
        root = Path.GetFullPath(root);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        RejectLinks(root);
        var items = new List<InventoryItem>();
        // Traverse ourselves: no ignored access errors or skipped hidden/system files.
        var pending = new Stack<string>(); pending.Push(root);
        while (pending.TryPop(out string? directory))
        {
            foreach (string child in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested(); RejectLinks(child);
                if (Directory.Exists(child)) { pending.Push(child); continue; }
                string relative = Path.GetRelativePath(root, child).Replace('\\', '/');
                using var source = File.OpenRead(child);
                Add(source, relative, relative, 0, 0, source.Length, items, token);
                progress?.Invoke(relative);
            }
        }
        return new InstallInventory(root, items.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray());
    }

    private static void Add(Stream stream, string id, string file, int depth, long absoluteOffset,
        long length, List<InventoryItem> items, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        byte[] prefix = new byte[(int)Math.Min(length, AssetFormatDetector.ProbeLength)];
        stream.Position = 0; stream.ReadExactly(prefix); stream.Position = 0;
        string hash = Hash(stream, token); stream.Position = 0;
        var format = AssetFormatDetector.Detect(prefix, id.Split('!').Last());
        ArcArchive? archive = null; string? note = null;
        // ARC has no magic. A candidate needs a plausible table offset, or an explicit ARC name.
        bool candidate = id.EndsWith(".arc", StringComparison.OrdinalIgnoreCase) ||
            prefix.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(prefix) >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(prefix) <= length - 4;
        if (candidate && depth < 4 && items.Count < 100_000)
        {
            try { archive = new ArcArchiveReader(stream).Read(id); }
            catch (Exception e) when (e is ArcFormatException or ArgumentException or EndOfStreamException)
            { if (id.EndsWith(".arc", StringComparison.OrdinalIgnoreCase)) note = e.Message; }
        }
        else if (candidate) note = "Container recursion/entry budget reached; complete bytes remain available.";
        string coverage = archive is not null ? "container" : format.Kind == AssetKind.Unknown ? "raw-only/unresolved" : "identified/raw";
        items.Add(new(id, file, absoluteOffset, length, hash, Convert.ToHexString(prefix.AsSpan(0, Math.Min(16, prefix.Length))),
            archive is not null ? "ARC" : format.Name, coverage, note, depth, archive is null ? format.Detail : null));
        if (archive is null) return;
        int index = 0;
        if (items.Count + archive.Entries.Count > 100_000)
        {
            items[^1] = items[^1] with { Note = "Container entry budget reached; complete bytes remain available." };
            return;
        }
        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            using var slice = new BoundedReadStream(stream, entry.Offset, entry.Size);
            // Record ordinal distinguishes duplicate or punctuation-containing names.
            Add(slice, $"{id}!{index++}:{entry.Name}", file, depth + 1, absoluteOffset + entry.Offset,
                entry.Size, items, token);
        }
    }

    public static AssetInspection Inspect(InstallInventory inventory, InventoryItem item, CancellationToken token = default)
    {
        string path = Path.GetFullPath(Path.Combine(inventory.Root, item.File));
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(inventory.Root));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Source escapes install.");
        RejectLinks(path);
        using var source = File.OpenRead(path);
        using var slice = new BoundedReadStream(source, item.Offset, item.Length);
        return AssetInspection.Read(slice, token);
    }

    internal static string Hash(Stream stream, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536]; int n;
        while ((n = stream.Read(buffer)) != 0) { token.ThrowIfCancellationRequested(); hash.AppendData(buffer, 0, n); }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
    internal static void RejectLinks(string path)
    {
        for (string? current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Linked paths are not followed: {current}");
    }
}

public static class InstallRawExporter
{
    public static void Export(InstallInventory inventory, string destination, CancellationToken token = default,
        Action<string>? progress = null)
    {
        destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(inventory.Root));
        if (Contains(root, destination) || Contains(destination, root)) throw new ArgumentException("Export outside the install.");
        if (File.Exists(destination) || Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any())
            throw new IOException("Destination must be new or empty.");
        string parent = Path.GetDirectoryName(destination) ?? throw new ArgumentException("Choose an output folder.");
        Directory.CreateDirectory(parent); InstallInventoryReader.RejectLinks(parent);
        if (Directory.Exists(destination)) InstallInventoryReader.RejectLinks(destination);
        string staging = Path.Combine(parent, ".gizmo-inventory-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            foreach (var item in inventory.Items)
            {
                token.ThrowIfCancellationRequested();
                string sourcePath = Path.GetFullPath(Path.Combine(root, item.File));
                if (!Contains(root, sourcePath)) throw new InvalidDataException("Source escapes install.");
                InstallInventoryReader.RejectLinks(sourcePath);
                using var source = File.OpenRead(sourcePath);
                using var slice = new BoundedReadStream(source, item.Offset, item.Length);
                string output = Path.GetFullPath(Path.Combine(staging, OutputPath(item)));
                if (!Contains(staging, output)) throw new InvalidDataException("Output escapes staging.");
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                using (var target = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
                {
                    byte[] buffer = new byte[65536]; int n;
                    while ((n = slice.Read(buffer)) != 0) { token.ThrowIfCancellationRequested(); target.Write(buffer, 0, n); }
                }
                using var copied = File.OpenRead(output);
                if (InstallInventoryReader.Hash(copied, token) != item.Sha256) throw new IOException($"Source changed: {item.Id}");
                progress?.Invoke(item.Id);
            }
            File.WriteAllText(Path.Combine(staging, "inventory.json"), JsonSerializer.Serialize(inventory, new JsonSerializerOptions { WriteIndented = true }));
            token.ThrowIfCancellationRequested();
            if (Directory.Exists(destination)) Directory.Delete(destination);
            Directory.Move(staging, destination);
        }
        finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
    }
    public static string OutputPath(InventoryItem item) => item.Depth == 0
        ? Path.Combine("files", item.File.Replace('/', Path.DirectorySeparatorChar))
        : Path.Combine("payloads", PayloadName(item.Id));

    public static void SaveInventory(InstallInventory inventory, string path)
    {
        path = Path.GetFullPath(path);
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(inventory.Root));
        if (Contains(root, path)) throw new ArgumentException("Save the inventory outside the install.");
        RejectOutputParent(path);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        JsonSerializer.Serialize(output, inventory, new JsonSerializerOptions { WriteIndented = true });
    }
    private static void RejectOutputParent(string path) => InstallInventoryReader.RejectLinks(Path.GetDirectoryName(path)!);

    public static string PayloadName(string id) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id))).ToLowerInvariant() + ".bin";
    private static bool Contains(string root, string path) => path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
