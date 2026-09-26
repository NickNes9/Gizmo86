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
            Console.WriteLine($"  {entry.Offset,12}  {entry.Size,12}  {Quoted(entry.Name)}");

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
    // Declared outside the try so a failure anywhere below can still report what the
    // run had already established, and so it can name the side that actually failed
    // rather than always blaming the archive.
    var problems = new List<string>();
    var matchedFiles = new HashSet<string>(StringComparer.Ordinal);
    var collisions = new List<string>();
    string subject = Path.GetFileName(archivePath);
    int matched = 0;

    try
    {
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        var archive = reader.Read(Path.GetFileName(archivePath));

        // A zero-entry archive is legal and the data contains a real 0-byte one, so
        // parsing it as empty is correct. Reporting success for it would not be: the
        // run checked nothing, and "0 of 0" reads as a clean bill of health.
        if (archive.Entries.Count == 0)
        {
            Console.WriteLine($"{archive.SourceName}: the archive contains no entries, so there was nothing to verify.");
            return 1;
        }

        if (!Directory.Exists(looseDirectory))
        {
            Console.WriteLine($"loose tree {looseDirectory}: the directory does not exist, so there was nothing to verify.");
            return 1;
        }

        foreach (var entry in archive.Entries)
        {
            subject = Path.GetFileName(archivePath);
            string loose = Path.Combine(looseDirectory, entry.Name);

            try
            {
                // File.Exists is also false for a name that is a directory or that the
                // ACL denies, so the wording must not claim the file is absent.
                if (!File.Exists(loose))
                {
                    problems.Add($"MISMATCH missing or unreadable in the loose tree: {Quoted(entry.Name)}");
                    continue;
                }

                if (new FileInfo(loose).Length != entry.Size)
                {
                    problems.Add($"MISMATCH size differs: {Quoted(entry.Name)} archive={entry.Size} loose={new FileInfo(loose).Length}");
                    continue;
                }

                subject = Quoted(entry.Name);
                byte[] archiveHash;
                using (var entryStream = reader.OpenEntry(entry))
                    archiveHash = SHA256.HashData(entryStream);

                subject = loose;
                byte[] looseHash;
                using (var looseStream = File.OpenRead(loose))
                    looseHash = SHA256.HashData(looseStream);

                if (!archiveHash.AsSpan().SequenceEqual(looseHash))
                {
                    problems.Add($"MISMATCH hash differs: {Quoted(entry.Name)}");
                    continue;
                }

                matched++;

                // Counted per physical loose file, not per entry name string: two
                // entries that differ only in trailing space or case reach the same
                // file on Windows, and the raw names would keep them two apart. Only
                // entries that actually matched are added, so on a platform that
                // keeps those names distinct the keys cannot collide and the count
                // still equals the number of files read.
                matchedFiles.Add(CollisionKey(entry.Name));
            }
            catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
            {
                // One unreadable loose file must not discard the entries already
                // checked, so the failure is recorded and the run carries on.
                problems.Add($"UNREADABLE {subject}: {error.Message}");
            }
        }

        subject = looseDirectory;
        var looseNames = Directory.EnumerateFiles(looseDirectory)
            .Select(Path.GetFileName)
            .OfType<string>()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        var looseNameSet = looseNames.ToHashSet(StringComparer.Ordinal);
        var archiveNames = archive.Entries.Select(entry => entry.Name).ToHashSet(StringComparer.Ordinal);

        // Win32 strips trailing spaces and dots from a path component and compares
        // names case-insensitively, so a loose file can be the very same asset under
        // a name that is not an exact ordinal match - the real data has 18 such
        // entries. Names here are never trimmed, folded or rewritten: the reader's
        // contract is to reproduce them byte-for-byte, so normalising would destroy
        // the property ticket 3 depends on. A non-exact match is reported as a
        // naming difference against the entry it collides with, never as a data
        // mismatch and never quietly counted as matched. No OS guard, because this
        // reports a discrepancy rather than resolving a path, so the same report is
        // the right one on every platform.
        var collidable = archive.Entries
            .Where(entry => !looseNameSet.Contains(entry.Name))
            .GroupBy(entry => CollisionKey(entry.Name), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(entry => entry.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);

        var extras = new List<string>();
        foreach (string name in looseNames)
        {
            if (archiveNames.Contains(name))
                continue;

            if (collidable.TryGetValue(CollisionKey(name), out var entryNames))
                collisions.Add($"NAME COLLISION loose {Quoted(name)} is archive entry {Describe(entryNames)} under a different name - a naming difference, not a data mismatch");
            else
                extras.Add(name);
        }

        string summary = $"{archive.SourceName}: {matched} of {archive.Entries.Count} entries match";
        if (collisions.Count > 0 || matchedFiles.Count != matched)
            summary += $" ({matched} entries read {matchedFiles.Count} distinct loose file(s))";
        if (collisions.Count > 0)
            summary += $"; {collisions.Count} name collision(s) noted below";

        Console.WriteLine($"{summary} {looseDirectory}");

        foreach (string problem in problems)
            Console.WriteLine($"  {problem}");

        foreach (string collision in collisions)
            Console.WriteLine($"  {collision}");

        if (extras.Count > 0)
        {
            // Names are quoted, so the separator cannot be confused with a space inside
            // a name, and the list is capped so a whole loose tree cannot become one
            // unreadable line. Everything cut is accounted for rather than dropped.
            const int ExtrasShown = 20;
            string shown = string.Join(", ", extras.Take(ExtrasShown).Select(Quoted));
            string omitted = extras.Count > ExtrasShown
                ? $", and {extras.Count - ExtrasShown} more not shown"
                : string.Empty;

            Console.WriteLine($"  {extras.Count} loose file(s) are not archive entries: {shown}{omitted}");

            // Only worth saying when it is actually on the list, which it is for a tree
            // this tool extracted but not for an arbitrary directory of loose assets.
            if (extras.Contains("files.list", StringComparer.Ordinal))
                Console.WriteLine("  (a files.list here is the extractor's own manifest, not a game asset)");
        }

        return problems.Count == 0 ? 0 : 1;
    }
    catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        // A run that dies part way through still shows the problems it had found.
        foreach (string problem in problems)
            Console.WriteLine($"  {problem}");

        Console.Error.WriteLine($"{subject}: {error.Message}");
        return 1;
    }
}

// Names are printed inside double quotes everywhere, so a leading or trailing space is
// visible rather than invisible, and a name reads the same way in `list` and `verify`.
static string Quoted(string name) => $"\"{name.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";

// The key exists only to find a colliding entry, never to rewrite a name.
static string CollisionKey(string name) => name.TrimEnd(' ', '.').ToUpperInvariant();

static string Describe(string[] entryNames) => entryNames.Length == 1
    ? Quoted(entryNames[0])
    : $"one of {string.Join(", ", entryNames.Select(Quoted))}";
