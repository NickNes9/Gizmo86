using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Export;

// Mirrors the game's archive tree onto disk: Category/entryName, one directory per canonical
// category. Raw is always written; the ExportOptions flags add decoded artifacts next to it.
// A decoded artifact is a convenience, so a failure to decode is a note, never a stop: the raw
// copy is already on disk by then, and refusing to finish would throw away a file the caller
// can still use.
public static class AssetExporter
{
    public static IReadOnlyList<ExportArtifact> Export(
        string dataDirectory,
        string outputDirectory,
        ExportOptions options,
        string? category = null,
        string? entryName = null,
        Action<string>? note = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (entryName is not null && category is null)
            throw new ArgumentException("An entry filter also requires a category filter.", nameof(entryName));

        IReadOnlyList<ArchiveDiscovery> discoveries = GameDataCatalog.Discover(dataDirectory);
        // Every archive that read, not only the ones that hold something. movies.arc is 0 bytes
        // and is a real, readable category that ships no entries on PC; dropping it here made
        // `export --category Movies` fail as "not found", left a whole-game export one directory
        // short of the categories it can actually name, and made the "catalog holds" list below
        // undercount itself. An empty archive contributes no artifacts, so nothing else moves.
        var readable = discoveries.Where(d => d.Category is not null).ToArray();
        var selected = readable
            .Where(d => category is null || MatchesCategory(d, category))
            .ToArray();
        if (selected.Length == 0)
        {
            string known = string.Join(", ", readable.Select(d => d.Category).Order(StringComparer.Ordinal));
            throw new ArgumentException(category is null
                ? $"No readable archives were found in {dataDirectory}."
                : $"Category '{category}' not found. The catalog holds: {known}.", nameof(category));
        }

        Directory.CreateDirectory(outputDirectory);
        var artifacts = new List<ExportArtifact>();
        bool matchedEntry = entryName is null;

        foreach (ArchiveDiscovery discovery in selected)
        {
            string categoryName = discovery.Category!;
            string categoryDirectory = Path.Combine(outputDirectory, categoryName);
            Directory.CreateDirectory(categoryDirectory);

            // Per category directory, not per run: two categories may each hold an entry
            // called "readme", and neither is a collision with the other. One shared set
            // would rename the second to readme_2 in a directory that never had the first.
            var writtenKeys = new HashSet<string>(StringComparer.Ordinal);

            using (var file = File.OpenRead(Path.Combine(dataDirectory, discovery.Archive)))
            {
                var reader = new ArcArchiveReader(file);
                ArcArchive archive = reader.Read(discovery.Archive);
                foreach (ArcEntry entry in archive.Entries)
                {
                    if (entryName is not null && !string.Equals(entry.Name, entryName, StringComparison.Ordinal))
                        continue;
                    matchedEntry = true;
                    ExportEntry(reader, entry, categoryName, discovery.Archive, categoryDirectory, options, artifacts, writtenKeys, note);
                }
            }
        }

        if (!matchedEntry)
            throw new ArgumentException($"No entry named '{entryName}' exists in category '{category}'.", nameof(entryName));

        if (options.WriteManifest)
        {
            var manifest = new ExportManifest(
                ExportManifestJson.SchemaVersion,
                ExportManifestJson.ExportVersion,
                new ExportSource(Path.GetFullPath(dataDirectory)),
                artifacts);
            File.WriteAllBytes(Path.Combine(outputDirectory, "manifest.json"), ExportManifestJson.Serialize(manifest));
        }

        return artifacts;
    }

    // A caller may name a category canonically ("Textures"), by the archive file ("textures.arc"),
    // or by the bare eight-character stem the game actually uses ("characte", which maps to
    // "Characters"). The stem is not derivable from the category, so it is a third accepted
    // spelling rather than a special case: without it the truncated names the game's own
    // archives carry would be unaddressable.
    private static bool MatchesCategory(ArchiveDiscovery discovery, string category)
        => string.Equals(discovery.Category, category, StringComparison.OrdinalIgnoreCase)
        || string.Equals(discovery.Archive, category, StringComparison.OrdinalIgnoreCase)
        || string.Equals(Path.GetFileNameWithoutExtension(discovery.Archive), category, StringComparison.OrdinalIgnoreCase);

    private static void ExportEntry(
        ArcArchiveReader reader, ArcEntry entry, string category, string archiveName, string categoryDirectory,
        ExportOptions options, List<ExportArtifact> artifacts, HashSet<string> writtenKeys, Action<string>? note)
    {
        string crc = entry.StoredCrc.ToString("X8");

        {
            string target = ResolveName(entry.Name, writtenKeys);
            string path = Path.Combine(categoryDirectory, target);
            string hash;
            long size;
            using (Stream source = reader.OpenEntry(entry))
                hash = CopyAndHash(source, path, out size);
            artifacts.Add(new ExportArtifact(category, archiveName, entry.Name, ExportConversions.FormatRaw,
                Relative(category, target), size, hash, crc, null, false));
        }

        bool decodeWanted = options.WritePng || options.WriteJpeg || options.WriteBmp || options.WriteDds;
        if (!decodeWanted)
            return;

        byte[] bytes;
        using (Stream source = reader.OpenEntry(entry))
        {
            using var buffer = new MemoryStream();
            source.CopyTo(buffer);
            bytes = buffer.ToArray();
        }

        if (options.WritePng || options.WriteJpeg || options.WriteBmp)
        {
            TxflTexture texture;
            try { texture = TxflCodec.Decode(bytes); }
            catch (TxflException error) { note?.Invoke($"SKIP decode {category}/{entry.Name}: {error.Message}"); return; }

            if (options.WritePng)
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".png",
                    ExportConversions.FormatPng,
                    ImageExporter.EncodePng(texture.Header.Width, texture.Header.Height, texture.Rgba32),
                    ExportConversions.Raster, alphaDropped: false, artifacts, writtenKeys);
            if (options.WriteBmp)
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".bmp",
                    ExportConversions.FormatBmp,
                    ImageExporter.EncodeBmp(texture.Header.Width, texture.Header.Height, texture.Rgba32),
                    ExportConversions.Raster, alphaDropped: false, artifacts, writtenKeys);
            if (options.WriteJpeg)
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".jpg",
                    ExportConversions.FormatJpeg,
                    ImageExporter.EncodeJpeg(texture.Header.Width, texture.Header.Height, texture.Rgba32),
                    ExportConversions.Jpeg,
                    ImageExporter.HasNonOpaqueAlpha(texture.Rgba32), artifacts, writtenKeys);
        }

        if (options.WriteDds)
        {
            try
            {
                var (header, payloadOffset) = TxflHeader.Parse(bytes);
                if (header.Format is not (TxflPixelFormat.Dxt1 or TxflPixelFormat.Dxt3))
                    note?.Invoke($"SKIP dds {category}/{entry.Name}: {header.Format} textures export as PNG only");
                else if (header.HasMipmaps)
                    note?.Invoke($"SKIP dds {category}/{entry.Name}: mipmapped textures export as PNG only");
                else
                    WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".dds",
                        ExportConversions.FormatDds,
                        DdsWriter.BuildDds(header, bytes.AsSpan(payloadOffset)),
                        ExportConversions.Dds, alphaDropped: false, artifacts, writtenKeys);
            }
            // Exactly the two types this block can throw: TxflException from TxflHeader.Parse, and
            // ArgumentException from DdsWriter.BuildDds's dimension and body-length guards, which
            // the header checks above do not cover. Widening no further - an IOException or a
            // decode failure here is not a texture problem, and the note must stay legible.
            catch (Exception error) when (error is TxflException or ArgumentException)
            {
                note?.Invoke($"SKIP dds {category}/{entry.Name}: {error.Message}");
            }
        }
    }

    // format is passed rather than inferred from conversion: the two vocabularies are
    // deliberately separate (ExportConversions), and "Raster" covers both PNG and BMP, so
    // nothing but the call site knows which of the two it asked for.
    private static void WriteDecoded(
        string category, string archiveName, string entryName, string crc, string categoryDirectory,
        string fileName, string format, byte[] content, string conversion, bool alphaDropped,
        List<ExportArtifact> artifacts, HashSet<string> writtenKeys)
    {
        string target = ResolveName(fileName, writtenKeys);
        File.WriteAllBytes(Path.Combine(categoryDirectory, target), content);
        artifacts.Add(new ExportArtifact(category, archiveName, entryName, format,
            Relative(category, target), content.Length,
            Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant(), crc, conversion, alphaDropped));
    }

    // Deterministic: fold case + trailing space/dot as a comparison key only; never observes the
    // filesystem, so it never claims how a filesystem resolves names. Suffixes start at _2.
    private static string ResolveName(string fileName, HashSet<string> writtenKeys)
    {
        string candidate = fileName;
        int suffix = 2;
        while (writtenKeys.Contains(NameKey(candidate)))
        {
            candidate = $"{fileName}_{suffix}";
            suffix++;
        }
        writtenKeys.Add(NameKey(candidate));
        return candidate;
    }

    // The key folds the two ways a name can collide across the platforms the collection spans:
    // case (Windows and macOS fold it, Linux does not) and a trailing space or dot (Windows
    // drops it, the others keep it). Both are folded so one run produces the same layout
    // regardless of which filesystem it is writing to.
    private static string NameKey(string name) => name.TrimEnd(' ', '.').ToUpperInvariant();

    private static string Relative(string category, string fileName) => $"{category}/{fileName}";

    private static string CopyAndHash(Stream source, string destinationPath, out long size)
    {
        using var output = File.Create(destinationPath);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[64 * 1024];
        long total = 0;
        while (true)
        {
            int read = source.Read(buffer, 0, buffer.Length);
            if (read == 0) break;
            output.Write(buffer, 0, read);
            hash.AppendData(buffer, 0, read);
            total += read;
        }
        size = total;
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
}
