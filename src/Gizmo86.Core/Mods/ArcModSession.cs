using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Models;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Mods;

public static class ArcModSession
{
    static readonly string[] Archives = ["models.arc", "textures.arc", "levels.arc", "scripts.arc"];
    public static string? ArchiveFor(CrocModManifest? manifest) =>
        manifest?.Contributions is [{ Type: "arc-delta", File: "changes.bin", Target: string target }]
            ? Archives.FirstOrDefault(a => a != "scripts.arc" && target.StartsWith(a + "/", StringComparison.Ordinal)) : null;

    public static bool HasTreasureScales(CrocModManifest? manifest) =>
        manifest?.Contributions.Any(c => c.Type == "treasure-scale") == true;

    public static IEnumerable<string> Targets(CrocModManifest manifest) =>
        manifest.SchemaVersion == 2
        ? Archives.Where(a => manifest.Contributions.Any(c => c.Type != "treasure-scale" && c.Target!.StartsWith(a + "/", StringComparison.Ordinal)))
            : ArchiveFor(manifest) is string one ? [one] : [];

    static string Hash(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }

    /// <summary>Write a candidate to an existing empty disposable directory.
    /// This does not prepare a launch or replace any source archive.</summary>
    public static void StageTreasureCandidate(string sourceDirectory, string candidateDirectory,
        IReadOnlyList<string> paths, Action<string>? log = null, string? pristineDirectory = null)
    {
        sourceDirectory = Path.GetFullPath(sourceDirectory);
        candidateDirectory = Path.GetFullPath(candidateDirectory);
        if (sourceDirectory.Equals(candidateDirectory, StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(candidateDirectory) || Directory.EnumerateFileSystemEntries(candidateDirectory).Any())
            throw new IOException("Choose a separate, empty candidate directory.");
        foreach (string name in new[] { "models.arc", "levels.arc", "datasets.arc" })
            OwnedDisplayPreparation.EnsureOrdinaryPath(Path.Combine(sourceDirectory, name));
        OwnedDisplayPreparation.EnsureOrdinaryPath(candidateDirectory);
        pristineDirectory = Path.GetFullPath(pristineDirectory ?? sourceDirectory);
        var selections = CrocArcDelta.ReadTreasureSelections(paths);
        // Each clone is routed through the same validated dataset writer. Subsequent
        // passes use the preceding disposable output, including its level edits.
        string scratch = Path.Combine(candidateDirectory, ".scale-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try
        {
            string current = sourceDirectory;
            for (int i = 0; i < selections.Count; i++)
            {
                string next = Directory.CreateDirectory(Path.Combine(scratch, i.ToString())).FullName;
                StageOneTreasureCandidate(current, next, selections[i], log, pristineDirectory);
                if (i > 0) Directory.Delete(current, recursive: true);
                current = next;
            }
            foreach (string name in new[] { "models.arc", "levels.arc", "datasets.arc" })
                File.Move(Path.Combine(current, name), Path.Combine(candidateDirectory, name));
        }
        catch
        {
            foreach (string name in new[] { "models.arc", "levels.arc", "datasets.arc" })
            {
                string path = Path.Combine(candidateDirectory, name);
                if (File.Exists(path)) File.Delete(path);
            }
            throw;
        }
        finally { Directory.Delete(scratch, recursive: true); }
    }

    private static void StageOneTreasureCandidate(string sourceDirectory, string candidateDirectory,
        CrocArcDelta.TreasureSelection selection, Action<string>? log, string pristineDirectory)
    {
        foreach (string name in new[] { "models.arc", "levels.arc" })
            OwnedDisplayPreparation.EnsureOrdinaryPath(Path.Combine(pristineDirectory, name));
        byte[] pristineLevel = ArcEntryEditor.Read(Path.Combine(pristineDirectory, "levels.arc"), selection.Entry);
        if (!Convert.ToHexString(SHA256.HashData(pristineLevel)).Equals(selection.LevelSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pristine treasure level SHA256 mismatch.");
        var pristinePlacement = Assets.PcLevelPlacementReader.Read(pristineLevel)
            .SingleOrDefault(p => p.Id == selection.PlacementId && p.ModelOffset >= 0)
            ?? throw new InvalidDataException("Pristine treasure placement not found.");
        using var levels = File.OpenRead(Path.Combine(sourceDirectory, "levels.arc"));
        var levelEntry = new ArcArchiveReader(levels, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads)
            .Read().Entries.SingleOrDefault(e => e.Name == selection.Entry)
            ?? throw new InvalidDataException("Treasure level entry not found.");
        if (levelEntry.Size is <= 0 or > ArcEntryEditor.MaxBytes) throw new InvalidDataException("Invalid level size.");
        byte[] level = new byte[(int)levelEntry.Size];
        levels.Position = levelEntry.Offset;
        levels.ReadExactly(level);
        var placement = Assets.PcLevelPlacementReader.Read(level).SingleOrDefault(p => p.Id == selection.PlacementId && p.ModelOffset >= 0)
            ?? throw new InvalidDataException("Treasure placement not found.");
        if (placement.ModelCrc != pristinePlacement.ModelCrc)
            throw new InvalidDataException("The staged treasure placement references a different model.");
        using var models = File.OpenRead(Path.Combine(sourceDirectory, "models.arc"));
        var modelReader = new ArcArchiveReader(models, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
        var entries = modelReader.Read().Entries;
        var model = entries.SingleOrDefault(e => e.StoredCrc == placement.ModelCrc)
            ?? throw new InvalidDataException("Treasure model not found.");
        if (model.Size is <= 0 or > ArcEntryEditor.MaxBytes) throw new InvalidDataException("Invalid model size.");
        byte[] modelBytes = new byte[(int)model.Size];
        models.Position = model.Offset;
        models.ReadExactly(modelBytes);
        if (!Convert.ToHexString(SHA256.HashData(modelBytes)).Equals(selection.ModelSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Treasure model SHA256 mismatch.");
        using (var pristineModels = File.OpenRead(Path.Combine(pristineDirectory, "models.arc")))
        {
            var reader = new ArcArchiveReader(pristineModels, ArcByteOrder.LittleEndian, ArcTablePosition.AfterPayloads);
            var original = reader.Read().Entries.SingleOrDefault(e => e.StoredCrc == pristinePlacement.ModelCrc)
                ?? throw new InvalidDataException("Pristine treasure model not found.");
            if (original.Size != modelBytes.Length) throw new InvalidDataException("Pristine treasure model size mismatch.");
            pristineModels.Position = original.Offset;
            byte[] bytes = new byte[(int)original.Size];
            pristineModels.ReadExactly(bytes);
            if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(selection.ModelSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Pristine treasure model SHA256 mismatch.");
        }
        string cloneName = TreasureCloneName(model.Name.Length, entries, selection.PlacementId);
        var created = new List<string>();
        try
        {
            string modelOutput = Path.Combine(candidateDirectory, "models.arc");
            PcTreasureModelCloneCandidate candidate;
            using (var output = new FileStream(modelOutput, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                created.Add(modelOutput);
                candidate = PcTreasureModelClone.WriteVisualCandidate(models, output, level, selection.PlacementId, cloneName, selection.Scale);
            }
            string levelOutput = Path.Combine(candidateDirectory, "levels.arc");
            ArcEntryEditor.Stage(levels, levelOutput, new Dictionary<ArcEntry, byte[]> { [levelEntry] = candidate.LevelPayload });
            created.Add(levelOutput);
            string datasetOutput = Path.Combine(candidateDirectory, "datasets.arc");
            using (var input = File.OpenRead(Path.Combine(sourceDirectory, "datasets.arc")))
            using (var output = new FileStream(datasetOutput, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                created.Add(datasetOutput);
                var changed = PcTreasureDatasetCandidate.Write(input, output, candidate.OriginalModelCrc,
                    candidate.OriginalModelPayload, candidate.ModelCrc, candidate.ModelPayload,
                    levelEntry.StoredCrc, level, candidate.LevelPayload);
                log?.Invoke($"Treasure {selection.PlacementId:X8}: staged {changed.Count} exact dataset copies.");
            }
        }
        catch
        {
            foreach (string path in created) File.Delete(path);
            throw;
        }
    }

    private static string TreasureCloneName(int length, IReadOnlyList<ArcEntry> entries, uint id)
    {
        if (length < 9 || length > 96) throw new InvalidDataException("Unsupported treasure model name length.");
        for (uint attempt = 0; attempt < 256; attempt++)
        {
            string name = ("G" + unchecked(id + attempt * 0x9E3779B9u).ToString("X8")).PadRight(length, '_');
            uint key = PcTreasureModelClone.CanonicalModelKey(name);
            if (!entries.Any(e => e.StoredCrc == key || e.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return name;
        }
        throw new InvalidDataException("No available treasure clone key.");
    }

    public static void Prepare(string directory, IReadOnlyList<string> paths, Action<string>? log = null)
    {
        Recover(directory);
        try
        {
            if (paths.Any(p => HasTreasureScales(CrocModPackage.ReadManifest(p))))
            {
                // All three resource changes and any ordinary layers must compose successfully
                // before the first original file is replaced. Existing per-archive journals
                // then cover every replacement and restoration as one launch operation.
                using var plan = TreasureScaleLaunchPlanner.Stage(directory, Path.GetTempPath(), paths, log);
                foreach (string name in Archives.Append("datasets.arc"))
                {
                    if (!plan.Files.TryGetValue(name,out string? prepared)) continue;
                    StageArchive(Path.Combine(directory,name),(arc,stage) =>
                    {
                        if (!plan.OriginalHashes.TryGetValue(name,out string? original) || Hash(arc) != original)
                            throw new IOException("Original ARC changed during treasure preparation: " + name);
                        File.Copy(prepared,stage,overwrite:false);
                        return true;
                    });
                }
                return;
            }
            var replacements = new List<ArcAssetReplacement>();
            var groups = paths.SelectMany(path =>
            {
                var targets = Targets(CrocModPackage.ReadManifest(path)).ToArray();
                if (targets.Length == 0) throw new InvalidDataException("Unsupported ARC mod.");
                return targets.Select(target => (target, path));
            }).GroupBy(x => x.target, x => x.path);
            foreach (var group in groups)
            {
                StageArchive(Path.Combine(directory, group.Key), (arc, stage) =>
                {
                    replacements.AddRange(CrocArcDelta.ComposeForLaunch(arc, stage, group.ToArray(), log));
                    return true;
                });
            }
            string datasets = Path.Combine(directory, "datasets.arc");
            if (replacements.Count > 0 && File.Exists(datasets))
                StageArchive(datasets, (arc, stage) => DatasetAssetOverlay.Stage(arc, stage, replacements, log));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            ArcFormatException or CrocModPackageException or TxflException or ArgumentException or OverflowException)
        {
            Recover(directory);
            throw new IOException("Mod preparation failed. " + ex.Message, ex);
        }
    }

    private static void StageArchive(string arc, Func<string, string, bool> compose)
    {
        string pending = arc + ".gizmo-pending", backup = arc + ".gizmo-original";
        string stage = arc + "." + Guid.NewGuid().ToString("N") + ".stage";
        OwnedDisplayPreparation.EnsureOrdinaryPath(arc);
        if (File.Exists(backup) || File.Exists(pending))
            throw new IOException("Unclaimed ARC recovery files at " + arc);
        string original = Hash(arc);
        try
        {
            if (!compose(arc, stage)) return;
            string modified = Hash(stage);
            using (var journal = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                journal.Write(System.Text.Encoding.ASCII.GetBytes(original + modified));
                journal.Flush(true);
            }
            if (Hash(arc) != original) throw new IOException("ARC changed during preparation.");
            File.Replace(stage, arc, backup);
            if (Hash(backup) != original || Hash(arc) != modified) throw new IOException("ARC verification failed.");
        }
        finally { if (File.Exists(stage)) File.Delete(stage); }
    }

    public static void Recover(string directory)
    {
        var errors = new List<string>();
        foreach (string name in Archives.Append("datasets.arc"))
        {
            string arc = Path.Combine(directory, name);
            string pending = arc + ".gizmo-pending", backup = arc + ".gizmo-original";
            if (!File.Exists(pending)) continue;
            try
            {
                foreach (string path in new[] { arc, pending, backup }) OwnedDisplayPreparation.EnsureOrdinaryPath(path);
                if (new FileInfo(pending).Length != 128) throw new IOException("Incomplete ARC journal.");
                string record = File.ReadAllText(pending);
                if (record.Length != 128 || !record.All(Uri.IsHexDigit)) throw new IOException("Invalid ARC journal.");
                string current = Hash(arc);
                if (File.Exists(backup))
                {
                    if (current != record[64..] || Hash(backup) != record[..64])
                        throw new IOException("ARC or backup changed. Both files retained.");
                    // The original may be owned by the game's installer or SYSTEM.
                    // ReplaceFile merges security metadata into its source and can
                    // fail even when both files allow ordinary rename/delete.
                    // The verified backup is an adjacent file on the same volume.
                    // Rename it over the staged archive, preserving its metadata.
                    File.Move(backup, arc, overwrite: true);
                }
                if (Hash(arc) != record[..64]) throw new IOException("Original ARC could not be verified.");
                File.Delete(pending);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { errors.Add(name + " " + e.Message); }
        }
        if (errors.Count != 0) throw new IOException(string.Join(" ", errors));
    }
}
