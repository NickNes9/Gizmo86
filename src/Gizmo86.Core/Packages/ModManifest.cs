namespace Gizmo86.Core.Packages;

public sealed record ModArchiveFingerprint(string Name, long Length, string Sha256);

public sealed record ModGameFingerprint(
    string ExecutableSha256,
    string IndexSha256,
    IReadOnlyList<ModArchiveFingerprint> Archives);

public sealed record ModAssetEntry(
    string Category,
    string Name,
    string OriginalSha256,
    string ReplacementSha256,
    string Payload);

public sealed record ModManifest(
    int SchemaVersion,
    string Title,
    string Author,
    string Version,
    ModGameFingerprint SupportedGame,
    IReadOnlyList<ModAssetEntry> Assets,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> Conflicts,
    string? RuntimeSettings);

public static class ModManifestValidator
{
    // Lowercase hex only. Accepting uppercase would let a manifest's hash field and its
    // payload path disagree in case while still comparing equal, so the shape is narrowed
    // rather than the comparison made case-insensitive.
    public static bool IsSha256Hex(string value)
    {
        if (value.Length != 64)
            return false;
        foreach (char character in value)
        {
            bool digit = character is >= '0' and <= '9';
            bool lower = character is >= 'a' and <= 'f';
            if (!digit && !lower)
                return false;
        }
        return true;
    }

    public static void Validate(ModManifest manifest)
    {
        if (manifest.SchemaVersion != ModPackage.SchemaVersion)
        {
            throw new ModPackageException(
                $"The manifest declares schemaVersion {manifest.SchemaVersion}, but this build requires {ModPackage.SchemaVersion}.");
        }

        RequireText(manifest.Title, "title");
        RequireText(manifest.Author, "author");
        RequireText(manifest.Version, "version");

        RequireHash(manifest.SupportedGame.ExecutableSha256, "supportedGame.executableSha256");
        RequireHash(manifest.SupportedGame.IndexSha256, "supportedGame.indexSha256");
        foreach (ModArchiveFingerprint archive in manifest.SupportedGame.Archives)
        {
            RequireText(archive.Name, "supportedGame.archives[].name");
            if (archive.Length < 0)
                throw new ModPackageException($"The archive '{archive.Name}' has a negative length {archive.Length}.");
            RequireHash(archive.Sha256, $"supportedGame.archives['{archive.Name}'].sha256");
        }

        foreach (ModAssetEntry asset in manifest.Assets)
        {
            RequireText(asset.Category, "assets[].category");
            RequireText(asset.Name, "assets[].name");
            RequireHash(asset.OriginalSha256, "assets[].originalSha256");
            RequireHash(asset.ReplacementSha256, "assets[].replacementSha256");

            // The payload path is derived from the hash, so the two are checked against each
            // other rather than trusted: a manifest that points at another asset's payload
            // would otherwise pass every shape check.
            string expected = ModPackage.PayloadEntryName(asset.ReplacementSha256);
            if (!string.Equals(asset.Payload, expected, StringComparison.Ordinal))
            {
                throw new ModPackageException(
                    $"The asset '{asset.Category}/{asset.Name}' declares payload '{asset.Payload}' but its replacementSha256 requires '{expected}'.");
            }
        }

        var identities = new HashSet<string>(StringComparer.Ordinal);
        foreach (ModAssetEntry asset in manifest.Assets)
        {
            string identity = asset.Category + "/" + asset.Name;
            if (!identities.Add(identity))
                throw new ModPackageException($"The manifest lists the asset '{identity}' more than once.");
        }

        foreach (string dependency in manifest.Dependencies)
            RequireText(dependency, "dependencies[]");
        foreach (string conflict in manifest.Conflicts)
            RequireText(conflict, "conflicts[]");
    }

    private static void RequireText(string value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ModPackageException($"The manifest field '{field}' is required and cannot be blank.");
    }

    private static void RequireHash(string value, string field)
    {
        if (!IsSha256Hex(value))
            throw new ModPackageException($"The manifest field '{field}' must be 64 lowercase hex characters, but was '{value}'.");
    }
}
