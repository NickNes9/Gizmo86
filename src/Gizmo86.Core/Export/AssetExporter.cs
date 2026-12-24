using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Audio;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Particles;
using Gizmo86.Core.Scripts;
using Gizmo86.Core.Shaders;
using Gizmo86.Core.Images;
using Gizmo86.Core.Media;
using Gizmo86.Core.Textures;
using Gizmo86.Core.Textures.Encoding;

namespace Gizmo86.Core.Export;

// Mirrors the game's archive tree onto disk: Category/entryName, one directory per canonical
// category. Only formats selected in ExportOptions are written. A decoded artifact is a
// convenience, so a failure to decode is reported as a note; there is no implicit raw fallback.
public static class AssetExporter
{
    private static readonly JsonSerializerOptions StructuredJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
    };

    public static IReadOnlyList<ExportArtifact> Export(
        string dataDirectory,
        string outputDirectory,
        ExportOptions options,
        string? category = null,
        string? entryName = null,
        Action<string>? note = null,
        CancellationToken cancellationToken = default,
        Action<ExportProgress>? progress = null,
        bool allowExistingDestination = false,
        Func<byte[], CancellationToken, byte[]>? decodeAudio = null,
        Func<IReadOnlyList<string>, bool>? confirmOverwrite = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.WriteRaw && !options.WritePng && !options.WriteDds && !options.WriteJpeg && !options.WriteFbx && !options.WriteWav && !options.WriteJson && !options.WriteText && !options.WriteJbsp)
            throw new ArgumentException("Choose at least one output: original bytes, PNG, DDS, JPEG, FBX, WAV, JSON, Text or JBSP blocks.", nameof(options));
        if (options.JpegQuality is < 1 or > 100)
            throw new ArgumentException("JPEG quality must be between 1 and 100.", nameof(options));
        cancellationToken.ThrowIfCancellationRequested();
        string destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputDirectory));
        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        if (destination.Equals(source, StringComparison.OrdinalIgnoreCase) ||
            destination.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            source.StartsWith(destination + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Export to a folder outside the game data directory.", nameof(outputDirectory));
        if (File.Exists(destination) || !allowExistingDestination && Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any())
            throw new IOException("The export destination must be new or empty. Existing files will not be overwritten.");

        string parent = Path.GetDirectoryName(destination)
            ?? throw new ArgumentException("Choose an export folder, not a drive root.", nameof(outputDirectory));
        Directory.CreateDirectory(parent);
        string staging = Path.Combine(parent, ".gizmo-export-" + Guid.NewGuid().ToString("N"));
        bool preserveStagingForRecovery = false;
        try
        {
            var artifacts = ExportIntoDirectory(dataDirectory, staging, options, category, entryName, note,
                cancellationToken, progress, decodeAudio);
            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(destination) && allowExistingDestination)
            {
                string[] conflicts = Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories)
                    .Select(path => Path.GetRelativePath(staging, path).Replace(Path.DirectorySeparatorChar, '/'))
                    .Where(relative => File.Exists(Path.Combine(destination, relative)))
                    .OrderBy(relative => relative, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                if (conflicts.Length > 0)
                {
                    if (confirmOverwrite is null)
                        throw new IOException("The export matches existing files. Explicit overwrite confirmation is required.");
                    if (!confirmOverwrite(conflicts))
                        throw new OperationCanceledException("Export cancelled; existing files were left unchanged.");
                }
            }
            if (!Directory.Exists(destination))
            {
                Directory.Move(staging, destination);
            }
            else if (allowExistingDestination)
            {
                MergeStagedFiles(staging, destination, cancellationToken, out preserveStagingForRecovery);
            }
            else
            {
                // Delete only an empty directory; a file added during export makes this fail safely.
                Directory.Delete(destination);
                Directory.Move(staging, destination);
            }
            return artifacts;
        }
        finally
        {
            if (!preserveStagingForRecovery && Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }

    private static void MergeStagedFiles(string staging, string destination, CancellationToken cancellationToken,
        out bool preserveStagingForRecovery)
    {
        preserveStagingForRecovery = false;
        string stagingRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(staging));
        string destinationRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        string backupRoot = Path.Combine(stagingRoot, ".gizmo-overwrite-backup");
        string[] stagedFiles = Directory.EnumerateFiles(stagingRoot, "*", SearchOption.AllDirectories).ToArray();
        var published = new List<string>(stagedFiles.Length);
        var backups = new List<(string Original, string Backup)>(stagedFiles.Length);
        var createdDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (string stagedFile in stagedFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string relative = Path.GetRelativePath(stagingRoot, stagedFile);
                if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
                    throw new IOException("The staged export contains an unsafe relative path.");

                string target = Path.GetFullPath(Path.Combine(destinationRoot, relative));
                if (!target.StartsWith(destinationRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The staged export would write outside the selected destination.");
                string parent = Path.GetDirectoryName(target)!;
                CreateDirectoriesTracked(parent, destinationRoot, createdDirectories);

                if (File.Exists(target))
                {
                    string backup = Path.Combine(backupRoot, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Move(target, backup);
                    backups.Add((target, backup));
                }

                File.Move(stagedFile, target);
                published.Add(target);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            var rollbackErrors = new List<Exception>();
            foreach (string target in published.AsEnumerable().Reverse())
            {
                try
                {
                    if (File.Exists(target)) File.Delete(target);
                }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException)
                {
                    rollbackErrors.Add(rollbackError);
                }
            }
            foreach ((string original, string backup) in backups.AsEnumerable().Reverse())
            {
                if (!File.Exists(backup)) continue;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(original)!);
                    File.Move(backup, original, overwrite: true);
                }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException)
                {
                    rollbackErrors.Add(rollbackError);
                }
            }
            foreach (string directory in createdDirectories.OrderByDescending(path => path.Length))
            {
                try
                {
                    if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                        Directory.Delete(directory);
                }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException)
                {
                    rollbackErrors.Add(rollbackError);
                }
            }
            if (rollbackErrors.Count > 0)
            {
                preserveStagingForRecovery = true;
                throw new IOException(
                    $"The export merge failed and could not fully restore overwritten files. Recovery data was kept at '{staging}'.",
                    new AggregateException("Merge failure and rollback failures.", [error, .. rollbackErrors]));
            }
            throw;
        }
    }

    private static void CreateDirectoriesTracked(string directory, string destinationRoot, HashSet<string> created)
    {
        var missing = new Stack<string>();
        string current = directory;
        while (!Directory.Exists(current) && current.StartsWith(destinationRoot, StringComparison.OrdinalIgnoreCase))
        {
            missing.Push(current);
            string? parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase)) break;
            current = parent;
        }

        while (missing.Count > 0)
        {
            string path = missing.Pop();
            Directory.CreateDirectory(path);
            created.Add(path);
        }
    }

    private static IReadOnlyList<ExportArtifact> ExportIntoDirectory(
        string dataDirectory, string outputDirectory, ExportOptions options,
        string? category, string? entryName, Action<string>? note,
        CancellationToken cancellationToken, Action<ExportProgress>? progress,
        Func<byte[], CancellationToken, byte[]>? decodeAudio)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (entryName is not null && category is null)
            throw new ArgumentException("An entry filter also requires a category filter.", nameof(entryName));

        IReadOnlyList<ArchiveDiscovery> discoveries = GameDataCatalog.Discover(dataDirectory);
        foreach (ArchiveDiscovery skipped in discoveries.Where(discovery => discovery.Note is not null))
            note?.Invoke($"SKIP {skipped.Note}");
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

        // Optional JSON views are specific to measured sound, stream, font, dataset, QuickData and level
        // layouts. A full export may include them alongside every original byte; JSON alone must
        // not silently turn into an incomplete export of unrelated categories.
        if (options.WriteJson && !options.WriteRaw && selected.Any(d => CategoryOf(d) is not ("Sounds" or "AudioStreams" or "Fonts" or "Datasets" or "QuickDatas" or "Levels")))
            throw new ArgumentException("JSON-only export currently covers Sounds, AudioStreams, Fonts, Datasets, measured QuickData maps and PC level block maps. Select one of those categories or include raw output.", nameof(options));
        if (options.WriteText && !options.WriteRaw && selected.Any(d => !HasStructuredText(CategoryOf(d)!)))
            throw new ArgumentException("Text-only export currently covers Scripts, Shaders, ParticleTypes, Characters, Animations, Sounds, AudioStreams, Datasets, QuickDatas and PC level structure maps. Select one of those categories or include raw output.", nameof(options));
        if (options.WriteJbsp && selected.All(d => CategoryOf(d) != "Levels"))
            throw new ArgumentException("JBSP block extraction requires the Levels category.", nameof(options));
        bool hasAudioCategory = selected.Any(d => CategoryOf(d) is "Sounds" or "AudioStreams");
        PcAudioResources? pcAudioResources = (options.WriteJson || options.WriteWav) && hasAudioCategory
            ? PcAudioResources.Find(dataDirectory) : null;
        if ((options.WriteJson || options.WriteWav) && hasAudioCategory && pcAudioResources is null)
            note?.Invoke("Audio link exports skipped: the PC audio identity index could not be read; original assets are still exported.");
        ScriptResourceKeyIndex? scriptResourceKeyIndex = null;
        if (options.WriteText && selected.Any(d => CategoryOf(d) == "Scripts"))
        {
            try { scriptResourceKeyIndex = ScriptResourceKeyIndex.ReadFromDirectory(dataDirectory, cancellationToken); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArcFormatException or InvalidDataException or ArgumentException)
            { note?.Invoke($"NOTE script resource labels unavailable: {error.Message}"); }
        }

        Directory.CreateDirectory(outputDirectory);
        var artifacts = new List<ExportArtifact>();
        using var fbxContext = options.WriteFbx && selected.Any(d => ModelCategory(CategoryOf(d)!) || CategoryOf(d) == "Datasets")
            ? new FbxExportArchiveContext(dataDirectory, options.FbxIncludeAnimations, note)
            : null;
        bool matchedEntry = entryName is null;

        int total = selected.Sum(d => d.IsStandaloneImage
            ? (entryName is null || string.Equals(d.Archive, entryName, StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            : d.Category is null
            ? 1
            : d.Entries.Count(e => entryName is null || e.EntryName == entryName));
        int completed = 0;
        progress?.Invoke(new ExportProgress(0, total, "Preparing export"));
        foreach (ArchiveDiscovery discovery in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string categoryName = CategoryOf(discovery)!;
            string categoryDirectory = Path.Combine(outputDirectory, categoryName);
            Directory.CreateDirectory(categoryDirectory);

            // A validated standalone image has no ARC entry table. Its file is its own payload,
            // with an optional decoded PNG beside the byte-exact copy.
            if (discovery.IsStandaloneImage)
            {
                if (entryName is not null && !string.Equals(discovery.Archive, entryName, StringComparison.OrdinalIgnoreCase))
                    continue;
                matchedEntry = true;
                ExportWholeFile(Path.Combine(dataDirectory, discovery.Archive), categoryName,
                    discovery.Archive, categoryDirectory, options, artifacts, note);
                progress?.Invoke(new ExportProgress(++completed, total, discovery.Archive));
                continue;
            }

            if (discovery.Category is null)
                continue;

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
                    ExportEntry(reader, entry, categoryName, discovery.Archive, categoryDirectory, options, artifacts,
                        writtenKeys, note, cancellationToken, dataDirectory, fbxContext, pcAudioResources,
                        scriptResourceKeyIndex, entryName is not null, decodeAudio);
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
    private static string DescribeSkip(Exception error, string expected)
    {
        string reason = error.Message.Contains("TXFL", StringComparison.OrdinalIgnoreCase)
            ? $"this entry is not {expected}"
            : error.Message;
        return $"{reason}. FBX exports a model's own textures beside the model instead.";
    }
    private static void ExportEntry(
        ArcArchiveReader reader, ArcEntry entry, string category, string archiveName, string categoryDirectory,
        ExportOptions options, List<ExportArtifact> artifacts, HashSet<string> writtenKeys, Action<string>? note, CancellationToken cancellationToken, string dataDirectory,
        FbxExportArchiveContext? fbxContext, PcAudioResources? pcAudioResources,
        ScriptResourceKeyIndex? scriptResourceKeyIndex, bool selectedEntry,
        Func<byte[], CancellationToken, byte[]>? decodeAudio)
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

        // Selected dataset export also exposes the measured embedded records. Bulk exports
        // retain their existing shape and do not unexpectedly multiply output files.
        if (selectedEntry && (options.WriteRaw || options.WritePng || options.WriteFbx || options.WriteWav) && archiveName.Equals("datasets.arc", StringComparison.OrdinalIgnoreCase)
            && entry.Size > 0 && entry.Size <= 64 * 1024 * 1024)
        {
            byte[] bundle = ReadEntryBytes(reader, entry);
            var sections = PcDatasetFirstSectionReader.ReadSupportedSections(bundle);
            string folderName = ResolveName(entry.Name + ".contents", writtenKeys);
            string folder = Path.Combine(categoryDirectory, folderName);
            if (sections.Count > 0)
            {
                Directory.CreateDirectory(folder);
                for (int sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
                {
                    var section = sections[sectionIndex];
                    for (int itemIndex = 0; itemIndex < section.Items.Count; itemIndex++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var item = section.Items[itemIndex];
                        string name = $"{sectionIndex:D2}-{section.SectionName}-{itemIndex:D5}-{item.Key:X8}.bin";
                        byte[] embedded = bundle.AsSpan(item.PayloadOffset, item.PayloadLength).ToArray();
                        if (options.WriteRaw)
                        {
                            File.WriteAllBytes(Path.Combine(folder, name), embedded);
                            artifacts.Add(new ExportArtifact(category, archiveName, entry.Name, ExportConversions.FormatRaw,
                                Relative(category, folderName + "/" + name), embedded.Length,
                                Convert.ToHexString(SHA256.HashData(embedded)).ToLowerInvariant(), crc, "gizmo86-dataset-record-1", false));
                        }
                        if (options.WriteFbx && section.SectionName == "Models")
                        {
                            try
                            {
                                var model = Models.ModelSurfaceReader.Load(embedded, dataDirectory, cancellationToken);
                                string fbxName = Path.ChangeExtension(name, ".fbx");
                                string fbxPath = Path.Combine(folder, fbxName);
                                string mediaFolderName = Path.GetFileNameWithoutExtension(fbxName) + ".fbm";
                                string mediaFolder = Path.Combine(folder, mediaFolderName);
                                Models.SurfacePart[] exportParts = model.Parts;
                                Models.CharacterRig? rig = fbxContext?.ResolveSkinRig(model.Name, model.Parts, out exportParts, note);
                                IEnumerable<Models.FbxAnimationSource>? animations = options.FbxIncludeAnimations && rig is not null
                                    ? fbxContext?.ReadAnimations(model.Name, rig, cancellationToken, note) : null;
                                Models.FbxWriter.Write(model with { Parts = exportParts }, fbxPath, mediaFolder, options.FbxOptions, rig, animations, note);
                                long fbxSize = new FileInfo(fbxPath).Length;
                                string fbxHash = HashFile(fbxPath);
                                artifacts.Add(new ExportArtifact(category, archiveName, entry.Name, ExportConversions.FormatFbx,
                                    Relative(category, folderName + "/" + fbxName), fbxSize, fbxHash, crc, "gizmo86-dataset-fbx-1", false));
                                if (Directory.Exists(mediaFolder))
                                    foreach (string media in Directory.EnumerateFiles(mediaFolder))
                                    {
                                        long imageSize = new FileInfo(media).Length;
                                        string imageHash = HashFile(media);
                                        artifacts.Add(new ExportArtifact(category, archiveName, entry.Name, ExportConversions.FormatPng,
                                            Relative(category, folderName + "/" + mediaFolderName + "/" + Path.GetFileName(media)), imageSize, imageHash, crc, "gizmo86-dataset-fbx-texture-1", false));
                                    }
                                note?.Invoke($"NOTE embedded FBX {entry.Name}/{name}: " +
                                    (rig is null ? "static mesh; no compatible rig association." : $"rig {rig.Name} associated by existing model-name and skin-palette rules."));
                            }
                            catch (Exception error) when (error is InvalidDataException or TxflException or ArgumentException or OverflowException)
                            { note?.Invoke($"SKIP embedded FBX {entry.Name}/{name}: {error.Message}"); }
                        }
                        if (options.WriteWav && section.SectionName == "Samples" && item.HeaderWord <= (uint)embedded.Length)
                        {
                            try
                            {
                                int prefix = (int)item.HeaderWord;
                                byte[] wav = Gizmo86.Core.Audio.PcSampleWave.Wrap(embedded.AsSpan(prefix));
                                string wavName = Path.ChangeExtension(name, ".wav");
                                File.WriteAllBytes(Path.Combine(folder, wavName), wav);
                                artifacts.Add(new ExportArtifact(category, archiveName, entry.Name, "wav",
                                    Relative(category, folderName + "/" + wavName), wav.Length,
                                    Convert.ToHexString(SHA256.HashData(wav)).ToLowerInvariant(), crc, "gizmo86-dataset-sample-wave-1", false));
                            }
                            catch (InvalidDataException error)
                            { note?.Invoke($"SKIP embedded WAV {entry.Name}/{name}: {error.Message}"); }
                        }
                        if (options.WritePng && section.SectionName == "Textures")
                        {
                            try
                            {
                                var texture = TxflCodec.Decode(embedded);
                                byte[] png = PngWriter.Encode(texture.Header.Width, texture.Header.Height, texture.Rgba32);
                                string pngName = Path.ChangeExtension(name, ".png");
                                File.WriteAllBytes(Path.Combine(folder, pngName), png);
                                artifacts.Add(new ExportArtifact(category, archiveName, entry.Name, ExportConversions.FormatPng,
                                    Relative(category, folderName + "/" + pngName), png.Length,
                                    Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant(), crc, "gizmo86-dataset-image-1", false));
                            }
                            catch (Exception error) when (error is TxflException or InvalidDataException or ArgumentException)
                            { note?.Invoke($"SKIP embedded PNG {entry.Name}/{name}: {error.Message}"); }
                        }
                    }
                }
                uint declared = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bundle.AsSpan(9));
                if (sections.Count != declared) note?.Invoke($"Dataset {entry.Name}: exported {sections.Count}/{declared} sections; remaining sections unsupported or invalid.");
            }
        }

        if (options.WriteWav && category.Equals("Samples", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                byte[] sourceAudio = ReadEntryBytes(reader, entry);
                byte[] wave = Gizmo86.Core.Audio.PcSampleWave.Wrap(sourceAudio);
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory,
                    entry.Name + ".wav", ExportConversions.FormatWav, wave,
                    ExportConversions.PcSampleWave, alphaDropped: false, artifacts, writtenKeys);
            }
            catch (InvalidDataException error)
            { note?.Invoke($"SKIP wav {category}/{entry.Name}: {error.Message}"); }
        }

        if (options.WriteWav && category.Equals("Sounds", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (pcAudioResources is null)
                    throw new InvalidDataException("The PC audio identity index is unavailable.");
                byte[] cuePayload = ReadEntryBytes(reader, entry);
                IReadOnlyList<PcAudioResource> clips = pcAudioResources.CueClips(cuePayload);
                var decoded = new List<(PcAudioResource Clip, byte[] Wave)>(clips.Count);
                foreach (PcAudioResource clip in clips)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    byte[] wave = pcAudioResources.ReadAudio(clip, cancellationToken);
                    if (Gizmo86.Core.Audio.GebReader.Read(wave) is null)
                        throw new InvalidDataException($"Linked sample {clip.Identity:X8} is not a supported WAVE stream.");
                    decoded.Add((clip, wave));
                }
                foreach ((PcAudioResource clip, byte[] wave) in decoded)
                {
                    string cueName = SafeAudioFileStem(entry.Name);
                    string clipName = SafeAudioFileStem(clip.Name);
                    WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory,
                        $"{cueName}_{clipName}.wav", ExportConversions.FormatWav, wave,
                        ExportConversions.PcSoundCueWave, alphaDropped: false, artifacts, writtenKeys);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                ArcFormatException or ArgumentException or OverflowException)
            {
                note?.Invoke($"SKIP wav {category}/{entry.Name}: {error.Message}");
            }
        }

        if (options.WriteWav && category.Equals("AudioStreams", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (pcAudioResources is null)
                    throw new InvalidDataException("The PC audio identity index is unavailable.");
                PcAudioResource stream = pcAudioResources.Stream(entry.StoredCrc)
                    ?? throw new InvalidDataException("No Dee audio stream is linked to this entry.");
                byte[] sourceAudio = pcAudioResources.ReadAudio(stream, cancellationToken);
                byte[] wave;
                if (GebReader.Read(sourceAudio) is { Format.IsPcm: true })
                    wave = sourceAudio;
                else if (BinkReader.IsBink(sourceAudio) && decodeAudio is not null)
                    wave = decodeAudio(sourceAudio, cancellationToken);
                else
                    throw new InvalidDataException(BinkReader.IsBink(sourceAudio)
                        ? "This Bink stream needs the desktop FFmpeg decoder; raw Bink bytes remain available."
                        : "The linked audio stream is neither supported WAVE nor Bink audio.");

                if (GebReader.Read(wave) is not { Format.IsPcm: true })
                    throw new InvalidDataException("The audio decoder did not return a supported PCM WAVE stream.");
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory,
                    SafeAudioFileStem(entry.Name) + ".wav", ExportConversions.FormatWav, wave,
                    ExportConversions.PcAudioStreamWave, alphaDropped: false, artifacts, writtenKeys);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                ArcFormatException or ArgumentException or OverflowException or InvalidOperationException or TimeoutException)
            {
                note?.Invoke($"SKIP wav {category}/{entry.Name}: {error.Message}");
            }
        }

        if (options.WriteJson && category is "Sounds" or "AudioStreams" or "Fonts" or "Datasets" or "QuickDatas" or "Levels")
        {
            try
            {
                byte[] payload = ReadEntryBytes(reader, entry);
                object document;
                string conversion;
                if (category == "Sounds")
                {
                    if (pcAudioResources is null)
                        throw new InvalidDataException("PC audio identity index is unavailable.");
                    IReadOnlyList<PcAudioResource> clips = pcAudioResources.CueClips(payload);
                    document = new
                    {
                        schemaVersion = 1,
                        kind = "pcSoundCue",
                        source = new { archive = archiveName, entryName = entry.Name, storedCrc = crc },
                        references = clips.Select((clip, index) => new
                        {
                            order = index,
                            sampleIdentity = clip.Identity.ToString("X8"),
                            sampleName = clip.Name,
                            externalFile = RelativeAudioPath(clip)
                        }).ToArray()
                    };
                    conversion = ExportConversions.PcSoundCueJson;
                }
                else if (category == "AudioStreams")
                {
                    PcAudioResource? stream = pcAudioResources?.Stream(entry.StoredCrc);
                    document = new
                    {
                        schemaVersion = 1,
                        kind = "pcAudioStreamReference",
                        source = new { archive = archiveName, entryName = entry.Name, storedCrc = crc },
                        payloadByteLength = payload.Length,
                        payloadHex = Convert.ToHexString(payload).ToLowerInvariant(),
                        externalAudio = stream is null ? null : new
                        {
                            identity = stream.Identity.ToString("X8"),
                            name = stream.Name,
                            file = RelativeAudioPath(stream)
                        }
                    };
                    conversion = ExportConversions.PcAudioStreamJson;
                }
                else if (category == "Fonts")
                {
                    if (!Gizmo86.Core.Fonts.PcGameFontMetadataReader.TryRead(payload, out var metadata, out string error) || metadata is null)
                        throw new InvalidDataException(error);
                    document = new
                    {
                        schemaVersion = 1,
                        kind = "pcFontMetadata",
                        metadata
                    };
                    conversion = ExportConversions.PcFontMetadataJson;
                }
                else if (category == "Datasets")
                {
                    if (payload.Length < 13) throw new InvalidDataException("Dataset header is shorter than the measured section-count field.");
                    uint declared = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(9));
                    var sections = PcDatasetFirstSectionReader.ReadSupportedSections(payload);
                    document = new
                    {
                        schemaVersion = 1,
                        kind = "pcDatasetSectionMap",
                        source = new { archive = archiveName, entryName = entry.Name, storedCrc = crc },
                        payloadByteLength = payload.Length,
                        declaredSections = declared,
                        parsedSections = sections.Count,
                        status = sections.Count == declared
                            ? "All declared section headers parsed; section payloads remain raw."
                            : "Partial: parsing stopped at an unsupported or invalid section.",
                        sections
                    };
                    conversion = ExportConversions.PcDatasetSectionsJson;
                }
                else if (category == "QuickDatas")
                {
                    if (!PcQuickDataStructureMapReader.TryRead(payload, out var map) || map is null)
                        throw new InvalidDataException("QuickData entry does not match the measured PC opening markers.");
                    document = new
                    {
                        schemaVersion = 1,
                        kind = "pcQuickDataStructureMap",
                        source = new { archive = archiveName, entryName = entry.Name, storedCrc = crc },
                        map
                    };
                    conversion = ExportConversions.PcQuickDataStructureMapJson;
                }
                else if (category == "Levels")
                {
                    PcJbspLevelMap map = PcJbspLevelReader.Read(payload, cancellationToken);
                    document = new
                    {
                        schemaVersion = 1,
                        kind = "pcJbspLevelBlockMap",
                        source = new { archive = archiveName, entryName = entry.Name, storedCrc = crc },
                        payloadByteLength = payload.Length,
                        recognition = map.Recognition,
                        status = "Record counts, widths and byte ranges are mapped; record meanings and full level geometry remain unresolved.",
                        firstArrayRawWordSamples = PcJbspLevelReader.ReadFirstArrayWordSamples(payload, map),
                        map
                    };
                    conversion = ExportConversions.PcJbspLevelMapJson;
                }
                else
                {
                    throw new InvalidDataException($"No measured JSON view is registered for {category}.");
                }

                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory,
                    entry.Name + ".json", ExportConversions.FormatJson,
                    JsonSerializer.SerializeToUtf8Bytes(document, StructuredJsonOptions),
                    conversion, alphaDropped: false, artifacts, writtenKeys);
            }
            catch (Exception error) when (error is InvalidDataException or IOException or ArgumentException)
            { note?.Invoke($"SKIP json {category}/{entry.Name}: {error.Message}"); }
        }

        if (options.WriteJbsp && category == "Levels")
        {
            try
            {
                byte[] payload = ReadEntryBytes(reader, entry);
                PcJbspLevelMap map = PcJbspLevelReader.Read(payload, cancellationToken);
                byte[] block = payload.AsSpan(map.BlockOffset, map.BlockByteLength).ToArray();
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory,
                    entry.Name + ".jbsp", ExportConversions.FormatJbsp, block,
                    ExportConversions.PcJbspLevelBlock, alphaDropped: false, artifacts, writtenKeys);

                try
                {
                    PcJbspPartitionPreview partitionPreview = PcJbspLevelReader.ReadPartitionSurface(payload, cancellationToken);
                    byte[] obj = PcJbspObjWriter.Write(partitionPreview.Surface);
                    WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory,
                        entry.Name + ".jbsp.obj", ExportConversions.FormatObj, obj,
                        ExportConversions.PcJbspPartitionObj, alphaDropped: false, artifacts, writtenKeys);
                }
                catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException)
                { note?.Invoke($"SKIP jbsp OBJ {category}/{entry.Name}: {error.Message}"); }
            }
            catch (Exception error) when (error is InvalidDataException or IOException or ArgumentException or OverflowException)
            { note?.Invoke($"SKIP jbsp {category}/{entry.Name}: {error.Message}"); }
        }

        if (options.WriteText && HasStructuredText(category))
        {
            try
            {
                byte[] payload = ReadEntryBytes(reader, entry);
                string report = DescribeStructuredText(category, payload, entry.Name, crc,
                    dataDirectory, scriptResourceKeyIndex, cancellationToken);
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory,
                    entry.Name + ".txt", ExportConversions.FormatText, System.Text.Encoding.UTF8.GetBytes(report),
                    ExportConversions.PcStructuredText, alphaDropped: false, artifacts, writtenKeys);
            }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or OverflowException)
            { note?.Invoke($"SKIP text {category}/{entry.Name}: {error.Message}"); }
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

        if (options.WritePng && !(selectedEntry && archiveName.Equals("datasets.arc", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                if (category == "Fonts")
                {
                    if (!Gizmo86.Core.Fonts.PcGameFontMetadataReader.TryRead(bytes!, out var font, out string fontError) || font is null)
                        throw new InvalidDataException(fontError);
                    var atlas = Gizmo86.Core.Fonts.PcGameFontAtlasReader.Read(dataDirectory, font, cancellationToken);
                    byte[] png = PngWriter.Encode(atlas.Texture.Header.Width, atlas.Texture.Header.Height, atlas.Texture.Rgba32);
                    WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + "_atlas.png",
                        ExportConversions.FormatPng, png, ExportConversions.PcFontAtlasPng,
                        alphaDropped: false, artifacts, writtenKeys);
                }
                else
                {
                    DecodedRaster texture = DecodeRaster(bytes!, entry.Name);
                    WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".png",
                        ExportConversions.FormatPng,
                        PngWriter.Encode(texture.Width, texture.Height, texture.Rgba32),
                        ExportConversions.Raster, alphaDropped: false, artifacts, writtenKeys);
                }
            }
            catch (Exception error) when (error is TxflException or InvalidDataException or ArgumentException or IOException or ArcFormatException)
            { note?.Invoke($"SKIP png {category}/{entry.Name}: {DescribeSkip(error, "a texture")}"); }
        }

        if (options.WriteJpeg)
        {
            try
            {
                byte[] buffer = bytes ?? ReadEntryBytes(reader, entry);
                DecodedRaster texture = DecodeRaster(buffer, entry.Name);
                WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".jpg",
                    ExportConversions.FormatJpeg,
                    JpegWriter.Encode(texture.Width, texture.Height, texture.Rgba32,
                        options.JpegQuality, options.JpegFlattenOntoBlack),
                    ExportConversions.Jpeg, alphaDropped: true, artifacts, writtenKeys);
            }
            catch (Exception error) when (error is TxflException or InvalidDataException or ArgumentException)
            { note?.Invoke($"SKIP jpeg {category}/{entry.Name}: {DescribeSkip(error, "a texture")}"); }
        }

        bool isPs2Icon = Path.GetExtension(entry.Name).Equals(".ICN", StringComparison.OrdinalIgnoreCase);
        if (options.WriteFbx && category.Equals("Characters", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                // characte.arc entries are rig records, not model-mesh payloads. Export the
                // measured bone hierarchy directly instead of sending it through the mesh reader.
                if (entry.Size > 8 * 1024 * 1024)
                    throw new InvalidDataException($"Character rig payload is larger than the 8 MiB export limit ({entry.Size} bytes).");
                byte[] rigBytes = ReadEntryBytes(reader, entry);
                Models.CharacterRig rig = Models.CharacterRigReader.Read(rigBytes);
                ExportCharacterRigFbx(rig, categoryDirectory, entry.Name, crc, archiveName,
                    category, artifacts, writtenKeys, options.FbxOptions);
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or ArgumentException or OverflowException)
            { note?.Invoke($"SKIP fbx {category}/{entry.Name}: {error.Message}"); }
        }
        else if (options.WriteFbx && (ModelCategory(category) || isPs2Icon))
        {
            try
            {
                byte[] modelBytes = ReadEntryBytes(reader, entry);
                Models.ModelSurface surface = isPs2Icon
                    ? Models.Ps2IconReader.Read(modelBytes, cancellationToken).Surface
                    : Models.ModelSurfaceReader.Load(modelBytes, dataDirectory);
                ExportModelFbx(surface, categoryDirectory, entry.Name, crc, archiveName, category,
                    artifacts, writtenKeys, note, options.FbxOptions, isPs2Icon ? null : fbxContext,
                    !isPs2Icon && options.FbxIncludeAnimations, cancellationToken);
            }
            catch (Exception error) when (error is InvalidDataException or TxflException or ArgumentException or OverflowException)
            {
                note?.Invoke($"SKIP fbx {category}/{entry.Name}: {error.Message}");
            }
        }

        if (options.WriteDds)
        {
            try
            {
                byte[] buffer = bytes ?? ReadEntryBytes(reader, entry);
                if (XboxXprTextureReader.HasMagic(buffer))
                {
                    XboxXprTexture xboxTexture = XboxXprTextureReader.Read(buffer);
                    if (xboxTexture.Header.MipLevels > 1)
                        note?.Invoke($"SKIP dds {category}/{entry.Name}: mipmapped Xbox textures export as PNG only");
                    else
                        WriteDecoded(category, archiveName, entry.Name, crc, categoryDirectory, entry.Name + ".dds",
                            ExportConversions.FormatDds, xboxTexture.BuildDds(),
                            ExportConversions.Dds, alphaDropped: false, artifacts, writtenKeys);
                }
                else
                {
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
            }
            catch (Exception error) when (error is TxflException or InvalidDataException or ArgumentException or OverflowException)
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

    private static string RelativeAudioPath(PcAudioResource resource)
        => $"{Path.GetFileName(Path.GetDirectoryName(resource.Path))}/{Path.GetFileName(resource.Path)}";

    private static string SafeAudioFileStem(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        var safe = new string(value.Select(character =>
            character is '/' or '\\' || invalid.Contains(character) ? '_' : character).ToArray()).Trim(' ', '.');
        return safe.Length == 0 ? "audio" : safe;
    }

    /// <summary>Reads the same structured interpretation used for text exports.</summary>
    public static string? PreviewStructuredText(string category, byte[] payload, string entryName,
        uint storedCrc, string dataDirectory, CancellationToken cancellationToken = default)
        => HasStructuredText(category) ? DescribeStructuredText(category, payload, entryName,
            storedCrc.ToString("X8"), dataDirectory, null, cancellationToken) : null;

    private static bool HasStructuredText(string category)
        => category is "Scripts" or "Shaders" or "ParticleTypes" or "Characters" or "Animations" or "Sounds" or "AudioStreams" or "Datasets" or "QuickDatas" or "Levels";

    private static string DescribeStructuredText(string category, byte[] payload, string entryName, string storedCrc,
        string dataDirectory, ScriptResourceKeyIndex? scriptResourceKeyIndex, CancellationToken cancellationToken)
    {
        using var source = new MemoryStream(payload, writable: false);
        return category switch
        {
            "Scripts" => GameScriptDisassembler.Inspect(source, entryName, cancellationToken, scriptResourceKeyIndex).Text,
            "Shaders" => ShaderDefinitionReader.Inspect(source, entryName, cancellationToken).Text,
            "ParticleTypes" => ParticleDefinitionReader.Inspect(source, entryName, cancellationToken).Text,
            "Characters" => Models.CharacterRigTextReader.Inspect(source, entryName, cancellationToken).Text,
            "Animations" => Models.AnimationClipTextReader.Inspect(source, entryName, cancellationToken).Text,
            "Sounds" => PcAudioDefinitionTextReader.InspectCue(source, entryName, dataDirectory, cancellationToken).Text,
            "AudioStreams" => PcAudioDefinitionTextReader.InspectStream(source, entryName,
                uint.Parse(storedCrc, System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture), dataDirectory, cancellationToken).Text,
            "Datasets" => DescribeDatasetText(payload),
            "QuickDatas" => DescribeQuickDataText(payload, cancellationToken),
            "Levels" => PcJbspLevelReader.DescribePreview(payload,
                PcJbspLevelReader.Read(payload, cancellationToken)),
            _ => throw new InvalidOperationException($"No structured text reader is registered for {category}.")
        };
    }

    private static string DescribeQuickDataText(byte[] payload, CancellationToken cancellationToken)
    {
        string candidates = AssetInspection.Read(new MemoryStream(payload, writable: false), cancellationToken).Text;
        return PcQuickDataStructureMapReader.TryRead(payload, out var map) && map is not null
            ? PcQuickDataStructureMapReader.DescribePreview(map) + "\n" + candidates
            : candidates;
    }

    private static string DescribeDatasetText(byte[] payload)
    {
        if (payload.Length < 13) throw new InvalidDataException("Dataset header is shorter than the measured section-count field.");
        uint declared = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(9));
        var sections = PcDatasetFirstSectionReader.ReadSupportedSections(payload);
        return JsonSerializer.Serialize(new
        {
            status = sections.Count == declared
                ? "All declared section headers parsed; payloads remain raw."
                : "Partial: parsing stopped at an unsupported or invalid section.",
            declaredSections = declared,
            parsedSections = sections.Count,
            sections
        }, StructuredJsonOptions);
    }

    private sealed record DecodedRaster(int Width, int Height, byte[] Rgba32);

    private static DecodedRaster DecodeRaster(ReadOnlySpan<byte> bytes, string name)
    {
        if (XboxXprTextureReader.HasMagic(bytes))
        {
            TxflTexture texture = XboxXprTextureReader.Read(bytes).Decode();
            return new DecodedRaster(texture.Header.Width, texture.Header.Height, texture.Rgba32);
        }
        if (Path.GetExtension(name).Equals(".ICN", StringComparison.OrdinalIgnoreCase))
        {
            Models.Ps2IconAsset icon = Models.Ps2IconReader.Read(bytes);
            Models.SurfaceTexture? texture = icon.Surface.Textures.Values.FirstOrDefault();
            if (texture is null) throw new InvalidDataException("This PS2 ICN icon contains no embedded texture.");
            return new DecodedRaster(texture.Width, texture.Height, texture.Rgba);
        }
        TxflTexture txfl = TxflCodec.Decode(bytes);
        return new DecodedRaster(txfl.Header.Width, txfl.Header.Height, txfl.Rgba32);
    }

    private static bool ModelCategory(string category)
        => category is "Models" or "Levels";

    private static void ExportModelFbx(
        Models.ModelSurface surface, string categoryDirectory, string entryName, string crc,
        string archiveName, string category, List<ExportArtifact> artifacts,
        HashSet<string> writtenKeys, Action<string>? note, Models.FbxExportOptions fbxOptions,
        FbxExportArchiveContext? fbxContext, bool includeAnimations, CancellationToken cancellationToken)
    {
        foreach (uint unresolved in surface.Parts.Select(p => p.MaterialId).Distinct()
            .Where(id => !surface.Textures.ContainsKey(id) && !surface.UntexturedMaterialIds.Contains(id)))
            note?.Invoke($"NOTE unresolved base texture for material 0x{unresolved:X8} on {category}/{entryName}");
        string target = ResolveName(entryName + ".fbx", writtenKeys);
        string fbxPath = Path.Combine(categoryDirectory, target);
        string textures = Path.Combine(categoryDirectory, Path.GetFileNameWithoutExtension(target) + ".fbm");
        // surface.Name carries the archive entry name, so the imported object is named after
        // the game asset rather than after an internal part id.
        Models.SurfacePart[] exportParts = surface.Parts;
        Models.CharacterRig? rig = fbxContext is null
            ? null
            : fbxContext.ResolveSkinRig(entryName, surface.Parts, out exportParts, note);
        IEnumerable<Models.FbxAnimationSource>? animations = includeAnimations && rig is not null
            ? fbxContext?.ReadAnimations(entryName, rig, cancellationToken, note)
            : null;
        Models.FbxWriter.Write(surface with { Name = entryName, Parts = exportParts }, fbxPath,
            textures, fbxOptions, rig, animations, note);
        artifacts.Add(new ExportArtifact(category, archiveName, entryName, ExportConversions.FormatFbx,
            Relative(category, target), new FileInfo(fbxPath).Length,
            HashFile(fbxPath),
            crc, ExportConversions.Fbx, false));
        foreach (string media in Directory.EnumerateFiles(textures))
        {
            artifacts.Add(new ExportArtifact(category, archiveName, entryName, ExportConversions.FormatPng,
                Relative(category, Path.GetFileNameWithoutExtension(target) + ".fbm" + "/" + Path.GetFileName(media)),
                new FileInfo(media).Length,
                HashFile(media),
                crc, ExportConversions.Raster, false));
        }
    }

    private static void ExportCharacterRigFbx(
        Models.CharacterRig rig, string categoryDirectory, string entryName, string crc,
        string archiveName, string category, List<ExportArtifact> artifacts,
        HashSet<string> writtenKeys, Models.FbxExportOptions fbxOptions)
    {
        string target = ResolveName(entryName + ".fbx", writtenKeys);
        string fbxPath = Path.Combine(categoryDirectory, target);
        var rigOnlySurface = new Models.ModelSurface(entryName, [], new Dictionary<uint, Models.SurfaceTexture>());
        // Character rigs have no texture sidecars. The category folder is passed as the writer's
        // required media directory so a misleading empty .fbm folder is not created per rig.
        Models.FbxWriter.Write(rigOnlySurface, fbxPath, categoryDirectory, fbxOptions, rig);
        artifacts.Add(new ExportArtifact(category, archiveName, entryName, ExportConversions.FormatFbx,
            Relative(category, target), new FileInfo(fbxPath).Length,
            HashFile(fbxPath), crc, ExportConversions.Fbx, false));
    }

    /// <summary>Reads the native character rig archive once and optionally decodes matching clips.</summary>
    private sealed class FbxExportArchiveContext : IDisposable
    {
        private const long MaxAnimationPayloadBytes = 16 * 1024 * 1024;
        private readonly string _dataDirectory;
        private readonly bool _includeAnimations;
        private readonly IReadOnlyList<Models.CharacterRig> _rigs;
        private readonly FileStream? _animationStream;
        private readonly ArcArchiveReader? _animationReader;
        private readonly ArcArchive? _animationArchive;
        private readonly Dictionary<string, Models.CharacterRig?> _animationRigCache =
            new(StringComparer.OrdinalIgnoreCase);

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

        public Models.CharacterRig? ResolveSkinRig(string modelName, Models.SurfacePart[] parts,
            out Models.SurfacePart[] resolvedParts, Action<string>? note)
        {
            resolvedParts = parts;
            int[] paletteBoneIndices = parts.SelectMany(part => part.Skinning?.BonePalette ?? [])
                .Where(index => index >= 0).Distinct().ToArray();
            Models.CharacterRigAssociationResult associationResult =
                Models.CharacterRigAssociationResolver.ResolveDetailed(modelName, _rigs, paletteBoneIndices);
            Models.CharacterRig? rig = associationResult.Association?.Rig;
            string modelKey = NormalizeRigName(modelName);
            bool isNicoleModel = modelKey.StartsWith("nicole", StringComparison.Ordinal) ||
                modelKey.StartsWith("nichole", StringComparison.Ordinal);
            // Preserve the documented Nicole cross-rig fallback: the original uniquely named
            // rig is still needed to map its extra palette joints by name to nichole_AS_HARRY.
            // Do not expose this rejected candidate as an automatic match in the UI/lookup.
            if (rig is null && isNicoleModel && associationResult.ResolutionMethod == "skin-palette-out-of-range" &&
                associationResult.Candidates.Count == 1)
                rig = associationResult.Candidates[0];
            if (rig is null)
            {
                if (parts.Any(part => part.Skinning is not null))
                {
                    string reason = associationResult.ResolutionMethod switch
                    {
                        "skin-palette-out-of-range" => "candidate rigs do not contain every referenced skin joint",
                        "skin-palette-range-ambiguous" => "multiple candidate rigs contain all referenced skin joints",
                        _ => "no matching character rig was found"
                    };
                    note?.Invoke($"NOTE FBX mesh {modelName} has skin weights but {reason}; exported as static geometry.");
                }
                return null;
            }

            int paletteOffset = associationResult.Association?.SkinPaletteOffset ?? 0;
            if (paletteOffset != 0)
            {
                resolvedParts = Models.ModelSkinPaletteRemapper.Apply(parts, rig, paletteOffset);
                note?.Invoke($"NOTE FBX skin palette for {modelName} maps by offset {paletteOffset} into {rig.Name}; the offset is recorded by its inferred model association.");
            }

            int[] missing = resolvedParts.SelectMany(part => part.Skinning?.BonePalette ?? [])
                .Where(index => index >= rig.Bones.Count).Distinct().Order().ToArray();
            if (missing.Length == 0) return rig;

            if (!isNicoleModel)
            {
                note?.Invoke($"NOTE FBX mesh {modelName} references rig joints {string.Join(", ", missing)} beyond {rig.Name} ({rig.Bones.Count} joints); omitting the unverified skeleton and skin clusters.");
                return null;
            }
            Models.CharacterRig[] playerRigs = _rigs
                .Where(candidate => NormalizeRigName(candidate.Name) == "nicholeasharry").ToArray();
            if (playerRigs.Length != 1)
            {
                note?.Invoke($"NOTE FBX mesh {modelName} references rig joints {string.Join(", ", missing)} beyond {rig.Name}, and the Nicole player-rig fallback is not uniquely available; omitting the unverified skeleton and skin clusters.");
                return null;
            }
            Models.CharacterRig player = playerRigs[0];
            foreach (int index in missing)
            {
                if (index >= player.Bones.Count)
                {
                    note?.Invoke($"NOTE FBX mesh {modelName} references rig joint {index}, outside both {rig.Name} and {player.Name}; omitting the unverified skeleton and skin clusters.");
                    return null;
                }
                string target = NormalizeRigName(player.Bones[index].Name);
                if (target.Length == 0 || rig.Bones.Count(bone => NormalizeRigName(bone.Name) == target) != 1)
                {
                    note?.Invoke($"NOTE FBX mesh {modelName} has no unique name-based mapping for fallback joint {index} from {player.Name}; omitting the unverified skeleton and skin clusters.");
                    return null;
                }
            }
            note?.Invoke($"NOTE FBX skin source inferred for {modelName}: palette joints {string.Join(", ", missing)} use {player.Name}.");
            return player;
        }

        public IEnumerable<Models.FbxAnimationSource> ReadAnimations(string modelName, Models.CharacterRig targetRig,
            CancellationToken cancellationToken, Action<string>? note)
        {
            if (!_includeAnimations || _animationReader is null || _animationArchive is null)
                return Array.Empty<Models.FbxAnimationSource>();
            Models.CharacterRig? animationRig = ResolveAnimationSetRig(modelName, targetRig);
            if (animationRig is null)
            {
                note?.Invoke($"NOTE FBX {modelName}: no matching character animation set was found.");
                return Array.Empty<Models.FbxAnimationSource>();
            }

            ArcArchiveReader animationReader = _animationReader;
            ArcArchive animationArchive = _animationArchive;
            ArcEntry[] matchedEntries = animationArchive.Entries
                .Where(entry => ReferenceEquals(ResolveAnimationRig(entry.Name), animationRig)).ToArray();
            string[] matchedClipNames = matchedEntries.Select(entry => entry.Name).ToArray();
            if (matchedClipNames.Length > 0)
            {
                const int namesShown = 8;
                string shownNames = string.Join(", ", matchedClipNames.Take(namesShown));
                string omitted = matchedClipNames.Length > namesShown
                    ? $" (+{matchedClipNames.Length - namesShown} more)"
                    : string.Empty;
                note?.Invoke($"NOTE FBX {modelName}: {matchedClipNames.Length} animation resource(s) matched {animationRig.Name}: {shownNames}{omitted}.");
            }
            return EnumerateAnimationSources(matchedEntries, animationReader, animationRig, cancellationToken, note);
        }

        private static IEnumerable<Models.FbxAnimationSource> EnumerateAnimationSources(
            IEnumerable<ArcEntry> entries, ArcArchiveReader reader, Models.CharacterRig animationRig,
            CancellationToken cancellationToken, Action<string>? note)
        {
            foreach (ArcEntry entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Models.FbxAnimationSource? source = ReadAnimationSource(entry, reader, animationRig, note);
                if (source is not null) yield return source;
            }
        }

        private static Models.FbxAnimationSource? ReadAnimationSource(ArcEntry entry, ArcArchiveReader reader,
            Models.CharacterRig animationRig, Action<string>? note)
        {
            if (entry.Size < 0 || entry.Size > MaxAnimationPayloadBytes)
            {
                note?.Invoke($"SKIP FBX animation {entry.Name}: clip size exceeds the {MaxAnimationPayloadBytes / 1024 / 1024} MiB decode limit; original animation remains available for raw export.");
                return null;
            }
            try
            {
                using Stream payload = reader.OpenEntry(entry);
                byte[] bytes = new byte[(int)entry.Size];
                payload.ReadExactly(bytes);
                Models.AnimationClip clip = Models.AnimationClipReader.Read(bytes);
                Models.AnimationClipChannelData channels = Models.AnimationClipChannelDecoder.Decode(clip);
                return new(clip, channels, animationRig);
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or ArgumentException or OverflowException)
            {
                note?.Invoke($"SKIP FBX animation {entry.Name}: {error.Message}");
                return null;
            }
        }

        private Models.CharacterRig? ResolveAnimationRig(string animationName)
        {
            if (_animationRigCache.TryGetValue(animationName, out Models.CharacterRig? cached)) return cached;
            Models.AnimationRigAssociationResult named =
                Models.AnimationRigAssociationResolver.ResolveDetailed(animationName, _rigs);
            if (named.Rig is not null || _animationReader is null || _animationArchive is null ||
                !Models.AnimationRigAssociationResolver.MayResolveByBoneChannelCount(animationName, _rigs))
            {
                _animationRigCache[animationName] = named.Rig;
                return named.Rig;
            }

            ArcEntry[] matches = _animationArchive.Entries.Where(entry =>
                string.Equals(entry.Name, animationName, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1 || matches[0].Size < 0 || matches[0].Size > MaxAnimationPayloadBytes)
            {
                _animationRigCache[animationName] = null;
                return null;
            }
            try
            {
                using Stream payload = _animationReader.OpenEntry(matches[0]);
                byte[] bytes = new byte[(int)matches[0].Size];
                payload.ReadExactly(bytes);
                Models.AnimationClipSummary summary = Models.AnimationClipReader.ReadSummary(bytes);
                Models.CharacterRig? rig = Models.AnimationRigAssociationResolver.Resolve(
                    animationName, summary.BoneChannelCount, _rigs);
                _animationRigCache[animationName] = rig;
                return rig;
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or ArgumentException or OverflowException)
            {
                _animationRigCache[animationName] = null;
                return null;
            }
        }

        private Models.CharacterRig? ResolveAnimationSetRig(string modelName, Models.CharacterRig targetRig)
        {
            bool HasClips(Models.CharacterRig rig) => _animationArchive!.Entries.Any(entry =>
                ReferenceEquals(ResolveAnimationRig(entry.Name), rig));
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

    // The file's own bytes are the whole payload. Preserve that copy when requested, and decode
    // the same buffer only for supported PNG/JPEG conversions. Read once because the four
    // measured files are 12,342 to 786,486 bytes as installed, and the source hashes then
    // describe the original buffer rather than a re-encoded image.
    //
    // No name resolution here, unlike the entry loop: the name came from a directory listing and
    // a directory cannot hold two files under one name.
    private static void ExportWholeFile(
        string sourcePath, string category, string fileName, string categoryDirectory,
        ExportOptions options, List<ExportArtifact> artifacts, Action<string>? note)
    {
        byte[] bytes = StandaloneImageDecoder.ReadFileBytes(sourcePath);
        StandaloneDecodedImage decodedImage = StandaloneImageDecoder.Decode(fileName, bytes);

        // The file is its own archive and its own entry: the bytes came from fileName, and the
        // only name that file has is fileName. storedCrc is the one field with nothing honest to
        // put in it - a non-archive has no entry table and so no stored CRC - and the column is
        // neither nullable nor readable without eight uppercase hex. What goes there is therefore
        // the CRC-32 of the file's own bytes, which is a measurement of the copy rather than a
        // stand-in for an archive's, and ExportArtifact.StoredCrc says so for a reader.
        string crc = Crc32(bytes).ToString("X8");
        if (options.WriteRaw)
        {
            File.WriteAllBytes(Path.Combine(categoryDirectory, fileName), bytes);
            artifacts.Add(new ExportArtifact(category, fileName, fileName, ExportConversions.FormatRaw,
                Relative(category, fileName), bytes.Length,
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), crc, null, false));
        }

        if (options.WritePng || options.WriteJpeg)
        {
            try
            {
                var writtenKeys = new HashSet<string>(StringComparer.Ordinal);
                if (options.WritePng)
                    WriteDecoded(category, fileName, fileName, crc, categoryDirectory,
                        Path.ChangeExtension(fileName, ".png"), ExportConversions.FormatPng,
                        PngWriter.Encode(decodedImage.Width, decodedImage.Height, decodedImage.Rgba32),
                        ExportConversions.Raster, false, artifacts, writtenKeys);
                if (options.WriteJpeg)
                    WriteDecoded(category, fileName, fileName, crc, categoryDirectory,
                        Path.ChangeExtension(fileName, ".jpg"), ExportConversions.FormatJpeg,
                        JpegWriter.Encode(decodedImage.Width, decodedImage.Height, decodedImage.Rgba32,
                            options.JpegQuality, options.JpegFlattenOntoBlack),
                        ExportConversions.Jpeg, false, artifacts, writtenKeys);
            }
            catch (Exception error) when (error is InvalidDataException or ArgumentException)
            {
                note?.Invoke($"SKIP image conversion {fileName}: {error.Message}");
            }
        }
        if (options.WriteDds)
            note?.Invoke($"SKIP DDS {fileName}: the standalone BMP/Targa image is not a TXFL or Xbox texture.");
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

    private static string HashFile(string path)
    {
        using var source = File.OpenRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[64 * 1024];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) != 0)
            hash.AppendData(buffer, 0, read);
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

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
