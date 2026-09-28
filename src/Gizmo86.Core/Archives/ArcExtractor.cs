namespace Gizmo86.Core.Archives;

// Hands archive entries out to the filesystem. This is the read-side counterpart to the
// package/install path: it deliberately does not let an entry name steer the target path.
// An entry name is written only if it is a bare file name, checked here rather than
// inherited from the reader, so a caller who builds an ArcArchive directly cannot steer
// an extraction outside the output directory.
public static class ArcExtractor
{
    private const int CopyBufferBytes = 64 * 1024;

    public static string[] ExtractAll(ArcArchiveReader reader, ArcArchive archive, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(outputDirectory);
        RequireWritableTarget(outputDirectory);
        ValidateBeforeAnyWrite(archive);

        var written = new string[archive.Entries.Count];
        for (int index = 0; index < archive.Entries.Count; index++)
            written[index] = CopyEntry(reader, archive.Entries[index], outputDirectory);
        return written;
    }

    public static string ExtractOne(ArcArchiveReader reader, ArcArchive archive, string outputDirectory, string name)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(outputDirectory);
        ArgumentNullException.ThrowIfNull(name);
        RequireWritableTarget(outputDirectory);

        foreach (ArcEntry entry in archive.Entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.Ordinal))
                return CopyEntry(reader, entry, outputDirectory);
        }

        throw new ArgumentException($"The archive '{archive.SourceName}' has no entry named '{name}'.");
    }

    private static void RequireWritableTarget(string outputDirectory)
    {
        // Refused before anything is written: opening entries to learn they had nowhere
        // to go would leave a half-extracted tree. The message mirrors the CLI's other
        // directory checks.
        if (!Directory.Exists(outputDirectory))
            throw new DirectoryNotFoundException($"The output directory does not exist: {outputDirectory}");
    }

    private static void ValidateBeforeAnyWrite(ArcArchive archive)
    {
        // Two refusals that must happen before the first byte is written, so an archive
        // with a catch in it does not land halfway on disk.
        // 1. Every name must be a bare file name (local guard, independent of the reader).
        // 2. On Windows, Win32 strips a trailing dot or space when it creates a file, so
        //    two entries whose names differ only by that suffix would compete for one
        //    file. That is genuine ambiguity, not something to paper over with a rename:
        //    refuse up front, naming both names.
        Dictionary<string, string>? windowsTargets = OperatingSystem.IsWindows()
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : null;

        foreach (ArcEntry entry in archive.Entries)
        {
            string name = RequireBareFile(entry.Name);
            if (windowsTargets is not null)
            {
                string target = name.TrimEnd(' ', '.');
                if (windowsTargets.TryGetValue(target, out string? other))
                    throw new ArgumentException(
                        $"Windows strips trailing dots and spaces from file names, so '{other}' and '{name}' would land on the same file '{target}'. This archive cannot be extracted whole on Windows without renaming an entry.");
                windowsTargets[target] = name;
            }
        }
    }

    private static string RequireBareFile(string name)
    {
        // Written only when the name is a bare file name. Path.GetFileName is the
        // platform's own idea of a leaf, so this also catches the forms the reader
        // rejects without having to re-implement its rules.
        string fileName = Path.GetFileName(name);
        if (fileName.Length == 0 || !string.Equals(fileName, name, StringComparison.Ordinal) || fileName is "." or "..")
            throw new ArgumentException($"Entry name '{name}' is not a bare file name and cannot be extracted.");
        return fileName;
    }

    private static string CopyEntry(ArcArchiveReader reader, ArcEntry entry, string outputDirectory)
    {
        string name = RequireBareFile(entry.Name);

        // FileMode.CreateNew is the no-clobber guarantee: an entry named like a file that
        // already exists is reported rather than silently overwritten, and the message
        // names the file so the user knows which prior extraction stands in the way.
        string target = Path.Combine(outputDirectory, name);
        using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, CopyBufferBytes))
        using (Stream input = reader.OpenEntry(entry))
            input.CopyTo(output, CopyBufferBytes);

        // The open above succeeds with the full name, but Windows strips a trailing dot
        // or space from the name it actually stores. Return the stored name so a caller
        // that compares the entry name against the file on disk sees the rename instead
        // of believing the disk name matched. This is the same trim the pre-scan keys on.
        return Path.Combine(outputDirectory, OperatingSystem.IsWindows() ? name.TrimEnd(' ', '.') : name);
    }
}