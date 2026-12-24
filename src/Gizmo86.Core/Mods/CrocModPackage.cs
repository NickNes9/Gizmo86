using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Gizmo86.Core.Mods;

/// <summary>
/// Community mod package format used by Gizmo86. A .croc is a ZIP container with
/// a format-tagged manifest; this reader handles data only and never executes code.
/// </summary>
public static class CrocModPackage
{
    public const string Extension = ".croc";
    public const string FormatId = "gizmo86.pitfall-mod";
    public const int SchemaVersion = 2;
    public const string ManifestName = "manifest.json";
    public const int MaximumManifestBytes = 256 * 1024;
    public const int MaximumArchiveEntries = 4096;

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32
    };

    static readonly Regex IdPattern = new("^[a-zA-Z0-9][a-zA-Z0-9._-]{1,79}$", RegexOptions.CultureInvariant);

    public static CrocModManifest ReadManifest(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (Directory.Exists(path)) return ReadDirectoryManifest(path);
        if (!File.Exists(path)) throw new FileNotFoundException("The mod package does not exist.", path);
        if (!string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase))
            throw new CrocModPackageException($"Community mod archives must use the {Extension} extension.");

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
            if (archive.Entries.Count > MaximumArchiveEntries)
                throw new CrocModPackageException($"The package has too many entries ({archive.Entries.Count}; limit {MaximumArchiveEntries}).");

            ZipArchiveEntry[] manifests = archive.Entries
                .Where(entry => string.Equals(entry.FullName, ManifestName, StringComparison.Ordinal))
                .ToArray();
            ValidateArchiveEntries(archive.Entries);
            if (manifests.Length != 1)
                throw new CrocModPackageException(manifests.Length == 0
                    ? "The archive has no root manifest.json."
                    : "The archive contains duplicate root manifest.json entries.");
            byte[] bytes = ReadBounded(manifests[0].Open(), MaximumManifestBytes, "manifest.json");
            CrocModManifest manifest = Deserialize(bytes);
            ValidateReferencedFiles(manifest, name => archive.GetEntry(name) is not null);
            return manifest;
        }
        catch (CrocModPackageException) { throw; }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
        {
            throw new CrocModPackageException("The .croc archive could not be read as a valid Gizmo mod package.", error);
        }
    }

    static CrocModManifest ReadDirectoryManifest(string directory)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        string manifestPath = Path.Combine(root, ManifestName);
        if (!File.Exists(manifestPath)) throw new CrocModPackageException("The mod folder has no root manifest.json.");
        if ((File.GetAttributes(manifestPath) & FileAttributes.ReparsePoint) != 0)
            throw new CrocModPackageException("Linked manifests are unsupported.");
        var info = new FileInfo(manifestPath);
        if (info.Length > MaximumManifestBytes) throw new CrocModPackageException("manifest.json exceeds the 256 KiB limit.");
        CrocModManifest manifest;
        try { manifest = Deserialize(File.ReadAllBytes(manifestPath)); }
        catch (CrocModPackageException) { throw; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new CrocModPackageException("The mod folder manifest could not be read.", error);
        }

        ValidateReferencedFiles(manifest, relative =>
        {
            string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            string prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            if (!File.Exists(full)) return false;
            for (string current = full; current != root; current = Path.GetDirectoryName(current)!)
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return false;
            return true;
        });
        return manifest;
    }

    static CrocModManifest Deserialize(byte[] bytes)
    {
        CrocModManifest? manifest = JsonSerializer.Deserialize<CrocModManifest>(bytes, JsonOptions);
        if (manifest is null) throw new CrocModPackageException("manifest.json is empty.");
        Validate(manifest);
        return manifest;
    }

    public static void Validate(CrocModManifest manifest)
    {
        if (!string.Equals(manifest.Format, FormatId, StringComparison.Ordinal))
            throw new CrocModPackageException($"This is not a Gizmo Pitfall mod manifest (format must be '{FormatId}').");
        if (manifest.SchemaVersion is not (1 or SchemaVersion))
            throw new CrocModPackageException($"Unsupported manifest schema version {manifest.SchemaVersion}; this Gizmo build supports 1 and {SchemaVersion}.");
        if (!IdPattern.IsMatch(manifest.Id ?? string.Empty))
            throw new CrocModPackageException("The mod id must be 2–80 letters, numbers, dots, underscores, or hyphens, and start with a letter or number.");
        Require(manifest.Name, "name", 120);
        Require(manifest.Version, "version", 40);
        Require(manifest.Author, "author", 120);
        Require(manifest.Description, "description", 2000);
        if (!string.Equals(manifest.Game, "pitfall-pc", StringComparison.OrdinalIgnoreCase))
            throw new CrocModPackageException("The manifest game must be 'pitfall-pc'.");
        if (manifest.Homepage is not null &&
            (!Uri.TryCreate(manifest.Homepage, UriKind.Absolute, out Uri? homepage) ||
             !string.Equals(homepage.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
             string.IsNullOrWhiteSpace(homepage.Host) || !string.IsNullOrEmpty(homepage.UserInfo)))
            throw new CrocModPackageException("The optional homepage must be an absolute HTTPS link without embedded credentials, or null.");
        if (manifest.Priority < 0 || manifest.Priority > 1_000_000)
            throw new CrocModPackageException("Priority must be between 0 and 1,000,000.");
        if (manifest.Contributions is null)
            throw new CrocModPackageException("The contributions list is missing.");

        if (manifest.SchemaVersion == 2) CrocBundle.Validate(manifest);
        if (manifest.ProjectFiles is { } projectFiles)
        {
            if (manifest.SchemaVersion != 2 || projectFiles.Count > 128 ||
                projectFiles.Distinct(StringComparer.OrdinalIgnoreCase).Count() != projectFiles.Count)
                throw new CrocModPackageException("Invalid project file list.");
            foreach (string file in projectFiles)
            {
                ValidateRelativePath(file);
                if (!file.StartsWith("project/", StringComparison.Ordinal))
                    throw new CrocModPackageException("Project files must be under project/.");
            }
        }
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (CrocModContribution contribution in manifest.Contributions)
        {
            if (contribution is null) throw new CrocModPackageException("The contributions list contains a null entry.");
            Require(contribution.Id, "contributions[].id", 120);
            Require(contribution.Type, "contributions[].type", 40);
            if (!ids.Add(contribution.Id)) throw new CrocModPackageException($"Contribution id '{contribution.Id}' is repeated.");
            if (!string.IsNullOrWhiteSpace(contribution.File)) ValidateRelativePath(contribution.File);
            if ((contribution.Type is "asset-override" or "inventory-item" or "projectile-profile") &&
                string.IsNullOrWhiteSpace(contribution.Target) && string.IsNullOrWhiteSpace(contribution.RuntimeProfile))
                throw new CrocModPackageException($"Contribution '{contribution.Id}' needs a target or runtimeProfile.");
        }
    }

    static void ValidateReferencedFiles(CrocModManifest manifest, Func<string, bool> exists)
    {
        if (manifest.SchemaVersion == 2 && !exists("README.md"))
            throw new CrocModPackageException("A v2 package requires README.md at the root.");
        foreach (string file in manifest.ProjectFiles ?? [])
            if (!exists(file)) throw new CrocModPackageException($"Missing project file '{file}'.");
        foreach (CrocModContribution contribution in manifest.Contributions)
        {
            if (string.IsNullOrWhiteSpace(contribution.File)) continue;
            if (!exists(contribution.File))
                throw new CrocModPackageException($"Contribution '{contribution.Id}' refers to missing or unsafe file '{contribution.File}'.");
        }
    }

    static void ValidateArchiveEntries(IReadOnlyCollection<ZipArchiveEntry> entries)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ZipArchiveEntry entry in entries)
        {
            bool directory = entry.Name.Length == 0;
            string name = directory ? entry.FullName.TrimEnd('/') : entry.FullName;
            if (name.Length == 0) continue;
            ValidateRelativePath(name);
            if (!names.Add(name)) throw new CrocModPackageException($"The archive repeats the entry '{name}'.");

            // Refuse Unix symbolic-link entries so the same package cannot become an
            // extraction escape if a future importer materializes its payload files.
            int unixType = (entry.ExternalAttributes >> 16) & 0xF000;
            if (unixType == 0xA000) throw new CrocModPackageException($"Symbolic link entry '{name}' is not allowed.");
        }
    }

    static void ValidateRelativePath(string path)
    {
        if (Path.IsPathRooted(path) || path.Contains('\\') || path.StartsWith('/') ||
            path.Split('/').Any(part => part is "" or "." or "..") || path.Contains(':'))
            throw new CrocModPackageException($"Contribution file path '{path}' must be a safe relative path using forward slashes.");
    }

    static void Require(string? value, string field, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength)
            throw new CrocModPackageException($"Manifest field '{field}' is required and must be no longer than {maximumLength} characters.");
    }

    static byte[] ReadBounded(Stream source, int maximumBytes, string label)
    {
        using (source)
        using (var buffer = new MemoryStream())
        {
            byte[] chunk = new byte[8192];
            int read;
            while ((read = source.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (buffer.Length + read > maximumBytes)
                    throw new CrocModPackageException($"{label} exceeds the {maximumBytes / 1024} KiB limit.");
                buffer.Write(chunk, 0, read);
            }
            return buffer.ToArray();
        }
    }
}

public sealed record CrocModManifest(
    string Format,
    int SchemaVersion,
    string Id,
    string Name,
    string Version,
    string Author,
    string Description,
    string Game,
    int Priority,
    string? Homepage,
    IReadOnlyList<CrocModContribution> Contributions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? ProjectFiles = null);

public sealed record CrocModContribution(
    string Type,
    string Id,
    string? Target,
    string? File,
    string? RuntimeProfile,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OriginalSha256 = null);

public sealed class CrocModPackageException : Exception
{
    public CrocModPackageException(string message) : base(message) { }
    public CrocModPackageException(string message, Exception innerException) : base(message, innerException) { }
}
