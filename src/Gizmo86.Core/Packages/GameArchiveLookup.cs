using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Packages;

// Resolves a recipe's (category, name) to the original bytes whose SHA-256 the manifest records.
// Two decisions are load-bearing here. The category selects the archive, because the manifest
// identifies an asset by the pair: resolving by name alone could return the entry of the same name
// from a different archive and record a hash of the wrong file, which is a silent wrong answer
// rather than an error. And each archive is parsed at most once, because ArcArchiveReader.Read
// costs real work on the big ones - datasets.arc is 485 MB - and this type exists so that cost is
// paid once per build rather than once per asset.
public sealed class GameArchiveLookup : IDisposable
{
    private readonly Dictionary<string, FileStream> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ArcArchiveReader> _readers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ArcArchive> _tables = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _archiveNames = [];

    public GameArchiveLookup(IReadOnlyList<(string Name, string Path)> archives)
    {
        try
        {
            foreach ((string name, string path) in archives)
            {
                // The game truncates archive names to eight characters, so the category a recipe
                // uses may be the truncated stem. Both the bare stem and the full file name are
                // accepted rather than deriving one from the other.
                //
                // The dictionaries above compare case-insensitively so that any casing of a
                // category resolves, which makes two names differing only by case the same key.
                // Windows and macOS cannot hold both in one directory, but Linux can, and there
                // the second assignment would silently replace the first: a category present in
                // both would return the wrong archive's bytes, and the displaced stream would be
                // dropped from _files, so Dispose would never close it. That is precisely the
                // silent-wrong-bytes answer and the stranded handle this class exists to prevent,
                // so a collision is refused rather than resolved.
                if (_files.ContainsKey(name))
                {
                    throw new ModPackageException(
                        $"Two archives are named '{name}' when case is ignored, so a category cannot be resolved to one of them.");
                }

                _archiveNames.Add(name);
                _files[name] = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                _readers[name] = new ArcArchiveReader(_files[name]);
            }
        }
        catch
        {
            // A partially-constructed object is never handed to a caller, so Dispose is
            // unreachable on the failure path and IDisposable's promise - no handle outlives
            // the object - would hold only when construction succeeded. That is not a corner
            // case here: the CLI opens every archive the game has from one call, so a single
            // missing or unreadable .arc would strand nineteen handles for the life of the
            // process. Closing what was opened and letting the original exception out is the
            // only thing a caller can be told, because there is no reference to dispose with.
            Dispose();
            throw;
        }
    }

    public byte[] ReadOriginal(string category, string name)
    {
        ArcArchive table = Table(category);

        // No ambiguity check on the entry name, deliberately. ArcArchiveLayout already refuses
        // repeated entry names, so ArcArchiveReader.Read throws before this ever sees a table
        // holding two entries called the same thing. A guard against an impossible state is a
        // claim no test can back, and this plan has already spent a review round on a guard that
        // turned out to be exactly that kind of claim - in the reader, where it was worse, because
        // it rejected a package the writer legitimately produced.
        ArcEntry? match = null;
        foreach (ArcEntry entry in table.Entries)
        {
            if (string.Equals(entry.Name, name, StringComparison.Ordinal))
            {
                match = entry;
                break;
            }
        }

        if (match is null)
        {
            throw new ModPackageException(
                $"The archive for category '{category}' has no entry named '{name}'.");
        }

        using Stream entryStream = _readers[table.SourceName!].OpenEntry(match);
        using var buffer = new MemoryStream();
        entryStream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private ArcArchive Table(string category)
    {
        string file = category.EndsWith(".arc", StringComparison.OrdinalIgnoreCase) ? category : category + ".arc";
        if (!_files.ContainsKey(file))
        {
            throw new ModPackageException(
                $"No archive matches category '{category}'. The installed game has: {string.Join(", ", _archiveNames.Order(StringComparer.Ordinal))}.");
        }

        if (!_tables.TryGetValue(file, out ArcArchive? table))
        {
            table = _readers[file].Read(file);
            _tables[file] = table;
        }

        return table;
    }

    public void Dispose()
    {
        foreach (FileStream file in _files.Values)
            file.Dispose();
    }
}
