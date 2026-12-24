using System.Collections.ObjectModel;
using System.Security.Cryptography;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.Mods;

/// <summary>Owns disposable staged archives. Never writes to the source directory.</summary>
internal sealed class TreasureScaleLaunchPlanner : IDisposable
{
    private readonly string root;
    private bool disposed;

    private TreasureScaleLaunchPlanner(string root, Dictionary<string, string> files, Dictionary<string, string> hashes)
    {
        this.root = root;
        Files = new ReadOnlyDictionary<string, string>(files);
        OriginalHashes = new ReadOnlyDictionary<string, string>(hashes);
    }

    internal IReadOnlyDictionary<string, string> Files { get; }
    internal IReadOnlyDictionary<string, string> OriginalHashes { get; }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal static TreasureScaleLaunchPlanner Stage(string sourceDirectory, string scratchParent,
        IReadOnlyList<string> paths, Action<string>? log = null)
    {
        if (paths.Count is 0 or > 256) throw new InvalidDataException("Supply 1–256 .croc files.");
        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceDirectory));
        string parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(scratchParent));
        if (!Directory.Exists(source) || !Directory.Exists(parent) ||
            parent.Equals(source, StringComparison.OrdinalIgnoreCase) ||
            parent.StartsWith(source + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose an existing scratch parent outside the source directory.");
        OwnedDisplayPreparation.EnsureOrdinaryPath(source);
        OwnedDisplayPreparation.EnsureOrdinaryPath(parent);

        var treasure = new List<string>();
        var groups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string path in paths)
        {
            var manifest = CrocModPackage.ReadManifest(path);
            bool hasScale = manifest.Contributions.Any(c => c.Type == "treasure-scale");
            if (hasScale) treasure.Add(path);
            // Portal contributions are prepared independently by the launch workspace.
            var ordinaryParts = manifest.Contributions.Where(c => c.Type is not ("treasure-scale" or "level-portal")).ToArray();
            if (ordinaryParts.Length > 0)
            {
                var targets = ArcModSession.Targets(manifest)
                    .Where(a => ordinaryParts.Any(c => c.Target?.StartsWith(a + "/", StringComparison.Ordinal) == true))
                    .ToArray();
                if (targets.Length == 0 || ordinaryParts.Any(c => !targets.Any(a =>
                    c.Target?.StartsWith(a + "/", StringComparison.Ordinal) == true)))
                    throw new InvalidDataException("Unsupported ARC mod.");
                foreach (string target in targets)
                {
                    if (!groups.TryGetValue(target, out var list)) groups[target] = list = [];
                    list.Add(path);
                }
            }
        }
        if (treasure.Count == 0) throw new InvalidDataException("A treasure-scale package is required.");

        string root = Path.Combine(parent, "gizmo-treasure-plan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string work = Directory.CreateDirectory(Path.Combine(root, "work")).FullName;
            string candidate = Directory.CreateDirectory(Path.Combine(root, "candidate")).FullName;
            var names = new HashSet<string>(["models.arc", "levels.arc", "datasets.arc"], StringComparer.Ordinal);
            names.UnionWith(groups.Keys);
            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in names)
            {
                string original = Path.Combine(source, name);
                OwnedDisplayPreparation.EnsureOrdinaryPath(original);
                string copy = Path.Combine(work, name);
                File.Copy(original, copy);
                // A read-only source must remain untouched, while its owned scratch
                // copy must be replaceable during composition and cleanup.
                File.SetAttributes(copy, File.GetAttributes(copy) & ~FileAttributes.ReadOnly);
                hashes[name] = Hash(copy);
                if (Hash(original) != hashes[name]) throw new IOException("Source ARC changed during copy: " + name);
            }

            var replacements = new List<ArcAssetReplacement>();
            foreach (var (name, layers) in groups)
            {
                string arc = Path.Combine(work, name);
                string stage = arc + ".stage";
                replacements.AddRange(CrocArcDelta.ComposeForLaunch(arc, stage, layers.ToArray(), log));
                File.Move(stage, arc, overwrite: true);
            }
            string datasets = Path.Combine(work, "datasets.arc");
            string datasetStage = datasets + ".stage";
            if (DatasetAssetOverlay.Stage(datasets, datasetStage, replacements, log))
                File.Move(datasetStage, datasets, overwrite: true);

            // The candidate validates its pristine level/model hashes against the composed
            // inputs. Conflicting edits to those bytes therefore fail closed.
            ArcModSession.StageTreasureCandidate(work, candidate, treasure, log, source);
            foreach (string staged in Directory.GetFiles(candidate))
                File.Move(staged, Path.Combine(work, Path.GetFileName(staged)), overwrite: true);
            var files = names.ToDictionary(name => name, name => Path.Combine(work, name), StringComparer.Ordinal);
            return new TreasureScaleLaunchPlanner(root, files, hashes);
        }
        catch
        {
            Directory.Delete(root, recursive: true);
            throw;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        Directory.Delete(root, recursive: true);
        disposed = true;
    }
}
