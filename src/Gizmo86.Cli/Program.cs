using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core;
using Gizmo86.Core.Archives;

if (args.Length == 2 && string.Equals(args[0], "scan", StringComparison.OrdinalIgnoreCase))
    return Scan(args[1]);

if (args.Length == 3 && string.Equals(args[0], "arc", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "list", StringComparison.OrdinalIgnoreCase))
    return List(args[2]);

if (args.Length == 5 && string.Equals(args[0], "arc", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "verify", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[3], "--against", StringComparison.OrdinalIgnoreCase))
    return Verify(args[2], args[4]);

Console.Error.WriteLine("Usage:");
Console.Error.WriteLine("  gizmo86 scan <PC game folder>");
Console.Error.WriteLine("  gizmo86 arc list <archive>");
Console.Error.WriteLine("  gizmo86 arc verify <archive> --against <loose-dir>");
return 2;

int Scan(string path)
{
    try
    {
        var snapshot = GameInstallScanner.Scan(path);
        Console.WriteLine(JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine(error.Message);
        return 1;
    }
}

int List(string archivePath)
{
    try
    {
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read(Path.GetFileName(archivePath));

        Console.WriteLine($"{archive.SourceName}: {archive.Entries.Count} entries, {archive.Length} bytes, table at {archive.Header.TableOffset}");
        foreach (var entry in archive.Entries)
            Console.WriteLine($"  {entry.Offset,12}  {entry.Size,12}  {entry.Name}");

        return 0;
    }
    catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{Path.GetFileName(archivePath)}: {error.Message}");
        return 1;
    }
}

int Verify(string archivePath, string looseDirectory)
{
    try
    {
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read(Path.GetFileName(archivePath));

        var problems = new List<string>();
        int matched = 0;

        foreach (var entry in archive.Entries)
        {
            string loose = Path.Combine(looseDirectory, entry.Name);
            if (!File.Exists(loose))
            {
                problems.Add($"not in the loose tree: {entry.Name}");
                continue;
            }

            if (new FileInfo(loose).Length != entry.Size)
            {
                problems.Add($"size differs: {entry.Name} archive={entry.Size} loose={new FileInfo(loose).Length}");
                continue;
            }

            byte[] archiveHash;
            using (var entryStream = reader.OpenEntry(entry))
                archiveHash = SHA256.HashData(entryStream);

            byte[] looseHash;
            using (var looseStream = File.OpenRead(loose))
                looseHash = SHA256.HashData(looseStream);

            if (!archiveHash.AsSpan().SequenceEqual(looseHash))
            {
                problems.Add($"hash differs: {entry.Name}");
                continue;
            }

            matched++;
        }

        var archiveNames = archive.Entries.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);
        var extras = Directory.EnumerateFiles(looseDirectory)
            .Select(Path.GetFileName)
            .Where(name => name is not null && !archiveNames.Contains(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Console.WriteLine($"{archive.SourceName}: {matched} of {archive.Entries.Count} entries match {looseDirectory}");
        foreach (string problem in problems)
            Console.WriteLine($"  MISMATCH {problem}");

        if (extras.Length > 0)
        {
            Console.WriteLine($"  {extras.Length} file(s) in the loose tree are not archive entries: {string.Join(", ", extras)}");
            Console.WriteLine("  (a files.list here is the extractor's own manifest, not a game asset)");
        }

        return problems.Count == 0 ? 0 : 1;
    }
    catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"{Path.GetFileName(archivePath)}: {error.Message}");
        return 1;
    }
}
