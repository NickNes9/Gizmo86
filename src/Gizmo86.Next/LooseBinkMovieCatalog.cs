using Gizmo86.Core.Media;
using Gizmo86.Core.Archives;

internal sealed record LooseBinkMovie(string RelativePath, string FullPath, long Size, BinkHeader Header);

/// <summary>Finds loose Bink 1 .smo cinematics without opening or decoding their full media payloads.</summary>
internal static class LooseBinkMovieCatalog
{
    internal static IReadOnlyList<ArcEntry> ReadMovieArchiveIndex(string archivePath)
    {
        FileStream stream;
        try { stream = File.OpenRead(archivePath); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return []; }
        using var archive = stream;
        // The retail PC install can ship MOVIES.ARC as a zero-byte placeholder.
        return archive.Length == 0 ? [] : new ArcArchiveReader(archive).Read().Entries;
    }

    public static IReadOnlyList<LooseBinkMovie> Find(string root, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        cancellationToken.ThrowIfCancellationRequested();

        string sourceRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!Directory.Exists(sourceRoot))
            throw new DirectoryNotFoundException($"Movie data folder was not found: {sourceRoot}");

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        };
        var movies = new List<LooseBinkMovie>();
        foreach (string path in Directory.EnumerateFiles(sourceRoot, "*", options)
                     .Where(path => Path.GetExtension(path).Equals(".smo", StringComparison.OrdinalIgnoreCase))
                     .Order(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (TryRead(sourceRoot, path, out LooseBinkMovie? movie)) movies.Add(movie!);
        }
        return movies;
    }

    public static bool TryRead(string root, string path, out LooseBinkMovie? movie)
    {
        movie = null;
        if (!Path.GetExtension(path).Equals(".smo", StringComparison.OrdinalIgnoreCase)) return false;

        string sourceRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string fullPath = Path.GetFullPath(path);
        string relativePath = Path.GetRelativePath(sourceRoot, fullPath);
        if (Path.IsPathRooted(relativePath) || relativePath.Equals("..", StringComparison.Ordinal) ||
            relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return false;

        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: BinkReader.HeaderLength, FileOptions.SequentialScan);
        byte[] prefix = new byte[BinkReader.HeaderLength];
        int read = stream.Read(prefix);
        BinkHeader? header = BinkReader.Read(prefix.AsSpan(0, read));
        if (header is not { Width: > 4, Height: > 4 }) return false;

        movie = new LooseBinkMovie(relativePath.Replace('\\', '/'), fullPath, stream.Length, header);
        return true;
    }
}
