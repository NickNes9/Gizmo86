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
        Action<string>? note = null,
        CancellationToken cancellationToken = default,
        Action<ExportProgress>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.WriteRaw && !options.WritePng && !options.WriteDds && !options.WriteJpeg && !options.WriteFbx)
            throw new ArgumentException("Choose at least one output: original bytes, PNG, DDS, JPEG or FBX.", nameof(options));
        if (options.JpegQuality is < 1 or > 100)
            throw new ArgumentException("JPEG quality must be between 1 and 100.", nameof(options));
        cancellationToken.ThrowIfCancellationRequested();
        string destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputDirectory));
        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        if (destination.Equals(source, StringComparison.OrdinalIgnoreCase) ||
            destination.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            source.StartsWith(destination + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Export to a folder outside the game data directory.", nameof(outputDirectory));
        if (File.Exists(destination) || Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any())
            throw new IOException("The export destination must be new or empty. Existing files will not be overwritten.");

        string parent = Path.GetDirectoryName(destination)
            ?? throw new ArgumentException("Choose an export folder, not a drive root.", nameof(outputDirectory));
        Directory.CreateDirectory(parent);
        string staging = Path.Combine(parent, ".gizmo-export-" + Guid.NewGuid().ToString("N"));
        try
        {
            var artifacts = ExportIntoDirectory(dataDirectory, staging, options, category, entryName, note, cancellationToken, progress);
            cancellationToken.ThrowIfCancellationRequested();
            // Delete only an empty directory; a file added during export makes this fail safely.
            if (Directory.Exists(destination)) Directory.Delete(destination);
            Directory.Move(staging, destination);
            return artifacts;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static IReadOnlyList<ExportArtifact> ExportIntoDirectory(
        string dataDirectory, string outputDirectory, ExportOptions options,
        string? category, string? entryName, Action<string>? note,
        CancellationToken cancellationToken, Action<ExportProgress>? progress)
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
        //
        // A file the catalog could not read as an archive gets a second chance, because the data
        // directory holds four images that are not archives and the filter dropped them: a
        // whole-game raw export wrote 16,322 files and none of those four were among them, which
        // lost the files a person opens the tool to see. A file that is neither a readable archive
        // nor one of the four still resolves to no category, so a directory of unreadable bytes is
        // still refused below rather than turned into a directory of raw copies.
        var readable = discoveries.Where(d => CategoryOf(d) is not null).ToArray();
        var selected = readable
            .Where(d => category is null || MatchesCategory(d, category))
            .ToArray();
        if (selected.Length == 0)
        {
            // Distinct because the sentence is a list of names a caller can pass to --category,
            // and four files sharing the Images category would otherwise print it four times.
            string known = string.Join(", ", readable.Select(d => CategoryOf(d)).Distinct().Order(StringComparer.Ordinal));
            throw new ArgumentException(category is null
                ? $"No readable archives were found in {dataDirectory}."
                : $"Category '{category}' not found. The catalog holds: {known}.", nameof(category));
        }

        Directory.CreateDirectory(outputDirectory);
        var artifacts = new List<ExportArtifact>();
        using var fbxContext = options.WriteFbx
            ? new FbxExportArchiveContext(dataDirectory, options.FbxIncludeAnimations, note)
            : null;
        bool matchedEntry = entryName is null;

        int total = selected.Sum(d => d.Category is null ? 1 : d.Entries.Count(e => entryName is null || e.EntryName == entryName));
        int completed = 0;
        progress?.Invoke(new ExportProgress(0, total, "Preparing export"));
        foreach (ArchiveDiscovery discovery in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string categoryName = CategoryOf(discovery)!;
            string categoryDirectory = Path.Combine(outputDirectory, categoryName);
            Directory.CreateDirectory(categoryDirectory);

            // A null category on a discovery that got past the filter means AssetCategory named
            // the file, so it is one of the four that is not an archive. There is no entry table
            // to read and no ArcArchiveReader that would accept a bitmap, so the file is its own
            // payload and the whole of it is copied.
            if (discovery.Category is null)
            {
                if (entryName is not null && !string.Equals(discovery.Archive, entryName, StringComparison.Ordinal))
                    continue;
                matchedEntry = true;
                ExportWholeFile(Path.Combine(dataDirectory, discovery.Archive), categoryName,
                    discovery.Archive, categoryDirectory, artifacts);
                progress?.Invoke(new ExportProgress(++completed, total, discovery.Archive));
                continue;
            }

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
                    cancellationToken.ThrowIfCancellationRequested();
                    matchedEntry = true;
                    ExportEntry(reader, entry, categoryName, discovery.Archive, categoryDirectory, options, artifacts, writtenKeys, note, cancellationToken, dataDirectory, fbxContext);
                    progress?.Invoke(new ExportProgress(++completed, total, entry.Name));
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

    // The category a discovery is filed under: the one the catalog read out of the archive table,
    // or, for a file that is not an archive, the one AssetCategory names it by. Null means the
    // file is neither, and the filter above has already refused it.
    private static string? CategoryOf(ArchiveDiscovery discovery)
        => discovery.Category ?? AssetCategory.ForStandaloneImageFileName(discovery.Archive);

    // A caller may name a category canonically ("Textures"), by the archive file ("textures.arc"),
    // or by the bare eight-character stem the game actually uses ("characte", which maps to
    // "Characters"). The stem is not derivable from the category, so it is a third accepted
    // spelling rather than a special case: without it the truncated names the game's own
    // archives carry would be unaddressable. The same three spellings reach the four standalone
    // images, because the first clause asks for a category and they have one.
    private static bool MatchesCategory(ArchiveDiscovery discovery, string category)
        => string.Equals(CategoryOf(discovery), category, StringComparison.OrdinalIgnoreCase)
        || string.Equals(discovery.Archive, category, StringComparison.OrdinalIgnoreCase)
        || string.Equals(Path.GetFileNameWithoutExtension(discovery.Archive), category, StringComparison.OrdinalIgnoreCase);

    // A model entry asked to become a PNG is not a failure to decode, it is the wrong kind of
    // payload, and saying so is the difference between a user understanding the export and
    // wondering what went wrong.
    private static string DescribeSkip(TxflException error, string expected)
    {
        string reason = error.Message.Contains("TXFL", StringComparison.OrdinalIgnoreCase)
            ? $"this entry is not {expected}"
            : error.Message;
        return $"{reason}. FBX exports a model's own textures beside the model instead.";
    }
    private static void ExportEntry(
        ArcArchiveReader reader, ArcEntry entry, string category, string archiveName, string categoryDirectory,
        ExportOptions options, List<ExportArtifact> artifacts, HashSet<string> writtenKeys, Action<string>? note, CancellationToken cancellationToken, string dataDirectory,
        FbxExportArchiveContext? fbxContext)
    {
        string crc = entry.StoredCrc.ToString("X8");

        if (options.WriteRaw)
        {
            string target = ResolveName(entry.Name, writtenKeys);
            string path = Path.Combine(categoryDirectory, target);
            string hash;
            long size;
            using (Stream source = reader.OpenEntry(entry))
                hash = CopyAndHash(source, path, out size, cancellationToken);
            artifacts.Add(new ExportArtifact(category, archiveName, entry.Name, ExportConversions.FormatRaw,
                Relative(category, target), size, hash, crc, null, false));
        }

        bool decodeWanted = options.WritePng || options.WriteDds || options.WriteJpeg;
        byte[]? bytes = null;
        if (decodeWanted)
        {
            using (Stream source = reader.OpenEntry(entry))
            using (var buffer = new MemoryStream())
            {
                source.CopyTo(buffer);
                bytes = buffer.ToArray();
            }
        }

        if (options.WritePng)
        {
            try
            {
                TxflTexture texture = TxflCodec.Decode(bytes!);
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".png",
                    ExportConversions.FormatPng,
                    PngWriter.Encode(texture.Header.Width, texture.Header.Height, texture.Rgba32),
                    ExportConversions.Raster, alphaDropped: false, artifacts, writtenKeys);
            }
            catch (TxflException error) { note?.Invoke($"SKIP png {category}/{entry.Name}: {DescribeSkip(error, "a texture")}"); }
        }

        if (options.WriteJpeg)
        {
            try
            {
                byte[] buffer = bytes ?? ReadEntryBytes(reader, entry);
                TxflTexture texture = TxflCodec.Decode(buffer);
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".jpg",
                    ExportConversions.FormatJpeg,
                    JpegWriter.Encode(texture.Header.Width, texture.Header.Height, texture.Rgba32,
                        options.JpegQuality, options.JpegFlattenOntoBlack),
                    ExportConversions.Jpeg, alphaDropped: true, artifacts, writtenKeys);
            }
            catch (TxflException error) { note?.Invoke($"SKIP jpeg {category}/{entry.Name}: {DescribeSkip(error, "a texture")}"); }
        }

        if (options.WriteFbx && ModelCategory(category))
        {
            try
            {
                byte[] modelBytes = ReadEntryBytes(reader, entry);
                Models.ModelSurface surface = Models.ModelSurfaceReader.Load(modelBytes, dataDirectory);
                ExportModelFbx(surface, categoryDirectory, entry.Name, crc, archiveName, category,
                    artifacts, writtenKeys, note, options.FbxOptions, fbxContext, options.FbxIncludeAnimations, cancellationToken);
            }
            catch (Exception error) when (error is InvalidDataException or TxflException)
            {
                note?.Invoke($"SKIP fbx {category}/{entry.Name}: {error.Message}");
            }
        }

        if (options.WriteDds)
        {
            try
            {
                byte[] buffer = bytes ?? ReadEntryBytes(reader, entry);
                var (header, payloadOffset) = TxflHeader.Parse(buffer);
                if (header.Format is not (TxflPixelFormat.Dxt1 or TxflPixelFormat.Dxt3))
                    note?.Invoke($"SKIP dds {category}/{entry.Name}: {header.Format} textures export as PNG only");
                else if (header.HasMipmaps)
                    note?.Invoke($"SKIP dds {category}/{entry.Name}: mipmapped textures export as PNG only");
                else
                    WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".dds",
                        ExportConversions.FormatDds,
                        DdsWriter.BuildDds(header, buffer.AsSpan(payloadOffset)),
                        ExportConversions.Dds, alphaDropped: false, artifacts, writtenKeys);
            }
            catch (Exception error) when (error is TxflException or ArgumentException)
            {
                note?.Invoke($"SKIP dds {category}/{entry.Name}: {error.Message}");
            }
        }
        return;
    }

    private static byte[] ReadEntryBytes(ArcArchiveReader reader, ArcEntry entry)
    {
        using Stream source = reader.OpenEntry(entry);
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static bool ModelCategory(string category)
        => category is "Models" or "Characters" or "Levels";

    private static void ExportModelFbx(
        Models.ModelSurface surface, string categoryDirectory, string entryName, string crc,
        string archiveName, string category, List<ExportArtifact> artifacts,
        HashSet<string> writtenKeys, Action<string>? note, Models.FbxExportOptions fbxOptions,
        FbxExportArchiveContext? fbxContext, bool includeAnimations, CancellationToken cancellationToken)
    {
        foreach (uint unresolved in surface.Parts.Select(p => p.MaterialId).Distinct()
            .Where(id => !surface.Textures.ContainsKey(id)))
            note?.Invoke($"NOTE unresolved texture id 0x{unresolved:X8} on {category}/{entryName}");
        string target = ResolveName(entryName + ".fbx", writtenKeys);
        string fbxPath = Path.Combine(categoryDirectory, target);
        string textures = Path.Combine(categoryDirectory, Path.GetFileNameWithoutExtension(target) + ".fbm");
        // surface.Name carries the archive entry name, so the imported object is named after
        // the game asset rather than after an internal part id.
        Models.CharacterRig? rig = fbxContext?.ResolveSkinRig(entryName, surface.Parts, note);
        IReadOnlyList<Models.FbxAnimationSource>? animations = includeAnimations && rig is not null
            ? fbxContext?.ReadAnimations(entryName, rig, cancellationToken, note)
            : null;
        Models.FbxWriter.Write(surface with { Name = entryName }, fbxPath, textures, fbxOptions, rig, animations, note);
        artifacts.Add(new ExportArtifact(category, archiveName, entryName, ExportConversions.FormatFbx,
            Relative(category, target), new FileInfo(fbxPath).Length,
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fbxPath))).ToLowerInvariant(),
            crc, ExportConversions.Fbx, false));
        foreach (string media in Directory.EnumerateFiles(textures))
        {
            artifacts.Add(new ExportArtifact(category, archiveName, entryName, ExportConversions.FormatPng,
                Relative(category, Path.GetFileNameWithoutExtension(target) + ".fbm" + "/" + Path.GetFileName(media)),
                new FileInfo(media).Length,
                Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(media))).ToLowerInvariant(),
                crc, ExportConversions.Raster, false));
        }
    }

    /// <summary>Reads the native character rig archive once and optionally decodes matching clips.</summary>
    private sealed class FbxExportArchiveContext : IDisposable
    {
        private readonly string _dataDirectory;
        private readonly bool _includeAnimations;
        private readonly IReadOnlyList<Models.CharacterRig> _rigs;
        private readonly FileStream? _animationStream;
        private readonly ArcArchiveReader? _animationReader;
        private readonly ArcArchive? _animationArchive;

        public FbxExportArchiveContext(string dataDirectory, bool includeAnimations, Action<string>? note)
        {
            _dataDirectory = dataDirectory;
            _includeAnimations = includeAnimations;
            string rigPath = Path.Combine(dataDirectory, "characte.arc");
            if (!File.Exists(rigPath))
            {
                _rigs = [];
                return;
            }

            try
            {
                using var rigStream = File.OpenRead(rigPath);
                var reader = new ArcArchiveReader(rigStream);
                ArcArchive archive = reader.Read("characte.arc");
                var rigs = new List<Models.CharacterRig>(archive.Entries.Count);
                foreach (ArcEntry entry in archive.Entries)
                {
                    try
                    {
                        using Stream payload = reader.OpenEntry(entry);
                        byte[] bytes = new byte[checked((int)entry.Size)];
                        payload.ReadExactly(bytes);
                        rigs.Add(Models.CharacterRigReader.Read(bytes));
                    }
                    catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or ArgumentException or OverflowException)
                    {
                        note?.Invoke($"NOTE FBX rig {entry.Name} could not be read: {error.Message}");
                    }
                }
                _rigs = rigs;
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or ArgumentException)
            {
                note?.Invoke($"NOTE FBX character rig archive could not be read: {error.Message}");
                _rigs = [];
            }

            if (!includeAnimations) return;
            string animationPath = Path.Combine(dataDirectory, "animatio.arc");
            if (!File.Exists(animationPath)) return;
            try
            {
                _animationStream = File.OpenRead(animationPath);
                _animationReader = new ArcArchiveReader(_animationStream);
                _animationArchive = _animationReader.Read("animatio.arc");
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or ArgumentException)
            {
                note?.Invoke($"NOTE FBX animation archive could not be read: {error.Message}");
                _animationStream?.Dispose();
            }
        }

        public Models.CharacterRig? ResolveSkinRig(string modelName, Models.SurfacePart[] parts, Action<string>? note)
        {
            Models.CharacterRigAssociation? association = Models.CharacterRigAssociationResolver.Resolve(modelName, _rigs);
            Models.CharacterRig? rig = association?.Rig;
            if (rig is null)
            {
                if (parts.Any(part => part.Skinning is not null))
                    note?.Invoke($"NOTE FBX mesh {modelName} has skin weights but no matching character rig.");
                return null;
            }

            int[] missing = parts.SelectMany(part => part.Skinning?.BonePalette ?? [])
                .Where(index => index >= rig.Bones.Count).Distinct().Order().ToArray();
            if (missing.Length == 0) return rig;

            string modelKey = NormalizeRigName(modelName);
            if (!modelKey.StartsWith("nicole", StringComparison.Ordinal) &&
                !modelKey.StartsWith("nichole", StringComparison.Ordinal))
                return rig;
            Models.CharacterRig[] playerRigs = _rigs
                .Where(candidate => NormalizeRigName(candidate.Name) == "nicholeasharry").ToArray();
            if (playerRigs.Length != 1) return rig;
            Models.CharacterRig player = playerRigs[0];
            foreach (int index in missing)
            {
                if (index >= player.Bones.Count) return rig;
                string target = NormalizeRigName(player.Bones[index].Name);
                if (target.Length == 0 || rig.Bones.Count(bone => NormalizeRigName(bone.Name) == target) != 1)
                    return rig;
            }
            note?.Invoke($"NOTE FBX skin source inferred for {modelName}: palette joints {string.Join(", ", missing)} use {player.Name}.");
            return player;
        }

        public IReadOnlyList<Models.FbxAnimationSource> ReadAnimations(string modelName, Models.CharacterRig targetRig,
            CancellationToken cancellationToken, Action<string>? note)
        {
            if (!_includeAnimations || _animationReader is null || _animationArchive is null) return [];
            Models.CharacterRig? animationRig = ResolveAnimationSetRig(modelName, targetRig);
            if (animationRig is null)
            {
                note?.Invoke($"NOTE FBX {modelName}: no matching character animation set was found.");
                return [];
            }

            var sources = new List<Models.FbxAnimationSource>();
            foreach (ArcEntry entry in _animationArchive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!ReferenceEquals(Models.AnimationRigAssociationResolver.Resolve(entry.Name, _rigs), animationRig))
                    continue;
                try
                {
                    using Stream payload = _animationReader.OpenEntry(entry);
                    if (entry.Size < 0 || entry.Size > int.MaxValue)
                    {
                        note?.Invoke($"SKIP FBX animation {entry.Name}: clip size is outside the supported range.");
                        continue;
                    }
                    byte[] bytes = new byte[(int)entry.Size];
                    payload.ReadExactly(bytes);
                    Models.AnimationClip clip = Models.AnimationClipReader.Read(bytes);
                    Models.AnimationClipChannelData channels = Models.AnimationClipChannelDecoder.Decode(clip);
                    sources.Add(new(clip, channels, animationRig));
                }
                catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or ArgumentException or OverflowException)
                {
                    note?.Invoke($"SKIP FBX animation {entry.Name}: {error.Message}");
                }
            }
            return sources;
        }

        private Models.CharacterRig? ResolveAnimationSetRig(string modelName, Models.CharacterRig targetRig)
        {
            bool HasClips(Models.CharacterRig rig) => _animationArchive!.Entries.Any(entry =>
                ReferenceEquals(Models.AnimationRigAssociationResolver.Resolve(entry.Name, _rigs), rig));
            if (HasClips(targetRig)) return targetRig;

            Models.CharacterRig? harry = _rigs.SingleOrDefault(rig => NormalizeRigName(rig.Name) == "harry");
            if (harry is null || !HasClips(harry)) return null;
            string modelKey = NormalizeRigName(modelName);
            string rigKey = NormalizeRigName(targetRig.Name);
            if (modelKey.StartsWith("nicole", StringComparison.Ordinal) || modelKey.StartsWith("nichole", StringComparison.Ordinal) ||
                rigKey.StartsWith("nicole", StringComparison.Ordinal) || rigKey.StartsWith("nichole", StringComparison.Ordinal))
                return harry;

            HashSet<string> left = harry.Bones.Select(bone => NormalizeBoneName(bone.Name)).Where(name => name.Length > 0).ToHashSet(StringComparer.Ordinal);
            HashSet<string> right = targetRig.Bones.Select(bone => NormalizeBoneName(bone.Name)).Where(name => name.Length > 0).ToHashSet(StringComparer.Ordinal);
            left.IntersectWith(right);
            return left.Count >= 30 ? harry : null;
        }

        private static string NormalizeRigName(string name) =>
            new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant().Replace("model", "", StringComparison.Ordinal);

        private static string NormalizeBoneName(string name)
        {
            string key = new string(name.Trim().TrimStart('?').Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            return key.StartsWith("bip02", StringComparison.Ordinal) ? "bip01" + key[5..] : key;
        }

        public void Dispose() => _animationStream?.Dispose();
    }

    // The file's own bytes are the whole payload, so they are copied rather than decoded. Nothing
    // is re-encoded on the way: a bitmap or a Targa that came back out of an encoder would be a
    // different file from the one the game ships, and this path has no codec to do it with
    // anyway. Read whole because the four files are 12,342 to 786,486 bytes as installed, and
    // because the size, the SHA-256 and the CRC-32 then all describe one buffer instead of three
    // passes over the file.
    //
    // No name resolution here, unlike the entry loop: the name came from a directory listing and
    // a directory cannot hold two files under one name.
    private static void ExportWholeFile(
        string sourcePath, string category, string fileName, string categoryDirectory,
        List<ExportArtifact> artifacts)
    {
        byte[] bytes = File.ReadAllBytes(sourcePath);
        File.WriteAllBytes(Path.Combine(categoryDirectory, fileName), bytes);

        // The file is its own archive and its own entry: the bytes came from fileName, and the
        // only name that file has is fileName. storedCrc is the one field with nothing honest to
        // put in it - a non-archive has no entry table and so no stored CRC - and the column is
        // neither nullable nor readable without eight uppercase hex. What goes there is therefore
        // the CRC-32 of the file's own bytes, which is a measurement of the copy rather than a
        // stand-in for an archive's, and ExportArtifact.StoredCrc says so for a reader.
        artifacts.Add(new ExportArtifact(category, fileName, fileName, ExportConversions.FormatRaw,
            Relative(category, fileName), bytes.Length,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
            Crc32(bytes).ToString("X8"), null, false));
    }

    // Reflected CRC-32 over polynomial 0xEDB88320, initial and final complement 0xFFFFFFFF: the
    // CRC-32/ISO-HDLC that PNG chunks and zip both use. Written out rather than borrowed from
    // PngWriter, whose copy folds a running value across the parts of one PNG chunk and never
    // complements, so it is not a whole-file digest.
    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint value = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            value ^= b;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? (value >> 1) ^ 0xEDB88320u : value >> 1;
        }
        return value ^ 0xFFFFFFFF;
    }

    // format is passed rather than inferred from conversion: the two vocabularies are
    // deliberately separate (ExportConversions), and Deserialize treats both as free text, so
    // the pairing would be a writer convention the reader has no way to check.
    // alphaDropped is kept because the manifest's written field set is frozen, not because a
    // reader needs it: nothing sets it any more, since JPEG was the only writer whose format
    // could not carry alpha, so every caller here passes false.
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

    private static string CopyAndHash(Stream source, string destinationPath, out long size, CancellationToken cancellationToken)
    {
        using var output = File.Create(destinationPath);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[64 * 1024];
        long total = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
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
