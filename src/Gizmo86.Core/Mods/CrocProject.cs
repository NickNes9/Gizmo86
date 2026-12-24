using System.IO.Compression;
using System.Text.Json;
using Gizmo86.Core.Archives;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Mods;

public sealed record CrocProjectRow(string File, string Target, string Status, string? ContributionId, string? InputPath, bool IsProjectFile = false);

/// <summary>An editable package uses a private working directory. Importing never writes to the input directory.</summary>
public sealed partial class CrocProject : IDisposable
{
    static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    readonly string workspace = Directory.CreateTempSubdirectory("gizmo-croc-project-").FullName;
    readonly List<CrocProjectRow> rows = [];
    string? projectId;
    public string? PackagePath { get; private set; }
    public IReadOnlyList<CrocProjectRow> Rows => rows;
    public CrocModManifest? Manifest => File.Exists(Path.Combine(workspace, "manifest.json"))
        ? CrocModPackage.ReadManifest(workspace) : null;

    public void Import(string path, string dataDirectory, string? entryOverride = null, CrocProjectRow? replace = null)
    {
        string entry = string.IsNullOrWhiteSpace(entryOverride) ? Path.GetFileNameWithoutExtension(path) : entryOverride;
        string extension = Path.GetExtension(path).ToLowerInvariant();
        string archive = extension == ".obj" ? "models.arc" : extension == ".png" ? "textures.arc" : "";
        string target = archive.Length == 0 ? "" : archive + "/" + entry;
        if (replace is { ContributionId: null } && (replace.IsProjectFile || !rows.Contains(replace) ||
            replace.InputPath != path || string.IsNullOrWhiteSpace(entryOverride)))
            throw new InvalidDataException("Select an unassigned input to map.");
        if (replace?.ContributionId != null)
        {
            var part = Manifest?.Contributions.SingleOrDefault(c => c.Id == replace.ContributionId);
            if (!rows.Contains(replace) || part is not { Type: "model-obj" or "texture-png" } ||
                archive.Length == 0 || part.Target?.StartsWith(archive + "/", StringComparison.Ordinal) != true)
                throw new InvalidDataException("Select a matching OBJ or PNG contribution to replace.");
        }
        if (archive.Length == 0)
        {
            rows.Add(new(path, target, "Unsupported file - excluded", null, path));
            return;
        }
        try
        {
            string output = replace?.ContributionId is string id
                ? CrocAuthoring.ReplaceEditedAsset(workspace, id, path, dataDirectory)
                : CrocAuthoring.AddAsset(Path.Combine(dataDirectory, archive), entry, workspace, path);
            var manifest = Manifest!;
            if (projectId != null && manifest.Id != projectId)
            {
                WriteManifest(manifest with { Id = projectId });
                manifest = Manifest!;
            }
            projectId = manifest.Id;
            var part = manifest.Contributions.Single(c => Path.GetFullPath(Path.Combine(workspace, c.File!)) == Path.GetFullPath(output));
            if (replace != null) rows.Remove(replace);
            rows.Add(new(part.File!, part.Target!, "Ready", part.Id, path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or CrocModPackageException
            or ArcFormatException or TxflException or FormatException or ArgumentException)
        {
            // A failed replacement must leave the existing contribution and row intact.
            if (replace != null && replace.ContributionId != null)
                throw new InvalidDataException("Could not replace the selected asset: " + e.Message, e);
            if (replace != null) rows.Remove(replace);
            rows.Add(new(path, target, e.Message, null, path));
        }
    }

    public void Remove(CrocProjectRow row)
    {
        if (row.IsProjectFile)
        {
            var manifest = Manifest!;
            var files = (manifest.ProjectFiles ?? []).Where(f => f != row.File).ToArray();
            if (files.Length == 0 && manifest.Contributions.Count == 0) File.Delete(Path.Combine(workspace, "manifest.json"));
            else WriteManifest(manifest with { ProjectFiles = files });
            rows.Remove(row);
            return;
        }
        if (row.ContributionId is string id)
        {
            var manifest = Manifest!;
            var parts = manifest.Contributions.Where(c => c.Id != id).ToArray();
            if (parts.Length == 0 && (manifest.ProjectFiles?.Count ?? 0) == 0) File.Delete(Path.Combine(workspace, "manifest.json"));
            else WriteManifest(manifest with { Contributions = parts });
        }
        rows.Remove(row);
    }

    public void Export(CrocProjectRow row, string destination)
    {
        if (row.ContributionId == null && !row.IsProjectFile) throw new InvalidDataException("Select a packaged file.");
        OwnedDisplayPreparation.EnsureOrdinaryPath(destination);
        File.Copy(Path.Combine(workspace, row.File), destination, overwrite: false);
    }

    public static CrocProject Open(string path, string? dataDirectory = null)
    {
        var project = new CrocProject();
        try
        {
            var manifest = CrocModPackage.ReadManifest(path);
            bool directory = Directory.Exists(path);
            if (directory) OwnedDisplayPreparation.EnsureOrdinaryPath(path);
            using var zip = directory ? null : ZipFile.OpenRead(path);
            var parts = new List<CrocModContribution>();
            long total = 0;
            foreach (var part in manifest.Contributions)
            {
                if (part.File == null) throw new InvalidDataException("Package contribution has no editable payload.");
                var updated = part;
                if (manifest.SchemaVersion == 1)
                {
                    if (part.Type == "arc-delta" && part.Target is string target)
                    {
                        string archive = target.Split('/')[0];
                        if (archive is not ("models.arc" or "textures.arc" or "levels.arc"))
                            throw new InvalidDataException("Unsupported legacy archive target.");
                        updated = part with { File = archive[..^4] + "/legacy/changes.bin" };
                    }
                    else if (part.Type == "level-portal" && !directory)
                    {
                        var portal = PortalModPackage.Read(path);
                        updated = part with { File = "levels/legacy/portal.json", Target = $"levels/{portal.SourceLevel:X8}" };
                    }
                    else throw new InvalidDataException("This legacy contribution cannot be reopened as an editable project.");
                }
                string destination = Path.GetFullPath(Path.Combine(project.workspace, updated.File!));
                if (!destination.StartsWith(project.workspace + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Project file is outside the work directory.");
                using var input = directory ? File.OpenRead(Path.Combine(path, part.File)) :
                    (zip!.GetEntry(part.File) ?? throw new InvalidDataException("Missing project file.")).Open();
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
                CopyBounded(input, output, ref total);
                parts.Add(updated);
                project.rows.Add(new(updated.File!, updated.Target ?? "", "Declared - validate on save", updated.Id, null));
            }
            foreach (string file in manifest.ProjectFiles ?? [])
            {
                string destination = Path.GetFullPath(Path.Combine(project.workspace, file));
                if (!destination.StartsWith(project.workspace + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Project file is outside the work directory.");
                using var input = directory ? File.OpenRead(Path.Combine(path, file)) :
                    (zip!.GetEntry(file) ?? throw new InvalidDataException("Missing project file.")).Open();
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
                CopyBounded(input, output, ref total);
                project.rows.Add(new(file, "Project only", "Project file", null, null, true));
            }
            var converted = manifest with { SchemaVersion = 2, Contributions = parts };
            CrocModPackage.Validate(converted);
            string readme = Path.Combine(project.workspace, "README.md");
            using (var input = directory ? (File.Exists(Path.Combine(path, "README.md")) ? File.OpenRead(Path.Combine(path, "README.md")) : null) :
                zip!.GetEntry("README.md")?.Open())
            {
                if (input != null) { using var output = File.Create(readme); CopyBounded(input, output, ref total); }
                else File.WriteAllText(readme, "# " + converted.Name + "\n");
            }
            project.WriteManifest(converted);
            project.projectId = converted.Id;
            project.PackagePath = directory ? null : path;
            if (dataDirectory != null) project.Check(dataDirectory);
            return project;
        }
        catch { project.Dispose(); throw; }
    }

    public void Check(string dataDirectory)
    {
        var manifest = Manifest;
        if (manifest == null) return;
        string package = Path.Combine(workspace, Guid.NewGuid().ToString("N") + ".croc");
        try
        {
            CrocBundle.Pack(workspace, package);
            foreach (string archive in ArcModSession.Targets(manifest))
            {
                string status = "Ready";
                try
                {
                    string path = Path.Combine(dataDirectory, archive);
                    if (File.Exists(path + ".gizmo-original") || File.Exists(path + ".gizmo-pending"))
                        throw new IOException("Exit Pitfall to validate against restored archives.");
                    CrocArcDelta.ValidateForLaunch(path, package);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or
                    CrocModPackageException or ArcFormatException or TxflException or ArgumentException)
                { status = e.Message; }
                for (int i = 0; i < rows.Count; i++)
                    if (rows[i].ContributionId != null && rows[i].Target.StartsWith(archive + "/", StringComparison.Ordinal))
                        rows[i] = rows[i] with { Status = status };
            }
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].ContributionId != null && rows[i].Target.StartsWith("levels/", StringComparison.Ordinal))
                    rows[i] = rows[i] with { Status = "Portal definition valid" };
            MarkTreasureScaleCandidate();
        }
        finally { if (File.Exists(package)) File.Delete(package); }
    }

    static void CopyBounded(Stream input, Stream output, ref long total)
    {
        byte[] buffer = new byte[65536];
        int read;
        while ((read = input.Read(buffer)) > 0)
        {
            total += read;
            if (total > 256L * 1024 * 1024) throw new InvalidDataException("Project exceeds the 256 MiB package budget.");
            output.Write(buffer, 0, read);
        }
    }

    void WriteManifest(CrocModManifest manifest)
    {
        CrocModPackage.Validate(manifest);
        string readme = Path.Combine(workspace, "README.md");
        if (!File.Exists(readme)) File.WriteAllText(readme, "# " + manifest.Name + "\n");
        string file = Path.Combine(workspace, "manifest.json");
        string temp = file + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(manifest, Options));
            File.Move(temp, file, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public void Save(string output, string dataDirectory, string name, string author, string description, string version,
        bool replaceExisting)
    {
        var manifest = Manifest ?? throw new InvalidDataException("Add at least one valid asset.");
        WriteManifest(manifest with { Name = name, Author = author, Description = description, Version = version });
        CrocAuthoring.PackValidated(workspace, output, dataDirectory, replaceExisting);
        PackagePath = output;
        for (int i = 0; i < rows.Count; i++)
            if (rows[i].ContributionId != null) rows[i] = rows[i] with { Status = "Ready" };
        MarkTreasureScaleCandidate();
    }

    void MarkTreasureScaleCandidate()
    {
        var ids = Manifest?.Contributions.Where(c => c.Type == "treasure-scale").Select(c => c.Id).ToHashSet();
        if (ids == null) return;
        for (int i = 0; i < rows.Count; i++)
            if (rows[i].ContributionId is string id && ids.Contains(id) && rows[i].Status == "Ready")
                rows[i] = rows[i] with { Status = "Native scale - playtest required" };
    }

    public void Dispose()
    {
        // Only the private directory created by this object is removed.
        if (Directory.Exists(workspace) && Path.GetFileName(workspace).StartsWith("gizmo-croc-project-", StringComparison.Ordinal))
            Directory.Delete(workspace, recursive: true);
    }
}
